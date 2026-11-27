using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private bool _uninstallBusy;
    private long _uninstallRevision;

    private bool CanUninstall => _session is NativeSession { UsesDefaultSettings: true } &&
        PortableUninstall.IsPackaged(Environment.ProcessPath);

    private void RefreshUninstall()
    {
        UninstallButton.IsEnabled = CanUninstall && !_uninstallBusy;
        UninstallAvailability.Text = CanUninstall ? "" : "从完整试用包启动后可使用自动卸载。";
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUninstall || _uninstallBusy) return;
        _uninstallRevision = _desktopPanels.Revision;
        UninstallStatus.Text = "";
        UninstallConfirm.Visibility = Visibility.Visible;
        UninstallConfirm.BringIntoView();
        CancelUninstallButton.Focus();
    }

    private void CancelUninstall_Click(object sender, RoutedEventArgs e) => CloseUninstall();

    private void CloseUninstall()
    {
        if (!_uninstallBusy) UninstallConfirm.Visibility = Visibility.Collapsed;
    }

    private void ConfirmUninstall_Click(object sender, RoutedEventArgs e)
    {
        if (CanUninstall && !_uninstallBusy) Start(UninstallAsync);
    }

    private async Task UninstallAsync()
    {
        if (_session is not NativeSession native || Environment.ProcessPath is not { } executable) return;
        _uninstallBusy = true;
        ConfirmUninstallButton.IsEnabled = CancelUninstallButton.IsEnabled = false;
        RefreshUninstall();
        UninstallStatus.Text = "正在校验程序包与待恢复项目…";
        try
        {
            var package = await Task.Run(() => PortableUninstall.Inspect(executable));
            if (_closing) return;
            if (_desktopPanels.Revision != _uninstallRevision)
                throw new IOException("分区内容已变化，请重新确认卸载。");
            var receipt = Path.Combine(native.Store.RootPath, "last-uninstall.txt");
            var (restored, created) = _desktopPanels.RestoreForUninstall(package.ProgramFiles);
            AutoStartRegistration?.RemoveCurrent();
            using var application = Process.GetCurrentProcess();
            using var worker = package.Launch(receipt, application);
            Status($"已恢复 {restored} 项，新增 {created} 个快捷方式。正在退出并卸载。");
            _ = Dispatcher.BeginInvoke(ExitDesktopPanels);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or COMException or
            JsonException or System.Security.SecurityException)
        {
            UninstallStatus.Text = $"卸载未启动。{error.Message}";
            Status("请处理设置页列出的恢复或程序包问题。");
        }
        finally
        {
            _uninstallBusy = false;
            ConfirmUninstallButton.IsEnabled = CancelUninstallButton.IsEnabled = true;
            RefreshUninstall();
        }
    }
}
