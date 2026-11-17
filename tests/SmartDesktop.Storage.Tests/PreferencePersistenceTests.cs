using System.Text.Json;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

// Executes the five A-03 PreferenceStoreContractTests behaviors against real, isolated disk roots,
// plus fault/restart cases. No change to shared test projects or fixture files is needed.
public sealed class PreferencePersistenceTests
{
    private static UserRuleSet Rules() => new(1, [new(Guid.NewGuid(), "office", RuleMatchKind.Extension, ".txt", 10, true)]);
    private static ManualOverrideSet Overrides() => new(1, [new(Guid.NewGuid(), "synthetic:key:1", ItemKind.Shortcut, "dev", true)]);

    [Fact]
    public async Task Missing_preferences_return_safe_defaults_without_creating_files()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var loaded = (await store.LoadSettingsAsync()).Data!;
        Assert.True(loaded.UsedDefaults);
        Assert.Equal(AppSettings.Default(), loaded.Settings);
        Assert.Empty((await store.LoadRulesAsync()).Data!.Rules);
        Assert.Empty((await store.LoadOverridesAsync()).Data!.Overrides);
        Assert.Empty(Directory.GetFiles(dir.Path));
    }

    [Fact]
    public async Task All_preferences_roundtrip_in_new_store_and_reject_invalid_replacements()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var settings = AppSettings.Default() with { PreferredMode = LayoutMode.Zones, PreferredTemplateId = "my-template" };
        var rules = Rules();
        var overrides = Overrides();
        Assert.True((await store.SaveSettingsAsync(settings)).Ok);
        Assert.True((await store.SaveRulesAsync(rules)).Ok);
        Assert.True((await store.SaveOverridesAsync(overrides)).Ok);
        store = new JsonStore(dir.Options());
        Assert.Equal(settings, (await store.LoadSettingsAsync()).Data!.Settings);
        Assert.False((await store.LoadSettingsAsync()).Data!.UsedDefaults);
        Assert.Equal(ContractJson.Checksum(rules), ContractJson.Checksum((await store.LoadRulesAsync()).Data!));
        Assert.Equal(ContractJson.Checksum(overrides), ContractJson.Checksum((await store.LoadOverridesAsync()).Data!));
        Assert.False((await store.SaveSettingsAsync(settings with { SchemaVersion = 999 })).Ok);
        Assert.False((await store.SaveSettingsAsync(settings with { PreferredTemplateId = "../private" })).Ok);
        Assert.False((await store.SaveRulesAsync(rules with { Rules = [rules.Rules[0] with { Pattern = "*.txt" }] })).Ok);
        Assert.False((await store.SaveOverridesAsync(overrides with { Overrides = [overrides.Overrides[0], overrides.Overrides[0] with { OverrideId = Guid.NewGuid() }] })).Ok);
        Assert.Equal(settings, (await store.LoadSettingsAsync()).Data!.Settings);
        Assert.Single((await store.LoadOverridesAsync()).Data!.Overrides);
        var copy = (await store.LoadRulesAsync()).Data!;
        copy.Rules[0] = copy.Rules[0] with { Pattern = ".png" };
        Assert.Equal(".txt", (await store.LoadRulesAsync()).Data!.Rules[0].Pattern);
        Assert.True((await store.SaveRulesAsync(rules with { Rules = [rules.Rules[0] with { Enabled = false }] })).Ok);
        Assert.False((await new JsonStore(dir.Options()).LoadRulesAsync()).Data!.Rules[0].Enabled);
    }

    [Fact]
    public async Task Pre_cancelled_saves_leave_all_documents_missing()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveSettingsAsync(AppSettings.Default(), cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveRulesAsync(Rules(), cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveOverridesAsync(Overrides(), cancel.Token));
        Assert.True((await store.LoadSettingsAsync()).Data!.UsedDefaults);
        Assert.Empty(Directory.GetFiles(dir.Path));
    }

    [Theory]
    [InlineData("{bad")]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\":999}")]
    [InlineData("{\"schemaVersion\":1,\"schemaVersion\":1}")]
    [InlineData("{\"schemaVersion\":\"x\"}")]
    public async Task Bad_settings_never_become_defaults_or_overwrite_existing_bytes(string json)
    {
        using var dir = new StorageTestDirectory();
        var path = Path.Combine(dir.Path, "settings.json");
        await File.WriteAllTextAsync(path, json);
        var store = new JsonStore(dir.Options());
        Assert.False((await store.LoadSettingsAsync()).Ok);
        Assert.False((await store.SaveSettingsAsync(AppSettings.Default())).Ok);
        Assert.Equal(json, await File.ReadAllTextAsync(path));
        Assert.True((await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Ok);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Write_or_readback_failure_retains_previous_preferences(bool corrupt)
    {
        using var dir = new StorageTestDirectory();
        var clean = new JsonStore(dir.Options());
        Assert.True((await clean.SaveSettingsAsync(AppSettings.Default())).Ok);
        var count = 0;
        bool Target(string path) => path.EndsWith("settings.json", StringComparison.Ordinal) && ++count == 1;
        var fs = new FaultyFileSystem(new PhysicalStorageFileSystem())
        {
            ThrowOnWriteWhen = corrupt ? null : Target,
            CorruptAfterWriteWhen = corrupt ? Target : null
        };
        var failed = await new JsonStore(dir.Options(fs)).SaveSettingsAsync(AppSettings.Default() with { AiEnabled = true });
        Assert.False(failed.Ok);
        Assert.Equal(ExtensionErrors.SettingsSaveFailed, failed.Code);
        Assert.Equal(AppSettings.Default(), (await new JsonStore(dir.Options()).LoadSettingsAsync()).Data!.Settings);
    }

    [Fact]
    public async Task Persistent_override_maps_new_item_id_only_after_identity_and_kind_verification()
    {
        using var dir = new StorageTestDirectory();
        var snapshot = DemoFixture.Snapshot();
        var item = snapshot.Items[0];
        var set = new ManualOverrideSet(1, [new(Guid.NewGuid(), item.PersistentKey!, item.Kind, "dev", true)]);
        Assert.True((await new JsonStore(dir.Options()).SaveOverridesAsync(set)).Ok);
        var loaded = (await new JsonStore(dir.Options()).LoadOverridesAsync()).Data!;
        var next = snapshot with { Items = snapshot.Items.Select(i => i with { ItemId = "new-" + i.ItemId }).ToArray() };
        next = next with { Fingerprint = ContractJson.ComputeFingerprint(next) };
        Assert.Equal("new-" + item.ItemId, Assert.Single(PreferenceGuard.Resolve(loaded, next).Data!.Assignments).ItemId);
        next = next with { Items = next.Items.Select(i => i with { PersistentKey = "different:" + i.PersistentKey }).ToArray() };
        next = next with { Fingerprint = ContractJson.ComputeFingerprint(next) };
        Assert.Single(PreferenceGuard.Resolve(loaded, next).Data!.Rejected);
        Assert.DoesNotContain("itemId", await File.ReadAllTextAsync(Path.Combine(dir.Path, "overrides.json")));
    }

    [Theory]
    [InlineData("readonly")]
    [InlineData("full")]
    [InlineData("read")]
    public async Task Permission_disk_full_and_read_failures_do_not_report_saved_or_defaults(string fault)
    {
        using var dir = new StorageTestDirectory();
        await new JsonStore(dir.Options()).SaveSettingsAsync(AppSettings.Default());
        var fs = new FaultyFileSystem(new PhysicalStorageFileSystem())
        {
            ThrowOnWriteWhen = fault == "read" ? null : _ => true,
            ThrowOnReadWhen = fault == "read" ? _ => true : null,
            WriteFailure = fault == "readonly" ? new UnauthorizedAccessException("synthetic") :
                new IOException("synthetic disk full", unchecked((int)0x80070070))
        };
        var store = new JsonStore(dir.Options(fs));
        Assert.False((await store.SaveSettingsAsync(AppSettings.Default() with { AiEnabled = true })).Ok);
        if (fault == "read") Assert.Null((await store.LoadSettingsAsync()).Data);
        Assert.Equal(AppSettings.Default(), (await new JsonStore(dir.Options()).LoadSettingsAsync()).Data!.Settings);
    }
}
