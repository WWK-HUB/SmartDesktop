using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.Contracts.Tests;

/// <summary>Reusable behavioral specification. D can run these same cases with its disk-store factory.</summary>
public abstract class PreferenceStoreContractTests
{
    protected abstract (ISettingsStore Settings, IUserRuleStore Rules) Create();
    protected static UserRuleSet Rules() => new(1, [new(Guid.NewGuid(), "office", RuleMatchKind.Extension, ".txt", 10, true)]);
    protected static ManualOverrideSet Overrides() => new(1, [new(Guid.NewGuid(), "synthetic:key:1", ItemKind.Shortcut, "dev", true)]);

    [Fact]
    public async Task Missing_settings_are_explicit_safe_defaults()
    {
        var (settings, _) = Create();
        var result = await settings.LoadSettingsAsync();
        Assert.True(result.Ok);
        Assert.True(result.Data!.UsedDefaults);
        Assert.Equal(AppSettings.Default(), result.Data.Settings);
        Assert.False(result.Data.Settings.AiEnabled);
        Assert.False(result.Data.Settings.ShowZonesWhenValid);
    }
    [Fact]
    public async Task Valid_settings_roundtrip_and_invalid_save_does_not_replace_them()
    {
        var (settings, _) = Create();
        var value = AppSettings.Default() with { PreferredMode = LayoutMode.Zones, PreferredTemplateId = "my-template" };
        Assert.True((await settings.SaveSettingsAsync(value)).Ok);
        var loaded = (await settings.LoadSettingsAsync()).Data!;
        Assert.False(loaded.UsedDefaults);
        Assert.Equal(value, loaded.Settings);
        Assert.False((await settings.SaveSettingsAsync(value with { SchemaVersion = 999 })).Ok);
        Assert.False((await settings.SaveSettingsAsync(value with { PreferredTemplateId = "../private" })).Ok);
        Assert.Equal(value, (await settings.LoadSettingsAsync()).Data!.Settings);
    }
    [Fact]
    public async Task Rule_data_roundtrips_disabled_state_and_rejects_invalid_replacement()
    {
        var (_, rules) = Create();
        var value = Rules();
        Assert.True((await rules.SaveRulesAsync(value)).Ok);
        Assert.Equal(ContractJson.Checksum(value), ContractJson.Checksum((await rules.LoadRulesAsync()).Data!));
        var copy = (await rules.LoadRulesAsync()).Data!;
        copy.Rules[0] = copy.Rules[0] with { Pattern = ".png" };
        Assert.Equal(".txt", (await rules.LoadRulesAsync()).Data!.Rules[0].Pattern);
        Assert.False((await rules.SaveRulesAsync(value with { Rules = [value.Rules[0] with { Pattern = "*.txt" }] })).Ok);
        Assert.Equal(".txt", (await rules.LoadRulesAsync()).Data!.Rules[0].Pattern);
        var disabled = value with { Rules = [value.Rules[0] with { Enabled = false }] };
        Assert.True((await rules.SaveRulesAsync(disabled)).Ok);
        Assert.False((await rules.LoadRulesAsync()).Data!.Rules[0].Enabled);
    }
    [Fact]
    public async Task Manual_overrides_roundtrip_and_duplicate_identity_is_rejected()
    {
        var (_, rules) = Create();
        var value = Overrides();
        Assert.True((await rules.SaveOverridesAsync(value)).Ok);
        Assert.Equal(ContractJson.Checksum(value), ContractJson.Checksum((await rules.LoadOverridesAsync()).Data!));
        Assert.False((await rules.SaveOverridesAsync(value with
        { Overrides = [value.Overrides[0], value.Overrides[0] with { OverrideId = Guid.NewGuid() }] })).Ok);
        Assert.Single((await rules.LoadOverridesAsync()).Data!.Overrides);
    }
    [Fact]
    public async Task Pre_cancelled_saves_do_not_change_any_preferences()
    {
        var (settings, rules) = Create();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => settings.SaveSettingsAsync(AppSettings.Default(), cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rules.SaveRulesAsync(Rules(), cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rules.SaveOverridesAsync(Overrides(), cancel.Token));
        Assert.True((await settings.LoadSettingsAsync()).Data!.UsedDefaults);
        Assert.Empty((await rules.LoadRulesAsync()).Data!.Rules);
        Assert.Empty((await rules.LoadOverridesAsync()).Data!.Overrides);
    }
}

public sealed class InMemoryPreferenceStoreContractTests : PreferenceStoreContractTests
{
    protected override (ISettingsStore Settings, IUserRuleStore Rules) Create()
    {
        var store = new MockPreferences();
        return (store, store);
    }
}
