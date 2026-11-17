using System.Windows;

namespace SmartDesktop.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        var chainReport = AppSessionFactory.Option(e.Args, "--native-chain");
        if (chainReport is not null)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = RunNativeChainAsync(chainReport, AppSessionFactory.Option(e.Args, "--settings"));
            return;
        }
        var native = e.Args.Contains("--native", StringComparer.OrdinalIgnoreCase);
        if (e.Args.Contains("--real", StringComparer.OrdinalIgnoreCase) && !native)
        {
            Console.Error.WriteLine("真实适配器请使用 --native；旧的 --real 开关不会再静默回退 Mock。");
            Shutdown(2);
            return;
        }
        var session = AppSessionFactory.Create(e.Args);
        var window = new MainWindow(session,
            e.Args.Contains("--smoke", StringComparer.OrdinalIgnoreCase),
            e.Args.Contains("--ui-self-test", StringComparer.OrdinalIgnoreCase));
        MainWindow = window;
        window.Show();
    }

    private async Task RunNativeChainAsync(string reportPath, string? settingsRoot)
    {
        IAppSession? session = null;
        int code = 1;
        try
        {
            var args = settingsRoot is null
                ? new[] { "--native" }
                : new[] { "--native", $"--settings={settingsRoot}" };
            session = AppSessionFactory.Create(args);
            var gate = Environment.GetEnvironmentVariable(NativeChain.RealWriteGate) == "1";
            if (session.Mode == AdapterMode.Native && !gate)
            {
                Console.Error.WriteLine($"{NativeChain.RealWriteGate}=1 未设置；拒绝在真实桌面上执行整理链路。");
                code = 3;
            }
            else
            {
                code = await NativeChain.RunAsync(session, reportPath, Console.Out);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            code = 1;
        }
        finally
        {
            if (session is not null) await session.DisposeAsync();
        }
        Shutdown(code);
    }
}
