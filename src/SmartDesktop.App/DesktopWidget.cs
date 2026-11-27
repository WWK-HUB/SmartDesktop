using System.Globalization;
using System.Text.Json.Serialization;

namespace SmartDesktop.App;

internal enum WidgetKind { Weather, Clock, Calendar, Countdown, Focus, Todo }
internal enum FocusPhase { Work, Break }
internal enum FocusAction { Toggle, Reset }

internal sealed record WeatherCity(long Id, string Name, string Area, double Latitude, double Longitude)
{
    [JsonIgnore]
    public string Label => string.IsNullOrWhiteSpace(Area) ? Name : $"{Name} · {Area}";
    internal bool IsValid => Id > 0 && Name is { Length: > 0 and <= 160 } && Area is { Length: <= 300 } &&
        double.IsFinite(Latitude) && Latitude is >= -90 and <= 90 &&
        double.IsFinite(Longitude) && Longitude is >= -180 and <= 180;
}

internal sealed record FocusTimer(FocusPhase Phase = FocusPhase.Work, DateTimeOffset? EndsUtc = null, int? PausedSeconds = null);

internal sealed record DesktopTodo(Guid Id, string Title, DateOnly? Due, string? Attachment, bool Completed = false)
{
    internal const int Limit = 40;
    internal bool IsValid => Id != Guid.Empty && Title is { Length: > 0 and <= 80 } &&
        !string.IsNullOrWhiteSpace(Title) && !Title.Any(char.IsControl) &&
        (Attachment is null || string.Equals(Attachment, DesktopPanelStore.LocalPath(Attachment), StringComparison.OrdinalIgnoreCase));
}

internal sealed record DesktopWidget(Guid Id, WidgetKind Kind, bool Wide = false)
{
    public WeatherCity? City { get; init; }
    public bool Fahrenheit { get; init; }
    public string? TimeZoneId { get; init; }
    public bool TwelveHour { get; init; }
    public string? EventName { get; init; }
    public DateOnly? EventDate { get; init; }
    public int FocusMinutes { get; init; } = 25;
    public int BreakMinutes { get; init; } = 5;
    public FocusTimer? Timer { get; init; }
    public DesktopTodo[]? Tasks { get; init; }

    internal FocusTimer CurrentTimer => Timer ?? new();
    internal bool IsValid => Id != Guid.Empty && (Kind switch
    {
        WidgetKind.Weather => City is { IsValid: true },
        WidgetKind.Clock => TimeZoneId is null or { Length: <= 128 },
        WidgetKind.Calendar => true,
        WidgetKind.Countdown => EventName is { Length: > 0 and <= 48 } && EventDate is not null,
        WidgetKind.Focus => FocusMinutes is >= 1 and <= 180 && BreakMinutes is >= 1 and <= 60 &&
            Enum.IsDefined(CurrentTimer.Phase) && CurrentTimer.PausedSeconds is null or >= 1 and <= 10800 &&
            (CurrentTimer.EndsUtc is null || CurrentTimer.PausedSeconds is null),
        WidgetKind.Todo => Tasks is null || Tasks.Length <= DesktopTodo.Limit &&
            Tasks.All(item => item is { IsValid: true }) && Tasks.DistinctBy(item => item.Id).Count() == Tasks.Length,
        _ => false
    });
}

internal static class WidgetDisplay
{
    internal static string Title(WidgetKind kind) => kind switch
    {
        WidgetKind.Weather => "天气",
        WidgetKind.Clock => "时钟",
        WidgetKind.Calendar => "月历",
        WidgetKind.Countdown => "倒数日",
        WidgetKind.Focus => "专注计时",
        WidgetKind.Todo => "待办",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    internal static DateTimeOffset ClockTime(DesktopWidget widget, DateTimeOffset utc)
    {
        if (widget.TimeZoneId is { } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
            return TimeZoneInfo.ConvertTime(utc, zone);
        return utc.ToLocalTime();
    }

    internal static DateOnly[] CalendarDays(DateOnly month)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        var offset = ((int)first.DayOfWeek + 6) % 7;
        return Enumerable.Range(0, 42).Select(i => (long)first.DayNumber - offset + i)
            .Select(day => day >= DateOnly.MinValue.DayNumber && day <= DateOnly.MaxValue.DayNumber
                ? DateOnly.FromDayNumber((int)day) : default).ToArray();
    }

    internal static string Countdown(DateOnly today, DateOnly target) => (target.DayNumber - today.DayNumber) switch
    {
        > 0 and var remaining => $"还剩 {remaining} 天",
        < 0 and var past => $"已过去 {-past} 天",
        _ => "就是今天"
    };

    internal static int Duration(DesktopWidget widget, FocusPhase phase) =>
        60 * (phase == FocusPhase.Work ? widget.FocusMinutes : widget.BreakMinutes);

    internal static int SecondsLeft(DesktopWidget widget, DateTimeOffset now)
    {
        var timer = widget.CurrentTimer;
        var total = Duration(widget, timer.Phase);
        return timer.EndsUtc is { } end ? (int)Math.Clamp(Math.Ceiling((end - now).TotalSeconds), 0, total)
            : Math.Min(total, timer.PausedSeconds ?? total);
    }

    internal static FocusTimer ChangeTimer(DesktopWidget widget, DateTimeOffset now, FocusAction action)
    {
        if (action == FocusAction.Reset) return new();
        var timer = widget.CurrentTimer;
        var left = SecondsLeft(widget, now);
        if (timer.EndsUtc is null) return timer with { EndsUtc = now.AddSeconds(left), PausedSeconds = null };
        if (left != 0) return timer with { EndsUtc = null, PausedSeconds = left };
        var next = timer.Phase == FocusPhase.Work ? FocusPhase.Break : FocusPhase.Work;
        return new(next, now.AddSeconds(Duration(widget, next)));
    }

    internal static string FormatSeconds(int seconds) =>
        string.Create(CultureInfo.InvariantCulture, $"{seconds / 60:D2}:{seconds % 60:D2}");
}

internal static class DesktopBoardOrder
{
    internal static Guid[] Normalize(Guid[]? order, DesktopPanel[] panels, DesktopWidget[] widgets)
    {
        var live = panels.Select(panel => panel.Id).Concat(widgets.Select(widget => widget.Id)).ToArray();
        var missing = live.ToHashSet();
        return [.. (order ?? []).Where(missing.Remove), .. live.Where(missing.Contains)];
    }

    // Update file slots while keeping widgets in the user's chosen mixed order. Newly created files go last.
    internal static Guid[] WithPanels(DesktopPanelState state, DesktopPanel[] panels)
    {
        var oldFiles = state.Panels.Select(panel => panel.Id).ToHashSet();
        var liveFiles = panels.Select(panel => panel.Id).ToHashSet();
        var widgets = state.Widgets ?? [];
        var order = Normalize(state.BoardOrder, state.Panels, widgets);
        var existing = new Queue<Guid>(panels.Select(panel => panel.Id).Where(oldFiles.Contains));
        return [.. order.Where(id => !oldFiles.Contains(id) || liveFiles.Contains(id))
            .Select(id => oldFiles.Contains(id) ? existing.Dequeue() : id),
            .. panels.Select(panel => panel.Id).Where(id => !oldFiles.Contains(id))];
    }
}
