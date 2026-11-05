using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>Versioned JSON semantics in memory only; does not read or persist personal data.</summary>
public sealed class MockPreferences : ISettingsStore, IUserRuleStore
{
    private string? _settings;
    private string? _rules;
    private string? _overrides;
    public bool FailSettingsLoad { get; set; }
    public bool FailSettingsSave { get; set; }
    public bool FailRulesLoad { get; set; }
    public bool FailRulesSave { get; set; }

    public Task<Result<SettingsLoadResult>> LoadSettingsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (FailSettingsLoad) return Done(Result<SettingsLoadResult>.Failure(ExtensionErrors.SettingsLoadFailed, "模拟设置读取失败；未采用默认值覆盖。"));
        var read = Read(_settings, AppSettings.Default, PreferenceGuard.Validate);
        return Done(read.Ok ? Result<SettingsLoadResult>.Success(new(read.Data!, _settings is null), "Mock：仅内存。")
            : Result<SettingsLoadResult>.Failure(read.Code, read.Message));
    }
    public Task<Result<Unit>> SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var valid = PreferenceGuard.Validate(settings);
        if (!valid.Ok) return Done(valid);
        if (FailSettingsSave) return Done(Result<Unit>.Failure(ExtensionErrors.SettingsSaveFailed, "模拟保存失败；旧设置保持不变。"));
        _settings = JsonSerializer.Serialize(settings, ContractJson.Options);
        return Done(Result<Unit>.Success(new(), "Mock：仅内存保存，不代表已落盘。"));
    }
    public Task<Result<UserRuleSet>> LoadRulesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Done(FailRulesLoad ? Result<UserRuleSet>.Failure(ExtensionErrors.RulesLoadFailed, "模拟规则读取失败。")
            : Read(_rules, () => new UserRuleSet(ExtensionVersion.Schema, []), PreferenceGuard.Validate));
    }
    public Task<Result<Unit>> SaveRulesAsync(UserRuleSet rules, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var valid = PreferenceGuard.Validate(rules);
        if (!valid.Ok) return Done(valid);
        if (FailRulesSave) return Done(Result<Unit>.Failure(ExtensionErrors.RulesSaveFailed, "模拟规则保存失败；旧数据不变。"));
        _rules = JsonSerializer.Serialize(rules, ContractJson.Options);
        return Done(Result<Unit>.Success(new(), "Mock：仅内存。"));
    }
    public Task<Result<ManualOverrideSet>> LoadOverridesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Done(FailRulesLoad ? Result<ManualOverrideSet>.Failure(ExtensionErrors.RulesLoadFailed, "模拟人工覆盖读取失败。")
            : Read(_overrides, () => new ManualOverrideSet(ExtensionVersion.Schema, []), PreferenceGuard.Validate));
    }
    public Task<Result<Unit>> SaveOverridesAsync(ManualOverrideSet overrides, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var valid = PreferenceGuard.Validate(overrides);
        if (!valid.Ok) return Done(valid);
        if (FailRulesSave) return Done(Result<Unit>.Failure(ExtensionErrors.RulesSaveFailed, "模拟人工覆盖保存失败；旧数据不变。"));
        _overrides = JsonSerializer.Serialize(overrides, ContractJson.Options);
        return Done(Result<Unit>.Success(new(), "Mock：仅内存。"));
    }

    public void SetSettingsJsonForTest(string json) => _settings = json;
    public void SetRulesJsonForTest(string json) => _rules = json;
    public void SetOverridesJsonForTest(string json) => _overrides = json;
    private static Task<T> Done<T>(T value) => Task.FromResult(value);
    private static Result<T> Read<T>(string? json, Func<T> defaults, Func<T, Result<Unit>> validate)
    {
        if (json is null) return Result<T>.Success(defaults(), "Mock：缺失数据的安全默认值。未授予写入许可。");
        try
        {
            var value = JsonSerializer.Deserialize<T>(json, ContractJson.Options);
            if (value is null) return Result<T>.Failure(ErrorCodes.StorageCorrupt, "空文档无效，未替换为默认数据。");
            var valid = validate(value);
            return valid.Ok ? Result<T>.Success(value, "Mock：内存读取。") : Result<T>.Failure(valid.Code, valid.Message);
        }
        catch (JsonException) { return Result<T>.Failure(ErrorCodes.StorageCorrupt, "JSON损坏或字段无效，保留原数据。"); }
    }
}
