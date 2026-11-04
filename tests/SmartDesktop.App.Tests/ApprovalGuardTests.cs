using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.App.Tests;

public sealed class ApprovalGuardTests
{
    [Fact]
    public async Task Forged_digest_and_wrong_backup_are_rejected_without_writes()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        var source = (await shell.ScanDesktopAsync()).Data!;
        var plan = DemoFixture.Plan(source);
        var reference = (await store.SaveSnapshotAsync(source, SnapshotKind.PreArrange)).Data!;
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, source.SnapshotId,
            "forged", DateTimeOffset.UtcNow, false);
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await shell.ExecutePlanAsync(plan, source, reference, approval)).Code);
        approval = approval with { Digest = plan.Digest };
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, (await shell.ExecutePlanAsync(plan, source, reference with { Checksum = "forged" }, approval)).Code);
        Assert.Equal(0, shell.WriteCalls);
    }

    [Fact]
    public async Task Approval_is_consumed_even_for_a_noop_plan()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        var source = (await shell.ScanDesktopAsync()).Data!;
        var plan = ContractJson.Seal(DemoFixture.Plan(source) with
        {
            TargetCells = source.Items.Select(i => new TargetCell(i.ItemId, i.CurrentCell!)).ToArray()
        });
        var reference = (await store.SaveSnapshotAsync(source, SnapshotKind.PreArrange)).Data!;
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, source.SnapshotId,
            plan.Digest, DateTimeOffset.UtcNow, false);
        Assert.True((await shell.ExecutePlanAsync(plan, source, reference, approval)).Ok);
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await shell.ExecutePlanAsync(plan, source, reference, approval)).Code);
        Assert.Equal(0, shell.WriteCalls);
    }

    [Fact]
    public async Task Change_after_backup_is_rejected_by_the_second_shell_validation()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        var source = (await shell.ScanDesktopAsync()).Data!;
        var plan = DemoFixture.Plan(source);
        var reference = (await store.SaveSnapshotAsync(source, SnapshotKind.PreArrange)).Data!;
        var approval = new Approval(Guid.NewGuid(), ApprovalAction.Arrange, plan.PlanId, source.SnapshotId,
            plan.Digest, DateTimeOffset.UtcNow, false);
        shell.SimulateExternalChange();
        Assert.Equal(ErrorCodes.PlanStale, (await shell.ExecutePlanAsync(plan, source, reference, approval)).Code);
        Assert.Equal(0, shell.WriteCalls);
    }
}
