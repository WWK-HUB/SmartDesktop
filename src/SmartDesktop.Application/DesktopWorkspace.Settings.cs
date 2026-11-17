using SmartDesktop.Contracts;

namespace SmartDesktop.Application;

public sealed record RuleRow(Guid RuleId, string Category, string CategoryLabel, string Match,
    string Pattern, string Priority, string EnabledText, string Source)
{
    public string Summary => $"{CategoryLabel} · {Match} · {Pattern} · 优先级 {Priority} · {EnabledText}";
}

public sealed record OverrideRow(Guid OverrideId, string PersistentKey, string Name, string Category,
    string CategoryLabel)
{
    public string Summary => $"{Name}（{PersistentKey}）→ {CategoryLabel}";
}

public sealed record MatchOption(RuleMatchKind Kind, string Label);

/// <summary>A-07: persisted settings, user rules and manual overrides with explicit save/load feedback.</summary>
public sealed partial class DesktopWorkspace
{
    private RuleRow? _selectedRule;
    private OverrideRow? _selectedOverride;
    private string _ruleCategoryId = "design";
    private RuleMatchKind _ruleMatchKind = RuleMatchKind.Keyword;
    private string _rulePattern = "";
    private string _rulePriority = "100";
    private bool _ruleEnabled = true;
    private string _settingsFeedback = "设置尚未修改。保存只影响下一次预览，不会自动扫描或整理桌面。";
    private LayoutTemplate? _preferredTemplate;

    public bool HasPreferences => preferences is not null;
    public bool CanEditSettings => !IsBusy && !HasUnknownWrite && preferences is not null;
    public string PersistenceLabel => preferences?.PersistenceLabel ?? "本组合未配置偏好存储，规则不落盘。";
    public string SettingsFeedback => _settingsFeedback;
    public string AiStatus => "AI 已关闭（默认；本阶段不提供启用入口，也不会把文件名或路径发送给模型）。";
    public string RulesSummary => preferences is null
        ? "未配置规则存储。"
        : $"已保存规则 {preferences.Rules.Rules.Length} 条（启用 {preferences.Rules.Rules.Count(r => r.Enabled)} 条）；人工分类 {preferences.Overrides.Overrides.Length} 项。";
    public string SettingsSummary => preferences is null
        ? "未配置偏好存储。" : $"首选模式 {preferences.PendingSettings.PreferredMode} · 首选模板 {preferences.PendingSettings.PreferredTemplateId ?? "未指定"} · 有效布局时显示分区 {(preferences.PendingSettings.ShowZonesWhenValid ? "开" : "关")}{(preferences.HasUnsavedSettings ? " · 有未保存改动" : "")}";

    public bool ShowZonesWhenValid
    {
        get => preferences?.PendingSettings.ShowZonesWhenValid ?? false;
        set
        {
            if (preferences is null || value == preferences.PendingSettings.ShowZonesWhenValid) return;
            preferences.PendingSettings = preferences.PendingSettings with { ShowZonesWhenValid = value };
            _settingsFeedback = value
                ? "分区显示偏好改为开（未保存）；只影响已确认有效布局的视觉显示，仍不会写入坐标。"
                : "分区显示偏好改为关（未保存）；只影响视觉显示。";
            Changed();
        }
    }

    public LayoutTemplate[] PreferredTemplateOptions => Templates;
    public LayoutTemplate? PreferredTemplate
    {
        get => _preferredTemplate ?? Templates.FirstOrDefault(t => t.TemplateId == preferences?.PendingSettings.PreferredTemplateId)
            ?? SelectedTemplate;
        set
        {
            _preferredTemplate = value;
            _settingsFeedback = value is null ? "未选择首选模板。" : $"首选模板改为 {value.Name}（{value.Mode}）（未保存）；保存后不会自动生成预览。";
            Changed();
        }
    }

    // ---- user rules ----
    public MatchOption[] RuleMatchOptions { get; } =
        [new(RuleMatchKind.ExactName, "精确名称"), new(RuleMatchKind.Keyword, "包含关键字"), new(RuleMatchKind.Extension, "文件扩展名")];

    public string RuleCategoryId
    {
        get => _ruleCategoryId;
        set { if (!string.IsNullOrWhiteSpace(value)) { _ruleCategoryId = value; Changed(); } }
    }
    public RuleMatchKind SelectedRuleMatchKind
    {
        get => _ruleMatchKind;
        set { _ruleMatchKind = value; Changed(); }
    }
    public string RulePattern
    {
        get => _rulePattern;
        set { _rulePattern = value ?? ""; Changed(); }
    }
    public string RulePriority
    {
        get => _rulePriority;
        set { _rulePriority = value ?? ""; Changed(); }
    }
    public bool RuleEnabled
    {
        get => _ruleEnabled;
        set { _ruleEnabled = value; Changed(); }
    }

    public RuleRow[] RuleRows => preferences?.Rules.Rules
        .OrderBy(r => r.CategoryId, StringComparer.Ordinal).ThenByDescending(r => r.Priority)
        .Select(r => new RuleRow(r.RuleId, r.CategoryId, CategoryLabel(r.CategoryId),
            RuleMatchOptions.FirstOrDefault(o => o.Kind == r.MatchKind)?.Label ?? r.MatchKind.ToString(), r.Pattern, r.Priority.ToString(),
            r.Enabled ? "启用" : "停用", "用户规则")).ToArray() ?? [];

    public RuleRow? SelectedRule
    {
        get => _selectedRule;
        set
        {
            _selectedRule = value;
            if (value is not null)
            {
                _ruleCategoryId = value.Category;
                _ruleMatchKind = preferences?.Rules.Rules.FirstOrDefault(r => r.RuleId == value.RuleId)?.MatchKind ?? RuleMatchKind.Keyword;
                _rulePattern = value.Pattern;
                _rulePriority = value.Priority;
                _ruleEnabled = preferences?.Rules.Rules.FirstOrDefault(r => r.RuleId == value.RuleId)?.Enabled ?? true;
                _settingsFeedback = $"已载入规则 {value.Summary}；修改后保存才会影响下一次分类。";
            }
            Changed();
        }
    }

    public OverrideRow[] OverrideRows => preferences?.Overrides.Overrides.Select(o => new OverrideRow(o.OverrideId,
        o.PersistentKey, Snapshot?.Items.FirstOrDefault(i => i.PersistentKey == o.PersistentKey)?.DisplayName ?? "（当前桌面未见）",
        o.CategoryId, CategoryLabel(o.CategoryId))).ToArray() ?? [];
    public OverrideRow? SelectedOverride
    {
        get => _selectedOverride;
        set { _selectedOverride = value; Changed(); }
    }

    public Task ShowSettingsAsync() => Run("正在读取设置与规则…", async () =>
    {
        await EnsurePreferencesLoadedAsync();
        RebuildSettings();
        Page = WorkspacePage.Settings;
        _settingsFeedback = preferences?.LoadWarning ?? _settingsFeedback;
        Message = $"设置来自 {PersistenceLabel}；修改不会触发后台整理，也不会绕过确认。";
    });

    /// <summary>Saves mode/template/show-zones preferences. A save failure keeps the old values and says so.</summary>
    public Task SaveSettingsAsync() => Run("正在保存设置…", async () =>
    {
        if (preferences is null) { Fail(ExtensionErrors.SettingsSaveFailed, "本组合未配置设置存储。", ""); return; }
        var template = PreferredTemplate;
        var next = preferences.PendingSettings with
        {
            PreferredTemplateId = template?.TemplateId ?? preferences.PendingSettings.PreferredTemplateId,
        };
        if (template is not null && template.Mode != next.PreferredMode)
            next = next with { PreferredMode = template.Mode };

        var saved = await preferences.SaveSettingsAsync(next);
        if (!saved.Ok)
        {
            _settingsFeedback = $"设置未保存：{saved.Code} · {saved.Message}（界面继续显示上次已保存值）";
            Fail(saved.Code, saved.Message, saved.TraceId);
            return;
        }
        _preferredTemplate = null;
        await coordinator.InvalidateInputsAsync(ZoneInvalidationReason.LayoutChanged);
        DisplayPlan = null;
        RebuildSettings();
        RebuildItems();
        Page = WorkspacePage.Settings;
        Message = $"设置已保存到 {preferences.PersistenceLabel}；旧预览已作废，需要重新生成并确认。";
        _settingsFeedback = "已保存；未自动扫描或整理桌面，下一次预览才会使用新设置。";
        Changed();
    });

    public Task AddRuleAsync() => SaveRuleAsync(null);
    public Task UpdateRuleAsync() => SaveRuleAsync(_selectedRule?.RuleId);
    public Task RemoveRuleAsync() => Run("正在删除规则…", async () =>
    {
        if (preferences is null || _selectedRule is null)
        {
            _settingsFeedback = "先在规则列表中选择一条规则。";
            Changed();
            return;
        }
        var saved = await preferences.RemoveRuleAsync(_selectedRule.RuleId);
        if (!saved.Ok) { _settingsFeedback = $"规则未删除：{saved.Code} · {saved.Message}"; RebuildSettings(); return; }
        _selectedRule = null;
        await RefreshClassificationAsync();
        RebuildSettings();
        Page = WorkspacePage.Settings;
        Message = "规则已删除；旧预览已作废，需要重新生成并确认。";
        _settingsFeedback = "规则已删除；下一次分类与预览使用剩余规则。";
        Changed();
    });

    private Task SaveRuleAsync(Guid? ruleId) => Run("正在保存规则…", async () =>
    {
        if (preferences is null) { Fail(ExtensionErrors.RulesSaveFailed, "本组合未配置规则存储。", ""); return; }
        if (!int.TryParse(_rulePriority, out var priority))
        {
            _settingsFeedback = "优先级必须是 -1000 到 1000 之间的整数。";
            Changed();
            return;
        }
        var saved = await preferences.AddOrUpdateRuleAsync(ruleId, _ruleCategoryId, _ruleMatchKind,
            _rulePattern, priority, _ruleEnabled);
        if (!saved.Ok)
        {
            _settingsFeedback = $"规则未保存：{saved.Code} · {saved.Message}（列表仍显示已持久化的版本）";
            RebuildSettings();
            return;
        }
        _selectedRule = null;
        await RefreshClassificationAsync();
        RebuildSettings();
        Page = WorkspacePage.Settings;
        Message = "规则已保存；下一次分类会按人工覆盖 > 用户规则 > 内置规则生效，旧预览已作废。";
        _settingsFeedback = "规则已保存；不会自动整理桌面。";
        Changed();
    });

    public Task RemoveOverrideAsync() => Run("正在撤销人工分类…", async () =>
    {
        if (preferences is null || _selectedOverride is null)
        {
            _settingsFeedback = "先在人工分类列表中选择一项。";
            Changed();
            return;
        }
        var saved = await preferences.ClearOverrideAsync(_selectedOverride.PersistentKey);
        if (!saved.Ok) { _settingsFeedback = $"人工分类未撤销：{saved.Code} · {saved.Message}"; RebuildSettings(); return; }
        _selectedOverride = null;
        await RefreshClassificationAsync();
        RebuildSettings();
        Page = WorkspacePage.Settings;
        Message = "人工分类已撤销；旧预览已作废，重新分类后需重新确认。";
        _settingsFeedback = "已撤销；下一次分类回落到规则或内置分类。";
        Changed();
    });

    public Task ReloadPreferencesAsync() => Run("正在重新读取设置与规则…", async () =>
    {
        if (preferences is null) { Fail(ExtensionErrors.SettingsLoadFailed, "本组合未配置偏好存储。", ""); return; }
        var loaded = await preferences.LoadAsync();
        _settingsFeedback = loaded.Ok ? "已重新读取设置与规则。" : $"读取失败：{loaded.Code} · {loaded.Message}";
        await RefreshClassificationAsync();
        RebuildSettings();
        Page = WorkspacePage.Settings;
        Message = preferences.LoadWarning ?? "已重新读取设置、规则与人工分类。";
    });

    /// <summary>Re-classifies with the current overrides and rules so the UI never shows stale sources.</summary>
    private async Task RefreshClassificationAsync()
    {
        await coordinator.InvalidateInputsAsync(ZoneInvalidationReason.LayoutChanged);
        DisplayPlan = null;
        RebuildSettings();
        if (coordinator.Source is null) { RebuildItems(); return; }
        var resolved = preferences?.ResolveAssignments(coordinator.Source);
        if (resolved is { Ok: false }) { _settingsFeedback = $"{_settingsFeedback} 人工分类复核失败：{resolved.Message}"; }
        await coordinator.ClassifyAsync(resolved?.Data ?? [], CurrentOptions);
        RebuildItems();
    }

    private void RebuildSettings()
    {
        if (_preferredTemplate is not null && !Templates.Contains(_preferredTemplate))
            _preferredTemplate = null;
        RebuildTemplate();
        Changed();
    }
}
