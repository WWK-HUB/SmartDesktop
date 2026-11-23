using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SmartDesktop.Application;
using SmartDesktop.Contracts;

namespace SmartDesktop.App;

public partial class MainWindow : Window
{
    private readonly IAppSession _session;
    private readonly DemoSession? _mock;
    private readonly bool _smoke;
    private readonly bool _uiSelfTest;
    private readonly AiSettingsFile _aiSettings;
    private readonly DesktopPanels _desktopPanels;
    private bool _exitDesktopPanels;
    private AiOrganizingWindow? _aiWindow;
    private Task _pendingOperation = Task.CompletedTask;
    private Task _startupOperation = Task.CompletedTask;
    private bool _closing;
    private bool _released;
    private int _exitCode;
    private bool _observationInvalidationQueued;
    private DesktopWorkspace Workspace => _session.Workspace;
    private bool _testApproval = true;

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
        _desktopPanels = new DesktopPanels(this, (session as NativeSession)?.Store.RootPath, _mock is null);
        DataContext = Workspace;
        Workspace.PropertyChanged += WorkspaceChanged;
        if (_session is NativeSession native) native.ObservationInvalidated += ObservationInvalidated;
        if (smoke || uiSelfTest) { WindowStartupLocation = WindowStartupLocation.Manual; Left = -20000; Top = -20000; ShowInTaskbar = false; }
        // Fault injection exists only for the Mock composition and is never a product surface.
        DevPanel.Visibility = _mock is null ? Visibility.Collapsed : Visibility.Visible;
        AdapterText.Text = $"适配器：{_session.AdapterSummary}";
        AvailabilityText.Text = _session.AvailabilityNote;
        InitializeAdapterChrome();
        Loaded += OnLoaded;
        UpdateChrome();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _desktopPanels.Start();
        ScanButton.Focus();
        if (_smoke || _uiSelfTest || _session.Mode == AdapterMode.Native)
            _startupOperation = InitializeAsync();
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
            else
            {
                await Workspace.ScanAsync();
                await Workspace.ShowClassificationAsync();
                await Workspace.ShowTemplatesAsync();
                await Workspace.PreviewAsync();
                await Capture("artifacts/wpf-smoke.png");
            }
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
        e.Cancel = true;
        if (_closing) return;
        if (!_exitDesktopPanels && _desktopPanels.HasResidentPanels)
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

    private void NewDesktopPanel_Click(object sender, RoutedEventArgs e) => _desktopPanels.Create();
    private void DesktopArchive_Click(object sender, RoutedEventArgs e) => _desktopPanels.ShowArchive();

    /// <summary>一次确认完成「取消所有分区并恢复桌面」：先给出数量摘要，再在确认框里一次性确认。</summary>
    private void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        var summary = _desktopPanels.ResetSummary();
        if (summary.Total == 0)
        {
            MessageBox.Show(this, summary.Describe(), "取消所有分区", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var question = $"{summary.Describe()}\n\n确认后不可撤销；已收纳的项目会回到个人桌面，图标位置由 Windows 安排。";
        var approved = MessageBox.Show(this, question, "取消所有分区并恢复桌面",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) == MessageBoxResult.OK;
        if (!approved) return;
        _desktopPanels.ResetAll(this);
        RefreshResetSummary();
    }

    private void RefreshResetSummary()
    {
        if (ResetSummaryText is null) return;
        ResetSummaryText.Text = _desktopPanels.ResetSummary().Describe();
    }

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
            _aiWindow?.InvalidateObservation();
            try
            {
                while (!_closing && !_pendingOperation.IsCompleted) await _pendingOperation;
                if (!_closing) Start(Workspace.InvalidateObservationAsync);
            }
            catch (Exception problem) { Console.Error.WriteLine(problem.GetType().Name); }
            finally { _observationInvalidationQueued = false; }
        });

    private void Scan_Click(object sender, RoutedEventArgs e) => Start(Workspace.ScanAsync);
    private void AiOrganizing_Click(object sender, RoutedEventArgs e) => Start(OpenAiOrganizingAsync);

    private async Task OpenAiOrganizingAsync()
    {
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (Workspace.HasUnknownWrite) return;
        await Workspace.ScanAsync();
        if (Workspace.Snapshot is not { } source || Workspace.HasUnknownWrite || _closing) return;
        var baseline = await Workspace.GetAiBaselineAsync(source, CancellationToken.None);
        if (!baseline.Ok)
        {
            MessageBox.Show(this, "无法读取当前分类，请检查规则设置后重试。", "智能整理",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        await EditAiOrganizingAsync(source, Workspace.CaptureAiTemplate(), baseline.Data!);
    }

    /// <summary>「取消所有分区并恢复桌面」的一次性摘要，供同页确认。</summary>
    internal AiResetSummary ResetSummary() => _desktopPanels.ResetSummary();

    private void PreviewBack_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowTemplatesAsync);

    private async Task EditAiOrganizingAsync(DesktopSnapshot source, LayoutTemplate template, CategoryAssignment[] baseline)
    {
        // 分区与收纳记录不依赖桌面扫描；桌面路径要另外读一次元数据才能拿到。
        var paths = await ReadDesktopPathsAsync(source);
        var candidates = AiCandidates.Collect(
            [.. paths.Values.Select(item => item.Path).OfType<string>()
                .Select(DesktopPanelStore.LocalPath).OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)],
            _desktopPanels.CandidatePanels(), _desktopPanels.CandidateArchive(),
            _mock is null ? File.Exists : null);
        var window = new AiOrganizingWindow(source, template, baseline, _session.Shell as IAiDesktopMetadata,
            _aiSettings, _mock is not null, candidates)
        {
            Owner = this,
            ApplyPlan = plan => !_observationInvalidationQueued && !_closing && _desktopPanels.ApplyAiPlan(plan)
        };
        _aiWindow = window;
        try
        {
            if (window.ShowDialog() == true && window.Accepted is not null && _mock is null)
                WindowState = WindowState.Minimized;
        }
        finally { _aiWindow = null; }
    }

    private async Task<IReadOnlyDictionary<string, AiMetadata>> ReadDesktopPathsAsync(DesktopSnapshot source)
    {
        if (_mock is not null || _session.Shell is not IAiDesktopMetadata reader) return new Dictionary<string, AiMetadata>();
        try
        {
            var metadata = await reader.ReadAsync(source, source.Items.Select(item => item.ItemId).ToArray(), CancellationToken.None);
            return metadata.Ok
                ? metadata.Data!.ToDictionary(item => item.ItemId, StringComparer.Ordinal)
                : new Dictionary<string, AiMetadata>();
        }
        catch (Exception problem) when (problem is not OutOfMemoryException)
        {
            // 读不到桌面路径不影响打开窗口：分区与收纳记录仍然可以参与整理。
            return new Dictionary<string, AiMetadata>();
        }
    }

    private void Home_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowHomeAsync);
    private void Classify_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowClassificationAsync);
    private void Templates_Click(object sender, RoutedEventArgs e) =>
        Start(Workspace.ShowTemplatesAsync);
    private void Cancel_Click(object sender, RoutedEventArgs e) => Start(Workspace.CancelAsync);
    private void History_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowHistoryAsync);
    private void Restore_Click(object sender, RoutedEventArgs e) => Start(Workspace.PreviewRestoreAsync);
    private void DeleteHistory_Click(object sender, RoutedEventArgs e) =>
        Start(() => Workspace.DeleteSelectedHistoryAsync(selected =>
            MessageBox.Show(this, $"删除 {selected.SavedAt} 的{selected.Kind}？删除后不能用此记录恢复布局。",
                "确认删除快照", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes));

    private void RecoverWrite_Click(object sender, RoutedEventArgs e)
    {
        if (!Workspace.CanRecoverWrite) return;
        var confirmed = MessageBox.Show(this,
            "请先确认前一次 Explorer 写入调用已经结束。仅重开 SmartDesktop 不足以确认。若无法确认，请选择否。\n\n确认后会只读重扫并解除写入锁。",
            "确认前次调用已结束", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        if (confirmed) Start(() => Workspace.RecoverWriteAsync(true));
    }
    private void Result_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowResultAsync);
    private void Hide_Click(object sender, RoutedEventArgs e) => Start(Workspace.HideZonesAsync);
    private void ShowZones_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowZonesAsync);
    private void ApplyCategory_Click(object sender, RoutedEventArgs e) => Start(Workspace.ApplyCategoryAsync);
    private void ClearCategory_Click(object sender, RoutedEventArgs e) => Start(Workspace.ClearCategoryAsync);
    private void SaveRegion_Click(object sender, RoutedEventArgs e) => Start(Workspace.SaveRegionAsync);
    private void RemoveRegion_Click(object sender, RoutedEventArgs e) => Start(Workspace.RemoveRegionAsync);
    private void CategoryUp_Click(object sender, RoutedEventArgs e) => Start(() => Workspace.MoveCategoryAsync(-1));
    private void CategoryDown_Click(object sender, RoutedEventArgs e) => Start(() => Workspace.MoveCategoryAsync(1));
    private void NewTemplate_Click(object sender, RoutedEventArgs e) => Start(Workspace.NewTemplateAsync);
    private void SaveTemplate_Click(object sender, RoutedEventArgs e) => Start(Workspace.SaveTemplateAsync);
    private void ReloadTemplates_Click(object sender, RoutedEventArgs e) => Start(Workspace.ReloadTemplatesAsync);
    private void Lock_Click(object sender, RoutedEventArgs e) => Start(() => Workspace.ToggleLockAsync(true));
    private void Unlock_Click(object sender, RoutedEventArgs e) => Start(() => Workspace.ToggleLockAsync(false));

    private void Template_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Workspace.IsBusy || TemplatePicker.SelectedItem is not LayoutTemplate template ||
            ReferenceEquals(template, Workspace.SelectedTemplate)) return;
        Start(() => Workspace.SelectTemplateAsync(template));
    }

    private void Mode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || ModePicker.SelectedItem is not ModeOption option) return;
        if (option.Mode == Workspace.Draft.Mode) return;
        Start(() => Workspace.SwitchModeAsync(option.Mode));
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (!Workspace.CanConfirm) return;
        var approved = _uiSelfTest
            ? _testApproval
            : MessageBox.Show(this, Workspace.ConfirmationText, "确认本次操作",
                MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK;
        if (approved && ScenarioPicker.SelectedIndex == 2) _mock?.Shell.SimulateExternalChange();
        Start(() => Workspace.ConfirmAsync(approved));
    }

    private void Scenario_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _mock is not { } mock) return;
        mock.Store.FailSave = ScenarioPicker.SelectedIndex == 1;
        mock.Zones.FailShow = ScenarioPicker.SelectedIndex == 5;
        mock.Shell.NextExecutionStatus = ScenarioPicker.SelectedIndex switch
        {
            3 => ExecutionStatus.Partial, 4 => ExecutionStatus.Unknown,
            7 => ExecutionStatus.Failed, 8 => ExecutionStatus.Blocked, _ => ExecutionStatus.Ok
        };
        if (Workspace.CanCancel) Start(Workspace.CancelAsync);
    }

    private void Preview_Click(object sender, RoutedEventArgs e) => Start(PreviewWithScenarioAsync);
    private async Task PreviewWithScenarioAsync()
    {
        if (ScenarioPicker.SelectedIndex == 6) await PrepareBlockingDraftAsync();
        await Workspace.PreviewAsync();
    }

    /// <summary>场景6：把开发区域压到1格，规划器应报告容量不足并阻断方案。</summary>
    private async Task PrepareBlockingDraftAsync()
    {
        Workspace.SelectedCategoryId = "dev";
        Workspace.RegionCol = "0";
        Workspace.RegionRow = "0";
        Workspace.RegionWidth = "1";
        Workspace.RegionHeight = "1";
        await Workspace.SaveRegionAsync();
    }

    /// <summary>Double clicks and keyboard repeats collapse into the same busy guard: no re-entry.</summary>
    private void Start(Func<Task> action)
    {
        if (_closing || Workspace.IsBusy || !_pendingOperation.IsCompleted) return;
        _pendingOperation = Perform(action);
    }

    private async Task Perform(Func<Task> action)
    {
        await action();
        UpdateChrome();
        RefreshResetSummary();
        await Dispatcher.InvokeAsync(() =>
        {
            PageTitle.Focus();
            PageTitle.BringIntoView();
        }, DispatcherPriority.ContextIdle);
    }

    private void WorkspaceChanged(object? sender, PropertyChangedEventArgs e) => UpdateChrome();
    private void UpdateChrome()
    {
        if (!IsInitialized) return;
        WriteCountText.Text = _mock is { } mock
            ? $"Mock 写入批次：{mock.Shell.WriteCalls}  ·  视觉：{_session.Coordinator.VisualState}  ·  状态：{_session.Coordinator.State}"
            : $"真实适配器  ·  视觉：{_session.Coordinator.VisualState}  ·  状态：{_session.Coordinator.State}  ·  未确认的操作不会写入";
        RefreshResetSummary();
        var page = Workspace.Page;
        foreach (var (button, active) in new[]
        {
            (HomeNav, page == WorkspacePage.Scan), (ClassificationNav, page == WorkspacePage.Classification),
            (TemplateNav, page == WorkspacePage.Template), (PreviewNav, page == WorkspacePage.Preview),
            (ResultNav, page == WorkspacePage.Result), (HistoryNav, page == WorkspacePage.History),
            (SettingsNav, page == WorkspacePage.Settings)
        })
        {
            button.Background = active ? (Brush)FindResource("Mint") : Brushes.Transparent;
            button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            button.Foreground = (Brush)FindResource(active ? "Pine" : "RailText");
        }
        SyncScroll();
    }

    private async Task Capture(string path)
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        UpdateLayout();
        var surface = (FrameworkElement)Content;
        var bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
