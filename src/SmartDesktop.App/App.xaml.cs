using System.Windows;

namespace SmartDesktop.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--real", StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("真实适配器尚未完成；当前基线仅支持 Mock。");
            Shutdown(2);
            return;
        }
        var window = new MainWindow(e.Args.Contains("--smoke", StringComparer.OrdinalIgnoreCase),
            e.Args.Contains("--ui-self-test", StringComparer.OrdinalIgnoreCase));
        MainWindow = window;
        window.Show();
    }
}
