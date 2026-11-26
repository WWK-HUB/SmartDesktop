using System.Windows.Threading;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private readonly DispatcherTimer _appearanceTimer = new() { Interval = TimeSpan.FromMilliseconds(280) };
    private PartitionAppearance? _pendingAppearance;

    private void QueueAppearanceSave(PartitionAppearance appearance)
    {
        _desktopPanels.PreviewAppearance(appearance);
        _pendingAppearance = appearance;
        _appearanceTimer.Stop();
        _appearanceTimer.Start();
    }

    private void FlushAppearance()
    {
        _appearanceTimer.Stop();
        if (_pendingAppearance is not { } appearance) return;
        _pendingAppearance = null;
        if (_desktopPanels.SaveAppearance(appearance) is not { } error) return;
        var saved = _desktopPanels.Appearance;
        _desktopPanels.PreviewAppearance(saved);
        AppearanceEditor.LoadAppearance(saved);
        Status(error);
    }
}
