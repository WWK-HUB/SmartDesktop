using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SmartDesktop.App;

internal partial class DesktopWidgetCard : UserControl, IDesktopBoardCard
{
    private static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
    private readonly DesktopPanels? _owner;
    private readonly DesktopPanelBoard? _board;
    private DesktopWidget _widget;
    private DateOnly? _selectedMonth;
    private (DateOnly Month, DateOnly Today, DesktopWidget? Event)? _lastCalendar;
    private WeatherForecast? _forecast;
    private CancellationTokenSource? _weatherRequest;
    private DateTimeOffset _nextWeatherTry;
    private string? _weatherFailure;
    private bool _retryThrottled;
    private int _lastFocusSeconds = -1;
    private FocusTimer? _lastTimer;
    private bool _wideLayout;

    public Guid CardId => _widget.Id;
    public FrameworkElement View => this;
    public bool Wide => _widget.Wide;
    public bool IsInViewport { get; private set; }
    public bool HasOpenMenu => MoreButton.ContextMenu.IsOpen;
    public TranslateTransform PositionMotion { get; } = new();
    internal WidgetKind Kind => _widget.Kind;

    internal DesktopWidgetCard(DesktopWidget widget, DesktopPanels? owner = null, DesktopPanelBoard? board = null)
    {
        _widget = widget;
        _owner = owner;
        _board = board;
        InitializeComponent();
        RenderTransform = PositionMotion;
        TitleText.Text = WidgetDisplay.Title(widget.Kind);
        AutomationProperties.SetName(this, TitleText.Text);
        switch (widget.Kind)
        {
            case WidgetKind.Weather: WeatherBody.Visibility = Visibility.Visible; break;
            case WidgetKind.Clock: ClockBody.Visibility = Visibility.Visible; break;
            case WidgetKind.Calendar: CalendarBody.Visibility = Visibility.Visible; break;
            case WidgetKind.Countdown: CountdownBody.Visibility = Visibility.Visible; break;
            case WidgetKind.Focus: FocusBody.Visibility = Visibility.Visible; break;
            case WidgetKind.Todo: TodoBody.Visibility = Visibility.Visible; break;
        }
        if (board is not null) board.AttachTitleDrag(TitleGrip, this);
        if (owner is null)
        {
            IsHitTestVisible = false;
            Focusable = false;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
            MoreButton.Visibility = DragGlyph.Visibility = Visibility.Collapsed;
            TodoEdit.Visibility = Visibility.Collapsed;
            if (widget.City is { } sample) _forecast = DesktopWeather.Sample(sample, DateTimeOffset.UtcNow);
        }
        else if (widget.City is { } city) LoadCity(city);
        if (Kind == WidgetKind.Weather) RenderWeather();
        Tick(DateTimeOffset.UtcNow);
    }

    internal void UpdateWidget(DesktopWidget widget)
    {
        var changesCity = _widget.City != widget.City;
        var changesUnits = _widget.Fahrenheit != widget.Fahrenheit;
        _widget = widget;
        if (changesCity && widget.City is { } city) LoadCity(city);
        if (changesCity || changesUnits) RenderWeather();
        if (widget.Kind == WidgetKind.Focus) _lastFocusSeconds = -1;
        Tick(DateTimeOffset.UtcNow);
    }

    public void SetViewportVisibility(bool visible)
    {
        if (IsInViewport == visible) return;
        IsInViewport = visible;
        if (visible) Tick(DateTimeOffset.UtcNow);
        else CancelWeather();
    }

    internal void ShowWideLayout(bool wide)
    {
        if (_wideLayout == wide) return;
        _wideLayout = wide;
        if (Kind == WidgetKind.Weather) RenderWeather();
    }

    internal void Tick(DateTimeOffset now)
    {
        switch (Kind)
        {
            case WidgetKind.Clock: RenderClock(now); break;
            case WidgetKind.Calendar: RenderCalendar(DateOnly.FromDateTime(now.LocalDateTime)); break;
            case WidgetKind.Countdown: RenderCountdown(DateOnly.FromDateTime(now.LocalDateTime)); break;
            case WidgetKind.Focus: RenderFocus(now); break;
            case WidgetKind.Todo: RenderTodo(DateOnly.FromDateTime(now.LocalDateTime)); break;
            case WidgetKind.Weather:
                if (_forecast is null && _weatherFailure is null) RenderWeather();
                if (IsInViewport && _owner is not null && _weatherRequest is null && now >= _nextWeatherTry)
                    _ = RefreshWeatherAsync(now);
                break;
        }
    }

    private void RenderClock(DateTimeOffset now)
    {
        var time = WidgetDisplay.ClockTime(_widget, now);
        TimeText.Text = time.ToString(_widget.TwelveHour ? "hh:mm" : "HH:mm", Chinese);
        ClockDate.Text = (_widget.TwelveHour ? time.ToString("tt", Chinese) + " · " : "") + time.ToString("M月d日 dddd", Chinese);
        var zone = _widget.TimeZoneId is { } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var match) ? match : null;
        ZoneText.Text = zone?.DisplayName ?? "";
        ZoneText.Visibility = zone is null ? Visibility.Collapsed : Visibility.Visible;
        ZoneText.ToolTip = ZoneText.Text;
    }

    private void RenderCalendar(DateOnly today)
    {
        var month = _selectedMonth ?? new DateOnly(today.Year, today.Month, 1);
        var countdown = _owner?.Widgets.FirstOrDefault(item => item.Kind == WidgetKind.Countdown);
        var state = (month, today, countdown);
        if (_lastCalendar == state) return;
        _lastCalendar = state;
        MonthLabel.Text = month.ToString("yyyy.MM", Chinese);
        CalendarDays.Children.Clear();
        foreach (var day in WidgetDisplay.CalendarDays(month))
        {
            var current = day.Month == month.Month;
            var isToday = day == today;
            var isEvent = day == countdown?.EventDate;
            var number = new TextBlock
            {
                Text = day.Day.ToString(CultureInfo.InvariantCulture), FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Opacity = current || isToday || isEvent ? 1 : 0.65,
                TextDecorations = isEvent ? TextDecorations.Underline : null,
                FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal
            };
            var cell = new Border
            {
                Width = 21, Height = 21, CornerRadius = new(10.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = number
            };
            number.SetResourceReference(TextBlock.ForegroundProperty,
                isToday ? "PartitionAccentInk" : isEvent ? "PartitionWarm" : current ? "PartitionInk" : "PartitionMuted");
            if (isToday)
            {
                number.Effect = null;
                cell.SetResourceReference(Border.BackgroundProperty, "PartitionEmphasis");
            }
            else if (isEvent)
            {
                cell.BorderThickness = new Thickness(1);
                cell.SetResourceReference(Border.BorderBrushProperty, "PartitionWarm");
            }
            var date = day.ToString("yyyy年M月d日 dddd", Chinese);
            AutomationProperties.SetName(cell, isEvent ? $"{date} · {countdown!.EventName}" : date);
            if (isEvent) cell.ToolTip = $"{date} · {countdown!.EventName}";
            CalendarDays.Children.Add(cell);
        }
        var target = countdown?.EventDate;
        CalendarEvent.Visibility = target is { } dateValue && dateValue.Year == month.Year && dateValue.Month == month.Month
            ? Visibility.Visible : Visibility.Hidden;
        CalendarEvent.Text = target is { } value ? $"{value:M月d日} · {countdown!.EventName}" : "";
        CalendarEvent.ToolTip = CalendarEvent.Text;
    }

    private void PreviousMonth(object sender, RoutedEventArgs e) => ShiftMonth(-1);
    private void NextMonth(object sender, RoutedEventArgs e) => ShiftMonth(1);
    private void TodayMonth(object sender, RoutedEventArgs e)
    {
        _selectedMonth = null;
        Tick(DateTimeOffset.UtcNow);
    }

    private void ShiftMonth(int delta)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var month = _selectedMonth ?? new DateOnly(today.Year, today.Month, 1);
        if (delta < 0 && month == DateOnly.MinValue || delta > 0 && month.Year == 9999 && month.Month == 12) return;
        _selectedMonth = month.AddMonths(delta);
        RenderCalendar(today);
    }

    private void RenderCountdown(DateOnly today)
    {
        var target = _widget.EventDate!.Value;
        var close = target.DayNumber - today.DayNumber is >= 0 and <= 3;
        DaysLeft.Text = WidgetDisplay.Countdown(today, target);
        DaysLeft.SetResourceReference(TextBlock.ForegroundProperty, close ? "PartitionWarm" : "PartitionInk");
        TitleMark.SetResourceReference(Border.BackgroundProperty, close ? "PartitionWarm" : "PartitionEmphasis");
        EventTitle.Text = _widget.EventName;
        EventTitle.ToolTip = EventTitle.Text;
        EventDate.Text = target.ToString("yyyy年M月d日 dddd", Chinese);
    }

    private void RenderFocus(DateTimeOffset now)
    {
        var timer = _widget.CurrentTimer;
        var left = WidgetDisplay.SecondsLeft(_widget, now);
        if (_lastFocusSeconds == left && _lastTimer == timer) return;
        _lastFocusSeconds = left;
        _lastTimer = timer;
        FocusTime.Text = WidgetDisplay.FormatSeconds(left);
        var work = timer.Phase == FocusPhase.Work;
        FocusPhaseLabel.Text = left == 0 ? (work ? "专注完成" : "休息完成") : (work ? "专注" : "休息");
        FocusToggle.Content = left == 0 ? (work ? "开始休息" : "开始专注") : timer.EndsUtc is not null ? "暂停" :
            timer.PausedSeconds is not null ? "继续" : "开始";
        var fraction = left / (double)WidgetDisplay.Duration(_widget, timer.Phase);
        FocusProgress.Data = ProgressGeometry(fraction);
    }

    private static Geometry ProgressGeometry(double fraction)
    {
        if (fraction <= 0) return Geometry.Empty;
        const double center = 52;
        const double radius = 41.5;
        if (fraction >= 1) return new EllipseGeometry(new(center, center), radius, radius);
        var angle = 2 * Math.PI * fraction;
        var end = new Point(center + radius * Math.Sin(angle), center - radius * Math.Cos(angle));
        return new PathGeometry([new PathFigure(new Point(center, center - radius),
            [new ArcSegment(end, new Size(radius, radius), 0, fraction > 0.5, SweepDirection.Clockwise, true)], false)]);
    }

    private void FocusToggle_Click(object sender, RoutedEventArgs e) => ChangeTimer(FocusAction.Toggle);
    private void FocusReset_Click(object sender, RoutedEventArgs e) => ChangeTimer(FocusAction.Reset);
    private void ChangeTimer(FocusAction action) =>
        SetError(_owner?.PutWidget(_widget with { Timer = WidgetDisplay.ChangeTimer(_widget, DateTimeOffset.UtcNow, action) }));

    private void LoadCity(WeatherCity city)
    {
        CancelWeather();
        _forecast = _owner?.Weather.Cached(city);
        _nextWeatherTry = _forecast is { } data && data.UpdatedUtc <= DateTimeOffset.UtcNow
            ? data.UpdatedUtc + DesktopWeather.RefreshInterval : default;
        _weatherFailure = null;
        _retryThrottled = false;
    }

    private void CancelWeather()
    {
        var pending = _weatherRequest;
        _weatherRequest = null;
        pending?.Cancel();
    }

    private async Task RefreshWeatherAsync(DateTimeOffset now)
    {
        if (_owner is null || _widget.City is not { } city || _weatherRequest is not null) return;
        using var request = new CancellationTokenSource();
        _weatherRequest = request;
        RenderWeather();
        try
        {
            var forecast = await _owner.Weather.ForecastAsync(city, now, request.Token);
            if (_weatherRequest != request) return;
            _forecast = forecast;
            _owner.Weather.Remember(forecast);
            _nextWeatherTry = now + DesktopWeather.RefreshInterval;
            _weatherFailure = null;
            _retryThrottled = false;
        }
        catch (Exception error) when (DesktopWeather.IsRequestError(error))
        {
            if (_weatherRequest != request) return;
            _weatherFailure = DesktopWeather.ErrorMessage(error);
            _retryThrottled = error is System.Net.Http.HttpRequestException { StatusCode: System.Net.HttpStatusCode.TooManyRequests };
            _nextWeatherTry = now + (_retryThrottled ? DesktopWeather.RefreshInterval : TimeSpan.FromMinutes(5));
        }
        finally
        {
            if (_weatherRequest == request)
            {
                _weatherRequest = null;
                RenderWeather();
            }
        }
    }

    private void RenderWeather()
    {
        CityText.Text = _widget.City?.Label;
        CityText.ToolTip = CityText.Text;
        ForecastDays.Visibility = _wideLayout && _forecast is not null ? Visibility.Visible : Visibility.Collapsed;
        WeatherRetry.Visibility = _weatherFailure is not null && !_retryThrottled && _weatherRequest is null && _owner is not null
            ? Visibility.Visible : Visibility.Collapsed;
        if (_forecast is not { } data)
        {
            Temperature.Text = "—";
            Conditions.Text = _weatherFailure ?? "正在获取天气…";
            WeatherGlyph.Text = "";
            WeatherUpdate.Text = "";
            ForecastDays.ItemsSource = null;
            TitleMark.SetResourceReference(Border.BackgroundProperty, "PartitionEmphasis");
            return;
        }
        var (glyph, condition) = WeatherStyle(data.Code, data.IsDay);
        var tone = data.IsDay && data.Code is 0 or 1 or 2 ? "PartitionWarm" : "PartitionCool";
        Temperature.Text = Unit(data.Temperature);
        TitleMark.SetResourceReference(Border.BackgroundProperty, tone);
        WeatherGlyph.SetResourceReference(TextBlock.ForegroundProperty, tone);
        WeatherGlyph.Text = glyph;
        var today = data.Days[0];
        var rain = today.RainChance is { } chance ? $" · 降雨 {chance}%" : "";
        Conditions.Text = $"{condition} · {Unit(today.Low)} / {Unit(today.High)}{rain}";
        var lastUpdate = data.UpdatedUtc.ToLocalTime().ToString("M/d HH:mm", Chinese);
        WeatherUpdate.Text = _owner is null ? "样式预览" :
            _weatherFailure is not null ? $"更新失败 · 上次 {lastUpdate}" : $"更新于 {lastUpdate}";
        WeatherUpdate.ToolTip = _weatherFailure ?? WeatherUpdate.Text;
        ForecastDays.ItemsSource = _wideLayout ? data.Days.Select(day =>
        {
            var (icon, label) = WeatherStyle(day.Code, true);
            return $"{day.Date.ToString("ddd", Chinese)}  {icon} {label}\n{Unit(day.Low)} / {Unit(day.High)}";
        }).ToArray() : null;
    }

    private string Unit(double celsius) => _widget.Fahrenheit ? $"{Math.Round(celsius * 9 / 5 + 32):0}°F" : $"{Math.Round(celsius):0}°C";

    private static (string Glyph, string Name) WeatherStyle(int code, bool day) => code switch
    {
        0 => (day ? "☀" : "☾", "晴"),
        1 or 2 => (day ? "⛅" : "☾", "少云"),
        3 => ("☁", "阴"),
        45 or 48 => ("≋", "雾"),
        71 or 73 or 75 or 77 or 85 or 86 => ("❄", "雪"),
        >= 95 => ("ϟ", "雷雨"),
        >= 51 and <= 82 => ("☂", "雨"),
        _ => ("·", "天气")
    };

    private void Retry_Click(object sender, RoutedEventArgs e) => _ = RefreshWeatherAsync(DateTimeOffset.UtcNow);
    private void Source_Click(object sender, RoutedEventArgs e)
    {
        if (_owner is null) return;
        try { Process.Start(new ProcessStartInfo(DesktopWeather.Attribution) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { SetError("暂时无法打开天气数据来源。"); }
    }

    private void ShowMenu(object sender, RoutedEventArgs e)
    {
        WidthItem.IsEnabled = _board?.Columns == 2;
        WidthItem.Header = Wide ? "恢复单列" : "横跨两列";
        MoreButton.ContextMenu.PlacementTarget = MoreButton;
        MoreButton.ContextMenu.IsOpen = true;
    }

    private void Edit_Click(object sender, RoutedEventArgs e) => _owner?.OpenWidgetSettings(CardId);
    private void MoveEarlier(object sender, RoutedEventArgs e) => _owner?.MoveCard(this, -1);
    private void MoveLater(object sender, RoutedEventArgs e) => _owner?.MoveCard(this, 1);
    private void Resize_Click(object sender, RoutedEventArgs e) => SetError(_owner?.PutWidget(_widget with { Wide = !Wide }));
    private void Remove_Click(object sender, RoutedEventArgs e) => SetError(_owner?.RemoveWidget(CardId));

    internal void SetError(string? error)
    {
        ErrorText.Text = error;
        ErrorText.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
    }

}
