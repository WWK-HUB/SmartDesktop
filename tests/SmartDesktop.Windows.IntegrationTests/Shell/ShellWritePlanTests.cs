using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class ShellWritePlanTests
{
    private static LayoutPlan PlanFor(DesktopSnapshot snapshot, params (string ItemId, Cell Cell)[] moves)
    {
        var byId = moves.ToDictionary(move => move.ItemId, move => move.Cell, StringComparer.Ordinal);
        var targets = snapshot.Items
            .Select(item => new TargetCell(item.ItemId, byId.TryGetValue(item.ItemId, out var cell)
                ? cell
                : item.CurrentCell!))
            .ToArray();
        return ContractJson.Seal(new LayoutPlan(Guid.NewGuid(), snapshot.SnapshotId, snapshot.Fingerprint,
            LayoutMode.Native, targets, [], PlanStatus.Valid, [], [], string.Empty, []));
    }

    private static Dictionary<string, IntPtr> PidlsFor(DesktopSnapshot snapshot, params string[] missing)
    {
        var map = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
        var pointer = new IntPtr(0x1000);
        foreach (var item in snapshot.Items)
        {
            if (item.PersistentKey is null || missing.Contains(item.PersistentKey, StringComparer.Ordinal))
            {
                continue;
            }

            map[item.PersistentKey] = pointer;
            pointer += 0x10;
        }

        return map;
    }

    private static DesktopSnapshot Snapshot()
    {
        var result = DesktopSnapshotFactory.Build(Samples.Probe(), new CalibrationCache());
        Assert.True(result.Ok, result.Message);
        return result.Data!.Snapshot;
    }

    [Fact]
    public void Skips_items_that_already_sit_on_the_target_cell()
    {
        var snapshot = Snapshot();
        var plan = PlanFor(snapshot);

        var writePlan = ShellWritePlan.Create(plan, snapshot, PidlsFor(snapshot));

        Assert.Empty(writePlan.Moving);
        Assert.All(writePlan.Prefilled, item => Assert.Equal(ExecutionStatus.Ok, item.Status));
        Assert.False(writePlan.HasMissing);
    }

    [Fact]
    public void Reports_missing_icons_without_planning_a_write()
    {
        var snapshot = Snapshot();
        var target = ExecutionSamples.FreeCell(snapshot);
        var plan = PlanFor(snapshot, (snapshot.Items[0].ItemId, target));
        var pidls = PidlsFor(snapshot, snapshot.Items[0].PersistentKey!);

        var writePlan = ShellWritePlan.Create(plan, snapshot, pidls);

        Assert.Empty(writePlan.Moving);
        Assert.True(writePlan.HasMissing);
        Assert.Contains(writePlan.Prefilled, item => item.Status == ExecutionStatus.Failed);
    }

    [Fact]
    public void Plans_only_the_items_that_need_to_move()
    {
        var snapshot = Snapshot();
        var target = ExecutionSamples.FreeCell(snapshot);
        var plan = PlanFor(snapshot, (snapshot.Items[0].ItemId, target));

        var writePlan = ShellWritePlan.Create(plan, snapshot, PidlsFor(snapshot));

        Assert.Single(writePlan.Moving);
        Assert.Equal(target, writePlan.Moving[0].Target);
        Assert.Equal(snapshot.Items.Length - 1,
            writePlan.Prefilled.Count(item => item.Status == ExecutionStatus.Ok));
    }

    [Fact]
    public void Splits_into_batches_of_at_most_32()
    {
        var moves = Enumerable.Range(0, 33)
            .Select(index => new PlannedMove($"item-{index}", new Cell(index % 10, index / 10), new IntPtr(index + 1)))
            .ToArray();

        var batches = ShellWritePlan.Chunk(moves);

        Assert.Equal(2, batches.Count);
        Assert.Equal(32, batches[0].Length);
        Assert.Single(batches[1]);
    }

    [Fact]
    public void Returns_no_batch_for_an_empty_move_list()
    {
        Assert.Empty(ShellWritePlan.Chunk([]));
    }

    [Fact]
    public void Orders_results_by_the_plan_targets()
    {
        var snapshot = Snapshot();
        var plan = PlanFor(snapshot);
        var reversed = plan.TargetCells
            .Reverse()
            .Select(target => new ShellWriteItemResult(target.ItemId, target.Cell, target.Cell, ExecutionStatus.Ok,
                null))
            .ToArray();

        var ordered = ShellWritePlan.Order(plan, reversed);

        Assert.Equal(plan.TargetCells.Select(target => target.ItemId), ordered.Select(item => item.ItemId));
    }

    [Fact]
    public async Task Reports_success_when_every_icon_is_already_in_place()
    {
        var probe = new FakeDesktopProbe();
        var writer = new FakeShellWriter
        {
            Handler = (plan, source) => new ShellWriteOutcome(false, ExecutionStatus.Ok,
                plan.TargetCells.Select(target => new ShellWriteItemResult(target.ItemId, target.Cell, target.Cell,
                    ExecutionStatus.Ok, null)).ToArray(),
                null, "没有需要移动的图标。")
        };
        var store = new FakeSnapshotStore();
        await using var adapter = new WindowsShellAdapter(probe, writer, store, TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(50), () => DateTimeOffset.UtcNow, false);
        var snapshot = (await adapter.ScanDesktopAsync()).Data!;
        var plan = ExecutionSamples.PlanMoveFirst(snapshot, ExecutionSamples.FreeCell(snapshot));
        var record = ExecutionSamples.PreArrangeRecord(snapshot);
        store.Record = record;

        var result = await adapter.ExecutePlanAsync(plan, snapshot,
            new SnapshotRef(record.RecordId, snapshot.SnapshotId, record.SavedAtUtc, record.Checksum),
            ExecutionSamples.ApprovalFor(plan));

        Assert.True(result.Ok, result.Message);
        Assert.Equal(ExecutionStatus.Ok, result.Data!.Status);
    }
}
