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
    private Task _pendingOperation = Task.CompletedTask;
    private DesktopWorkspace Workspace => _session.Workspace;
    private bool _testApproval = true;

    public MainWindow(IAppSession session, bool smoke = false, bool uiSelfTest = false)
    {
        _session = session;
        _mock = session as DemoSession;
        _smoke = smoke;
        _uiSelfTest = uiSelfTest;
        InitializeComponent();
        DataContext = Workspace;
        Workspace.PropertyChanged += WorkspaceChanged;
        if (smoke || uiSelfTest) { WindowStartupLocation = WindowStartupLocation.Manual; Left = -20000; Top = -20000; ShowInTaskbar = false; }
        // Fault injection exists only for the Mock composition and is never a product surface.
        DevPanel.Visibility = _mock is null ? Visibility.Collapsed : Visibility.Visible;
        AdapterText.Text = $"适配器：{_session.AdapterSummary}";
        AvailabilityText.Text = _session.AvailabilityNote;
        InitializeAdapterChrome();
        Loaded += OnLoaded;
        Closed += async (_, _) =>
        {
            Workspace.PropertyChanged -= WorkspaceChanged;
            await _session.DisposeAsync();
        };
        UpdateChrome();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ScanButton.Focus();
        if (!_smoke && !_uiSelfTest) return;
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
            System.Windows.Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory("artifacts");
            File.WriteAllText("artifacts/wpf-smoke-error.txt", ex.ToString());
            System.Windows.Application.Current.Shutdown(1);
        }
    }

    private void Scan_Click(object sender, RoutedEventArgs e) => Start(Workspace.ScanAsync);
    private void Home_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowHomeAsync);
    private void Classify_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowClassificationAsync);
    private void Templates_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowTemplatesAsync);
    private void Cancel_Click(object sender, RoutedEventArgs e) => Start(Workspace.CancelAsync);
    private void History_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowHistoryAsync);
    private void Restore_Click(object sender, RoutedEventArgs e) => Start(Workspace.PreviewRestoreAsync);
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
        if (Workspace.IsBusy) return;
        _pendingOperation = Perform(action);
    }

    private async Task Perform(Func<Task> action)
    {
        await action();
        UpdateChrome();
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
        var page = Workspace.Page;
        foreach (var (button, active) in new[]
        {
            (HomeNav, page == WorkspacePage.Scan), (ClassificationNav, page == WorkspacePage.Classification),
            (TemplateNav, page == WorkspacePage.Template), (PreviewNav, page == WorkspacePage.Preview),
            (ResultNav, page == WorkspacePage.Result), (HistoryNav, page == WorkspacePage.History),
            (SettingsNav, page == WorkspacePage.Settings)
        })
        {
            button.Background = active ? new SolidColorBrush(Color.FromRgb(225, 235, 250)) : Brushes.Transparent;
            button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            button.Foreground = (Brush)FindResource(active ? "Accent" : "Ink");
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
