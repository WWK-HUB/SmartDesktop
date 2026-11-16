using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

/// <summary>B-06：跨应用/跨 Explorer 会话恢复与身份/环境边界。</summary>
public sealed class CrossSessionRestoreTests
{
    private static WindowsShellAdapter Create(FakeDesktopProbe probe) =>
        new(probe, new FakeShellWriter(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(2),
            TimeSpan.FromMilliseconds(50), () => DateTimeOffset.UtcNow, false);

    private static SnapshotRecord Record(DesktopSnapshot snapshot, SnapshotKind kind = SnapshotKind.Manual)
    {
        var record = new SnapshotRecord(Guid.NewGuid(), ContractVersion.Schema, snapshot, DateTimeOffset.UtcNow,
            kind, string.Empty);
        return record with { Checksum = ContractJson.Checksum(record) };
    }

    private static DesktopSnapshot Recompute(DesktopSnapshot snapshot)
    {
        var draft = snapshot with { Fingerprint = string.Empty };
        return draft with { Fingerprint = ContractJson.ComputeFingerprint(draft) };
    }

    /// <summary>模拟「上次应用运行」的快照：itemId 全是旧的、会话不同，但 persistentKey 与显示参数不变。</summary>
    private static DesktopSnapshot AsPreviousSession(DesktopSnapshot current, string sessionId = "previous-explorer-1")
    {
        var items = current.Items
            .Select((item, index) => item with { ItemId = $"previous-{index}" })
            .ToArray();
        var grid = current.Grid with { Display = current.Grid.Display with { ShellSessionId = sessionId } };
        return Recompute(current with { Items = items, Grid = grid, SnapshotId = Guid.NewGuid() });
    }

    [Fact]
    public async Task Restores_a_snapshot_from_a_previous_explorer_session()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var previous = AsPreviousSession(current);

        var preview = await adapter.PrepareRestoreAsync(Record(previous), current);

        Assert.True(preview.Ok, preview.Message);
        Assert.Equal(current.Items.Length, preview.Data!.Matches.Length);
        Assert.All(preview.Data.Matches, match =>
            Assert.Contains(current.Items, item => item.ItemId == match.CurrentItemId));
        // 计划必须用当前会话的 itemId，而不是历史 itemId。
        Assert.All(preview.Data.Plan.TargetCells, target =>
            Assert.DoesNotContain("previous-", target.ItemId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rejects_when_the_dpi_changed_since_the_snapshot()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var previous = AsPreviousSession(current);
        previous = previous with
        {
            Grid = previous.Grid with { Display = previous.Grid.Display with { DpiX = 120, DpiY = 120 } }
        };
        previous = Recompute(previous);

        var preview = await adapter.PrepareRestoreAsync(Record(previous), current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.RestoreConflict, preview.Code);
    }

    [Fact]
    public async Task Rejects_when_the_resolution_changed_since_the_snapshot()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var previous = AsPreviousSession(current);
        previous = previous with
        {
            Grid = previous.Grid with
            {
                Display = previous.Grid.Display with { WidthPixels = current.Grid.Display.WidthPixels - 100 }
            }
        };
        previous = Recompute(previous);

        var preview = await adapter.PrepareRestoreAsync(Record(previous), current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.RestoreConflict, preview.Code);
    }

    [Fact]
    public async Task Rejects_when_an_item_identity_changed_across_sessions()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var previous = AsPreviousSession(current);
        previous = previous with
        {
            Items = previous.Items
                .Select((item, index) => index == 0 ? item with { PersistentKey = @"C:\old\renamed.lnk" } : item)
                .ToArray()
        };
        previous = Recompute(previous);

        var preview = await adapter.PrepareRestoreAsync(Record(previous), current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.RestoreIdentityMismatch, preview.Code);
    }

    [Fact]
    public async Task Rejects_when_a_new_icon_occupies_the_historical_cell()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var current = (await adapter.ScanDesktopAsync()).Data!;

        // 历史快照：把第 0 项放到另一个图标当前所在的格点，制造目标冲突。
        var historical = current with { Items = current.Items.ToArray(), SnapshotId = Guid.NewGuid() };
        var occupied = current.Items[1].CurrentCell!;
        historical = historical with
        {
            Items = historical.Items
                .Select((item, index) => index == 0 ? item with { CurrentCell = occupied } : item)
                .ToArray()
        };
        historical = Recompute(historical);

        var preview = await adapter.PrepareRestoreAsync(Record(historical), current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.RestoreConflict, preview.Code);
    }

    [Fact]
    public async Task Rejects_restore_of_an_unsupported_environment()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var previous = AsPreviousSession(current);
        previous = previous with
        {
            Grid = previous.Grid with
            {
                Display = previous.Grid.Display with { MonitorCount = 2 }
            }
        };
        previous = Recompute(previous);

        var preview = await adapter.PrepareRestoreAsync(Record(previous), current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.RestoreConflict, preview.Code);
    }
}
