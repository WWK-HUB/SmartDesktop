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
    private readonly DemoSession _session = new();
    private readonly bool _smoke;
    private readonly bool _uiSelfTest;
    private Task _pendingOperation = Task.CompletedTask;
    private DesktopWorkspace Workspace => _session.Workspace;
    private bool _testApproval = true;

    public MainWindow(bool smoke = false, bool uiSelfTest = false)
    {
        _smoke = smoke;
        _uiSelfTest = uiSelfTest;
        InitializeComponent();
        DataContext = Workspace;
        Workspace.PropertyChanged += WorkspaceChanged;
        if (smoke || uiSelfTest) { WindowStartupLocation = WindowStartupLocation.Manual; Left = -20000; Top = -20000; ShowInTaskbar = false; }
        Loaded += OnLoaded;
        Closed += async (_, _) =>
        {
            Workspace.PropertyChanged -= WorkspaceChanged;
            await _session.Zones.DisposeAsync();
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
    private void Preview_Click(object sender, RoutedEventArgs e) => Start(Workspace.PreviewAsync);
    private void Cancel_Click(object sender, RoutedEventArgs e) => Start(Workspace.CancelAsync);
    private void History_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowHistoryAsync);
    private void Restore_Click(object sender, RoutedEventArgs e) => Start(Workspace.PreviewRestoreAsync);
    private void Result_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowResultAsync);
    private void Hide_Click(object sender, RoutedEventArgs e) => Start(Workspace.HideZonesAsync);

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (!Workspace.CanConfirm) return;
        var approved = _uiSelfTest ? _testApproval : MessageBox.Show(this, Workspace.ConfirmationText,
            "确认Mock操作", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK;
        if (approved && ScenarioPicker.SelectedIndex == 2) _session.Shell.SimulateExternalChange();
        Start(() => Workspace.ConfirmAsync(approved));
    }

    private void Scenario_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _session.Store.FailSave = ScenarioPicker.SelectedIndex == 1;
        _session.Zones.FailShow = ScenarioPicker.SelectedIndex == 5;
        _session.Planner.BlockPlan = ScenarioPicker.SelectedIndex == 6;
        _session.Shell.NextExecutionStatus = ScenarioPicker.SelectedIndex switch
        {
            3 => ExecutionStatus.Partial, 4 => ExecutionStatus.Unknown,
            7 => ExecutionStatus.Failed, 8 => ExecutionStatus.Blocked, _ => ExecutionStatus.Ok
        };
        if (Workspace.CanCancel) Start(Workspace.CancelAsync);
    }

    private void Start(Func<Task> action) => _pendingOperation = Perform(action);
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
        WriteCountText.Text = $"模拟写入批次：{_session.Shell.WriteCalls}  ·  视觉：{_session.Coordinator.VisualState}";
        var page = Workspace.Page;
        foreach (var (button, active) in new[]
        {
            (HomeNav, page == WorkspacePage.Scan), (ClassificationNav, page == WorkspacePage.Classification),
            (TemplateNav, page == WorkspacePage.Template), (PreviewNav, page == WorkspacePage.Preview),
            (ResultNav, page == WorkspacePage.Result), (HistoryNav, page == WorkspacePage.History)
        })
        {
            button.Background = active ? new SolidColorBrush(Color.FromRgb(225, 235, 250)) : Brushes.Transparent;
            button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            button.Foreground = (Brush)FindResource(active ? "Accent" : "Ink");
        }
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
