using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Planning;

namespace SmartDesktop.App.Tests;

public sealed class AiWorkflowTests
{
    [Fact]
    public async Task AdoptedSuggestionsArrangeAndRestoreWithoutChangingLockedOrExcludedIcons()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        await using var zones = new MockTrackedZones();
        var coordinator = new AppCoordinator(shell, new RuleBasedPlanner(), store, zones);
        var source = (await coordinator.ScanAsync()).Data!;
        var group = new AiGroup("ai-classes", "课程资料", AiAnchor.Right);
        var moved = source.Items[0];
        var excluded = source.Items[1];
        var locked = source.Items[^1];
        var assignments = new[]
        {
            new CategoryAssignment(moved.ItemId, group.Key, AssignmentSource.Ai, "已采纳", true),
            new CategoryAssignment(excluded.ItemId, "unclassified", AssignmentSource.Unclassified, "保留原位", false),
            new CategoryAssignment(locked.ItemId, "unclassified", AssignmentSource.Unclassified, "保留原位", false)
        };
        var original = DemoFixture.Template(LayoutMode.Zones) with { Regions = [] };
        var compiled = AiLayoutCompiler.Compile(source, original, assignments, [group], default);
        Assert.True(compiled.Ok, compiled.Message);
        var preview = await coordinator.PreviewAcceptedAiAsync(source.SnapshotId, source.Fingerprint,
            compiled.Data!, assignments, [group]);
        Assert.True(preview.Ok, preview.Message);
        Assert.Equal(group.Label, Assert.Single(preview.Data!.Zones).Title);
        Assert.Equal(0, shell.WriteCalls);
        Assert.Equal(excluded.CurrentCell, preview.Data.TargetCells.Single(c => c.ItemId == excluded.ItemId).Cell);
        Assert.Equal(locked.CurrentCell, preview.Data.TargetCells.Single(c => c.ItemId == locked.ItemId).Cell);
        Assert.True(preview.Data.TargetCells.Single(c => c.ItemId == moved.ItemId).Cell.Col >= source.Grid.Columns / 2);

        Assert.Equal(ExecutionStatus.Ok, (await coordinator.ConfirmAsync(true)).Data?.Status);
        Assert.Equal(1, shell.WriteCalls);
        Assert.NotNull(coordinator.LastBackupId);
        var restore = await coordinator.PreviewRestoreAsync(coordinator.LastBackupId.Value);
        Assert.True(restore.Ok, restore.Message);
        Assert.Equal(ExecutionStatus.Ok, (await coordinator.ConfirmAsync(true)).Data?.Status);
        Assert.Equal(2, shell.WriteCalls);
        var actual = (await shell.ScanDesktopAsync()).Data!;
        Assert.All(actual.Items, item => Assert.Equal(source.Items.Single(i => i.ItemId == item.ItemId).CurrentCell, item.CurrentCell));
    }

    [Fact]
    public async Task ChangedSnapshotCannotReuseAcceptedAiAssignments()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        await using var zones = new MockTrackedZones();
        var coordinator = new AppCoordinator(shell, new RuleBasedPlanner(), store, zones);
        var source = (await coordinator.ScanAsync()).Data!;
        shell.SimulateExternalChange();
        Assert.True((await coordinator.ScanAsync()).Ok);

        var result = await coordinator.PreviewAcceptedAiAsync(source.SnapshotId, source.Fingerprint,
            DemoFixture.Template(), DemoFixture.Assignments(), []);
        Assert.Equal(ErrorCodes.PlanStale, result.Code);
        Assert.Null(coordinator.Plan);
        Assert.Equal(0, shell.WriteCalls);
    }

    [Fact]
    public void ContradictoryAnchorReportsLockedItemInsteadOfMovingIt()
    {
        var source = DemoFixture.Snapshot();
        var group = new AiGroup("ai-classes", "课程资料", AiAnchor.Left);
        var locked = source.Items[^1];
        var result = AiLayoutCompiler.Compile(source, DemoFixture.Template() with { Regions = [] },
            [new CategoryAssignment(locked.ItemId, group.Key, AssignmentSource.Ai, "已采纳", true)], [group], default);
        Assert.Equal(ErrorCodes.PlanBlocked, result.Code);
        Assert.Null(result.Data);
    }
}
