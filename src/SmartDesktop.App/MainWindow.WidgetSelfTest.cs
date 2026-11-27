using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private async Task VerifyDesktopWidgetsAsync(string folder, Action<bool, string> check, Func<Button, Task> click)
    {
        check(WidgetsPage.Visibility == Visibility.Collapsed && _widgetButtons.Count == 0,
            "the partition page does not show or build the widget library");
        await click(WidgetsNav);
        check(Page == "小组件" && WidgetsPage.Visibility == Visibility.Visible && PanelsPage.Visibility == Visibility.Collapsed,
            "widget navigation opens a dedicated management page");
        await Capture($"{folder}/11-widgets.png");
        check(_widgetButtons.Count == 6 && _desktopPanels.Widgets.Length == 0 && _desktopPanels.Board is null,
            "six preview cards are available in a fresh profile without populating the desktop");
        await click(_widgetButtons[WidgetKind.Clock].Primary);
        await click(_widgetButtons[WidgetKind.Calendar].Primary);
        await click(_widgetButtons[WidgetKind.Focus].Primary);
        var board = _desktopPanels.Board!;
        check(board.Cards.Count == 0 && board.WidgetCards.Count == 3, "widgets work without file partitions or model settings");
        await click(_widgetButtons[WidgetKind.Weather].Primary);
        check(Page == "小组件" && WidgetEditorHost.IsVisible, "widget settings open in the widget page");
        var searchRow = WidgetFields.Children.OfType<WrapPanel>().Single();
        searchRow.Children.OfType<TextBox>().Single().Text = "上海";
        await click(searchRow.Children.OfType<Button>().Single());
        WidgetFields.Children.OfType<ComboBox>().Last().SelectedIndex = 1;
        await click(SaveWidgetButton);
        var weather = _desktopPanels.Widgets.Single(widget => widget.Kind == WidgetKind.Weather);
        check(weather.City == DesktopWeather.SampleCity && weather.Fahrenheit, "city selection and temperature unit apply in the same window");
        await click(_widgetButtons[WidgetKind.Countdown].Primary);
        WidgetFields.Children.OfType<TextBox>().Single().Text = "项目截止";
        WidgetFields.Children.OfType<DatePicker>().Single().SelectedDate = DateTime.Today;
        await click(SaveWidgetButton);
        var calendar = board.WidgetCards.Single(card => card.Kind == WidgetKind.Calendar);
        check(calendar.CalendarDays.Children.Count == 42 && calendar.CalendarEvent.Text.Contains("项目截止") &&
            board.WidgetCards.Single(card => card.Kind == WidgetKind.Countdown).DaysLeft.Text == "就是今天",
            "the calendar marks the saved countdown and renders a stable six-week grid");
        var weatherCard = board.WidgetCards.Single(card => card.Kind == WidgetKind.Weather);
        weatherCard.SetViewportVisibility(true);
        check(weatherCard.Temperature.Text.EndsWith("°F") && weatherCard.CityText.Text.Contains("上海"),
            "visible weather card displays the configured city and unit");
        await VerifyTodoAsync(folder, check, click, board);
        var widgetRoot = Path.GetFullPath(Path.Combine(folder, $"widgets-{Guid.NewGuid():N}"));
        var store = new DesktopPanelStore(widgetRoot);
        var alpha = new DesktopPanel(Guid.NewGuid(), "课程资料", []);
        var beta = new DesktopPanel(Guid.NewGuid(), "开发工具", []);
        store.Save([alpha, beta]);
        using (var panels = new DesktopPanels(this, widgetRoot, nativeDesktop: false))
        {
            panels.Start();
            var mixed = panels.Board!;
            var clock = new DesktopWidget(Guid.NewGuid(), WidgetKind.Clock, Wide: true) { TimeZoneId = "UTC", TwelveHour = true };
            check(panels.PutWidget(clock) is null && mixed.CardOrder.SequenceEqual([alpha.Id, beta.Id, clock.Id]) &&
                panels.PutWidget(clock with { Id = Guid.NewGuid() }) is not null,
                "adding appends one widget and duplicate kinds are rejected");
            var card = mixed.WidgetCards.Single();
            check(panels.InsertCard(card, beta.Id, after: false) && mixed.CardOrder.SequenceEqual([alpha.Id, clock.Id, beta.Id]),
                "a widget can be inserted between two file cards");
            panels.MoveCard(card, 1);
            check(mixed.CardOrder.SequenceEqual([alpha.Id, beta.Id, clock.Id]), "one-step card movement follows mixed order");
            check(panels.InsertCard(mixed.Cards[1], clock.Id, after: true) &&
                mixed.CardOrder.SequenceEqual([alpha.Id, clock.Id, beta.Id]), "a file card can land on the other side of a widget");
            mixed.Place(new Rect(0, 0, 1300, 720));
            mixed.UpdateLayout();
            check(Grid.GetColumnSpan(card) == 3, "a wide widget spans both columns");
            mixed.Place(new Rect(0, 0, 800, 540));
            mixed.UpdateLayout();
            check(Grid.GetColumnSpan(card) == 1 && store.Read().Widgets!.Single().Wide,
                "a narrow work area falls back to one column without losing the saved widget width");
            var doc = Path.Combine(widgetRoot, "synthetic.txt");
            File.WriteAllText(doc, "widget test");
            check(panels.Drop(mixed.Cards[0], new DataObject(DataFormats.FileDrop, new[] { doc }), null) &&
                panels.Panels[0].Paths.SequenceEqual([doc]), "a file drop still targets the original file partition");
            var plan = new AiDesktopPanelPlan([new("智能资料", [new("w1", "synthetic", doc)])], 0);
            check(panels.Apply(plan) is null && panels.BoardOrder.Take(3).SequenceEqual([alpha.Id, clock.Id, beta.Id]) &&
                panels.BoardOrder[^1] == panels.Panels.Last().Id, "a new AI partition is appended without moving widgets");
        }
        using (var reopened = new DesktopPanels(this, widgetRoot, nativeDesktop: false))
        {
            reopened.Start();
            check(reopened.Widgets.Single() is { Wide: true, TimeZoneId: "UTC", TwelveHour: true } &&
                reopened.BoardOrder[1] == reopened.Widgets.Single().Id, "restart restores widget settings and mixed order");
            check(reopened.RestoreAllAvailable(cancelPanels: true).Issues.Length == 0 && reopened.Panels.Length == 0 &&
                reopened.Board?.WidgetCards.Count == 1 &&
                store.Load().Length == 0, "restoring desktop leaves the widget board available");
            check(reopened.RemoveWidget(reopened.Widgets.Single().Id) is null && reopened.Board is null,
                "removing the last widget closes the empty board");
        }
        foreach (var kind in Enum.GetValues<WidgetKind>()) await click(_widgetButtons[kind].Remove);
        check(_desktopPanels.Board is null, "removing all widget kinds leaves the fresh profile empty");
        await click(PanelsNav);
        PanelsPage.ScrollToTop();
        Status("");

        var today = new DateOnly(2024, 2, 29);
        var now = new DateTimeOffset(2024, 2, 29, 12, 0, 0, TimeSpan.Zero);
        check(WidgetDisplay.CalendarDays(today)[0] == new DateOnly(2024, 1, 29) &&
            WidgetDisplay.CalendarDays(today)[41] == new DateOnly(2024, 3, 10) &&
            WidgetDisplay.Countdown(today, today.AddDays(1)) == "还剩 1 天" &&
            WidgetDisplay.Countdown(today, today.AddDays(-1)) == "已过去 1 天", "leap month and countdown boundaries use calendar dates");
        var focus = new DesktopWidget(Guid.NewGuid(), WidgetKind.Focus);
        focus = focus with { Timer = WidgetDisplay.ChangeTimer(focus, now, FocusAction.Toggle) };
        check(WidgetDisplay.SecondsLeft(focus, now.AddMinutes(26)) == 0, "focus deadline remains correct after a suspended interval");
        var paused = focus with { Timer = WidgetDisplay.ChangeTimer(focus, now.AddMinutes(5), FocusAction.Toggle) };
        var resumed = WidgetDisplay.ChangeTimer(paused, now.AddHours(2), FocusAction.Toggle);
        check(resumed.EndsUtc == now.AddHours(2).AddMinutes(20) &&
            WidgetDisplay.ChangeTimer(focus, now.AddMinutes(26), FocusAction.Toggle) is { Phase: FocusPhase.Break, EndsUtc: not null },
            "pause preserves remaining time across restart and completion waits for an explicit break");

        var handler = new WidgetWeatherFake();
        using var api = new DesktopWeather(widgetRoot, mock: false, handler);
        var cities = await api.SearchAsync("Springfield", CancellationToken.None);
        check(cities.Length == 2 && cities[0].Label != cities[1].Label &&
            handler.Last?.Host == "geocoding-api.open-meteo.com", "weather search distinguishes same-name cities");
        var snapshot = await api.ForecastAsync(cities[0], now, CancellationToken.None);
        api.Remember(snapshot);
        check(snapshot.Days.Length == 3 && snapshot.Days[1].RainChance is null &&
            handler.Last?.Query.Contains("forecast_days=3") == true && handler.Last?.Query.Contains("Springfield") == false,
            "forecast uses city coordinates and handles missing precipitation probability");
        using var newWeather = new DesktopWeather(widgetRoot, mock: false);
        check(newWeather.Cached(cities[0])?.UpdatedUtc == now && newWeather.Cached(cities[1]) is null,
            "weather cache survives restart and cannot be shown for a different selected city");
        api.Remember(snapshot with { City = cities[1], Temperature = 19 });
        check(api.Cached(cities[0])?.Temperature == 23 && api.Cached(cities[1])?.Temperature == 19,
            "offline cache retains independent readings after switching cities");
        handler.Status = HttpStatusCode.TooManyRequests;
        await ExpectWeatherFailure("rate limit", "请求过多");
        handler.Status = HttpStatusCode.ServiceUnavailable;
        await ExpectWeatherFailure("offline service", "无法获取");
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

        async Task ExpectWeatherFailure(string name, string message)
        {
            try { await api.ForecastAsync(cities[0], now, CancellationToken.None); }
            catch (Exception error) when (DesktopWeather.IsRequestError(error))
            {
                check(DesktopWeather.ErrorMessage(error).Contains(message) && api.Cached(cities[0]) == snapshot,
                    $"{name} retains the last successful weather response");
                return;
            }
            check(false, $"{name} should fail the weather request");
        }
    }

    private sealed class WidgetWeatherFake : HttpMessageHandler
    {
        internal Uri? Last { get; private set; }
        internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request.RequestUri;
            var body = Last?.Host == "geocoding-api.open-meteo.com" ?
                """{"results":[{"id":1,"name":"Springfield","admin1":"Illinois","country":"US","latitude":39.8,"longitude":-89.6},{"id":2,"name":"Springfield","admin1":"Missouri","country":"US","latitude":37.2,"longitude":-93.3}]}""" :
                """{"current":{"temperature_2m":23,"weather_code":2,"is_day":1},"daily":{"time":["2024-02-29","2024-03-01","2024-03-02"],"weather_code":[2,61,0],"temperature_2m_min":[17,16,17],"temperature_2m_max":[25,21,24],"precipitation_probability_max":[20,null,5]}}""";
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(body) });
        }
    }
}
