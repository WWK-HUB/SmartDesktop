using System.Runtime.InteropServices;
using System.Windows;

namespace SmartDesktop.App;

public partial class App : System.Windows.Application
{
    private NativeInstanceLease? _nativeInstance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        IAppSession? session = null;
        try
        {
            var options = StartupOptions.Parse(e.Args);
            if (!options.Mock)
            {
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ||
                    RuntimeInformation.OSArchitecture != Architecture.X64)
                    throw new InvalidOperationException("真实桌面模式要求 Windows 11 x64。");
                if (options.ChainReport is not null &&
                    Environment.GetEnvironmentVariable(NativeChain.RealWriteGate) != "1")
                {
                    Console.Error.WriteLine($"隔离实机链未授权，请在测试环境明确设置 {NativeChain.RealWriteGate}=1。");
                    Shutdown(3);
                    return;
                }
                _nativeInstance = NativeInstanceLease.TryAcquire();
                if (_nativeInstance is null)
                {
                    if (options.AutoStart) { Shutdown(); return; }
                    ShowStartupError("SmartDesktop 已在当前 Windows 用户下运行。请返回已有窗口，或从系统托盘打开。",
                        options.ChainReport is not null || options.ReadOnlyCheck);
                    Shutdown(4);
                    return;
                }
            }
            session = AppSessionFactory.Create(options);
            if (options.ReadOnlyCheck)
            {
                var native = (NativeSession)session;
                int code;
                await using (native)
                {
                    await native.Workspace.ScanAsync();
                    var workspace = native.Workspace;
                    var ready = workspace.Page != SmartDesktop.Application.WorkspacePage.Error && workspace.Snapshot is not null;
                    Console.WriteLine($"mode=Native status={(ready ? "OK" : workspace.ErrorCode)} " +
                        $"canWrite={workspace.Snapshot?.CanWrite == true && !workspace.HasUnknownWrite} " +
                        $"dispatchedWriteBatches={native.DispatchedWriteBatches}");
                    code = ready && native.DispatchedWriteBatches == 0 ? 0 : 1;
                }
                session = null;
                Shutdown(code);
                return;
            }
            if (options.ChainReport is { } report)
            {
                int code;
                await using (session)
                    code = await NativeChain.RunAsync(session, report, Console.Out, options.Mock ? null : () =>
                        MessageBox.Show("请在隔离桌面上手动拖动一个合成测试图标到空格，再确认已完成。测试结束后请把该图标拖回原位。",
                            "隔离实机 · 验证过期预览", MessageBoxButton.OKCancel,
                            MessageBoxImage.Information, MessageBoxResult.Cancel) == MessageBoxResult.OK,
                        options.Mock ? null : message => MessageBox.Show(message, "隔离实机 · 确认本次写入",
                            MessageBoxButton.OKCancel, MessageBoxImage.Warning,
                            MessageBoxResult.Cancel) == MessageBoxResult.OK);
                session = null;
                Shutdown(code);
                return;
            }
            var window = new MainWindow(session, options.Smoke, options.UiSelfTest);
            MainWindow = window;
            if (!options.Mock && options.SettingsRoot is null && Environment.ProcessPath is { } executable &&
                string.Equals(System.IO.Path.GetFileName(executable), "SmartDesktop.App.exe", StringComparison.OrdinalIgnoreCase))
                window.AutoStartRegistration = WindowsAutoStart.CurrentUser(executable);
            if (options.AutoStart) window.StartInTray();
            else window.Show();
        }
        catch (Exception problem)
        {
            if (session is not null)
            {
                try { await session.DisposeAsync(); }
                catch (Exception cleanup) { Console.Error.WriteLine(cleanup.GetType().Name); }
            }
            ShowStartupError(problem.Message, e.Args.Any(arg => arg.StartsWith("--native-chain", StringComparison.OrdinalIgnoreCase)
                || arg is "--smoke" or "--ui-self-test" or "--startup-check"
                || arg.Equals("--autostart", StringComparison.OrdinalIgnoreCase)));
            Shutdown(2);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _nativeInstance?.Dispose();
        base.OnExit(e);
    }

    private static void ShowStartupError(string message, bool consoleOnly)
    {
        Console.Error.WriteLine(message);
        if (!consoleOnly)
            MessageBox.Show(message, "SmartDesktop 无法启动", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
