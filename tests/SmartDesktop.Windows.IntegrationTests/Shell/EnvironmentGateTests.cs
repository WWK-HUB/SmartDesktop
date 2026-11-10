using System.Text.Json;
using SmartDesktop.Shell.Windows;
using SmartDesktop.Shell.Windows.Interop;
using Xunit.Abstractions;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

/// <summary>
/// B-02 的真实环境关卡：状态版本复用、环境广播失效、释放后不再扫描、DPI 变化重新标定。
/// 默认 Skip，设置 SMARTDESKTOP_WINDOWS_GATE=1 后运行；只在真实桌面跑，CI 不执行。
/// 与 G1 关卡放在同一测试集合里串行执行，避免广播消息互相干扰。
/// </summary>
[Collection("ManualWindowsGate")]
public sealed class EnvironmentGateTests(ITestOutputHelper output)
{
    [ManualWindowsGateFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task B02_01_unchanged_desktop_keeps_the_same_version()
    {
        await using var adapter = new WindowsShellAdapter();

        var first = await adapter.ScanDesktopAsync();
        Assert.True(first.Ok, $"{first.Code}: {first.Message}");
        var second = await adapter.ScanDesktopAsync();
        Assert.True(second.Ok, $"{second.Code}: {second.Message}");
        Assert.Equal(first.Data!.SnapshotId, second.Data!.SnapshotId);
        Assert.Equal(first.Data.Fingerprint, second.Data.Fingerprint);

        var change = await adapter.CheckForChangesAsync();
        Assert.True(change.Ok, change.Message);
        Assert.False(change.Data!.Changed);
        Assert.False(adapter.IsStateInvalid);

        output.WriteLine($"snapshotId={first.Data.SnapshotId} fingerprint={first.Data.Fingerprint}");
        output.WriteLine($"reasons={string.Join(',', change.Data.Reasons)} recalibrated={adapter.LastScanRecalibrated}");
    }

    [ManualWindowsGateFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task B02_02_environment_broadcast_invalidates_and_revalidation_clears_it()
    {
        await using var adapter = new WindowsShellAdapter();
        var invalidated = 0;
        adapter.StateInvalidated += (_, args) =>
        {
            Interlocked.Increment(ref invalidated);
            output.WriteLine($"收到失效事件：{args.Reason}");
        };

        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, $"{scan.Code}: {scan.Message}");
        Assert.False(adapter.IsStateInvalid);

        // 广播 WM_SETTINGCHANGE（和安装程序改系统设置时的行为一致），不修改任何设置。
        NativeMethods.SendMessageTimeout(NativeMethods.HwndBroadcast, MessageWindow.WmSettingChange,
            IntPtr.Zero, "Environment", NativeMethods.SmtoAbortIfHung, 2000, out _);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (!adapter.IsStateInvalid && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        output.WriteLine($"广播后 IsStateInvalid={adapter.IsStateInvalid} 事件次数={Volatile.Read(ref invalidated)}");
        Assert.True(adapter.IsStateInvalid, "广播 WM_SETTINGCHANGE 后应标记状态失效");
        Assert.True(Volatile.Read(ref invalidated) >= 1, "应至少触发一次 StateInvalidated 事件");

        var revalidated = await adapter.CheckForChangesAsync();
        Assert.True(revalidated.Ok, revalidated.Message);
        Assert.False(revalidated.Data!.Changed);
        Assert.False(adapter.IsStateInvalid);
        Assert.Equal(scan.Data!.Fingerprint, revalidated.Data.CurrentFingerprint);
        output.WriteLine($"重核验后 IsStateInvalid={adapter.IsStateInvalid} changed={revalidated.Data.Changed}");
    }

    [ManualWindowsGateFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task B02_03_disposed_adapter_releases_the_watcher()
    {
        var adapter = new WindowsShellAdapter();
        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, $"{scan.Code}: {scan.Message}");

        await adapter.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => adapter.ScanDesktopAsync());
        output.WriteLine("释放后扫描被拒绝，监听窗口与 STA 线程已回收");
    }

    [ManualWindowsGateFact]
    [Trait("Category", "ManualWindowsGate")]
    public async Task B02_04_dpi_or_display_change_recalibrates_the_grid()
    {
        var statePath = Path.Combine(Path.GetTempPath(), "smartdesktop-b02-state.json");
        PreviousState? previous = null;
        if (File.Exists(statePath))
        {
            try
            {
                previous = JsonSerializer.Deserialize<PreviousState>(File.ReadAllText(statePath));
            }
            catch (JsonException)
            {
                previous = null;
            }
        }

        await using var adapter = new WindowsShellAdapter();
        var scan = await adapter.ScanDesktopAsync();
        Assert.True(scan.Ok, $"{scan.Code}: {scan.Message}");
        var snapshot = scan.Data!;
        var current = new PreviousState(
            snapshot.Grid.Display.DpiX,
            snapshot.Grid.Display.WidthPixels,
            snapshot.Grid.SpacingX,
            snapshot.Grid.SpacingY,
            snapshot.Grid.Display.ShellSessionId,
            snapshot.Fingerprint);

        output.WriteLine($"当前 dpi={current.Dpi} display={current.Width} spacing={current.SpacingX}x{current.SpacingY} " +
                         $"session={current.SessionId} recalibrated={adapter.LastScanRecalibrated}");
        output.WriteLine($"fingerprint={current.Fingerprint}");

        if (previous is not null)
        {
            output.WriteLine($"上次 dpi={previous.Dpi} display={previous.Width} spacing={previous.SpacingX}x{previous.SpacingY} " +
                             $"session={previous.SessionId}");
            var environmentChanged = previous.Dpi != current.Dpi || previous.Width != current.Width ||
                                     previous.SpacingX != current.SpacingX || previous.SpacingY != current.SpacingY;
            var sessionChanged = !string.IsNullOrEmpty(previous.SessionId) &&
                                 previous.SessionId != current.SessionId;
            if (environmentChanged)
            {
                // 版本必须换新；网格必须重新标定成功（新环境下的 origin/格距由本次扫描重新推导）。
                Assert.NotEqual(previous.Fingerprint, current.Fingerprint);
                Assert.True(snapshot.Grid.Calibrated, "显示环境变化后必须重新标定成功");
                output.WriteLine($"环境变化：已换版本并重新标定（grid={snapshot.Grid.Columns}x{snapshot.Grid.Rows} " +
                                 $"spacing={snapshot.Grid.SpacingX}x{snapshot.Grid.SpacingY}）");
            }

            if (sessionChanged)
            {
                // Explorer 重启：身份与视图都会变，必须换版本，不能沿用旧快照。
                Assert.NotEqual(previous.Fingerprint, current.Fingerprint);
            }

            if (!environmentChanged && !sessionChanged)
            {
                Assert.Fail("显示环境与会话均未变：未执行变化场景，不能记为B02-04通过。请在隔离环境人工完成指定变化后重跑。");
            }
        }
        else
        {
            File.WriteAllText(statePath, JsonSerializer.Serialize(current));
            Assert.Fail("仅已写入初始基线，尚未验证变化：请在隔离环境人工改变显示缩放或重启Explorer后重跑。首次采集不能记为通过。");
        }

        File.WriteAllText(statePath, JsonSerializer.Serialize(current));
    }

    public sealed record PreviousState(int Dpi, int Width, int SpacingX, int SpacingY, string SessionId, string Fingerprint);
}
