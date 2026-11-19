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
    public static ZonesAvailability RealOverlay() => new(true, false,
        "真实分区支持单显示器的 100% 或 125% 缩放。只有核验成功的布局才可显示。");

    public string ModeLabel => Available ? $"Zones（{(MockVisualization ? "Mock 模拟" : "真实")}）" : "Zones（不可用）";
}

/// <summary>Settings, rules and manual-override persistence with explicit load/save failures. Preferences never grant writes.</summary>
public sealed class WorkspacePreferences(IUserRuleStore rules, ISettingsStore settings, string? persistenceLabel = null)
{
    public const int MaxRules = 1000;

    /// <summary>Honest description of where preferences are stored in this composition.</summary>
    public string PersistenceLabel { get; } = persistenceLabel ?? "本次会话内存（Mock，关闭后丢失、不跨重启）";

    public AppSettings Settings { get; private set; } = AppSettings.Default();

    /// <summary>Unsaved edits; only <see cref="SaveSettingsAsync"/> promotes them to <see cref="Settings"/>.</summary>
    public AppSettings PendingSettings { get; set; } = AppSettings.Default();
    public bool HasUnsavedSettings => !Settings.Equals(PendingSettings);
    public UserRuleSet Rules { get; private set; } = new(ExtensionVersion.Schema, []);
    public ManualOverrideSet Overrides { get; private set; } = new(ExtensionVersion.Schema, []);
    public OverrideRejection[] LastRejected { get; private set; } = [];
    internal void SetRejected(OverrideRejection[] rejected) => LastRejected = rejected;
    public string? LoadWarning { get; private set; }

    /// <summary>True once a real (non-mock) preferences store answered a save in this session.</summary>
    public bool LastSavePersisted { get; private set; }

    public async Task<Result<Unit>> LoadAsync(CancellationToken cancellationToken = default)
    {
        LoadWarning = null;
        var loaded = await settings.LoadSettingsAsync(cancellationToken);
        if (loaded.Ok && loaded.Data is not null) { Settings = loaded.Data.Settings; PendingSettings = Settings; }
        else
        {
            PendingSettings = Settings = AppSettings.Default();
            LoadWarning = $"设置读取失败（{loaded.Code}），本次使用安全默认值且不覆盖原数据。";
        }

        var loadedRules = await rules.LoadRulesAsync(cancellationToken);
        if (loadedRules.Ok && loadedRules.Data is not null) Rules = loadedRules.Data;
        else
        {
            Rules = new(ExtensionVersion.Schema, []);
            LoadWarning = $"{LoadWarning} 分类规则读取失败（{loadedRules.Code}），本次从空规则集开始且不覆盖原数据。".Trim();
        }

        var overrides = await rules.LoadOverridesAsync(cancellationToken);
        if (overrides.Ok && overrides.Data is not null) Overrides = overrides.Data;
        else
        {
            Overrides = new(ExtensionVersion.Schema, []);
            LoadWarning = $"{LoadWarning} 人工分类读取失败（{overrides.Code}），本次从空集合开始且不覆盖原数据。".Trim();
        }
        return Result<Unit>.Success(new Unit(), LoadWarning ?? "偏好、规则与人工分类已读取。");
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
        if (saved.Ok) { Settings = value; PendingSettings = value; LastSavePersisted = true; }
        return saved;
    }

    /// <summary>Adds or replaces one rule. Rules never move icons by themselves; the next preview uses them.</summary>
    public async Task<Result<Unit>> AddOrUpdateRuleAsync(Guid? ruleId, string categoryId, RuleMatchKind kind,
        string pattern, int priority, bool enabled, CancellationToken cancellationToken = default)
    {
        var trimmed = pattern?.Trim() ?? "";
        if (!PreferenceGuard.Identifier(categoryId))
            return Result<Unit>.Failure(ExtensionErrors.InvalidData, "类别标识无效。");
        if (!Enum.IsDefined(kind))
            return Result<Unit>.Failure(ExtensionErrors.InvalidData, "匹配方式无效。");
        if (trimmed.Length is 0 or > 256)
            return Result<Unit>.Failure(ExtensionErrors.InvalidData, "匹配内容需为 1–256 个字符。");
        if (Rules.Rules.Length >= MaxRules && ruleId is null)
            return Result<Unit>.Failure(ExtensionErrors.InvalidData, $"最多保存 {MaxRules} 条规则。");

        var id = ruleId is { } existingId && existingId != Guid.Empty ? existingId : Guid.NewGuid();
        var entry = new UserClassificationRule(id, categoryId, kind, trimmed, priority, enabled);
        var duplicated = Rules.Rules.Any(r => r.RuleId != id && r.CategoryId == categoryId &&
            r.MatchKind == kind && string.Equals(r.Pattern, trimmed, StringComparison.OrdinalIgnoreCase));
        if (duplicated)
            return Result<Unit>.Failure(ExtensionErrors.InvalidData, "同一类别下已有完全相同的匹配规则。");

        var next = new UserRuleSet(ExtensionVersion.Schema,
            [.. Rules.Rules.Where(r => r.RuleId != id), entry]);
        return await CommitRulesAsync(next, cancellationToken);
    }

    public Task<Result<Unit>> RemoveRuleAsync(Guid ruleId, CancellationToken cancellationToken = default) =>
        CommitRulesAsync(new UserRuleSet(ExtensionVersion.Schema, [.. Rules.Rules.Where(r => r.RuleId != ruleId)]),
            cancellationToken);

    public async Task<Result<Unit>> SaveRulesAsync(UserRuleSet next, CancellationToken cancellationToken = default)
    {
        var valid = ValidateRules(next);
        if (!valid.Ok) return valid;
        return await CommitRulesAsync(next, cancellationToken);
    }

    public static Result<Unit> ValidateRules(UserRuleSet set)
    {
        if (set.SchemaVersion != ExtensionVersion.Schema)
            return Result<Unit>.Failure(ExtensionErrors.UnsupportedVersion, "规则版本不受支持。");
        if (set.Rules.Length > MaxRules)
            return Result<Unit>.Failure(ExtensionErrors.InvalidData, $"最多保存 {MaxRules} 条规则。");
        var ids = new HashSet<Guid>();
        foreach (var rule in set.Rules)
        {
            if (rule.RuleId == Guid.Empty) return Result<Unit>.Failure(ExtensionErrors.InvalidData, "规则标识为空。");
            if (!ids.Add(rule.RuleId)) return Result<Unit>.Failure(ExtensionErrors.InvalidData, "规则标识重复。");
            if (!PreferenceGuard.Identifier(rule.CategoryId))
                return Result<Unit>.Failure(ExtensionErrors.InvalidData, "规则类别无效。");
            if (!Enum.IsDefined(rule.MatchKind))
                return Result<Unit>.Failure(ExtensionErrors.InvalidData, "规则匹配方式无效。");
            if (string.IsNullOrWhiteSpace(rule.Pattern) || rule.Pattern.Length > 256)
                return Result<Unit>.Failure(ExtensionErrors.InvalidData, "规则匹配内容需为 1–256 个字符。");
        }
        return Result<Unit>.Success(new Unit(), "规则集有效。");
    }

    private async Task<Result<Unit>> CommitRulesAsync(UserRuleSet next, CancellationToken cancellationToken)
    {
        var valid = ValidateRules(next);
        if (!valid.Ok) return valid;
        var saved = await rules.SaveRulesAsync(next, cancellationToken);
        if (saved.Ok) { Rules = next; LastSavePersisted = true; }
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
