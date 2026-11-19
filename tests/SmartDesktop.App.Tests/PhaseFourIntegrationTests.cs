using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Planning;
using SmartDesktop.Storage;

namespace SmartDesktop.App.Tests;

public sealed class PhaseFourIntegrationTests
{
    [Fact]
    public async Task StoredRuleUsesExactNameAndPriorityInWorkspacePreview()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        await using var zones = new MockTrackedZones();
        var preferences = new MockPreferences();
        var prefs = new WorkspacePreferences(preferences, preferences);
        var planner = new RuleBasedPlanner();
        var coordinator = new AppCoordinator(shell, planner, store, zones, zones, planner.ClassifyWithPreferencesAsync);
        var workspace = new DesktopWorkspace(coordinator, store, store, [DemoFixture.Template()], prefs);
        await preferences.SaveRulesAsync(new UserRuleSet(ExtensionVersion.Schema,
        [
            new(Guid.NewGuid(), "office", RuleMatchKind.ExactName, "Cod", 0, true),
            new(Guid.NewGuid(), "office", RuleMatchKind.Keyword, "Codex", 20, true),
            new(Guid.NewGuid(), "dev", RuleMatchKind.ExactName, "Codex", 10, true)
        ]));

        await workspace.ScanAsync();
        await workspace.ShowTemplatesAsync();
        await workspace.PreviewAsync();

        var item = workspace.Snapshot!.Items.Single(item => item.DisplayName == "Codex");
        var selected = coordinator.Assignments.Single(assignment => assignment.ItemId == item.ItemId);
        Assert.Equal(AssignmentSource.UserRule, selected.Source);
        Assert.Equal("dev", selected.CategoryId);
        Assert.True(workspace.CanConfirm);
        Assert.Equal(0, shell.WriteCalls);
    }

    [Fact]
    public async Task PendingWriteAllowsReadOnlyScanButRequiresExplicitRecoveryAndNewPreview()
    {
        var store = new MockStore();
        var shell = new MockShellAdapter(store);
        await using var zones = new MockTrackedZones();
        var pending = true;
        var unlocks = 0;
        var coordinator = new AppCoordinator(shell, new RuleBasedPlanner(), store, zones, zones,
            pendingWrite: () => pending, unlockWrite: (_, confirmed, _) =>
            {
                Assert.True(confirmed);
                unlocks++;
                pending = false;
                return Task.FromResult(Result<Unit>.Success(new Unit()));
            });
        var workspace = new DesktopWorkspace(coordinator, store, store, [DemoFixture.Template()]);
        await workspace.ScanAsync();
        Assert.True(workspace.CanRecoverWrite);
        Assert.True(workspace.CanScan);
        Assert.False(workspace.CanClassify);

        await workspace.RecoverWriteAsync(false);
        Assert.Equal(0, unlocks);
        Assert.True(workspace.HasUnknownWrite);
        await workspace.RecoverWriteAsync(true);
        Assert.Equal(1, unlocks);
        Assert.Null(workspace.Snapshot);
        Assert.False(workspace.CanConfirm);
        Assert.Equal(0, shell.WriteCalls);
    }

    [Fact]
    public async Task DiskPreferencesSelectTemplateAndHistoryDeletionRequiresConfirmation()
    {
        var root = Directory.CreateTempSubdirectory("smartdesktop-a11-");
        try
        {
            var store = new JsonStore(new JsonStoreOptions { RootPath = root.FullName });
            var shell = new MockShellAdapter(store);
            await using var zones = new MockTrackedZones();
            var planner = new RuleBasedPlanner();
            var preferred = DemoFixture.Template(LayoutMode.Zones) with { TemplateId = "saved-zones" };
            Assert.True((await store.SaveTemplateAsync(preferred)).Ok);
            Assert.True((await store.SaveSettingsAsync(AppSettings.Default() with
            {
                PreferredMode = LayoutMode.Zones, PreferredTemplateId = preferred.TemplateId
            })).Ok);
            var prefs = new WorkspacePreferences(store, store);
            var coordinator = new AppCoordinator(shell, planner, store, zones, zones, planner.ClassifyWithPreferencesAsync,
                () => prefs.Settings.ShowZonesWhenValid);
            var workspace = new DesktopWorkspace(coordinator, store, store,
                [DemoFixture.Template(), DemoFixture.Template(LayoutMode.Zones)], prefs,
                ZonesAvailability.RealOverlay(), mock: false, historyMaintenance: store);

            await workspace.ScanAsync();
            Assert.Equal("saved-zones", workspace.SelectedTemplate.TemplateId);
            Assert.DoesNotContain("合成", workspace.ScanSummary);
            Assert.Equal(0, shell.WriteCalls);
            await workspace.ShowTemplatesAsync();
            await workspace.PreviewAsync();
            Assert.Contains("移动真实桌面上的图标", workspace.ConfirmationText);
            await workspace.ConfirmAsync(true);
            Assert.Equal(VisualState.N, coordinator.VisualState);
            var writes = shell.WriteCalls;
            Assert.True(writes > 0);
            await workspace.ShowZonesAsync();
            Assert.Equal(VisualState.Z, coordinator.VisualState);
            await workspace.HideZonesAsync();
            Assert.Equal(writes, shell.WriteCalls);

            await workspace.ShowHistoryAsync();
            workspace.SelectedHistory = Assert.Single(workspace.History);
            await workspace.DeleteSelectedHistoryAsync(_ => false);
            Assert.Single((await store.ListSnapshotsAsync()).Data!);
            await workspace.DeleteSelectedHistoryAsync(_ => true);
            Assert.Empty((await store.ListSnapshotsAsync()).Data!);
            Assert.Equal(writes, shell.WriteCalls);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
