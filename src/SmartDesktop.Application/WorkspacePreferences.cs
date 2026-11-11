using SmartDesktop.Contracts;

namespace SmartDesktop.Application;

/// <summary>What the current composition can honestly claim about Zones visualisation.</summary>
public sealed record ZonesAvailability(bool Available, bool MockVisualization, string Detail)
{
    /// <summary>Mock overlay: exercises the N/P/Z/F flow, never evidence of the real capability.</summary>
    public static ZonesAvailability MockOverlay() => new(true, true,
        "分区视觉由 Mock 覆盖层模拟：仅验证界面与状态流，不能作为真实视觉能力或 G3 证据。");

    /// <summary>Real adapters merged but G3 not passed: the Zones entry stays disabled with a reason.</summary>
    public static ZonesAvailability RealUnavailable(string detail) => new(false, false, detail);

    public string ModeLabel => Available ? $"Zones（{(MockVisualization ? "Mock 模拟" : "真实")}）" : "Zones（不可用）";
}

/// <summary>Settings and manual-override persistence with explicit load/save failures. Preferences never grant writes.</summary>
public sealed class WorkspacePreferences(IUserRuleStore rules, ISettingsStore settings)
{
    public AppSettings Settings { get; private set; } = AppSettings.Default();
    public ManualOverrideSet Overrides { get; private set; } = new(ExtensionVersion.Schema, []);
    public OverrideRejection[] LastRejected { get; private set; } = [];
    public string? LoadWarning { get; private set; }

    public async Task<Result<Unit>> LoadAsync(CancellationToken cancellationToken = default)
    {
        LoadWarning = null;
        var loaded = await settings.LoadSettingsAsync(cancellationToken);
        if (loaded.Ok && loaded.Data is not null) Settings = loaded.Data.Settings;
        else LoadWarning = $"设置读取失败（{loaded.Code}），本次使用安全默认值且不覆盖原数据。";

        var overrides = await rules.LoadOverridesAsync(cancellationToken);
        if (overrides.Ok && overrides.Data is not null) Overrides = overrides.Data;
        else LoadWarning = $"{LoadWarning} 人工分类读取失败（{overrides.Code}），本次从空集合开始且不覆盖原数据。".Trim();
        return Result<Unit>.Success(new Unit(), LoadWarning ?? "偏好与人工分类已读取。");
    }

    /// <summary>Resolves manual overrides against one snapshot with persistent-identity checks.</summary>
    public Result<CategoryAssignment[]> ResolveAssignments(DesktopSnapshot snapshot)
    {
        var resolved = PreferenceGuard.Resolve(Overrides, snapshot);
        if (!resolved.Ok || resolved.Data is null)
        {
            LastRejected = [];
            return Result<CategoryAssignment[]>.Failure(resolved.Code, resolved.Message);
        }
        LastRejected = resolved.Data.Rejected;
        return Result<CategoryAssignment[]>.Success(resolved.Data.Assignments, "人工分类已按持久身份复核。");
    }

    public async Task<Result<Unit>> SetOverrideAsync(DesktopItem item, string categoryId,
        CancellationToken cancellationToken = default)
    {
        if (item.PersistentKey is null)
            return Result<Unit>.Failure(ErrorCodes.RestoreIdentityMismatch, "该图标没有持久身份，不能保存人工分类。");
        if (!PreferenceGuard.Identifier(categoryId))
            return Result<Unit>.Failure(ExtensionErrors.InvalidData, "类别标识无效。");
        var existing = Overrides.Overrides.FirstOrDefault(o =>
            string.Equals(o.PersistentKey, item.PersistentKey, StringComparison.Ordinal));
        var entry = new ManualCategoryOverride(existing?.OverrideId is { } id && id != Guid.Empty ? id : Guid.NewGuid(),
            item.PersistentKey, item.Kind, categoryId, true);
        var next = new ManualOverrideSet(ExtensionVersion.Schema,
            [.. Overrides.Overrides.Where(o => !string.Equals(o.PersistentKey, item.PersistentKey, StringComparison.Ordinal)), entry]);
        return await CommitOverridesAsync(next, cancellationToken);
    }

    public Task<Result<Unit>> ClearOverrideAsync(string persistentKey, CancellationToken cancellationToken = default) =>
        CommitOverridesAsync(new ManualOverrideSet(ExtensionVersion.Schema,
            [.. Overrides.Overrides.Where(o => !string.Equals(o.PersistentKey, persistentKey, StringComparison.Ordinal))]),
            cancellationToken);

    public async Task<Result<Unit>> SaveSettingsAsync(AppSettings value, CancellationToken cancellationToken = default)
    {
        var valid = PreferenceGuard.Validate(value);
        if (!valid.Ok) return valid;
        var saved = await settings.SaveSettingsAsync(value, cancellationToken);
        if (saved.Ok) Settings = value;
        return saved;
    }

    private async Task<Result<Unit>> CommitOverridesAsync(ManualOverrideSet next, CancellationToken cancellationToken)
    {
        var valid = PreferenceGuard.Validate(next);
        if (!valid.Ok) return valid;
        var saved = await rules.SaveOverridesAsync(next, cancellationToken);
        if (saved.Ok) { Overrides = next; LastRejected = []; }
        return saved;
    }
}
