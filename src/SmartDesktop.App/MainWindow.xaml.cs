using System.ComponentModel;
using System.IO;
using System.Security;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SmartDesktop.Application;
using SmartDesktop.Contracts;

namespace SmartDesktop.App;

/// <summary>
/// 单窗口管理界面，包括分区、智能整理、设置、小组件和个性化。
/// 桌面右侧的分区卡片仍是独立工具窗口，由 <see cref="DesktopPanels"/> 维护。
/// </summary>
public partial class MainWindow : Window
{
    private readonly IAppSession _session;
    private readonly DemoSession? _mock;
    private readonly bool _smoke;
    private readonly bool _uiSelfTest;
    private readonly AiSettingsFile _aiSettings;
    private readonly DesktopPanels _desktopPanels;
    internal WindowsAutoStart? AutoStartRegistration { get; set; }
    private bool _updatingAutoStart;
    private bool _updatingBoardOnTop;
    private bool _sentStartupReminder;
    private bool _panelsStarted;
    private bool _exitDesktopPanels;
    private OrganizeView? _organize;
    private Task _pendingOperation = Task.CompletedTask;
    private Task _startupOperation = Task.CompletedTask;
    private bool _closing;
    private bool _released;
    private int _exitCode;
    private bool _observationInvalidationQueued;
    private Guid? _naming;
    private Guid? _addingItem;
    private (string Message, Func<string?> Run)? _confirm;
    private int _guideStep;
    private string? _guideMarkerPath;
    private string _page = "分区";
    private DesktopWorkspace Workspace => _session.Workspace;

    private static readonly (string Title, string Body, string Hint)[] GuideSteps =
    [
        ("重启后继续显示桌面分区",
            "整理时收纳的项目会移出原桌面。重启后，SmartDesktop 启动才会显示分区。建议现在开启登录自启动。",
            "请把应用保留在固定文件夹。重启后没看到分区时，到原解压文件夹运行 SmartDesktop.App.exe。应用已运行时可从任务栏右下角托盘打开。要把项目放回原桌面，请在「分区」页选择恢复。"),
        ("桌面分区",
            "点击桌面右侧把手可收起或固定分区，悬停可临时展开。滚轮浏览全部卡片。",
            "在「小组件」页添加桌面卡片，可拖动标题和文件分区混排。在「设置」可开启桌面分区置顶。"),
        ("新建与整理",
            "点「新建分区」命名后就能拖入文件。也可以到「智能整理」让模型按你的要求分组，候选来自桌面、已有分区和已收纳项目。",
            "智能整理需要先在「模型连接」里填写服务地址、模型并同意数据授权；不授权也能手动建分区。"),
        ("预览与确认",
            "智能整理分三步：选择图标与需求 → 编辑方案 → 确认应用。预览会区分备份后移出桌面的快捷方式、已有收纳的重新分组，以及保留原文件的引用。",
            "应用后分区会出现在桌面右侧，原有分区顺序保留。"),
        ("恢复与退出",
            "「分区」页可以一键取消所有分区并恢复桌面，已收纳的项目会回到原桌面，图标位置由 Windows 安排。",
            "关闭窗口后可用托盘打开应用，也可以在「设置」开启登录自启动。按 F1 可重开教程。")
    ];

    public MainWindow(IAppSession session, bool smoke = false, bool uiSelfTest = false)
    {
        _session = session;
        _mock = session as DemoSession;
        _smoke = smoke;
        _uiSelfTest = uiSelfTest;
        _aiSettings = new AiSettingsFile((session as NativeSession)?.Store.RootPath);
        if (session is NativeSession nativeSession && !smoke && !uiSelfTest)
        {
            _guideMarkerPath = Path.Combine(nativeSession.Store.RootPath, "getting-started.seen");
            ContentRendered += FirstLaunchGuide_ContentRendered;
        }
        InitializeComponent();
        // 卡片菜单、托盘与分区页都调用这个窗口的公开入口，输入与确认只在页面里发生。
        var recoveryParent = session is NativeSession { UsesDefaultSettings: true } ? DesktopRecoveryLibrary.DefaultParent : null;
        _desktopPanels = new DesktopPanels(this, (session as NativeSession)?.Store.RootPath, _mock is null, recoveryParent);
        _desktopPanels.Changed += RefreshPanels;
        AppearanceEditor.AppearanceChanged += QueueAppearanceSave;
        _appearanceTimer.Tick += (_, _) => FlushAppearance();
        DataContext = Workspace;
        Workspace.PropertyChanged += WorkspaceChanged;
        if (_session is NativeSession observationSource) observationSource.ObservationInvalidated += ObservationInvalidated;
        if (smoke || uiSelfTest)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -20000;
            Top = -20000;
            ShowInTaskbar = false;
        }
        AdapterText.Text = $"适配器：{_session.AdapterSummary}";
        AvailabilityText.Text = _session.AvailabilityNote;
        AdapterBadge.Text = _mock is null ? "" : "演示模式";
        StorageText.Text = _session is NativeSession storageSource
            ? $"模型与应用设置位于 {storageSource.Store.RootPath}。启用恢复目录后，分区与收纳记录会保存在恢复备份内。"
            : "演示模式使用内存中的合成数据，不读写真实桌面或个人文件。";
        Loaded += OnLoaded;
        ShowPage("分区");
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        FitToWorkArea();
        StartPanels();
        NewPanelButton.Focus();
        if (_smoke || _uiSelfTest || _session.Mode == AdapterMode.Native)
            _startupOperation = InitializeAsync();
    }

    private void StartPanels()
    {
        if (_panelsStarted) return;
        _panelsStarted = true;
        _desktopPanels.Start();
        RefreshPanels();
    }

    internal void StartInTray()
    {
        _ = new WindowInteropHelper(this).EnsureHandle();
        _desktopPanels.KeepTrayResident();
        StartPanels();
    }

    /// <summary>
    /// 小屏与高缩放：默认 1000×680 放不进可见工作区时先缩窗口、再让步最小尺寸，
    /// 并把窗口夹回可见范围，避免标题栏或底部按钮落到屏幕外。
    /// 离屏自检模式不参与，否则截图会被挤小。
    /// </summary>
    private void FitToWorkArea()
    {
        if (_smoke || _uiSelfTest) return;
        var area = SystemParameters.WorkArea;
        var fitted = WindowFit.Apply(area.Left, area.Top, area.Width, area.Height, Width, Height, MinWidth, MinHeight);
        MinWidth = fitted.MinWidth;
        MinHeight = fitted.MinHeight;
        Width = fitted.Frame.Width;
        Height = fitted.Frame.Height;
        Left = fitted.Frame.Left;
        Top = fitted.Frame.Top;
    }

    private async Task InitializeAsync()
    {
        if (!_smoke && !_uiSelfTest)
        {
            await Workspace.ScanAsync();
            return;
        }
        try
        {
            if (_uiSelfTest) await RunUiSelfTest();
            else await Capture("artifacts/wpf-smoke.png");
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory("artifacts");
            File.WriteAllText("artifacts/wpf-smoke-error.txt", ex.ToString());
            _exitCode = 1;
        }
        _ = Dispatcher.BeginInvoke(Close);
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_released || e.Cancel) return;
        FlushAppearance();
        e.Cancel = true;
        if (_closing) return;
        if (!_exitDesktopPanels && _desktopPanels.IsTrayResident)
        {
            Hide();
            return;
        }
        _closing = true;
        IsEnabled = false;
        Title = "SmartDesktop · 正在等待当前操作并释放资源";
        try { await Task.WhenAll(_startupOperation, _pendingOperation); }
        catch (Exception ex) { Console.Error.WriteLine(ex.GetType().Name); _exitCode = 1; }
        Workspace.PropertyChanged -= WorkspaceChanged;
        _organize?.Dispose();
        EndWidgetEdit();
        _desktopPanels.Dispose();
        if (_session is NativeSession native) native.ObservationInvalidated -= ObservationInvalidated;
        try { await _session.DisposeAsync(); }
        catch (Exception ex) { Console.Error.WriteLine(ex.GetType().Name); _exitCode = 1; }
        _released = true;
        _ = Dispatcher.BeginInvoke(() =>
        {
            var app = System.Windows.Application.Current;
            if (ReferenceEquals(app.MainWindow, this)) app.Shutdown(_exitCode);
            else Close();
        });
    }

    // ---------- 页面切换 ----------

    internal string Page => _page;

    private void ShowPage(string page)
    {
        if (_page == "个性化" && page != _page) FlushAppearance();
        if (_page == "设置" && page != _page) CloseUninstall();
        _page = page;
        PanelsPage.Visibility = page == "分区" ? Visibility.Visible : Visibility.Collapsed;
        OrganizePage.Visibility = page == "智能整理" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = page == "设置" ? Visibility.Visible : Visibility.Collapsed;
        WidgetsPage.Visibility = page == "小组件" ? Visibility.Visible : Visibility.Collapsed;
        PersonalizationPage.Visibility = page == "个性化" ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (button, active) in new[]
        {
            (PanelsNav, page == "分区"), (OrganizeNav, page == "智能整理"),
            (SettingsNav, page == "设置"), (WidgetsNav, page == "小组件"), (PersonalizationNav, page == "个性化")
        })
        {
            button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            button.Foreground = (Brush)FindResource(active ? "RailText" : "RailMuted");
            button.Background = active ? (Brush)FindResource("NavSelection") : Brushes.Transparent;
            button.BorderBrush = active ? (Brush)FindResource("NavSelectionEdge") : Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, active ? "当前页面" : "");
        }
        if (page == "分区") RefreshPanels();
        if (page == "智能整理") RefreshOrganizeChrome();
        if (page == "设置") RefreshSettings();
        if (page == "小组件") RefreshWidgetStrip();
        if (page == "个性化") AppearanceEditor.LoadAppearance(_pendingAppearance ?? _desktopPanels.Appearance);
        Animate(PageOf(page));
    }

    private FrameworkElement PageOf(string page) => page switch
    {
        "智能整理" => OrganizePage,
        "设置" => SettingsPage,
        "小组件" => WidgetsPage,
        "个性化" => PersonalizationPage,
        _ => PanelsPage
    };

    /// <summary>
    /// 页面与教程的短过渡，遵循 Windows 动画设置。
    /// 系统关闭动画效果时直接跳过，不做折中时长。
    /// </summary>
    private static void Animate(FrameworkElement element)
    {
        element.BeginAnimation(OpacityProperty, null);
        var translate = element.RenderTransform as TranslateTransform;
        if (translate is null)
        {
            translate = new TranslateTransform();
            element.RenderTransform = translate;
        }

        translate.BeginAnimation(TranslateTransform.YProperty, null);
        if (!SystemParameters.ClientAreaAnimation || element.Visibility != Visibility.Visible)
        {
            element.Opacity = 1;
            translate.Y = 0;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(160);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        element.Opacity = 1;
        translate.Y = 0;
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(.15, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(7, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }

    private void PanelsNav_Click(object sender, RoutedEventArgs e) => ShowPanels();
    private void OrganizeNav_Click(object sender, RoutedEventArgs e) => ShowOrganize();
    private void SettingsNav_Click(object sender, RoutedEventArgs e) => ShowPage("设置");
    private void WidgetsNav_Click(object sender, RoutedEventArgs e) => ShowPage("小组件");
    private void PersonalizationNav_Click(object sender, RoutedEventArgs e) => ShowPage("个性化");

    internal void ShowPanels()
    {
        ShowPage("分区");
        RefreshPanels();
    }

    internal void ShowOrganize() => ShowPage("智能整理");

    private void RefreshOrganizeChrome()
    {
        var open = _organize is not null;
        OrganizeIntro.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        OrganizeHost.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        StartOrganizeButton.IsEnabled = !open && !_closing;
        OrganizeStateText.Text = open
            ? "整理页已打开：选择图标与需求 → 编辑方案 → 确认应用。"
            : "点「开始整理」会扫描桌面并打开整理页。分区与收纳记录不依赖扫描，扫描失败也能整理它们。";
    }

    private void RefreshSettings()
    {
        RefreshUninstall();
        RefreshAutoStart();
        RefreshBoardOnTop();
        RefreshRecoverySettings();
        IncludeSharedDesktopBox.IsChecked = _desktopPanels.IncludeSharedDesktop;
        IncludeSharedDesktopBox.IsEnabled = _desktopPanels.SupportsSharedDesktop;
        SharedDesktopHint.Text = _desktopPanels.SupportsSharedDesktop
            ? "关闭时添加公用桌面项目会保留原位置。开启后，确认收纳的快捷方式会从同机所有账户的桌面移除。Windows 可能要求管理员确认。"
            : "可以添加公用桌面项目的引用。要移出公用桌面上的快捷方式，请使用位于同一磁盘的恢复位置。";
        AiStateText.Text = _mock is not null
            ? "演示模式使用合成响应，不发起网络请求，也不需要授权。"
            : ModelState();
    }

    private void RefreshBoardOnTop()
    {
        _updatingBoardOnTop = true;
        KeepBoardOnTopBox.IsChecked = _desktopPanels.KeepBoardOnTop;
        KeepBoardOnTopBox.IsEnabled = !_desktopPanels.StoreInvalid;
        _updatingBoardOnTop = false;
    }

    private void KeepBoardOnTop_Changed(object sender, RoutedEventArgs e)
    {
        if (!_updatingBoardOnTop) ChangeBoardOnTop(KeepBoardOnTopBox.IsChecked == true);
    }

    internal string? ChangeBoardOnTop(bool enabled)
    {
        var error = _desktopPanels.SetKeepBoardOnTop(enabled);
        RefreshBoardOnTop();
        Status(error ?? (enabled ? "桌面分区已置顶。" : "桌面分区置顶已关闭。"));
        return error;
    }

    private void RefreshAutoStart()
    {
        _updatingAutoStart = true;
        try
        {
            var registration = AutoStartRegistration?.Read();
            AutoStartBox.IsChecked = registration is { Registered: true };
            AutoStartBox.IsEnabled = registration is not null;
            AutoStartHint.Text = registration switch
            {
                null => "在正式应用的默认启动模式下可以启用。需要手动打开时，请运行解压目录中的 SmartDesktop.App.exe。",
                { Registered: true, CurrentPath: false } => "自启动指向旧路径。若已移动或升级应用，请关闭后重新开启。",
                _ => "开启后，应用会在当前用户登录时启动并驻留托盘。需要手动打开时，请运行解压目录中的 SmartDesktop.App.exe。"
            };
            RefreshStartupPrompts(registration);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            AutoStartBox.IsEnabled = false;
            AutoStartHint.Text = "无法读取 Windows 自启动设置。";
            RefreshStartupPrompts(null);
        }
        finally { _updatingAutoStart = false; }
    }

    private void AutoStart_Changed(object sender, RoutedEventArgs e)
    {
        if (!_updatingAutoStart) SetAutoStart(AutoStartBox.IsChecked == true);
    }

    private void EnableAutoStart_Click(object sender, RoutedEventArgs e)
    {
        var error = SetAutoStart(true);
        if (!GuideOpen) return;
        if (error is null) GuideNextButton.Focus();
        else
        {
            GuideAutoStartStatus.Text = error;
            GuideAutoStartStatus.Visibility = Visibility.Visible;
        }
    }

    private string? SetAutoStart(bool enabled)
    {
        if (AutoStartRegistration is not { } registration) return "当前模式无法设置登录自启动。";
        string? failure = null;
        try
        {
            registration.Set(enabled);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            failure = registration.Command.Length > 260 && enabled
                ? error.Message : "无法更新 Windows 自启动设置。请检查当前用户的系统权限。";
        }
        Status(failure ?? (enabled ? "已开启登录 Windows 后自动启动。" : "已关闭登录自启动。"));
        RefreshAutoStart();
        return failure;
    }

    private void RefreshStartupPrompts((bool Registered, bool CurrentPath)? registration)
    {
        var needsStartup = registration is { CurrentPath: false };
        var stale = registration is { Registered: true, CurrentPath: false };
        var action = stale ? "更新自启动路径" : "开启登录自启动";
        StartupReminder.Visibility = needsStartup && ArchiveList.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        StartupReminderText.Text = stale
            ? "自启动目前指向旧目录。更新路径后，下次登录将使用当前应用。也可到当前解压文件夹运行 SmartDesktop.App.exe。"
            : "已收纳的图标需要打开 SmartDesktop 才会在分区内显示。建议开启自启动，也可到解压文件夹运行 SmartDesktop.App.exe。";
        ReminderAutoStartButton.Content = action;

        var startupStep = GuideOpen && _guideStep == 0;
        GuideAutoStartButton.Content = action;
        GuideAutoStartButton.Visibility = startupStep && needsStartup ? Visibility.Visible : Visibility.Collapsed;
        GuideAutoStartStatus.Text = registration is { CurrentPath: true } ? "当前应用已登记为登录自启动。" : "";
        GuideAutoStartStatus.Visibility = startupStep && GuideAutoStartStatus.Text.Length > 0
            ? Visibility.Visible : Visibility.Collapsed;
        GuideNextButton.Content = startupStep && needsStartup ? "稍后，下一步" :
            _guideStep < GuideSteps.Length - 1 ? "下一步" : "开始使用";
    }

    private void IncludeSharedDesktop_Changed(object sender, RoutedEventArgs e)
    {
        var enabled = IncludeSharedDesktopBox.IsChecked == true;
        if (enabled == _desktopPanels.IncludeSharedDesktop) return;
        var error = _desktopPanels.SetIncludeSharedDesktop(enabled);
        if (error is null) _organize?.InvalidateObservation();
        RefreshSettings();
        Status(error ?? (enabled ? "已启用。添加公用桌面快捷方式时会先显示搬移预览。" : "已关闭。已收纳的公用快捷方式仍可恢复。"));
    }

    private string ModelState()
    {
        try
        {
            var saved = _aiSettings.Load();
            if (saved is null) return "尚未配置模型。可手动建分区；要使用智能整理，请先填写服务地址、模型并同意数据授权。";
            var authorized = !_aiSettings.BlockRequests && ModelOrganizer.NormalizeAddress(saved.Address) is { } address &&
                ModelOrganizer.IsAuthorized(new ModelProfile(address, saved.Protocol, saved.Model, saved.Output), saved.Consent);
            var consent = authorized ? "已授权当前模型服务。" : "请在模型连接中确认当前的数据发送范围。";
            var key = saved.ProtectedKey is null ? "未保存密钥。" : "密钥已在本机加密保存。";
            return $"地址 {saved.Address} · 模型 {saved.Model} · {consent}{key}";
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException)
        {
            return "无法读取模型设置。请打开模型连接重新填写。";
        }
    }

    // ---------- 分区列表 ----------

    /// <summary>分区页的一行：名称、项数、Id。</summary>
    internal sealed record PanelRow(Guid Id, string Name, string Summary);

    internal sealed record ArchiveRow(ArchivedDesktopItem Item, DesktopItemAvailability Availability)
    {
        public string Name => Path.GetFileName(Item.OriginalPath);
        public string OriginalPath => Item.OriginalPath;
        public string StoredPath => Item.StoredPath;
        public bool Available => Availability.Available;
        public bool CanMigrate => Available && Item.BackupHash is null;
        public bool NeedsRelink => !Available && (Item.ReplacementPath is not { } replacement || !Path.Exists(replacement));
        public string? Problem => Available ? null : NeedsRelink ? Availability.Message : $"已重新关联 · {Item.ReplacementPath}";
    }

    private void RefreshPanels()
    {
        if (PanelList is null) return;
        if (Page == "小组件") RefreshWidgetStrip();
        var rows = _desktopPanels.Panels
            .Select(panel => new PanelRow(panel.Id, panel.Name, panel.Paths.Length == 0 ? "空分区" : $"{panel.Paths.Length} 项"))
            .ToArray();
        PanelList.ItemsSource = rows;
        ExistingPanelsHeading.Text = $"现有分区（{rows.Length}）";
        PanelsEmpty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelsSummary.Text = _desktopPanels.StoreInvalid
            ? "分区设置无法读取。请检查用户数据目录中的 desktop-panels.json。"
            : rows.Length == 0
                ? "当前没有分区。"
                : $"共 {rows.Length} 个分区，按保存顺序排列；卡片在桌面右侧同序显示。";
        PanelsSummary.Visibility = _desktopPanels.StoreInvalid ? Visibility.Visible : Visibility.Collapsed;

        var archived = _desktopPanels.ArchiveItems
            .Select(item => new ArchiveRow(item, DesktopItemAvailability.Read(item.StoredPath)))
            .ToArray();
        var unavailable = archived.Count(row => row.NeedsRelink);
        ArchiveHealthNotice.Visibility = unavailable > 0 || _desktopPanels.StoreInvalid || _desktopPanels.PendingRecovery
            ? Visibility.Visible : Visibility.Collapsed;
        ArchiveHealthHeading.Text = _desktopPanels.StoreInvalid || _desktopPanels.PendingRecovery
            ? "请重新连接分区恢复目录" : "部分收纳项目不可用";
        ArchiveHealthText.Text = _desktopPanels.StoreInvalid || _desktopPanels.PendingRecovery
            ? "请检查收纳与恢复目录是否可用。重新连接可读取清单并处理未完成的操作。"
            : unavailable == 0 ? "" :
                $"{unavailable} 个收纳项目找不到或暂时无法访问。可在收纳清单选择「重新关联」，或放回备份后点击「重新检查」。";
        var firstArchive = ArchiveList.Items.Count == 0 && archived.Length > 0;
        ArchiveList.ItemsSource = archived;
        ArchiveHeading.Text = $"已收纳项目（{archived.Length}）";
        RefreshAutoStart();
        if (firstArchive && !_sentStartupReminder && (!IsVisible || WindowState == WindowState.Minimized) &&
            StartupReminder.Visibility == Visibility.Visible)
            _sentStartupReminder = _desktopPanels.NotifyStartupReminder();
        ArchiveEmpty.Visibility = archived.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ArchiveHint.Visibility = archived.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        RestoreAllButton.IsEnabled = archived.Any(row => row.Available) && !_desktopPanels.StoreInvalid;
        RetryRecoveryButton.Visibility = _desktopPanels.PendingRecovery || _desktopPanels.StoreInvalid
            ? Visibility.Visible : Visibility.Collapsed;
        MigrateLegacyButton.Visibility = _desktopPanels.LegacyItems.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        MigrateLegacyButton.IsEnabled = archived.Any(row => row.CanMigrate) && !_desktopPanels.StoreInvalid;
        var history = _desktopPanels.History;
        HistoryHeading.Text = $"整理历史（{history.Length}）";
        HistoryList.ItemsSource = history;
        HistoryEmpty.Visibility = history.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshResetSummary();
    }

    private void UndoGrouping_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not DesktopHistoryEntry entry || !entry.CanUndo) return;
        var restores = entry.Archived.Length == 0 ? "" : $"\n将 {entry.Archived.Length} 个收纳快捷方式放回原桌面。{SharedRestoreNotice(entry.Archived)}";
        Ask($"撤销 {entry.TimeText} 的「{entry.Title}」？\n{entry.Detail}{restores}",
            () => Apply(_desktopPanels.UndoGrouping(entry.Id), "已撤销此次整理。"));
    }

    internal void RefreshResetSummary()
    {
        if (ResetSummaryText is null) return;
        ResetSummaryText.Text = _desktopPanels.ResetSummary().Describe();
    }

    // ---------- 新建 / 改名（同页输入） ----------

    private void NewPanel_Click(object sender, RoutedEventArgs e) => BeginName(null);

    internal void BeginRename(Guid id)
    {
        var panel = _desktopPanels.Panels.FirstOrDefault(item => item.Id == id);
        if (panel is null) return;
        ShowPanels();
        BeginName(id, panel.Name);
    }

    internal void BeginName(Guid? id, string initial = "")
    {
        if (Page != "分区") ShowPanels();
        EndConfirm();
        _addingItem = null;
        _naming = id;
        NameLabel.Text = id is null ? "新建分区名称" : "重命名分区";
        System.Windows.Automation.AutomationProperties.SetName(NameBox, "分区名称");
        NameBox.MaxLength = 48;
        NameBox.Text = initial;
        NamePanel.Visibility = Visibility.Visible;
        NameBox.Focus();
        NameBox.SelectAll();
        Status(id is null ? "输入名称后按回车或点「确定」。" : "输入新名称后按回车或点「确定」；留空取消。");
    }

    private void NameCancel_Click(object sender, RoutedEventArgs e) => EndName();

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ConfirmName();
        else if (e.Key == Key.Escape) EndName();
        e.Handled = true;
    }

    private void NameConfirm_Click(object sender, RoutedEventArgs e) => ConfirmName();

    /// <summary>同页确认：名称合法才写入，失败时保持输入框可见以便修正。</summary>
    internal string? ConfirmName()
    {
        var name = NameBox.Text.Trim();
        if (_addingItem is { } target)
        {
            var added = _desktopPanels.AddReference(target, name);
            if (added is null && ConfirmOpen) return null;
            if (added is null) EndName();
            Status(added ?? "已添加项目引用。");
            return added;
        }
        if (name.Length == 0) { EndName(); return null; }
        var renaming = _naming;
        var error = renaming is { } id ? _desktopPanels.Rename(id, name) : _desktopPanels.Create(name);
        if (error is not null) { Status(error); return error; }
        EndName();
        RefreshPanels();
        Status(renaming is null ? $"已创建分区「{name}」。" : $"已改名为「{name}」。");
        return null;
    }

    private void EndName()
    {
        _naming = null;
        _addingItem = null;
        NamePanel.Visibility = Visibility.Collapsed;
        NameBox.Text = string.Empty;
    }

    internal void BeginAddItem(Guid panelId)
    {
        BeginName(null);
        _addingItem = panelId;
        NameLabel.Text = "本地文件或文件夹路径";
        System.Windows.Automation.AutomationProperties.SetName(NameBox, NameLabel.Text);
        NameBox.MaxLength = 32767;
    }

    // ---------- 同页确认 ----------

    /// <summary>在页面里二次确认不可撤销的操作；确认后执行并把结果写进状态行。</summary>
    private void Ask(string message, Func<string?> run)
    {
        ShowPanels();
        EndName();
        var revision = _desktopPanels.Revision;
        _confirm = (message, () => revision == _desktopPanels.Revision ? run() : "分区或收纳记录已更新，请重新确认操作。");
        ConfirmLabel.Text = message;
        ConfirmPanel.Visibility = Visibility.Visible;
        ConfirmAcceptButton.Focus();
        ConfirmPanel.BringIntoView();
        Status("请确认这次操作，或点「取消」放弃。");
    }

    private void ConfirmAccept_Click(object sender, RoutedEventArgs e) => Confirm();
    private void ConfirmCancel_Click(object sender, RoutedEventArgs e) => EndConfirm();

    /// <summary>执行待确认操作；返回结果文字，出错时保留在状态行。</summary>
    internal string? Confirm()
    {
        if (_confirm is not { } pending) return "没有待确认的操作。";
        EndConfirm();
        var result = pending.Run();
        if (result is not null) Status(result);
        return result;
    }

    private void EndConfirm()
    {
        _confirm = null;
        ConfirmPanel.Visibility = Visibility.Collapsed;
        ConfirmLabel.Text = string.Empty;
    }

    internal bool ConfirmOpen => ConfirmPanel.Visibility == Visibility.Visible;

    internal void AskShortcutIntake(Guid panel, string[] paths, string[] shortcuts)
    {
        if (_closing) return;
        var shared = shortcuts.Count(_desktopPanels.IsOnSharedDesktop);
        var names = string.Join("、", shortcuts.Take(8).Select(Path.GetFileName));
        if (shortcuts.Length > 8) names += $" 等 {shortcuts.Length} 项";
        var notice = shared == 0 ? "" : $"\n其中 {shared} 个位于公用桌面。收纳会影响所有账户，Windows 可能要求管理员确认。";
        _desktopPanels.OpenManager();
        Ask($"收纳快捷方式「{names}」？\n应用会先验证独立备份，再将这些快捷方式移出桌面。其余项目保留原路径。{notice}",
            () => Apply(_desktopPanels.AddPaths(panel, paths, shortcuts), "已添加项目并收纳确认的快捷方式。"));
    }

    internal void AskSharedRestore(ArchivedDesktopItem item)
    {
        _desktopPanels.OpenManager();
        Ask($"将「{Path.GetFileName(item.OriginalPath)}」放回公用桌面？所有账户可再次看到这个快捷方式。Windows 可能要求管理员确认。",
            () => Apply(_desktopPanels.RestoreArchive([item]), "已放回公用桌面，分区引用已移除。"));
    }

    private void RetryRecovery_Click(object sender, RoutedEventArgs e)
    {
        if (_desktopPanels.SharedRecovery)
            Ask("恢复上次中断的公用桌面操作？Windows 可能要求管理员确认。",
                () => Apply(_desktopPanels.RetryRecovery(allowElevation: true), "已重新连接恢复目录。"));
        else
            Apply(_desktopPanels.RetryRecovery(allowElevation: false), "已重新连接分区恢复目录。");
    }

    // ---------- 分区行操作 ----------

    private static Guid? IdOf(object sender) =>
        ((FrameworkElement)sender).DataContext is PanelRow row ? row.Id : null;

    private void PanelUp_Click(object sender, RoutedEventArgs e) => MovePanel(IdOf(sender), -1);
    private void PanelDown_Click(object sender, RoutedEventArgs e) => MovePanel(IdOf(sender), 1);

    private void MovePanel(Guid? id, int offset)
    {
        if (id is not { } panel) return;
        var error = _desktopPanels.Move(panel, offset);
        if (error is not null) { Status(error); return; }
        RefreshPanels();
        Status("分区顺序已保存，桌面卡片同步更新。");
    }

    private void PanelReveal_Click(object sender, RoutedEventArgs e)
    {
        if (IdOf(sender) is not { } id) return;
        _desktopPanels.Reveal(id);
        Status("已在桌面右侧定位该分区。");
    }

    private void PanelRename_Click(object sender, RoutedEventArgs e)
    {
        if (IdOf(sender) is { } id) BeginRename(id);
    }

    private void PanelDelete_Click(object sender, RoutedEventArgs e)
    {
        if (IdOf(sender) is { } id) DeletePanel(id);
    }

    internal void DeletePanel(Guid id)
    {
        var panel = _desktopPanels.Panels.FirstOrDefault(item => item.Id == id);
        if (panel is null) return;
        Ask($"删除分区「{panel.Name}」？分区里的项目可以继续从原路径或收纳目录打开，文件不会被删除。",
            () =>
            {
                var error = _desktopPanels.Delete(id);
                if (error is not null) return error;
                RefreshPanels();
                Status($"已删除分区「{panel.Name}」。");
                return null;
            });
    }

    private void ResetAll_Click(object sender, RoutedEventArgs e) => ResetAll();

    /// <summary>一次同页确认完成「取消所有分区并恢复桌面」；无归档时直接提交空分区集合。</summary>
    internal bool ResetAll()
    {
        if (_desktopPanels.StoreInvalid)
        {
            Status("无法读取分区或收纳设置，请检查数据目录后重启应用。");
            return false;
        }
        var summary = _desktopPanels.ResetSummary();
        if (summary.Total == 0) { Status(summary.Describe()); return true; }
        Ask($"{summary.Describe()}\n\n先恢复可用项目。遇到失联或同名冲突时，应用会保留尚待处理的项目和分区。{SharedRestoreNotice(_desktopPanels.ArchiveItems)}",
            () => RestoreAvailable(cancelPanels: true));
        return true;
    }

    private void RestoreOne_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ArchiveRow row) return;
        if (_desktopPanels.IsOnSharedDesktop(row.Item.OriginalPath)) { AskSharedRestore(row.Item); return; }
        Ask($"将「{row.Name}」移回桌面并从所有分区移除？", () => Apply(_desktopPanels.RestoreArchive([row.Item]), "已恢复到桌面，分区引用已移除。"));
    }

    private void RestoreAll_Click(object sender, RoutedEventArgs e)
    {
        var items = _desktopPanels.ArchiveItems;
        if (items.Length == 0) return;
        Ask($"恢复 {items.Length} 个收纳记录中当前可用的项目？失联或同名冲突的项目会保留在清单里。{SharedRestoreNotice(items)}",
            () => RestoreAvailable(cancelPanels: false));
    }

    private string SharedRestoreNotice(ArchivedDesktopItem[] items)
    {
        var count = items.Count(item => _desktopPanels.IsOnSharedDesktop(item.OriginalPath));
        return count == 0 ? string.Empty : $"\n其中 {count} 个将回到公用桌面，所有账户可再次看到。Windows 可能要求管理员确认。";
    }

    /// <summary>把命令结果落成状态文字：null 表示成功并显示成功文案，否则原样显示原因。</summary>
    private string? Apply(string? error, string success)
    {
        RefreshPanels();
        Status(error ?? success);
        return error;
    }

    private void RevealBoardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_desktopPanels.Board is null) { Status("请先新建分区或添加小组件。"); return; }
        WindowState = WindowState.Minimized;
    }

    private void ScanPanelButton_Click(object sender, RoutedEventArgs e) => Start(ScanAsync);

    private void ArchiveHealthDetails_Click(object sender, RoutedEventArgs e)
    {
        ArchivedItemsMenu.IsExpanded = true;
        ArchivedItemsMenu.BringIntoView();
    }

    private void CheckArchiveHealth_Click(object sender, RoutedEventArgs e)
    {
        var repaired = _desktopPanels.RepairArchiveShortcuts();
        RefreshPanels();
        Status(repaired == 0 ? "已重新检查收纳项目。" : $"已从备份修复 {repaired} 个快捷方式。");
    }

    private async Task ScanAsync()
    {
        await Workspace.ScanAsync();
        _organize?.InvalidateObservation();
        Status(Workspace.ScanSummary ?? "已重新扫描桌面。");
        ShowPanels();
        _ = _desktopPanels.RepairArchiveShortcuts();
    }

    // ---------- 智能整理 ----------

    private void StartOrganize_Click(object sender, RoutedEventArgs e) => Start(OpenOrganizeAsync);

    private void OrganizeSettings_Click(object sender, RoutedEventArgs e)
    {
        ShowOrganize();
        if (_organize is { } view) view.ShowSettings();
        else Start(() => OpenOrganizeAsync(showSettings: true));
    }

    internal void OrganizeApplied()
    {
        _organize?.Dispose();
        _organize = null;
        OrganizeHost.Content = null;
        ShowPanels();
        Status("已应用桌面分区，卡片按保存顺序显示在桌面右侧。");
    }

    private Task OpenOrganizeAsync() => OpenOrganizeAsync(showSettings: false);

    private async Task OpenOrganizeAsync(bool showSettings)
    {
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (_closing) return;
        try { await Workspace.ScanAsync(); }
        catch (Exception problem) when (problem is not OutOfMemoryException)
        {
            // 扫描失败也要能整理分区与收纳记录。
            Status($"扫描桌面失败（{problem.GetType().Name}）：{problem.Message} 仍可整理已有分区与收纳项目。");
        }
        if (_closing) return;
        var snapshot = Workspace.Snapshot ?? EmptySnapshot();
        var paths = await ReadDesktopPathsAsync(snapshot);
        if (_closing) return;
        var intent = _organize?.Intent.Text;
        var selected = _organize?.IncludedKeys();
        _organize?.Dispose();
        _organize = CreateOrganize(snapshot, paths);
        if (!string.IsNullOrEmpty(intent)) _organize.Intent.Text = intent;
        if (selected is not null) _organize.RestoreSelection(selected);
        OrganizeHost.Content = _organize;
        if (showSettings) _organize.ShowSettings();
        RefreshOrganizeChrome();
    }

    private OrganizeView CreateOrganize(DesktopSnapshot source, IReadOnlyDictionary<string, string> paths)
    {
        var revision = _desktopPanels.Revision;
        var candidates = AiCandidates.Collect(
            [.. paths.Values.Distinct(StringComparer.OrdinalIgnoreCase)],
            _desktopPanels.CandidatePanels(), _desktopPanels.CandidateArchive(),
            _mock is null ? path => DesktopItemAvailability.Read(path).Available : null);
        var view = new OrganizeView(source, Workspace.CaptureLockedPersistentKeys(),
            _session.Shell as IAiDesktopMetadata, _aiSettings, _mock is not null, candidates, paths)
        {
            CanArchiveShortcut = _desktopPanels.CanArchiveShortcut,
            IsSharedShortcut = _desktopPanels.IsOnSharedDesktop,
            ApplyPlan = plan => _observationInvalidationQueued || _closing || revision != _desktopPanels.Revision
                ? "桌面或分区已更新，请刷新候选后重新生成方案。"
                : _mock is null && plan.Groups.SelectMany(group => group.Items).Any(item => !Path.Exists(item.Path))
                    ? "有项目已移动或无法访问，请刷新候选后重新生成方案。"
                    : _desktopPanels.Apply(plan),
            RefreshCandidates = () => Start(OpenOrganizeAsync),
            Applied = _ => OrganizeApplied()
        };
        return view;
    }

    private static DesktopSnapshot EmptySnapshot() => new(
        ContractVersion.Schema, Guid.NewGuid(), DateTimeOffset.UtcNow, [],
        new DesktopGrid(0, 0, 0, 0, new Contracts.Point(0, 0),
            new DisplayInfo(0, 0, 0, 96, 96, string.Empty, false, false), false),
        string.Empty, false, []);

    private async Task<IReadOnlyDictionary<string, string>> ReadDesktopPathsAsync(DesktopSnapshot source)
    {
        if (_mock is not null || _session.Shell is not IAiDesktopMetadata reader || source.Items.Length == 0)
            return new Dictionary<string, string>();
        try
        {
            var metadata = await reader.ReadAsync(source, source.Items.Select(item => item.ItemId).ToArray(), CancellationToken.None);
            if (metadata.Ok)
                return metadata.Data!.Select(item => (item.ItemId, Path: DesktopPanelStore.LocalPath(item.Path)))
                    .Where(item => item.Path is not null).ToDictionary(item => item.ItemId, item => item.Path!, StringComparer.Ordinal);
            Status(metadata.Message + " 仍可整理已保存的分区。");
        }
        catch (Exception problem) when (problem is not OutOfMemoryException)
        {
            // 读不到桌面路径不影响打开整理页：分区与收纳记录仍然可以参与整理。
            Status("暂时无法读取桌面项目路径。仍可整理已保存的分区。");
        }
        return new Dictionary<string, string>();
    }

    // ---------- 新手教程 ----------

    private void FirstLaunchGuide_ContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= FirstLaunchGuide_ContentRendered;
        if (_guideMarkerPath is null || File.Exists(_guideMarkerPath)) return;
        ShowGuide();
        try { File.WriteAllText(_guideMarkerPath, DateTimeOffset.UtcNow.ToString("O")); }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(problem.GetType().Name);
        }
    }

    private void Guide_Click(object sender, RoutedEventArgs e) => ShowGuide();

    internal void ShowGuide()
    {
        _guideStep = 0;
        GuidePanel.Visibility = Visibility.Visible;
        RenderGuide();
        GuideNextButton.Focus();
    }

    internal void CloseGuide()
    {
        GuidePanel.Visibility = Visibility.Collapsed;
        GuideButton.Focus();
    }

    internal bool GuideOpen => GuidePanel.Visibility == Visibility.Visible;

    private void RenderGuide()
    {
        var step = GuideSteps[_guideStep];
        GuideStepCounter.Text = $"第 {_guideStep + 1} 步，共 {GuideSteps.Length} 步";
        GuideProgress.Maximum = GuideSteps.Length;
        GuideProgress.Value = _guideStep + 1;
        GuideTitle.Text = step.Title;
        GuideBody.Text = step.Body;
        GuideHint.Text = step.Hint;
        GuideBackButton.IsEnabled = _guideStep > 0;
        RefreshAutoStart();
        Animate(GuideContent);
        if (System.Windows.Automation.Peers.AutomationPeer.ListenerExists(
                System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(GuideTitle)
                ?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    private void GuideNext_Click(object sender, RoutedEventArgs e) => GuideNext();

    internal void GuideNext()
    {
        if (_guideStep < GuideSteps.Length - 1) { _guideStep++; RenderGuide(); return; }
        CloseGuide();
    }

    private void GuideBack_Click(object sender, RoutedEventArgs e) => GuideBack();

    internal void GuideBack()
    {
        if (_guideStep == 0) return;
        _guideStep--;
        RenderGuide();
    }

    private void GuideClose_Click(object sender, RoutedEventArgs e) => CloseGuide();

    // ---------- 环境与生命周期 ----------

    internal void ExitDesktopPanels()
    {
        _exitDesktopPanels = true;
        Close();
    }

    private void ObservationInvalidated(object? sender, EventArgs e) =>
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (_closing || _observationInvalidationQueued) return;
            _observationInvalidationQueued = true;
            _organize?.InvalidateObservation();
            try
            {
                while (!_closing && !_pendingOperation.IsCompleted) await _pendingOperation;
                if (!_closing) Start(Workspace.InvalidateObservationAsync);
            }
            catch (Exception problem) { Console.Error.WriteLine(problem.GetType().Name); }
            finally { _observationInvalidationQueued = false; }
        });

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1) { ShowGuide(); e.Handled = true; return; }
        if (e.Key == Key.Escape && GuideOpen) { CloseGuide(); e.Handled = true; return; }
        if (e.Key == Key.Escape && Page == "小组件" && _widgetEditor is not null)
        { EndWidgetEdit(); e.Handled = true; return; }
        if (e.Key == Key.Escape && Page == "分区" && ConfirmOpen) { EndConfirm(); e.Handled = true; return; }
        if (e.Key == Key.Escape && Page == "分区" && RelinkEditor.IsVisible) { CloseRelink(); e.Handled = true; return; }
        if (e.Key == Key.Escape && Page == "设置" && UninstallConfirm.IsVisible && !_uninstallBusy)
        { CloseUninstall(); e.Handled = true; return; }
        if (Keyboard.Modifiers == ModifierKeys.Alt)
        {
            var page = e.SystemKey switch
            {
                Key.D1 => "分区", Key.D2 => "智能整理", Key.D3 => "设置",
                Key.D4 => "小组件", Key.D5 => "个性化", _ => null
            };
            if (page is not null) { ShowPage(page); e.Handled = true; }
            return;
        }
        if (e.Key == Key.F5) { Start(Page == "智能整理" ? OpenOrganizeAsync : ScanAsync); e.Handled = true; }
    }

    /// <summary>键盘与按钮重复触发都走同一个忙保护，不会重入。</summary>
    private void Start(Func<Task> action)
    {
        if (_closing || Workspace.IsBusy || !_pendingOperation.IsCompleted) return;
        _pendingOperation = Perform(action);
    }

    private async Task Perform(Func<Task> action)
    {
        await action();
        RefreshPanels();
    }

    private void WorkspaceChanged(object? sender, PropertyChangedEventArgs e) => RefreshResetSummary();

    internal void Status(string message) => StatusText.Text = message;

    internal async Task Capture(string path)
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        // Wait for the page and tutorial content to be drawn at their settled positions.
        foreach (var element in new[] { PageOf(_page), GuideContent })
        {
            element.BeginAnimation(OpacityProperty, null);
            element.Opacity = 1;
            if (element.RenderTransform is not TranslateTransform translate) continue;
            translate.BeginAnimation(TranslateTransform.YProperty, null);
            translate.Y = 0;
        }
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        UpdateLayout();
        var surface = (FrameworkElement)Content;
        // 离屏位图没有子像素合成，ClearType 会在截图里留下彩边和重影；
        // 只在取图期间改用灰度抗锯齿，屏幕上仍是系统默认渲染。
        var previous = TextOptions.GetTextRenderingMode(surface);
        TextOptions.SetTextRenderingMode(surface, TextRenderingMode.Grayscale);
        var bounds = new Rect(0, 0, surface.ActualWidth, surface.ActualHeight);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height),
            96, 96, PixelFormats.Pbgra32);
        try
        {
            var composed = new DrawingVisual();
            using (var context = composed.RenderOpen())
            {
                context.DrawRectangle(Background ?? Brushes.White, null, bounds);
                var content = new VisualBrush(surface)
                {
                    ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds,
                    ViewportUnits = BrushMappingMode.Absolute, Viewport = bounds
                };
                context.DrawRectangle(content, null, bounds);
            }
            bitmap.Render(composed);
        }
        finally { TextOptions.SetTextRenderingMode(surface, previous); }
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
