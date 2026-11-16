using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class ShellAdapterTests
{
    [Fact]
    public async Task Reuses_the_snapshot_version_when_the_desktop_did_not_change()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);

        var first = await adapter.ScanDesktopAsync();
        var second = await adapter.ScanDesktopAsync();

        Assert.True(first.Ok);
        Assert.True(second.Ok);
        Assert.Equal(first.Data!.SnapshotId, second.Data!.SnapshotId);
        Assert.Equal(first.Data.Fingerprint, second.Data.Fingerprint);
        Assert.False(adapter.IsStateInvalid);
    }

    [Fact]
    public async Task Issues_a_new_snapshot_version_when_an_icon_moves()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var first = await adapter.ScanDesktopAsync();

        probe.Result = Samples.Probe(null, Samples.Item(@"C:\Users\tester\Desktop\alpha.lnk", 96, 0));
        var second = await adapter.ScanDesktopAsync();

        Assert.True(second.Ok);
        Assert.NotEqual(first.Data!.SnapshotId, second.Data!.SnapshotId);
        Assert.NotEqual(first.Data.Fingerprint, second.Data.Fingerprint);
    }

    [Fact]
    public async Task Detects_changes_without_committing_a_new_version()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        await adapter.ScanDesktopAsync();

        var unchanged = await adapter.CheckForChangesAsync();
        Assert.True(unchanged.Ok);
        Assert.False(unchanged.Data!.Changed);

        probe.Result = Samples.Probe(null,
            Samples.Item(@"C:\Users\tester\Desktop\alpha.lnk", 0, 212),
            Samples.Item(@"C:\Users\tester\Desktop\beta.lnk", 96, 106),
            Samples.Item(@"C:\Users\tester\Desktop\myweb", 192, 212, ItemKind.Folder),
            Samples.Item("::{645FF040-5081-101B-9F08-00AA002F954E}", 288, 0, ItemKind.Special, movable: false));
        var changed = await adapter.CheckForChangesAsync();

        Assert.True(changed.Ok);
        Assert.True(changed.Data!.Changed);
        Assert.Contains("ITEMS_OR_POSITIONS_CHANGED", changed.Data.Reasons);
    }

    [Fact]
    public async Task Reports_an_explorer_session_change_as_an_invalidation()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        await adapter.ScanDesktopAsync();

        probe.Result = Samples.Probe(Samples.Environment(session: "explorer-99-999"));
        var changed = await adapter.CheckForChangesAsync();

        Assert.True(changed.Ok);
        Assert.True(changed.Data!.Changed);
        Assert.Contains("EXPLORER_SESSION_CHANGED", changed.Data.Reasons);
    }

    [Fact]
    public async Task Reports_a_dpi_change_as_an_invalidation()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        await adapter.ScanDesktopAsync();

        probe.Result = Samples.Probe(Samples.Environment(dpi: 120));
        var changed = await adapter.CheckForChangesAsync();

        Assert.True(changed.Ok);
        Assert.Contains("DPI_CHANGED", changed.Data!.Reasons);
    }

    [Fact]
    public async Task Rejects_a_plan_that_does_not_cover_the_scanned_items()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var snapshot = (await adapter.ScanDesktopAsync()).Data!;
        var plan = ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint,
            LayoutMode.Native, [], [], PlanStatus.Valid, [], [], string.Empty, []));
        var reference = new SnapshotRef(Guid.NewGuid(), snapshot.SnapshotId, DateTimeOffset.UtcNow, "checksum");
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, snapshot.SnapshotId,
            string.Empty, DateTimeOffset.UtcNow, false);

        var result = await adapter.ExecutePlanAsync(plan, snapshot, reference, approval);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.PlanBlocked, result.Code);
        Assert.Null(result.Data);
        Assert.Equal(1, probe.Calls);
    }

    [Fact]
    public async Task Rejects_restore_with_an_invalid_snapshot_record()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var snapshot = (await adapter.ScanDesktopAsync()).Data!;
        var record = new SnapshotRecord(Guid.NewGuid(), ContractVersion.Schema, snapshot, DateTimeOffset.UtcNow,
            SnapshotKind.Manual, "checksum");
        var reference = new SnapshotRef(record.RecordId, snapshot.SnapshotId, record.SavedAtUtc, record.Checksum);
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Restore, Guid.NewGuid(), snapshot.SnapshotId,
            string.Empty, DateTimeOffset.UtcNow, false);

        var preview = await adapter.PrepareRestoreAsync(record, snapshot);
        var restore = await adapter.RestoreSnapshotAsync(
            new RestorePreview(record.RecordId, MakePlan(snapshot), []), snapshot, reference, approval);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, preview.Code);
        Assert.False(restore.Ok);
        Assert.Equal(ErrorCodes.RestoreConflict, restore.Code);
    }

    [Fact]
    public async Task Maps_probe_failures_to_scan_unavailable()
    {
        var probe = new FakeDesktopProbe { Failure = new ProbeUnavailableException(ProbeStage.Tab, unchecked((int)0x80004005), "FindWindowSW 未返回桌面视图。") };
        await using var adapter = Create(probe);

        var result = await adapter.ScanDesktopAsync();

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ScanUnavailable, result.Code);
        Assert.Contains("Tab", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Maps_probe_timeouts_to_scan_unavailable()
    {
        var probe = new FakeDesktopProbe { Delay = TimeSpan.FromMilliseconds(400) };
        await using var adapter = Create(probe, TimeSpan.FromMilliseconds(50));

        var result = await adapter.ScanDesktopAsync();

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ScanUnavailable, result.Code);
    }

    [Fact]
    public async Task Maps_com_activation_denied_to_scan_unavailable()
    {
        var probe = new FakeDesktopProbe { Failure = new UnauthorizedAccessException("Retrieving the COM class factory ... 0x80070005") };
        await using var adapter = Create(probe);

        var result = await adapter.ScanDesktopAsync();

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ScanUnavailable, result.Code);
        Assert.Contains("UnauthorizedAccessException", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Does_not_scan_on_idle_and_releases_the_watcher()
    {
        var probe = new FakeDesktopProbe();
        var adapter = Create(probe, enableEnvironmentWatch: true);
        try
        {
            var scan = await adapter.ScanDesktopAsync();
            Assert.True(scan.Ok, scan.Message);
            var callsAfterScan = probe.Calls;

            await Task.Delay(600); // 大于 10 个去抖周期

            Assert.Equal(callsAfterScan, probe.Calls);
            Assert.False(adapter.IsStateInvalid);
        }
        finally
        {
            await adapter.DisposeAsync();
        }

        await Assert.ThrowsAsync<ObjectDisposedException>(() => adapter.ScanDesktopAsync());
    }

    [Fact]
    public async Task Throws_after_disposal()
    {
        var probe = new FakeDesktopProbe();
        var adapter = Create(probe);
        await adapter.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => adapter.ScanDesktopAsync());
    }

    private static WindowsShellAdapter Create(FakeDesktopProbe probe, TimeSpan? scanTimeout = null,
        bool enableEnvironmentWatch = false) =>
        new(probe, scanTimeout ?? TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(50),
            () => DateTimeOffset.UtcNow, enableEnvironmentWatch);

    private static LayoutPlan MakePlan(DesktopSnapshot snapshot) =>
        new(Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint, LayoutMode.Native, [], [],
            PlanStatus.Valid, [], [], string.Empty, []);
}
