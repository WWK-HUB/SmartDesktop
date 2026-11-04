using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.App.Tests;

public sealed class CoordinatorTests
{
    private sealed class Session
    {
        public MockStore Store { get; } = new();
        public MockPlanner Planner { get; } = new();
        public MockZones Zones { get; } = new();
        public MockShellAdapter Shell { get; }
        public AppCoordinator App { get; }
        public Session() { Shell = new(Store); App = new(Shell, Planner, Store, Zones); }
        public async Task Preview(LayoutMode mode = LayoutMode.Native)
        {
            Assert.True((await App.ScanAsync()).Ok);
            Assert.True((await App.PreviewAsync(DemoFixture.Template(mode))).Ok);
        }
    }

    [Fact]
    public async Task Normal_flow_saves_then_executes_and_can_restore_with_another_backup()
    {
        var s = new Session();
        await s.Preview();
        Assert.Equal(ExecutionStatus.Ok, (await s.App.ConfirmAsync(true)).Data!.Status);
        Assert.Equal(1, s.Store.SaveCalls);
        var record = (await s.Store.ListSnapshotsAsync()).Data!.Single();
        Assert.True((await s.App.PreviewRestoreAsync(record.RecordId)).Ok);
        Assert.Equal(ExecutionStatus.Ok, (await s.App.ConfirmAsync(true)).Data!.Status);
        Assert.Equal(2, s.Store.SaveCalls);
        var restored = (await s.Shell.ScanDesktopAsync()).Data!;
        Assert.All(restored.Items, i => Assert.Equal(DemoFixture.Snapshot().Items.Single(t => t.ItemId == i.ItemId).CurrentCell, i.CurrentCell));
    }

    [Fact]
    public async Task Cancel_preview_and_unconfirmed_execution_never_write()
    {
        var s = new Session();
        await s.Preview();
        Assert.False((await s.App.ConfirmAsync(false)).Ok);
        await s.App.CancelPreviewAsync();
        Assert.False((await s.App.ConfirmAsync(true)).Ok);
        Assert.Equal(0, s.Shell.WriteCalls);
        Assert.Equal(0, s.Store.SaveCalls);
    }

    [Fact]
    public async Task Save_failure_prevents_writes()
    {
        var s = new Session();
        await s.Preview();
        s.Store.FailSave = true;
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, (await s.App.ConfirmAsync(true)).Code);
        Assert.Equal(0, s.Shell.WriteCalls);
    }

    [Fact]
    public async Task Stale_preview_is_invalidated_before_backup_and_write()
    {
        var s = new Session();
        await s.Preview();
        s.Shell.SimulateExternalChange();
        Assert.Equal(ErrorCodes.PlanStale, (await s.App.ConfirmAsync(true)).Code);
        Assert.Null(s.App.Plan);
        Assert.Equal(0, s.Shell.WriteCalls);
        Assert.Equal(0, s.Store.SaveCalls);
    }

    [Fact]
    public async Task Blocked_plan_and_new_failed_preview_do_not_leave_old_confirmation_available()
    {
        var s = new Session();
        await s.Preview();
        s.Planner.BlockPlan = true;
        Assert.Equal(ErrorCodes.PlanBlocked, (await s.App.PreviewAsync(DemoFixture.Template())).Code);
        Assert.Null(s.App.Plan);
        Assert.False((await s.App.ConfirmAsync(true)).Ok);
        Assert.Equal(0, s.Shell.WriteCalls);
    }

    [Theory]
    [InlineData(ExecutionStatus.Partial)] [InlineData(ExecutionStatus.Failed)] [InlineData(ExecutionStatus.Unknown)]
    public async Task Non_success_status_is_preserved_and_zones_not_shown(ExecutionStatus status)
    {
        var s = new Session();
        await s.Preview(LayoutMode.Zones);
        s.Shell.NextExecutionStatus = status;
        Assert.Equal(status, (await s.App.ConfirmAsync(true)).Data!.Status);
        Assert.Equal(0, s.Zones.ShowCalls);
        if (status == ExecutionStatus.Unknown)
        {
            Assert.Equal(ErrorCodes.ExecutionUnknown, (await s.App.ScanAsync()).Code);
            Assert.True((await s.App.HideZonesAsync()).Ok);
        }
    }

    [Fact]
    public async Task Zones_failure_preserves_successful_icon_result_and_backup()
    {
        var s = new Session();
        await s.Preview(LayoutMode.Zones);
        s.Zones.FailShow = true;
        Assert.Equal(ExecutionStatus.Ok, (await s.App.ConfirmAsync(true)).Data!.Status);
        Assert.Equal(VisualState.F, s.App.VisualState);
        Assert.Equal(VisualState.N, s.Zones.State);
        Assert.Single((await s.Store.ListSnapshotsAsync()).Data!);
    }

    [Fact]
    public async Task Repeated_confirmation_does_not_execute_twice()
    {
        var s = new Session();
        await s.Preview();
        Assert.True((await s.App.ConfirmAsync(true)).Ok);
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await s.App.ConfirmAsync(true)).Code);
        Assert.Equal(1, s.Shell.WriteCalls);
    }

    [Fact]
    public async Task Concurrent_request_is_rejected_instead_of_overlapping()
    {
        var s = new Session();
        s.Shell.ScanDelayMs = 100;
        var first = s.App.ScanAsync();
        Assert.Equal(ErrorCodes.Busy, (await s.App.ScanAsync()).Code);
        Assert.True((await first).Ok);
    }

    [Fact]
    public async Task Cancellation_before_write_never_writes()
    {
        var s = new Session();
        await s.Preview();
        using var ct = new CancellationTokenSource();
        ct.Cancel();
        Assert.Equal(ErrorCodes.Cancelled, (await s.App.ConfirmAsync(true, ct.Token)).Code);
        Assert.Equal(0, s.Shell.WriteCalls);
    }

    [Fact]
    public async Task Restore_save_failure_does_not_write_again()
    {
        var s = new Session();
        await s.Preview();
        await s.App.ConfirmAsync(true);
        var record = (await s.Store.ListSnapshotsAsync()).Data!.Single();
        await s.App.PreviewRestoreAsync(record.RecordId);
        s.Store.FailSave = true;
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, (await s.App.ConfirmAsync(true)).Code);
        Assert.Equal(1, s.Shell.WriteCalls);
    }

    [Fact]
    public async Task Restore_never_guesses_identity_from_display_name()
    {
        var s = new Session();
        var original = DemoFixture.Snapshot();
        var reference = (await s.Store.SaveSnapshotAsync(original, SnapshotKind.Manual)).Data!;
        var changed = original with { Items = original.Items.Select((i, n) => n == 0 ? i with { PersistentKey = "different" } : i).ToArray() };
        s.Shell.SetCurrentForTest(changed);
        Assert.Equal(ErrorCodes.RestoreIdentityMismatch, (await s.App.PreviewRestoreAsync(reference.RecordId)).Code);
        Assert.Equal(0, s.Shell.WriteCalls);
    }

    [Fact]
    public async Task Repeated_visual_hide_does_not_call_shell_write()
    {
        var s = new Session();
        for (var i = 0; i < 100; i++) await s.App.HideZonesAsync();
        Assert.Equal(0, s.Shell.WriteCalls);
    }
}
