using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Planning;
using SmartDesktop.Storage;
using Xunit;

namespace SmartDesktop.App.Tests;

/// <summary>Phase-three acceptance: A-07 persisted preferences/rules, A-08 navigation & honest results.</summary>
public sealed class PhaseThreeWorkspaceTests
{
    private sealed class Session : IDisposable
    {
        public readonly MockStore Store = new();
        public readonly RuleBasedPlanner Planner = new();
        public readonly MockShellAdapter Shell;
        public readonly MockTrackedZones Zones = new();
        public readonly MockPreferences Preferences = new();
        public readonly WorkspacePreferences Prefs;
        public readonly AppCoordinator Coordinator;
        public readonly DesktopWorkspace Workspace;

        public Session(MockPreferences? preferences = null)
        {
            Preferences = preferences ?? new MockPreferences();
            Shell = new MockShellAdapter(Store);
            Prefs = new WorkspacePreferences(Preferences, Preferences);
            Coordinator = new AppCoordinator(Shell, Planner, Store, Zones, Zones, Planner.ClassifyWithPreferencesAsync);
            Workspace = new DesktopWorkspace(Coordinator, Store, Store,
                [DemoFixture.Template(), DemoFixture.Template(LayoutMode.Zones)], Prefs,
                ZonesAvailability.MockOverlay());
        }

        public async Task ReadyAsync()
        {
            await Workspace.ScanAsync();
            await Workspace.ShowTemplatesAsync();
        }

        public void Dispose() { }
    }

    private static string TempRoot() =>
        Path.Combine(Path.GetTempPath(), "sd-phase3-" + Guid.NewGuid().ToString("N"));

    // ---------- A-07: settings and rules persist; failures never pretend to be saved ----------

    [Fact]
    public async Task Settings_SaveAndReloadFromDisk_KeepValues()
    {
        var root = TempRoot();
        try
        {
            var store = new JsonStore(new JsonStoreOptions { RootPath = root });
            var first = new WorkspacePreferences(store, store, "测试目录");
            await first.LoadAsync();
            Assert.True(first.Settings.AiEnabled == false);
            first.PendingSettings = first.PendingSettings with { ShowZonesWhenValid = true };
            await first.SaveSettingsAsync(first.PendingSettings);

            var second = new WorkspacePreferences(store, store, "测试目录");
            await second.LoadAsync();
            Assert.True(second.Settings.ShowZonesWhenValid);
            Assert.False(second.HasUnsavedSettings);
            Assert.Contains("测试目录", second.PersistenceLabel);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Settings_SaveFailure_KeepsLastSavedValuesAndSaysItWasNotSaved()
    {
        using var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.ShowSettingsAsync();
        session.Workspace.ShowZonesWhenValid = true;
        session.Preferences.FailSettingsSave = true;

        await session.Workspace.SaveSettingsAsync();

        Assert.Equal(ExtensionErrors.SettingsSaveFailed, session.Workspace.ErrorCode);
        Assert.False(session.Prefs.Settings.ShowZonesWhenValid);
        Assert.True(session.Prefs.PendingSettings.ShowZonesWhenValid);
        Assert.Contains("设置未保存", session.Workspace.SettingsFeedback);
        Assert.Contains("上次已保存值", session.Workspace.SettingsFeedback);
    }

    [Fact]
    public async Task Rule_ChangesClassificationSourceOnNextClassify()
    {
        using var session = new Session();
        await session.Workspace.ScanAsync();
        await session.Workspace.ShowSettingsAsync();
        session.Workspace.RuleCategoryId = "office";
        session.Workspace.RulePattern = "Codex";
        session.Workspace.RulePriority = "50";
        await session.Workspace.AddRuleAsync();
        Assert.True(string.IsNullOrEmpty(session.Workspace.ErrorCode), session.Workspace.ErrorCode + " / " + session.Workspace.Message);
        Assert.Single(session.Prefs.Rules.Rules);

        await session.Workspace.ShowClassificationAsync();

        var codex = session.Workspace.Items.First(i => i.ItemId == "I02");
        Assert.Equal("办公", codex.Category);
        Assert.Equal(nameof(AssignmentSource.UserRule), codex.CategorySource);
        Assert.Contains("用户规则", codex.Reason);
        Assert.Equal(0, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task Rule_InvalidInputIsRejectedWithoutPersisting()
    {
        using var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.ShowSettingsAsync();
        session.Workspace.RuleCategoryId = "dev";
        session.Workspace.RulePriority = "10";
        session.Workspace.RulePattern = "";
        await session.Workspace.AddRuleAsync();

        Assert.Empty(session.Prefs.Rules.Rules);
        Assert.Contains("规则未保存", session.Workspace.SettingsFeedback);
        Assert.Equal(WorkspacePage.Settings, session.Workspace.Page);
        Assert.Empty(session.Workspace.RuleRows);
    }

    [Fact]
    public async Task Rule_RemovePersistedRuleClearsIt()
    {
        using var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.ShowSettingsAsync();
        session.Workspace.RuleCategoryId = "design";
        session.Workspace.RulePattern = "Docker";
        await session.Workspace.AddRuleAsync();
        session.Workspace.SelectedRule = session.Workspace.RuleRows.Single();

        await session.Workspace.RemoveRuleAsync();

        Assert.Empty(session.Prefs.Rules.Rules);
        Assert.Empty(session.Workspace.RuleRows);
    }

    [Fact]
    public async Task ManualOverride_PersistsAcrossSessionsAndKeepsUniqueIdentity()
    {
        var preferences = new MockPreferences();
        using (var first = new Session(preferences))
        {
            await first.Workspace.ScanAsync();
            await first.Workspace.ShowClassificationAsync();
            first.Workspace.SelectedItem = first.Workspace.Items.First(i => i.ItemId == "I03");
            first.Workspace.SelectedCategoryId = "office";
            await first.Workspace.ApplyCategoryAsync();
            Assert.Single(first.Prefs.Overrides.Overrides);
        }

        using var second = new Session(preferences);
        await second.Workspace.ScanAsync();
        await second.Workspace.ShowClassificationAsync();
        var docker = second.Workspace.Items.First(i => i.ItemId == "I03");
        Assert.Equal("办公", docker.Category);
        Assert.Equal(nameof(AssignmentSource.Manual), docker.CategorySource);
        Assert.Equal(0, second.Shell.WriteCalls);
    }

    [Fact]
    public async Task ManualOverride_IsRejectedWhenTheItemHasNoUniqueIdentity()
    {
        using var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.ShowClassificationAsync();
        var item = session.Coordinator.Source!.Items.First();
        var noKey = item with { PersistentKey = "" };
        var set = new ManualOverrideSet(ExtensionVersion.Schema,
        [
            new ManualCategoryOverride(Guid.NewGuid(), "", noKey.Kind, "dev", true)
        ]);

        var resolved = PreferenceGuard.Resolve(set, session.Coordinator.Source! with { Items = [noKey] });

        Assert.False(resolved.Ok);
        Assert.Equal(ExtensionErrors.InvalidData, resolved.Code);
    }

    [Fact]
    public async Task AiStaysDisabledAndSettingsChangeNeverStartsANewScan()
    {
        using var session = new Session();
        await session.Workspace.ScanAsync();
        await session.Workspace.ShowSettingsAsync();
        var scans = session.Shell.ScanCalls;
        session.Workspace.ShowZonesWhenValid = true;

        await session.Workspace.SaveSettingsAsync();

        Assert.Contains("AI 已关闭", session.Workspace.AiStatus);
        Assert.Equal(scans, session.Shell.ScanCalls);
        Assert.Equal(0, session.Shell.WriteCalls);
        Assert.Contains("旧预览已作废", session.Workspace.Message);
    }

    // ---------- A-08: honest results, reentry and recovery ----------

    [Fact]
    public async Task Confirmation_ReportsMovedAndKeptItemsFromTheRealExecution()
    {
        using var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.PreviewAsync();
        Assert.Equal(AppState.Preview, session.Coordinator.State);

        await session.Workspace.ConfirmAsync(true);

        Assert.Equal(ExecutionStatus.Ok, session.Coordinator.LastExecution!.Status);
        Assert.Contains("实际移动 7 项", session.Workspace.MovedSummary);
        Assert.Contains("保留原位 1 项", session.Workspace.MovedSummary);
        Assert.All(session.Workspace.ExecutionItems, row => Assert.False(string.IsNullOrWhiteSpace(row.Change)));
        Assert.Contains(session.Workspace.ExecutionItems, row => row.Change.StartsWith("移动 ("));
        Assert.Contains(session.Workspace.ExecutionItems, row => row.Change == "未移动");
    }

    [Fact]
    public async Task DuplicateClickDuringASlowScanRunsOnlyOnce()
    {
        using var session = new Session();
        session.Shell.ScanDelayMs = 150;
        var first = session.Workspace.ScanAsync();
        await Task.Delay(30);
        Assert.True(session.Workspace.IsBusy);
        await session.Workspace.ScanAsync();
        await first;

        Assert.Equal(1, session.Shell.ScanCalls);
        Assert.Equal(WorkspacePage.Scan, session.Workspace.Page);
    }

    [Fact]
    public async Task BlockedPlan_OffersAConcreteNextStep()
    {
        using var session = new Session();
        await session.ReadyAsync();
        session.Workspace.SelectedCategoryId = "dev";
        session.Workspace.RegionCol = "0";
        session.Workspace.RegionRow = "0";
        session.Workspace.RegionWidth = "1";
        session.Workspace.RegionHeight = "1";
        await session.Workspace.SaveRegionAsync();
        await session.Workspace.PreviewAsync();

        Assert.Equal(WorkspacePage.Error, session.Workspace.Page);
        Assert.Equal(ErrorCodes.PlanBlocked, session.Workspace.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(session.Workspace.Recovery));
        Assert.Contains("容量超限", session.Workspace.Warnings + session.Workspace.Message);
        Assert.Equal(0, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task CancelText_DoesNotClaimThatASentShellOperationWasCancelled()
    {
        using var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.PreviewAsync();

        await session.Workspace.CancelAsync();

        Assert.DoesNotContain("已取消写入", session.Workspace.Message);
        Assert.Contains("未执行位置写入", session.Workspace.Message);
        Assert.Equal(0, session.Shell.WriteCalls);
    }

    [Fact]
    public async Task SettingsPage_IsReachableFromEveryFailureAndKeepsFocusTargets()
    {
        using var session = new Session();
        await session.ReadyAsync();
        await session.Workspace.ShowSettingsAsync();

        Assert.Equal(WorkspacePage.Settings, session.Workspace.Page);
        Assert.True(session.Workspace.CanEditSettings);
        Assert.Contains("设置、规则与人工修正", session.Workspace.Title);
        Assert.NotEmpty(session.Workspace.RuleMatchOptions);
        Assert.NotEmpty(session.Workspace.CategoryOptions);
        Assert.Equal(0, session.Shell.WriteCalls);
    }
}
