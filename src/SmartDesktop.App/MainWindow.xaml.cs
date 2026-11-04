using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.App;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private readonly DemoSession _session = new();
    private readonly bool _smoke;
    private LayoutMode Mode => ModePicker.SelectedIndex == 1 ? LayoutMode.Zones : LayoutMode.Native;
    public MainWindow(bool smoke = false)
    {
        _smoke = smoke;
        InitializeComponent();
        if (smoke) { Left = -20000; Top = -20000; ShowInTaskbar = false; }
        Loaded += OnLoaded;
        Closed += async (_, _) => await _session.Zones.DisposeAsync();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_smoke) return;
        try
        {
            await Run(async () =>
            {
                Report(await _session.Coordinator.ScanAsync());
                Report(await _session.Coordinator.PreviewAsync(DemoFixture.Template()));
                await RefreshItems();
            });
            UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(this);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory("artifacts");
            using var stream = File.Create("artifacts/wpf-smoke.png");
            encoder.Save(stream);
            System.Windows.Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory("artifacts");
            File.WriteAllText("artifacts/wpf-smoke-error.txt", ex.ToString());
            System.Windows.Application.Current.Shutdown(1);
        }
    }

    private async void Scan_Click(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        Report(await _session.Coordinator.ScanAsync());
        await RefreshItems();
    });
    private async void Preview_Click(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        _session.Planner.BlockPlan = ScenarioPicker.SelectedIndex == 6;
        Report(await _session.Coordinator.PreviewAsync(DemoFixture.Template(Mode)));
        await RefreshItems();
    });
    private async void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "确认执行当前演示方案？仅改变内存数据，不操作真实桌面。",
            "确认演示", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await Run(async () =>
        {
            _session.Store.FailSave = ScenarioPicker.SelectedIndex == 1;
            _session.Zones.FailShow = ScenarioPicker.SelectedIndex == 5;
            _session.Shell.NextExecutionStatus = ScenarioPicker.SelectedIndex switch
            {
                3 => ExecutionStatus.Partial, 4 => ExecutionStatus.Unknown, _ => ExecutionStatus.Ok
            };
            if (ScenarioPicker.SelectedIndex == 2) _session.Shell.SimulateExternalChange();
            var result = await _session.Coordinator.ConfirmAsync(true);
            Report(result);
            if (result.Data is not null) Log($"模拟执行状态：{result.Data.Status}；视觉：{_session.Coordinator.VisualState}；视觉错误：{_session.Coordinator.VisualError ?? "无"}");
            await RefreshItems();
            await RefreshHistory();
        });
    }
    private async void Cancel_Click(object sender, RoutedEventArgs e) => await Run(async () => Report(await _session.Coordinator.CancelPreviewAsync()));
    private async void Hide_Click(object sender, RoutedEventArgs e) => await Run(async () => Report(await _session.Coordinator.HideZonesAsync()));
    private async void History_Click(object sender, RoutedEventArgs e) => await Run(RefreshHistory);
    private async void Restore_Click(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        if (HistoryList.SelectedItem is not SnapshotSummary record) return;
        Report(await _session.Coordinator.PreviewRestoreAsync(record.RecordId));
        await RefreshItems();
    });
    private async void Mode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        await Run(async () => Report(await _session.Coordinator.CancelPreviewAsync()));
    }
    private void History_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) RestoreButton.IsEnabled = HistoryList.SelectedItem is SnapshotSummary { Available: true };
    }
    private async Task RefreshItems()
    {
        var current = await _session.Shell.ScanDesktopAsync();
        if (current.Data is null) return;
        var plan = _session.Coordinator.Plan;
        ItemsGrid.ItemsSource = current.Data.Items.Select(i => new
        {
            图标 = i.DisplayName,
            当前格点 = $"({i.CurrentCell?.Col},{i.CurrentCell?.Row})",
            预览格点 = plan?.TargetCells.FirstOrDefault(t => t.ItemId == i.ItemId)?.Cell is Cell c ? $"({c.Col},{c.Row})" : "—",
            固定 = i.ItemId == "I08" ? "是" : "否"
        }).ToArray();
    }
    private async Task RefreshHistory()
    {
        var result = await _session.Store.ListSnapshotsAsync();
        HistoryList.ItemsSource = result.Data;
        RestoreButton.IsEnabled = false;
    }
    private async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { Log($"演示错误：{ex.Message}"); }
        finally
        {
            PreviewButton.IsEnabled = _session.Coordinator.Source is not null && !_session.Coordinator.HasUnknownWrite;
            ConfirmButton.IsEnabled = _session.Coordinator.Plan is not null && !_session.Coordinator.HasUnknownWrite;
            StatusText.Text = $"模式：Mock；状态：{_session.Coordinator.State}；模拟写入批次：{_session.Shell.WriteCalls}；分区：{_session.Coordinator.VisualState}";
        }
    }
    private void Report<T>(Result<T> result) => Log($"{result.Code}：{result.Message}");
    private void Log(string message)
    {
        LogText.AppendText(message + Environment.NewLine);
        LogText.ScrollToEnd();
    }
}
