using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private void VerifyWindowChrome(Action<bool, string> check)
    {
        UpdateLayout();
        check(WindowStyle == WindowStyle.None && WindowChrome.GetWindowChrome(this) is { CornerRadius.TopLeft: > 0, CaptionHeight: > 0 },
            "the manager uses rounded custom chrome");
        var handle = new WindowInteropHelper(this).Handle;
        check(Hit(this, new Point(ActualWidth / 2, 23)) == 2 &&
            Hit(this, new Point(3, ActualHeight / 2)) == 10 &&
            Hit(NewPanelButton, new Point(NewPanelButton.ActualWidth / 2, NewPanelButton.ActualHeight / 2)) == 1,
            "Windows recognizes draggable caption, resize border and interactive title buttons");

        int Hit(FrameworkElement element, Point position)
        {
            var point = element.PointToScreen(position);
            var coordinates = (ushort)(int)point.X | ((uint)(ushort)(int)point.Y << 16);
            return (int)SendMessageW(handle, 0x0084, 0, (nint)coordinates); // WM_NCHITTEST
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageW(nint handle, uint message, nint wParam, nint lParam);
}
