using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using Xunit;

namespace SmartDesktop.App.Tests;

/// <summary>Phase-two acceptance: A-04 manual classification, A-05 template/regions/locks, A-06 Native/Zones.</summary>
public sealed class PhaseTwoWorkspaceTests
{
    private sealed class Session
    {
        public readonly MockStore Store = new();
        public readonly ScenarioPlanner Planner = new();
        public readonly MockShellAdapter Shell;
        public readonly MockTrackedZones Zones = new();
        public readonly MockPreferences Preferences = new();
        public readonly WorkspacePreferences Prefs;
        public readonly AppCoordinator Coordinator;
        public readonly DesktopWorkspace Workspace;

        public Session(ZonesAvailability? availability = null)
        {
            Shell = new MockShellAdapter(Store);
            Prefs = new WorkspacePreferences(Preferences, Preferences);
            Coordinator = new AppCoordinator(Shell, Planner, Store, Zones, Zones);
            Workspace = new DesktopWorkspace(Coordinator, Store, Store,
                [DemoFixture.Template(), DemoFixture.Template(LayoutMode.Zones)], Prefs,
                availability ?? ZonesAvailability.MockOverlay());
        }

        public async Task ReadyAsync()
        {
            await Workspace.ScanAsync();
            await Workspace.ShowTemplatesAsync();
            Assert.Equal(WorkspacePage.Template, Workspace.Page);
        }
    }

    // ---------- A-04: manual classification ----------

    [Fact]
    public async Task ManualCategory_IsSentToPlannerWithManualSourceAndInvalidatesPreview()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.ShowClassificationAsync();
        await session.Workspace.PreviewAsync();
        Assert.Equal(AppState.Preview, session.Coordinator.State);

        session.Workspace.SelectedItem = session.Workspace.Items.First(i => i.ItemId == "I01");
        session.Workspace.SelectedCategoryId = "design";
        await session.Workspace.ApplyCategoryAsync();

        var row = session.Workspace.Items.First(i => i.ItemId == "I01");
        Assert.Equal("设计", row.Category);
        Assert.Equal(nameof(AssignmentSource.Manual), row.CategorySource);
        Assert.Contains("旧预览与分区已作废", session.Workspace.Message);
        Assert.Null(session.Coordinator.Plan);
        Assert.Single(session.Prefs.Overrides.Overrides);
        Assert.Equal("design", session.Prefs.Overrides.Overrides.Single().CategoryId);
        Assert.Equal(0, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task ManualCategory_ThenConfirm_RequiresNewPreviewAndWritesNothing()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.PreviewAsync();
        session.Workspace.SelectedCategoryId = "office";
        session.Workspace.SelectedItem = session.Workspace.Items.First(i => i.ItemId == "I02");
        await session.Workspace.ApplyCategoryAsync();

        await session.Workspace.ConfirmAsync(true);

        Assert.Equal(WorkspacePage.Error, session.Workspace.Page);
        Assert.Equal(ErrorCodes.ApprovalInvalid, session.Workspace.ErrorCode);
        Assert.Equal(0, session.Shell.WriteCalls);
        Assert.Equal(0, session.Store.SaveCalls);
    }

    [Fact]
    public async Task TemplateChange_ImmediatelyInvalidatesPreview()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.PreviewAsync();
        Assert.NotNull(session.Coordinator.Plan);

        await session.Workspace.SelectTemplateAsync(session.Workspace.Templates.First(t => t.Mode == LayoutMode.Zones));

        Assert.Null(session.Coordinator.Plan);
        Assert.Null(session.Workspace.DisplayPlan);
        Assert.Contains("旧预览已作废", session.Workspace.Message);
        Assert.Equal(AppState.Scanned, session.Coordinator.State);
    }

    [Fact]
    public async Task UnknownItem_StaysInPlace_InTheCoordinatorPreview()
    {
        var snapshot = DemoFixture.Snapshot();
        var unknown = new DesktopItem("I09", "神秘工具", ItemKind.Shortcut, new Cell(11, 7),
            new Point(10, 10), "demo:item:09", new ItemMeta(), true);
        snapshot = snapshot with { Items = [.. snapshot.Items, unknown] };
        snapshot = snapshot with { Fingerprint = ContractJson.ComputeFingerprint(snapshot) };
        var shell = new StaticShell(snapshot);
        var planner = new ScenarioPlanner();
        var coordinator = new AppCoordinator(shell, planner, new MockStore(), new MockTrackedZones());
        var scan = await coordinator.ScanAsync();
        Assert.True(scan.Ok, scan.Message);

        var classified = await coordinator.ClassifyAsync();
        Assert.True(classified.Ok, classified.Message);
        Assert.Equal("unclassified",
            classified.Data!.Single(a => a.ItemId == "I09").CategoryId);

        var preview = await coordinator.PreviewAsync(DemoFixture.Template());
        Assert.True(preview.Ok, preview.Message);
        var target = preview.Data!.TargetCells.Single(t => t.ItemId == "I09").Cell;
        Assert.Equal(new Cell(11, 7), target);
    }

    // ---------- A-05: custom template, regions, locks, capacity ----------

    [Fact]
    public async Task CustomTemplate_CanBeCreatedSavedReloadedAndUsed()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.NewTemplateAsync();
        session.Workspace.TemplateId = "phase2-custom";
        session.Workspace.TemplateName = "相位二自定义模板";
        session.Workspace.SelectedCategoryId = "dev";
        session.Workspace.RegionCol = "0";
        session.Workspace.RegionRow = "0";
        session.Workspace.RegionWidth = "3";
        session.Workspace.RegionHeight = "2";
        await session.Workspace.SaveRegionAsync();
        session.Workspace.SelectedLock = session.Workspace.LockRows.First(l => l.PersistentKey == "demo:item:01");
        await session.Workspace.ToggleLockAsync(true);
        await session.Workspace.SaveTemplateAsync();

        Assert.Equal(WorkspacePage.Template, session.Workspace.Page);
        Assert.Contains(session.Workspace.Templates, t => t.TemplateId == "phase2-custom");
        Assert.DoesNotContain(session.Workspace.TemplateIssues, i => i.Severity == "错误");

        await session.Workspace.ReloadTemplatesAsync();
        var stored = session.Workspace.Templates.Single(t => t.TemplateId == "phase2-custom");
        await session.Workspace.SelectTemplateAsync(stored);
        await session.Workspace.PreviewAsync();

        Assert.Equal(WorkspacePage.Preview, session.Workspace.Page);
        Assert.Equal(PlanStatus.Valid, session.Coordinator.Plan!.Status);
        Assert.Equal("保留原位", session.Workspace.Items.First(i => i.ItemId == "I01").Change);
    }

    [Fact]
    public async Task OverlappingRegions_AreReadableAndBlockPreview()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.NewTemplateAsync();
        session.Workspace.SelectedCategoryId = "design";
        session.Workspace.RegionCol = "0";
        session.Workspace.RegionRow = "0";
        session.Workspace.RegionWidth = "3";
        session.Workspace.RegionHeight = "2";
        await session.Workspace.SaveRegionAsync();

        Assert.Contains(session.Workspace.TemplateIssues, i => i.Severity == "错误" && i.Message.Contains("重叠"));
        Assert.False(session.Workspace.CanSaveTemplate);

        await session.Workspace.PreviewAsync();
        Assert.Equal(WorkspacePage.Template, session.Workspace.Page);
        Assert.Equal(ExtensionErrors.InvalidData, session.Workspace.ErrorCode);
        Assert.Null(session.Coordinator.Plan);
    }

    [Fact]
    public async Task OutOfBoundsRegion_IsReportedReadably()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.NewTemplateAsync();
        session.Workspace.SelectedCategoryId = "office";
        session.Workspace.RegionCol = "20";
        session.Workspace.RegionRow = "0";
        session.Workspace.RegionWidth = "3";
        session.Workspace.RegionHeight = "2";
        await session.Workspace.SaveRegionAsync();

        Assert.Contains(session.Workspace.TemplateIssues, i => i.Message.Contains("越界"));
        Assert.False(session.Workspace.TemplateValid);
    }

    [Fact]
    public async Task LockedItem_StaysPut_InPlannedTargets()
    {
        var session = new Session();
        await session.ReadyAsync();
        session.Workspace.SelectedLock = session.Workspace.LockRows.First(l => l.PersistentKey == "demo:item:01");
        await session.Workspace.ToggleLockAsync(true);
        await session.Workspace.PreviewAsync();

        Assert.True(session.Workspace.Page == WorkspacePage.Preview,
            $"{session.Workspace.Message} | {session.Workspace.ErrorCode} | {session.Workspace.Warnings}");
        Assert.Equal("保留原位", session.Workspace.Items.First(i => i.ItemId == "I01").Change);
        Assert.Equal("锁定", session.Workspace.Items.First(i => i.ItemId == "I01").Constraint);
    }

    [Fact]
    public async Task LockOutsideItsRegion_IsReportedAsBlockingIssue()
    {
        var session = new Session();
        await session.ReadyAsync();
        session.Workspace.SelectedLock = session.Workspace.LockRows.First(l => l.PersistentKey == "demo:item:05");
        await session.Workspace.ToggleLockAsync(true);
        await session.Workspace.PreviewAsync();

        Assert.Equal(WorkspacePage.Error, session.Workspace.Page);
        Assert.Equal(ErrorCodes.PlanBlocked, session.Workspace.ErrorCode);
        Assert.Contains("区域外", session.Workspace.Warnings);
        Assert.Equal(0, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task CapacityShortage_IsShownPerCategory()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.ShowClassificationAsync();
        session.Workspace.SelectedCategoryId = "design";
        session.Workspace.RegionCol = "4";
        session.Workspace.RegionRow = "0";
        session.Workspace.RegionWidth = "1";
        session.Workspace.RegionHeight = "1";
        await session.Workspace.SaveRegionAsync();

        var design = session.Workspace.CapacityRows.Single(c => c.Category == "design");
        Assert.True(design.Shortage);
        Assert.Contains("容量不足", design.Text);
    }

    // ---------- A-06: Native/Zones and pure visual show/hide ----------

    [Fact]
    public async Task ZonesUnavailable_DisablesModeSwitchWithExplanation()
    {
        var session = new Session(ZonesAvailability.RealUnavailable("真实分区尚未通过 G3，入口保持禁用。"));
        await session.ReadyAsync();

        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);

        Assert.Equal(ErrorCodes.ZonesUnavailable, session.Workspace.ErrorCode);
        Assert.Contains("G3", session.Workspace.Message);
        Assert.Equal(WorkspacePage.Template, session.Workspace.Page);
        Assert.Null(session.Coordinator.Plan);
    }

    [Fact]
    public async Task ModeSwitch_RequiresNewPreviewAndConfirmation()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.PreviewAsync();
        Assert.NotNull(session.Coordinator.Plan);

        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);

        Assert.Null(session.Coordinator.Plan);
        Assert.Contains("必须重新生成预览", session.Workspace.Message);
        Assert.Equal(LayoutMode.Zones, session.Workspace.Draft.Mode);
        Assert.Equal(0, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task ShowHideZones_MakeZeroShellWrites_AndReShowAfterHide()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);
        Assert.Equal(1, session.Shell.WriteCalls);
        Assert.Equal(VisualState.Z, session.Coordinator.VisualState);

        await session.Workspace.HideZonesAsync();
        Assert.Equal(VisualState.N, session.Coordinator.VisualState);
        Assert.Equal(1, session.Shell.WriteCalls);

        await session.Workspace.ShowZonesAsync();
        Assert.Equal(VisualState.Z, session.Coordinator.VisualState);
        Assert.Equal(1, session.Shell.WriteCalls);
        Assert.Contains("仅视觉", session.Workspace.Message);
    }

    [Fact]
    public async Task Failed_reshow_preserves_result_page_and_allows_a_visual_only_retry()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);
        var execution = session.Coordinator.LastExecution;
        await session.Workspace.HideZonesAsync();

        session.Zones.FailShow = true;
        await session.Workspace.ShowZonesAsync();
        Assert.Equal(WorkspacePage.Result, session.Workspace.Page);
        Assert.Equal(ErrorCodes.ZonesUnavailable, session.Workspace.ErrorCode);
        Assert.Equal(VisualState.F, session.Coordinator.VisualState);
        Assert.True(session.Workspace.CanShowZones);

        session.Zones.FailShow = false;
        await session.Workspace.ShowZonesAsync();
        Assert.Equal(WorkspacePage.Result, session.Workspace.Page);
        Assert.Empty(session.Workspace.ErrorCode);
        Assert.Equal(VisualState.Z, session.Coordinator.VisualState);
        Assert.Same(execution, session.Coordinator.LastExecution);
        Assert.Equal(1, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task Selecting_another_template_clears_confirmed_visual_and_hides_it()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);
        Assert.Equal(VisualState.Z, session.Coordinator.VisualState);

        await session.Workspace.SelectTemplateAsync(session.Workspace.Templates.First(t => t.Mode == LayoutMode.Native));

        Assert.False(session.Coordinator.CanShowZones);
        Assert.Equal(VisualState.N, session.Coordinator.VisualState);
        Assert.Equal(1, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task EnvironmentChange_BlocksStaleZones_WithoutWrites()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);
        Assert.Equal(VisualState.Z, session.Coordinator.VisualState);
        session.Shell.SimulateExternalChange();

        await session.Workspace.ShowZonesAsync();

        Assert.Equal(VisualState.F, session.Coordinator.VisualState);
        Assert.Equal(ErrorCodes.ZonesUnavailable, session.Workspace.ErrorCode);
        Assert.Equal(1, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task VisualFailure_DoesNotOverwriteExecutionResult()
    {
        var session = new Session();
        await session.ReadyAsync();
        session.Zones.FailShow = true;
        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);

        Assert.Equal(WorkspacePage.Result, session.Workspace.Page);
        Assert.Equal(ExecutionStatus.Ok, session.Coordinator.LastExecution!.Status);
        Assert.Equal(VisualState.F, session.Coordinator.VisualState);
        Assert.StartsWith("F ·", session.Workspace.VisualSummary);
        Assert.Contains("ok · 成功", session.Workspace.ExecutionSummary);

        session.Zones.FailShow = false;
        await session.Workspace.ShowZonesAsync();
        Assert.Equal(VisualState.Z, session.Coordinator.VisualState);
        Assert.Equal(ExecutionStatus.Ok, session.Coordinator.LastExecution.Status);
        Assert.Equal(1, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task NativeZonesNative_TogglesRequirePreviewEachTime()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);
        Assert.Equal(VisualState.N, session.Coordinator.VisualState);
        Assert.StartsWith("Native", session.Workspace.PlanSummary);

        await session.Workspace.ScanAsync();
        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);
        Assert.True(session.Coordinator.VisualState == VisualState.Z,
            $"{session.Workspace.Message} | {session.Workspace.VisualSummary} | {session.Workspace.ExecutionSummary}");
        Assert.StartsWith("Zones", session.Workspace.PlanSummary);

        await session.Workspace.ScanAsync();
        await session.Workspace.SwitchModeAsync(LayoutMode.Native);
        Assert.Null(session.Coordinator.Plan);
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);
        Assert.Equal(VisualState.N, session.Coordinator.VisualState);
        Assert.Equal(ExecutionStatus.Ok, session.Coordinator.LastExecution!.Status);
        Assert.True(session.Shell.WriteCalls >= 1);
    }

    [Fact]
    public async Task RestorePreview_InvalidatesOldZones()
    {
        var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.SwitchModeAsync(LayoutMode.Zones);
        await session.Workspace.PreviewAsync();
        await session.Workspace.ConfirmAsync(true);
        Assert.Equal(VisualState.Z, session.Coordinator.VisualState);

        await session.Workspace.ShowHistoryAsync();
        Assert.NotEmpty(session.Workspace.History);
        session.Workspace.SelectedHistory = session.Workspace.History.First();
        await session.Workspace.PreviewRestoreAsync();

        Assert.Equal(VisualState.N, session.Coordinator.VisualState);
        Assert.False(session.Coordinator.CanShowZones);
    }

    // The WPF self-test hosts the real planner. This fixture only drives the coordinator's
    // success and blocked paths through IPlanner, without adding an App.Tests project dependency.
    private sealed class ScenarioPlanner : IPlanner
    {
        public Task<Result<CategoryAssignment[]>> ClassifyAsync(DesktopSnapshot snapshot,
            CategoryAssignment[] overrides, ClassificationOptions options, CancellationToken ct = default)
        {
            var assignments = DemoFixture.Assignments().ToDictionary(a => a.ItemId);
            foreach (var manual in overrides) assignments[manual.ItemId] = manual;
            return Task.FromResult(Result<CategoryAssignment[]>.Success(snapshot.Items.Select(item =>
                assignments.GetValueOrDefault(item.ItemId) ??
                new CategoryAssignment(item.ItemId, "unclassified", AssignmentSource.Unclassified, "测试未分类", false)).ToArray()));
        }

        public Task<Result<LayoutPlan>> CreatePlanAsync(DesktopSnapshot snapshot, CategoryAssignment[] assignments,
            LayoutTemplate template, CancellationToken ct = default)
        {
            var fixture = DemoFixture.Plan(snapshot, template.Mode);
            var locked = snapshot.Items.Where(item => template.LockedPersistentKeys.Contains(item.PersistentKey)).ToArray();
            var targets = snapshot.Items.Select(item => locked.Contains(item)
                ? new TargetCell(item.ItemId, item.CurrentCell!)
                : fixture.TargetCells.FirstOrDefault(t => t.ItemId == item.ItemId)
                    ?? new TargetCell(item.ItemId, item.CurrentCell!)).ToArray();
            var blocked = locked.Any(item => item.ItemId == "I05");
            var plan = ContractJson.Seal(fixture with { TargetCells = targets,
                LockedPersistentKeys = template.LockedPersistentKeys,
                Status = blocked ? PlanStatus.Blocked : PlanStatus.Valid,
                BlockingIssues = blocked ? ["测试锁定项位于区域外。"] : [] });
            return Task.FromResult(Result<LayoutPlan>.Success(plan));
        }
    }

    private sealed class StaticShell(DesktopSnapshot snapshot) : IShellAdapter
    {
        public Task<Result<DesktopSnapshot>> ScanDesktopAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<DesktopSnapshot>.Success(snapshot, "静态测试桌面。"));

        public Task<Result<ExecutionResult>> ExecutePlanAsync(LayoutPlan plan, DesktopSnapshot source,
            SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<ExecutionResult>.Failure(ErrorCodes.NotImplemented, "测试不做真实写入。"));

        public Task<Result<RestorePreview>> PrepareRestoreAsync(SnapshotRecord target, DesktopSnapshot current,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<RestorePreview>.Failure(ErrorCodes.NotImplemented, "测试不做恢复。"));

        public Task<Result<ExecutionResult>> RestoreSnapshotAsync(RestorePreview preview, DesktopSnapshot current,
            SnapshotRef snapshotRef, Approval approval, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<ExecutionResult>.Failure(ErrorCodes.NotImplemented, "测试不做恢复。"));
    }
}
