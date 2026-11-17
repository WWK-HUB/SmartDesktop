using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.App.Tests;

public sealed class WorkspaceTests
{
    private sealed class Session
    {
        public MockStore Store { get; } = new();
        public MockPlanner Planner { get; } = new();
        public MockZones Zones { get; } = new();
        public MockShellAdapter Shell { get; }
        public AppCoordinator Coordinator { get; }
        public DesktopWorkspace View { get; }
        public Session()
        {
            Shell = new(Store);
            Coordinator = new(Shell, Planner, Store, Zones);
            View = new(Coordinator, Store, Store, [DemoFixture.Template(), DemoFixture.Template(LayoutMode.Zones)], zones: ZonesAvailability.MockOverlay());
        }
        public async Task Preview(LayoutMode mode = LayoutMode.Native)
        {
            await View.ScanAsync();
            await View.ShowClassificationAsync();
            await View.ShowTemplatesAsync();
            await View.SelectTemplateAsync(View.Templates.Single(t => t.Mode == mode));
            await View.PreviewAsync();
            Assert.Equal(WorkspacePage.Preview, View.Page);
        }
    }

    [Fact]
    public async Task Scan_classify_template_preview_cancel_exposes_truthful_rows_and_zero_writes()
    {
        var s = new Session();
        Assert.False(s.View.CanClassify);
        await s.Preview();
        Assert.Equal(8, s.View.Items.Length);
        Assert.Equal(7, s.View.Items.Count(i => i.Change == "拟移动"));
        Assert.Contains("拟移动 7 项", s.View.PlanSummary);
        Assert.All(s.View.Items, i => { Assert.NotEqual("待分类", i.Category); Assert.Contains("夹具", i.Reason); });
        Assert.Equal("锁定", s.View.Items.Single(i => i.Name == "myweb").Constraint);
        Assert.True(s.View.CanConfirm);
        await s.View.CancelAsync();
        Assert.False(s.View.CanConfirm);
        Assert.Null(s.Coordinator.Plan);
        Assert.Equal(0, s.Shell.WriteCalls);
        Assert.Equal(0, s.Store.SaveCalls);
    }

    [Fact]
    public async Task Dialog_refusal_clears_the_preview_instead_of_leaving_a_reusable_confirmation()
    {
        var s = new Session();
        await s.Preview();
        await s.View.ConfirmAsync(false);
        Assert.Null(s.Coordinator.Plan);
        Assert.False(s.View.CanConfirm);
        Assert.Equal(0, s.Shell.WriteCalls);
        Assert.Equal(0, s.Store.SaveCalls);
    }

    [Fact]
    public async Task Blocked_plan_shows_reason_and_never_leaves_a_hidden_executable_plan()
    {
        var s = new Session();
        await s.Preview();
        s.Planner.BlockPlan = true;
        await s.View.PreviewAsync();
        Assert.Equal(WorkspacePage.Error, s.View.Page);
        Assert.Equal(ErrorCodes.PlanBlocked, s.View.ErrorCode);
        Assert.Contains("容量不足", s.View.Warnings);
        Assert.False(s.View.CanConfirm);
        await s.View.ConfirmAsync(true);
        Assert.Equal(0, s.Shell.WriteCalls);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task Save_failure_and_stale_source_show_recovery_and_write_zero(bool saveFailure)
    {
        var s = new Session();
        await s.Preview();
        if (saveFailure) s.Store.FailSave = true;
        else s.Shell.SimulateExternalChange();
        await s.View.ConfirmAsync(true);
        Assert.Equal(WorkspacePage.Error, s.View.Page);
        Assert.Equal(saveFailure ? ErrorCodes.SnapshotSaveFailed : ErrorCodes.PlanStale, s.View.ErrorCode);
        Assert.NotEmpty(s.View.Recovery);
        Assert.NotEmpty(s.View.TraceId);
        Assert.False(s.View.CanConfirm);
        Assert.Equal(0, s.Shell.WriteCalls);
    }

    [Theory]
    [InlineData(ExecutionStatus.Ok, "ok")]
    [InlineData(ExecutionStatus.Partial, "partial")]
    [InlineData(ExecutionStatus.Failed, "failed")]
    [InlineData(ExecutionStatus.Blocked, "blocked")]
    [InlineData(ExecutionStatus.Unknown, "unknown")]
    public async Task Results_preserve_all_five_aggregate_statuses_and_individual_reports(ExecutionStatus status, string label)
    {
        var s = new Session();
        await s.Preview();
        s.Shell.NextExecutionStatus = status;
        await s.View.ConfirmAsync(true);
        Assert.Equal(WorkspacePage.Result, s.View.Page);
        Assert.StartsWith(label, s.View.ExecutionSummary);
        Assert.Equal(8, s.View.ExecutionItems.Length);
        Assert.All(s.View.ExecutionItems, i => Assert.NotEmpty(i.Status));
        if (status == ExecutionStatus.Unknown)
        {
            Assert.False(s.View.CanScan);
            Assert.False(s.View.CanPreview);
            Assert.False(s.View.CanConfirm);
            Assert.True(s.View.CanBrowse);
            await s.View.ShowHistoryAsync();
            s.View.SelectedHistory = s.View.History.Single();
            Assert.False(s.View.CanRestore);
            await s.View.HideZonesAsync();
            Assert.True(s.View.HasUnknownWrite);
        }
    }

    [Fact]
    public async Task History_restore_requires_selection_preview_confirmation_and_a_pre_restore_backup()
    {
        var s = new Session();
        await s.View.ShowHistoryAsync();
        Assert.Empty(s.View.History);
        Assert.False(s.View.CanRestore);
        await s.Preview();
        await s.View.ConfirmAsync(true);
        await s.View.ShowHistoryAsync();
        Assert.False(s.View.CanRestore);
        s.View.SelectedHistory = s.View.History.Single();
        Assert.True(s.View.CanRestore);
        await s.View.PreviewRestoreAsync();
        Assert.Equal(AppState.Restoring, s.View.State);
        Assert.Contains("恢复", s.View.ConfirmLabel);
        Assert.Equal(1, s.Shell.WriteCalls);
        await s.View.ConfirmAsync(true);
        Assert.Equal(2, s.Store.SaveCalls);
        Assert.Equal(2, s.Shell.WriteCalls);
        var records = (await s.Store.ListSnapshotsAsync()).Data!;
        Assert.Contains(records, r => r.Kind == SnapshotKind.PreRestore);
        var actual = (await s.Shell.ScanDesktopAsync()).Data!;
        Assert.All(actual.Items, i => Assert.Equal(DemoFixture.Snapshot().Items.Single(o => o.ItemId == i.ItemId).CurrentCell, i.CurrentCell));
    }

    [Fact]
    public async Task Corrupt_history_is_visible_with_a_reason_but_cannot_be_restored()
    {
        var s = new Session();
        await s.Preview();
        await s.View.ConfirmAsync(true);
        s.Store.CorruptForTest(s.View.History.Single().RecordId);
        await s.View.ShowHistoryAsync();
        s.View.SelectedHistory = s.View.History.Single();
        Assert.Contains("不可用", s.View.SelectedHistory.Availability);
        Assert.False(s.View.CanRestore);
        await s.View.PreviewRestoreAsync();
        Assert.Equal(WorkspacePage.Error, s.View.Page);
        Assert.Equal(1, s.Shell.WriteCalls);
    }

    [Fact]
    public async Task Visual_failure_and_hide_preserve_completed_coordinate_report()
    {
        var s = new Session();
        await s.Preview(LayoutMode.Zones);
        s.Zones.FailShow = true;
        await s.View.ConfirmAsync(true);
        Assert.StartsWith("ok", s.View.ExecutionSummary);
        Assert.StartsWith("F", s.View.VisualSummary);
        Assert.Equal(VisualState.N, s.Zones.State);
        await s.View.HideZonesAsync();
        Assert.StartsWith("ok", s.View.ExecutionSummary);
        Assert.Equal(1, s.Shell.WriteCalls);
    }

    [Fact]
    public async Task Loading_is_observable_and_duplicate_scan_is_not_dispatched()
    {
        var s = new Session();
        s.Shell.ScanDelayMs = 80;
        var scan = s.View.ScanAsync();
        Assert.True(s.View.IsBusy);
        Assert.False(s.View.CanScan);
        Assert.Contains("扫描", s.View.BusyText);
        await s.View.ScanAsync();
        await scan;
        Assert.False(s.View.IsBusy);
        Assert.Equal(1, s.Shell.ScanCalls);
    }

    [Theory]
    [InlineData(WorkspacePage.Scan)] [InlineData(WorkspacePage.Template)] [InlineData(WorkspacePage.History)]
    public async Task Leaving_preview_invalidates_confirmation(WorkspacePage destination)
    {
        var s = new Session();
        await s.Preview();
        if (destination == WorkspacePage.Scan) await s.View.ShowHomeAsync();
        if (destination == WorkspacePage.Template) await s.View.ShowTemplatesAsync();
        if (destination == WorkspacePage.History) await s.View.ShowHistoryAsync();
        Assert.Null(s.Coordinator.Plan);
        Assert.False(s.View.CanConfirm);
        Assert.Equal(0, s.Shell.WriteCalls);
        if (destination == WorkspacePage.Scan) Assert.All(s.View.Items, i => Assert.Equal("—", i.Target));
    }
}
