using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class RestoreTests
{
    private static WindowsShellAdapter Create(FakeDesktopProbe probe, FakeShellWriter writer,
        FakeSnapshotStore? store = null) =>
        new(probe, writer, store, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(50),
            () => DateTimeOffset.UtcNow, false);

    private static SnapshotRecord Record(DesktopSnapshot snapshot, SnapshotKind kind)
    {
        var record = new SnapshotRecord(Guid.NewGuid(), ContractVersion.Schema, snapshot, DateTimeOffset.UtcNow, kind,
            string.Empty);
        return record with { Checksum = ContractJson.Checksum(record) };
    }

    private static DesktopSnapshot WithFirstItemAt(DesktopSnapshot snapshot, Cell target)
    {
        var items = snapshot.Items
            .Select((item, index) => index == 0
                ? item with
                {
                    CurrentCell = target,
                    ViewPoint = new Point(target.Col * snapshot.Grid.SpacingX, target.Row * snapshot.Grid.SpacingY)
                }
                : item)
            .ToArray();
        var draft = snapshot with { Items = items, Fingerprint = string.Empty };
        return draft with { Fingerprint = ContractJson.ComputeFingerprint(draft) };
    }

    [Fact]
    public async Task Prepares_a_restore_preview_by_persistent_identity()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe, new FakeShellWriter());
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var targetCell = ExecutionSamples.FreeCell(current);
        var historical = WithFirstItemAt(current, targetCell);

        var preview = await adapter.PrepareRestoreAsync(Record(historical, SnapshotKind.Manual), current);

        Assert.True(preview.Ok, preview.Message);
        Assert.Equal(historical.Items.Length, preview.Data!.Matches.Length);
        Assert.Contains(preview.Data.Matches, match => match.CurrentItemId == current.Items[0].ItemId);
        Assert.Contains(preview.Data.Plan.TargetCells,
            target => target.ItemId == current.Items[0].ItemId && target.Cell == targetCell);
        Assert.Equal(PlanStatus.Valid, preview.Data.Plan.Status);
    }

    [Fact]
    public async Task Rejects_a_corrupt_snapshot_record()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe, new FakeShellWriter());
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var record = Record(WithFirstItemAt(current, ExecutionSamples.FreeCell(current)), SnapshotKind.Manual);

        var preview = await adapter.PrepareRestoreAsync(record with { Checksum = "tampered" }, current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, preview.Code);
    }

    [Fact]
    public async Task Rejects_a_snapshot_from_a_different_display_environment()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe, new FakeShellWriter());
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var otherEnvironment = current with
        {
            Grid = current.Grid with { SpacingX = current.Grid.SpacingX + 7 }
        };
        var historical = WithFirstItemAt(otherEnvironment, ExecutionSamples.FreeCell(current));

        var preview = await adapter.PrepareRestoreAsync(Record(historical, SnapshotKind.Manual), current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.RestoreConflict, preview.Code);
    }

    [Fact]
    public async Task Rejects_when_an_item_is_missing_on_the_current_desktop()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe, new FakeShellWriter());
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var historical = WithFirstItemAt(current, ExecutionSamples.FreeCell(current));
        historical = historical with
        {
            Items = historical.Items.Append(new DesktopItem("extra-key", "extra", ItemKind.File, new Cell(0, 0), null,
                @"C:\d\extra.txt", null, true)).ToArray()
        };
        historical = historical with { Fingerprint = ContractJson.ComputeFingerprint(historical) };

        var preview = await adapter.PrepareRestoreAsync(Record(historical, SnapshotKind.Manual), current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.RestoreIdentityMismatch, preview.Code);
    }

    [Fact]
    public async Task Rejects_when_the_same_display_name_has_a_different_identity()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe, new FakeShellWriter());
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var historical = WithFirstItemAt(current, ExecutionSamples.FreeCell(current));
        historical = historical with
        {
            Items = historical.Items
                .Select((item, index) => index == 0 ? item with { PersistentKey = @"C:\other\a.lnk" } : item)
                .ToArray()
        };
        historical = historical with { Fingerprint = ContractJson.ComputeFingerprint(historical) };

        var preview = await adapter.PrepareRestoreAsync(Record(historical, SnapshotKind.Manual), current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.RestoreIdentityMismatch, preview.Code);
    }

    [Fact]
    public async Task Keeps_new_icons_at_their_current_cell()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe, new FakeShellWriter());
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var historical = WithFirstItemAt(current, ExecutionSamples.FreeCell(current));
        // 历史快照里没有这个新图标，恢复时它应留在当前位置。
        historical = historical with
        {
            Items = historical.Items.Skip(1).ToArray()
        };
        historical = historical with { Fingerprint = ContractJson.ComputeFingerprint(historical) };

        var preview = await adapter.PrepareRestoreAsync(Record(historical, SnapshotKind.Manual), current);

        Assert.True(preview.Ok, preview.Message);
        var untouched = current.Items[0];
        Assert.Contains(preview.Data!.Plan.TargetCells,
            target => target.ItemId == untouched.ItemId && target.Cell == untouched.CurrentCell);
    }

    [Fact]
    public async Task Restores_and_reports_readback_with_a_pre_restore_backup()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        await using var adapter = Create(probe, writer, store);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var targetCell = ExecutionSamples.FreeCell(current);
        var historical = WithFirstItemAt(current, targetCell);
        store.HistoricalRecord = Record(historical, SnapshotKind.Manual);
        var preview = await adapter.PrepareRestoreAsync(store.HistoricalRecord, current);
        Assert.True(preview.Ok, preview.Message);

        var backup = await store.SaveSnapshotAsync(current, SnapshotKind.PreRestore);
        Assert.True(backup.Ok, backup.Message);
        writer.Handler = (layout, source) =>
        {
            MoveFirstItemInProbe(probe, targetCell, source.Grid);
            return ExecutionSamples.OkOutcome(layout);
        };
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Restore, preview.Data!.Plan.PlanId,
            current.SnapshotId, preview.Data.Plan.Digest, DateTimeOffset.UtcNow, false);

        var result = await adapter.RestoreSnapshotAsync(preview.Data, current, backup.Data!, approval);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(ExecutionStatus.Ok, result.Data!.Status);
        Assert.Equal(1, writer.Calls);
        Assert.Equal(targetCell, result.Data.ItemResults.Single(item => item.ItemId == current.Items[0].ItemId).ActualCell);
    }

    [Fact]
    public async Task Requires_a_pre_restore_backup_before_writing()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        await using var adapter = Create(probe, writer, store);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var preview = await adapter.PrepareRestoreAsync(
            Record(WithFirstItemAt(current, ExecutionSamples.FreeCell(current)), SnapshotKind.Manual), current);
        var arrangeBackup = await store.SaveSnapshotAsync(current, SnapshotKind.PreArrange);
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Restore, preview.Data!.Plan.PlanId,
            current.SnapshotId, preview.Data.Plan.Digest, DateTimeOffset.UtcNow, false);

        var result = await adapter.RestoreSnapshotAsync(preview.Data, current, arrangeBackup.Data!, approval);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, result.Code);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Rejects_an_arrange_approval_for_restore()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        await using var adapter = Create(probe, writer, store);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var preview = await adapter.PrepareRestoreAsync(
            Record(WithFirstItemAt(current, ExecutionSamples.FreeCell(current)), SnapshotKind.Manual), current);
        var backup = await store.SaveSnapshotAsync(current, SnapshotKind.PreRestore);
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, preview.Data!.Plan.PlanId,
            current.SnapshotId, preview.Data.Plan.Digest, DateTimeOffset.UtcNow, false);

        var result = await adapter.RestoreSnapshotAsync(preview.Data, current, backup.Data!, approval);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ApprovalInvalid, result.Code);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Restore_rejects_unavailable_or_changed_history_before_dispatch()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter();
        var store = new FakeSnapshotStore();
        await using var adapter = Create(probe, writer, store);
        var current = (await adapter.ScanDesktopAsync()).Data!;
        var record = Record(WithFirstItemAt(current, ExecutionSamples.FreeCell(current)), SnapshotKind.Manual);
        var preview = (await adapter.PrepareRestoreAsync(record, current)).Data!;
        var backup = (await store.SaveSnapshotAsync(current, SnapshotKind.PreRestore)).Data!;
        var approval = ExecutionSamples.ApprovalFor(preview.Plan) with { Action = ApprovalAction.Restore };

        Assert.Equal(ErrorCodes.RestoreConflict, (await adapter.RestoreSnapshotAsync(preview, current, backup, approval)).Code);
        var changed = record with { Snapshot = current, Checksum = "" };
        store.HistoricalRecord = changed with { Checksum = ContractJson.Checksum(changed) };
        Assert.Equal(ErrorCodes.RestoreConflict, (await adapter.RestoreSnapshotAsync(preview, current, backup, approval)).Code);
        Assert.Equal(0, writer.Calls);
    }

    private static void MoveFirstItemInProbe(FakeDesktopProbe probe, Cell target, DesktopGrid grid)
    {
        var items = probe.Result.Items.ToArray();
        var originX = grid.Origin?.X ?? 0;
        var originY = grid.Origin?.Y ?? 0;
        items[0] = items[0] with
        {
            PixelX = originX + target.Col * grid.SpacingX,
            PixelY = originY + target.Row * grid.SpacingY
        };
        probe.Result = new ProbeResult(probe.Result.Environment, items, probe.Result.Notes);
    }
}
