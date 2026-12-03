using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private sealed record WidgetButtons(Button Primary, Button Locate, Button Remove, Border Badge);
    private sealed record ZoneOption(string Label, string? Id);
    private readonly Dictionary<WidgetKind, WidgetButtons> _widgetButtons = [];
    private (WidgetKind Kind, Guid Id, Func<DesktopWidget, DesktopWidget?> Read)? _widgetEditor;
    private CancellationTokenSource? _citySearch;

    private void WidgetStrip_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var available = e.NewSize.Width;
        if (available <= 10) return;
        var columns = Math.Clamp((int)(available / 220), 1, 3);
        var width = Math.Floor(available / columns) - 12;
        foreach (var card in WidgetsStrip.Children.OfType<Border>()) card.Width = width;
    }

    private void RefreshWidgetStrip()
    {
        _desktopPanels.Appearance.ApplyTo(WidgetsStrip.Resources);
        if (_widgetButtons.Count == 0)
            foreach (var kind in Enum.GetValues<WidgetKind>()) AddWidgetPreview(kind);
        foreach (var (kind, buttons) in _widgetButtons)
        {
            var configured = _desktopPanels.Widgets.Any(widget => widget.Kind == kind);
            buttons.Primary.Content = configured ? "设置" : "添加";
            AutomationProperties.SetName(buttons.Primary, (configured ? "设置" : "添加") + WidgetDisplay.Title(kind));
            buttons.Locate.Visibility = buttons.Remove.Visibility = buttons.Badge.Visibility =
                configured ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void AddWidgetPreview(WidgetKind kind)
    {
        var title = WidgetDisplay.Title(kind);
        var subtitle = kind switch
        {
            WidgetKind.Weather => "自选城市实况与三日预报",
            WidgetKind.Clock => "大字号时钟与多时区显示",
            WidgetKind.Calendar => "月视图联动倒数日标记",
            WidgetKind.Countdown => "关键日程与临近提醒",
            WidgetKind.Focus => "番茄专注与休息环形计时",
            WidgetKind.Todo => "截止日期与本地文件附件",
            _ => "桌面卡片组件"
        };
        var sample = new DesktopWidget(Guid.NewGuid(), kind) with
        {
            City = kind == WidgetKind.Weather ? DesktopWeather.SampleCity : null,
            EventName = "课程提交",
            EventDate = DateOnly.FromDateTime(DateTime.Today).AddDays(12),
            Tasks = kind == WidgetKind.Todo ?
                [new(Guid.NewGuid(), "整理课件", null, null), new(Guid.NewGuid(), "提交作业", DateOnly.FromDateTime(DateTime.Today), null)] : null
        };
        var preview = new DesktopWidgetCard(sample) { Width = 232 };
        var stage = new Border
        {
            Height = 108,
            CornerRadius = new(10),
            Padding = new Thickness(10, 8, 10, 8),
            Background = (Brush)FindResource("WidgetStageBrush"),
            ClipToBounds = true,
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Child = preview
            }
        };
        var badge = new Border
        {
            Visibility = Visibility.Collapsed,
            Background = (Brush)FindResource("AccentSoft"),
            BorderBrush = (Brush)FindResource("AccentBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = new(8),
            Padding = new Thickness(7, 1.5, 7, 1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "已添加", FontSize = 11, FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("Accent")
            }
        };
        DockPanel.SetDock(badge, Dock.Right);
        var header = new DockPanel { Margin = new Thickness(2, 8, 2, 0) };
        header.Children.Add(badge);
        header.Children.Add(new TextBlock
        {
            Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Ink"), VerticalAlignment = VerticalAlignment.Center
        });
        var caption = new TextBlock
        {
            Text = subtitle, FontSize = 11.5, Foreground = (Brush)FindResource("Muted"),
            Margin = new Thickness(2, 2, 2, 0), TextTrimming = TextTrimming.CharacterEllipsis
        };
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var primary = new Button { Padding = new Thickness(12, 4, 12, 4), MinHeight = 30, Margin = new Thickness(0, 0, 6, 0) };
        primary.Style = (Style)FindResource("Primary");
        primary.Click += (_, _) => AddOrEditWidget(kind);
        var locate = new Button { Content = "定位", Padding = new Thickness(10, 4, 10, 4), MinHeight = 30, Margin = new Thickness(0, 0, 6, 0) };
        AutomationProperties.SetName(locate, "定位" + title);
        locate.Click += (_, _) =>
        {
            if (_desktopPanels.Widgets.FirstOrDefault(widget => widget.Kind == kind) is not { } widget) return;
            _desktopPanels.Reveal(widget.Id);
            WindowState = WindowState.Minimized;
        };
        var remove = new Button { Content = "移除", Padding = new Thickness(10, 4, 10, 4), MinHeight = 30, Margin = new Thickness(0) };
        AutomationProperties.SetName(remove, "移除" + title);
        remove.Click += (_, _) =>
        {
            if (_desktopPanels.Widgets.FirstOrDefault(widget => widget.Kind == kind) is not { } widget) return;
            if (_widgetEditor?.Id == widget.Id) EndWidgetEdit();
            Status(_desktopPanels.RemoveWidget(widget.Id) ?? $"已移除{title}。");
        };
        actions.Children.Add(primary);
        actions.Children.Add(locate);
        actions.Children.Add(remove);
        var body = new StackPanel();
        body.Children.Add(stage);
        body.Children.Add(header);
        body.Children.Add(caption);
        body.Children.Add(actions);
        WidgetsStrip.Children.Add(new Border
        {
            Width = 228, Padding = new Thickness(10), Margin = new Thickness(0, 0, 10, 10), CornerRadius = new(14),
            BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
            Background = (Brush)FindResource("GlassPanel"),
            Effect = (System.Windows.Media.Effects.Effect)FindResource("CardShadow"),
            Child = body
        });
        _widgetButtons.Add(kind, new(primary, locate, remove, badge));
    }

    private void AddOrEditWidget(WidgetKind kind)
    {
        if (_desktopPanels.Widgets.Any(widget => widget.Kind == kind) || kind is WidgetKind.Weather or WidgetKind.Countdown)
            EditWidget(kind);
        else
            Status(_desktopPanels.PutWidget(new(Guid.NewGuid(), kind)) ?? $"已添加{WidgetDisplay.Title(kind)}。");
    }

    internal void EditWidget(WidgetKind kind)
    {
        if (Page != "小组件") ShowPage("小组件");
        EndWidgetEdit();
        var widget = _desktopPanels.Widgets.FirstOrDefault(item => item.Kind == kind) ?? new(Guid.NewGuid(), kind);
        WidgetEditorTitle.Text = $"{WidgetDisplay.Title(kind)}设置";
        WidgetWideBox.IsChecked = widget.Wide;
        WidgetEditorStatus.Text = "";
        WidgetEditorHost.Visibility = Visibility.Visible;
        Func<DesktopWidget, DesktopWidget?> read = kind switch
        {
            WidgetKind.Weather => EditWeather(widget),
            WidgetKind.Clock => EditClock(widget),
            WidgetKind.Countdown => EditCountdown(widget),
            WidgetKind.Focus => EditFocus(widget),
            WidgetKind.Todo => EditTodo(widget),
            _ => current => current
        };
        _widgetEditor = (kind, widget.Id, read);
        WidgetEditorHost.BringIntoView();
        if (WidgetFields.Children.OfType<Control>().FirstOrDefault() is { } first) first.Focus();
        else WidgetWideBox.Focus();
    }

    private void EndWidgetEdit()
    {
        _citySearch?.Cancel();
        _citySearch = null;
        _widgetEditor = null;
        WidgetFields.Children.Clear();
        WidgetEditorHost.Visibility = Visibility.Collapsed;
    }

    private void CloseWidgetEditor_Click(object sender, RoutedEventArgs e) => EndWidgetEdit();

    private void SaveWidget_Click(object sender, RoutedEventArgs e)
    {
        if (_widgetEditor is not { } editor) return;
        var current = _desktopPanels.Widgets.FirstOrDefault(widget => widget.Id == editor.Id) ?? new(editor.Id, editor.Kind);
        if (editor.Read(current) is not { } updated) return;
        var error = _desktopPanels.PutWidget(updated with { Wide = WidgetWideBox.IsChecked == true });
        if (error is not null) { WidgetEditorStatus.Text = error; return; }
        EndWidgetEdit();
        _widgetButtons[editor.Kind].Primary.Focus();
        Status($"已保存{WidgetDisplay.Title(editor.Kind)}。");
    }

    private void AddWidgetField(string label, Control field)
    {
        var name = new Label
        {
            Content = label, Target = field, Padding = new Thickness(0, 5, 0, 2),
            Foreground = (Brush)FindResource("Ink")
        };
        AutomationProperties.SetLabeledBy(field, name);
        field.HorizontalAlignment = HorizontalAlignment.Left;
        WidgetFields.Children.Add(name);
        WidgetFields.Children.Add(field);
    }

    private Func<DesktopWidget, DesktopWidget?> EditWeather(DesktopWidget widget)
    {
        WidgetFields.Children.Add(new TextBlock
        {
            Text = "搜索会向 Open-Meteo 发送城市名。选中并保存后，应用用该城市坐标获取天气。",
            Style = (Style)FindResource("Body")
        });
        var search = new TextBox { Width = 220, MaxLength = 80 };
        var button = new Button { Content = "搜索城市", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4) };
        var searchRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetName(search, "城市搜索");
        searchRow.Children.Add(search);
        searchRow.Children.Add(button);
        WidgetFields.Children.Add(searchRow);
        var cities = new ComboBox { DisplayMemberPath = nameof(WeatherCity.Label), MinWidth = 250, MaxWidth = 450 };
        if (widget.City is { } saved) { cities.ItemsSource = new[] { saved }; cities.SelectedItem = saved; }
        AddWidgetField("选择城市", cities);
        var units = new ComboBox { ItemsSource = new[] { "摄氏 °C", "华氏 °F" }, SelectedIndex = widget.Fahrenheit ? 1 : 0 };
        AddWidgetField("温度单位", units);
        button.Click += async (_, _) => await SearchCitiesAsync(search, button, cities);
        search.KeyDown += async (_, args) =>
        {
            if (args.Key != System.Windows.Input.Key.Enter || !button.IsEnabled) return;
            args.Handled = true;
            await SearchCitiesAsync(search, button, cities);
        };
        _ = Dispatcher.BeginInvoke(() => { if (search.IsVisible) search.Focus(); });
        return current =>
        {
            if (cities.SelectedItem is WeatherCity city) return current with { City = city, Fahrenheit = units.SelectedIndex == 1 };
            WidgetEditorStatus.Text = "请搜索并从结果中选择一个城市。";
            cities.Focus();
            return null;
        };
    }

    private async Task SearchCitiesAsync(TextBox search, Button button, ComboBox cities)
    {
        var query = search.Text.Trim();
        if (query.Length < 2) { WidgetEditorStatus.Text = "请输入至少两个字符。"; return; }
        _citySearch?.Cancel();
        using var request = new CancellationTokenSource();
        _citySearch = request;
        button.IsEnabled = false;
        WidgetEditorStatus.Text = "正在搜索城市…";
        try
        {
            var results = await _desktopPanels.Weather.SearchAsync(query, request.Token);
            if (_citySearch != request) return;
            if (results.Length > 0)
            {
                cities.ItemsSource = results;
                cities.SelectedIndex = results.Length == 1 ? 0 : -1;
                cities.Focus();
            }
            WidgetEditorStatus.Text = results.Length == 0 ? "未找到城市，可改用拼音或英文名称。" :
                "请核对城市和地区，再保存天气设置。";
        }
        catch (Exception error) when (DesktopWeather.IsRequestError(error))
        {
            if (_citySearch == request) WidgetEditorStatus.Text = DesktopWeather.ErrorMessage(error);
        }
        finally
        {
            if (_citySearch == request) { _citySearch = null; button.IsEnabled = true; }
        }
    }

    private Func<DesktopWidget, DesktopWidget?> EditClock(DesktopWidget widget)
    {
        var zones = new[] { new ZoneOption("跟随 Windows 本地时区", null) }
            .Concat(TimeZoneInfo.GetSystemTimeZones().Select(zone => new ZoneOption(zone.DisplayName, zone.Id))).ToArray();
        var zonePicker = new ComboBox
        {
            ItemsSource = zones, DisplayMemberPath = nameof(ZoneOption.Label), MinWidth = 242, MaxWidth = 430,
            SelectedItem = zones.FirstOrDefault(zone => zone.Id == widget.TimeZoneId) ?? zones[0]
        };
        AddWidgetField("时区", zonePicker);
        var format = new ComboBox { ItemsSource = new[] { "24 小时制", "12 小时制" }, SelectedIndex = widget.TwelveHour ? 1 : 0 };
        AddWidgetField("时间格式", format);
        return current => current with { TimeZoneId = ((ZoneOption?)zonePicker.SelectedItem)?.Id, TwelveHour = format.SelectedIndex == 1 };
    }

    private Func<DesktopWidget, DesktopWidget?> EditCountdown(DesktopWidget widget)
    {
        var name = new TextBox { Width = 250, Text = widget.EventName ?? "", MaxLength = 48 };
        var date = new DatePicker { Width = 162, SelectedDate = widget.EventDate?.ToDateTime(TimeOnly.MinValue) };
        AddWidgetField("事件名称", name);
        AddWidgetField("目标日期", date);
        return current =>
        {
            if (name.Text.Trim() is { Length: > 0 } label && date.SelectedDate is { } selected)
                return current with { EventName = label, EventDate = DateOnly.FromDateTime(selected) };
            WidgetEditorStatus.Text = "请输入事件名称，并选择目标日期。";
            return null;
        };
    }

    private Func<DesktopWidget, DesktopWidget?> EditFocus(DesktopWidget widget)
    {
        var focus = new TextBox { Width = 75, MaxLength = 3, Text = widget.FocusMinutes.ToString(CultureInfo.CurrentCulture) };
        var rest = new TextBox { Width = 75, MaxLength = 2, Text = widget.BreakMinutes.ToString(CultureInfo.CurrentCulture) };
        AddWidgetField("专注分钟数（1–180）", focus);
        AddWidgetField("休息分钟数（1–60）", rest);
        if (widget.Timer is not null) WidgetEditorStatus.Text = "修改时长会重置当前计时。";
        return current =>
        {
            if (!int.TryParse(focus.Text, out var workMinutes) || workMinutes is < 1 or > 180 ||
                !int.TryParse(rest.Text, out var restMinutes) || restMinutes is < 1 or > 60)
            { WidgetEditorStatus.Text = "请填写有效的专注和休息时长。"; return null; }
            return current with
            {
                FocusMinutes = workMinutes, BreakMinutes = restMinutes,
                Timer = current.FocusMinutes == workMinutes && current.BreakMinutes == restMinutes ? current.Timer : null
            };
        };
    }
}
