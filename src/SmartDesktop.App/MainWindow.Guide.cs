using System.IO;
using System.Windows;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private readonly string? _guideMarkerPath;

    private void FirstLaunchGuide_ContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= FirstLaunchGuide_ContentRendered;
        if (!File.Exists(_guideMarkerPath)) ShowGettingStarted(firstLaunch: true);
    }

    private void Guide_Click(object sender, RoutedEventArgs e) => ShowGettingStarted();

    private void ShowGettingStarted(bool firstLaunch = false)
    {
        if (_closing) return;
        var guide = new GettingStartedWindow(firstLaunch) { Owner = this };
        var finished = guide.ShowDialog() == true;
        if (_guideMarkerPath is { } marker && !File.Exists(marker))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
                using var file = File.Open(marker, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
            }
            catch (IOException problem) { Console.Error.WriteLine(problem.GetType().Name); }
            catch (UnauthorizedAccessException problem) { Console.Error.WriteLine(problem.GetType().Name); }
        }
        if (firstLaunch && finished && ScanButton.IsVisible && ScanButton.IsEnabled) ScanButton.Focus();
    }
}
