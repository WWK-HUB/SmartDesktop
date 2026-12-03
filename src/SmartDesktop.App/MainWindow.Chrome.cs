using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        var handle = new WindowInteropHelper(this).Handle;
        const int cornerPreference = 33;
        var round = 2;
        _ = DwmSetWindowAttribute(handle, cornerPreference, in round, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint handle, int attribute, in int value, uint length);

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 860;
        NavColumn.Width = new GridLength(compact ? 0 : 168);
        Grid.SetRowSpan(NavRail, compact ? 1 : 2);
        Grid.SetColumnSpan(NavRail, compact ? 2 : 1);
        NavStrip.Orientation = compact ? Orientation.Horizontal : Orientation.Vertical;
        NavStrip.ItemWidth = compact ? double.NaN : 146;
        NavRail.Padding = compact ? new Thickness(10, 4, 10, 4) : new Thickness(10, 10, 10, 10);
        ContentFrame.Margin = compact ? new Thickness(9, 0, 9, 0) : new Thickness(0, 0, 9, 0);
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        var maximized = WindowState == WindowState.Maximized;
        var action = maximized ? "还原窗口" : "最大化";
        MaximizeButton.Content = maximized ? "" : "";
        MaximizeButton.ToolTip = action;
        AutomationProperties.SetName(MaximizeButton, action);
        WindowFrame.CornerRadius = new CornerRadius(maximized ? 0 : 11);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void CloseWindow_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);
}
