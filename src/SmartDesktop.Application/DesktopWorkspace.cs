using System.ComponentModel;
using SmartDesktop.Contracts;

namespace SmartDesktop.Application;

public enum WorkspacePage { Scan, Classification, Template, Preview, Result, History, Settings, Error }

public sealed record DesktopRow(string ItemId, string Name, string Category, string CategorySource,
    string Reason, string Current, string Target, string Change, string Constraint);
public sealed record ExecutionRow(string ItemId, string Name, string Target, string Actual, string Status,
    string Error, string Change);
public sealed record HistoryRow(Guid RecordId, string SavedAt, string Kind, string Availability, bool Available);
public sealed record RegionRow(string Category, string Label, string Rectangle, string Cells, string Conflict);
public sealed record LockRow(string PersistentKey, string Name, bool Locked, string Movable)
{
    public string LockedText => Locked ? "已锁定" : "未锁定";
}
public sealed record CapacityRow(string Category, string Label, int Needed, int Available, string Text, bool Shortage);
public sealed record TemplateIssueRow(string Severity, string Message);
public sealed record CategoryOption(string Id, string Label);
public sealed record ModeOption(LayoutMode Mode, string Label, bool Enabled);

/// <summary>UI-independent presentation of the phase-three workflow. Uses only the frozen interfaces.</summary>
public sealed partial class DesktopWorkspace(AppCoordinator coordinator, ISnapshotStore store,
    ITemplateStore templates, LayoutTemplate[] demoTemplates,
    WorkspacePreferences? preferences = null, ZonesAvailability? zones = null, bool mock = true,
    ISnapshotHistoryMaintenance? historyMaintenance = null) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool _busy;
    private HistoryRow? _selectedHistory;
    private DesktopRow? _selectedItem;
    private LockRow? _selectedLock;
    private RegionRow? _selectedRegion;
    private LayoutTemplate _selectedTemplate = demoTemplates[0];
    private TemplateDraft _draft = TemplateDraft.FromTemplate(demoTemplates[0]);
    private bool _restorePreview;
    private bool _preferencesLoaded;
    private bool _initialTemplateSelected;
    private string? _preferenceWarning;
    private string _selectedCategoryId = "dev";
    private string _regionCol = "0";
    private string _regionRow = "0";
    private string _regionWidth = "3";
    private string _regionHeight = "2";
    public WorkspacePage Page { get; private set; } = WorkspacePage.Scan;
    public AppState State => coordinator.State;
    public bool IsBusy => _busy;
    public string BusyText { get; private set; } = "";
    public bool HasUnknownWrite => coordinator.HasUnknownWrite;
    public bool CanScan => !IsBusy && (!HasUnknownWrite || coordinator.SupportsWriteRecovery);
    public bool CanClassify => CanScan && !HasUnknownWrite && coordinator.Source is not null;
    public bool CanPreview => CanClassify && Page == WorkspacePage.Template;
    public bool CanConfirm => !IsBusy && !HasUnknownWrite && coordinator.Plan is { Status: PlanStatus.Valid } &&
        coordinator.State is AppState.Preview or AppState.Restoring;
    public bool CanCancel => !IsBusy && coordinator.Plan is not null && !HasUnknownWrite;
    public bool CanBrowse => !IsBusy;
    public bool CanViewResult => !IsBusy && ExecutionItems.Length > 0;
    public bool CanRestore => !IsBusy && !HasUnknownWrite && SelectedHistory is { Available: true };
    public bool CanDeleteHistory => !IsBusy && !HasUnknownWrite && historyMaintenance is not null && SelectedHistory is { Available: true };
    public bool CanRecoverWrite => !IsBusy && HasUnknownWrite && coordinator.SupportsWriteRecovery;
    public bool CanShowZones => !IsBusy && coordinator.CanShowZones;
    public bool CanApplyCategory => CanClassify && SelectedItem is not null;
    public bool CanEditTemplate => !IsBusy;
    public bool CanSaveTemplate => !IsBusy && DraftIssues.All(i => !i.IsError);
    private string UnknownWriteGuidance => coordinator.SupportsWriteRecovery
        ? "执行结果未知。请先确认前次 Shell 调用已结束，再重新扫描并解除写入锁。"
        : "执行结果待确认：本会话已阻断扫描、预览与新写入。仍可查看历史和隐藏分区。";
    public string DisabledReason => IsBusy ? BusyText : HasUnknownWrite
        ? UnknownWriteGuidance
        : coordinator.Source is null ? "请先扫描桌面。"
        : coordinator.Plan is null ? "先生成有效预览，再确认；每份预览仅可执行一次。"
        : "确认后将重新扫描，并保存、复读当前快照；任一步失败都停止写入。";
    public string RestoreReason => SelectedHistory is null ? "先选择一条历史记录。" : !SelectedHistory.Available
        ? "所选记录不可用，请查看记录原因；不会使用空布局恢复。" : HasUnknownWrite
        ? DisabledReason : "先核验身份并预览；确认恢复前会另存当前布局。";
    public string Title => Page switch
    {
        WorkspacePage.Scan => mock ? "扫描演示桌面" : "扫描 Windows 桌面",
        WorkspacePage.Classification => "分类与人工修正",
        WorkspacePage.Template => "模板、区域与锁定",
        WorkspacePage.Preview => _restorePreview ? "恢复方案预览" : "整理方案预览",
        WorkspacePage.Result => "查看执行结果",
        WorkspacePage.History => "历史与布局恢复",
        WorkspacePage.Settings => "设置、规则与人工修正",
        _ => "操作提示"
    };
    public string PageHint => Page switch
    {
        WorkspacePage.Scan => mock ? "扫描合成图标，不读取真实桌面。" : "只读扫描图标与网格。整理前需预览并明确确认。",
        WorkspacePage.Classification => "人工分类会以 Manual 来源传给规划器；未知项保持原位。",
        WorkspacePage.Template => "预设或自定义模板；先保存，再生成预览并逐次确认。",
        WorkspacePage.Preview => "比较当前位置与目标位置。预览和取消都不会写入坐标。",
        WorkspacePage.Result => "图标执行与分区视觉分别报告；部分成功或未知不能当作全部成功。",
        WorkspacePage.History => mock ? "仅列出当前 Mock 会话的快照，退出后丢失。" : "快照保存在本机。恢复与删除快照分别需要确认。",
        WorkspacePage.Settings => "设置、规则与人工修正是布局输入：保存后必须重新生成预览并确认；AI 默认关闭。",
        _ => "查看具体原因与下一步。未完成的写入不会被显示为取消成功。"
    };
    public string Message { get; private set; } = "就绪。先扫描，再查看分类与布局。";
    public string ErrorCode { get; private set; } = "";
    public string TraceId { get; private set; } = "";
    public string Recovery { get; private set; } = "";
    public string ExecutionSummary { get; private set; } = "尚无执行结果";
    public string MovedSummary { get; private set; } = "尚无逐项差异";
    public string VisualSummary => coordinator.VisualState switch
    {
        VisualState.Z => mock ? "Z · 分区显示（Mock 模拟）" : "Z · 真实分区已显示",
        VisualState.P => "P · 分区准备中",
        VisualState.F => $"F · 视觉失败，已请求隐藏；{coordinator.VisualError ?? ErrorCodes.ZonesUnavailable}",
        _ => "N · 分区隐藏"
    };
    public DesktopSnapshot? Snapshot => coordinator.Source;
    public LayoutPlan? DisplayPlan { get; private set; }
    public DesktopRow[] Items { get; private set; } = [];
    public ExecutionRow[] ExecutionItems { get; private set; } = [];
    public HistoryRow[] History { get; private set; } = [];
    public string HistorySummary => History.Length == 0 ? "还没有快照。确认执行前会自动保存；取消不会产生历史。" : $"共 {History.Length} 条快照";
    public string PlanSummary { get; private set; } = "尚未生成方案";
    public string ScanSummary => Snapshot is null ? "尚未扫描" : $"{Snapshot.Items.Length} 个{(mock ? "合成" : "桌面")}图标 · {Snapshot.Grid.Columns} × {Snapshot.Grid.Rows} 格点 · {(Snapshot.CanWrite && !HasUnknownWrite ? "可规划" : "仅只读")}";
    public string Warnings => string.Join(Environment.NewLine, new[] { _preferenceWarning ?? "" }
        .Concat(Snapshot?.Warnings ?? []).Concat(DisplayPlan?.BlockingIssues ?? []).Concat(DisplayPlan?.Warnings ?? [])
        .Where(w => !string.IsNullOrWhiteSpace(w)));
    public LayoutTemplate[] Templates { get; private set; } = demoTemplates.Select(ContractJson.Clone).ToArray();
    public LayoutTemplate SelectedTemplate => _selectedTemplate;

    public Task SelectTemplateAsync(LayoutTemplate value) => Run("正在切换模板…", async () =>
    {
        if (ReferenceEquals(value, _selectedTemplate)) return;
        if (value.Mode == LayoutMode.Zones && !CanUseZones)
        {
            Fail(ErrorCodes.ZonesUnavailable, ZonesInfo, "");
            return;
        }
        _selectedTemplate = value;
        _draft = TemplateDraft.FromTemplate(value);
        if (!await InvalidateInputsCoreAsync()) return;
        Page = WorkspacePage.Template;
        Message = "模板已切换，旧预览已作废，需要重新生成并确认。";
    });

    public HistoryRow? SelectedHistory
    {
        get => _selectedHistory;
        set { _selectedHistory = value; Changed(); }
    }
    public string ConfirmLabel => (_restorePreview ? "确认恢复" : "确认整理") + (mock ? "（仅模拟）" : "");
    public string ConfirmationText => $"{ConfirmLabel}？\n\n{PlanSummary}\n将重新扫描并保存、复读{(_restorePreview ? "恢复前" : "整理前")}快照。\n" +
        (mock ? "仅改变内存合成数据，不操作真实桌面。" : "确认后将按预览移动真实桌面上的图标；不会移动磁盘文件。");

    // ---- A-04: manual classification ----
    public DesktopRow? SelectedItem
    {
        get => _selectedItem;
        set
        {
            _selectedItem = value;
            var assigned = value is null ? null : coordinator.Assignments
                .FirstOrDefault(a => a.ItemId == value.ItemId)?.CategoryId;
            if (assigned is not null) _selectedCategoryId = assigned;
            Changed();
        }
    }
    public CategoryOption[] CategoryOptions { get; } =
        [new("dev", "开发"), new("design", "设计"), new("office", "办公"), new("project", "项目")];
    public string SelectedCategoryId
    {
        get => _selectedCategoryId;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            _selectedCategoryId = value;
            var region = _draft.RegionFor(value);
            if (region is not null)
            {
                _regionCol = region.Col.ToString();
                _regionRow = region.Row.ToString();
                _regionWidth = region.Width.ToString();
                _regionHeight = region.Height.ToString();
            }
            Changed();
        }
    }
    public string ManualSummary
    {
        get
        {
            if (preferences is null) return "未配置人工分类存储；本次仅使用内置规则。";
            var rejected = preferences.LastRejected.Length;
            return $"已保存人工分类 {preferences.Overrides.Overrides.Length} 项；最近一次复核拒绝 {rejected} 项。";
        }
    }
    public string[] RejectedOverrides => preferences is null
        ? []
        : preferences.LastRejected.Select(r => $"拒绝 {r.OverrideId}：{r.Code}").ToArray();
    public string RejectedText => RejectedOverrides.Length == 0
        ? "人工分类复核未拒绝任何项。"
        : string.Join(Environment.NewLine, RejectedOverrides);

    // ---- A-05: template, regions, locks, capacity ----
    public TemplateDraft Draft => _draft;
    public string TemplateName
    {
        get => _draft.Name;
        set { if (value is not null && value != _draft.Name) { _draft.Name = value; RebuildTemplate(); } }
    }
    public string TemplateId
    {
        get => _draft.TemplateId;
        set { if (value is not null && value != _draft.TemplateId) { _draft.TemplateId = value; RebuildTemplate(); } }
    }
    public string TemplateIdText => $"模板标识：{_draft.TemplateId}";
    public string DraftSummary =>
        $"{_draft.Mode} · {_draft.CategoryOrder.Count} 个类别 · {_draft.Regions.Count} 个区域 · {_draft.LockedPersistentKeys.Count} 个锁定项";
    private readonly ModeOption[] _availableModes =
    [
        new(LayoutMode.Native, "Native · 整理图标位置", true),
        new(LayoutMode.Zones, zones?.ModeLabel ?? "Zones", true)
    ];
    private readonly ModeOption[] _unavailableModes =
    [
        new(LayoutMode.Native, "Native · 整理图标位置", true),
        new(LayoutMode.Zones, "Zones（不可用）", false)
    ];
    public ModeOption[] ModeOptions => CanUseZones ? _availableModes : _unavailableModes;
    public ModeOption? SelectedMode => ModeOptions.FirstOrDefault(m => m.Mode == _draft.Mode);
    private bool CanUseZones => (zones?.Available ?? false) &&
        (mock || Snapshot?.Grid.Display is not { } display || SupportsZones(display));
    private static bool SupportsZones(DisplayInfo display) =>
        display.MonitorCount == 1 && display.DpiX is 96 or 120 && display.DpiX == display.DpiY;
    public string ZonesInfo => !CanUseZones && zones?.Available == true
        ? "当前显示器配置不支持分区，请使用 Native。分区要求单显示器、100% 或 125% 缩放。"
        : zones?.Detail ?? "未配置分区可用性检测；建议保持 Native。";
    public string ZonesDetail => $"{zones?.ModeLabel ?? "Zones（不可用）"} · 当前视觉 {VisualSummary} · {ZonesInfo}";
    public string RegionsSummary => string.Join(Environment.NewLine,
        _draft.CategoryOrder.Select(c => _draft.RegionFor(c) is { } r
            ? $"{CategoryLabel(c)}：({r.Col}, {r.Row}) {r.Width}×{r.Height}"
            : $"{CategoryLabel(c)}：未设置区域（规划器自动选择）"));
    public RegionRow[] RegionRows { get; private set; } = [];
    public string[] CategoryRows => [.. _draft.CategoryOrder.Select(c => $"{CategoryLabel(c)}（{c}）")];
    public RegionRow? SelectedRegion
    {
        get => _selectedRegion;
        set
        {
            _selectedRegion = value;
            if (value is not null)
            {
                var region = _draft.RegionFor(value.Category);
                if (region is not null) SelectedCategoryId = value.Category;
                if (region is not null)
                {
                    _regionCol = region.Col.ToString();
                    _regionRow = region.Row.ToString();
                    _regionWidth = region.Width.ToString();
                    _regionHeight = region.Height.ToString();
                }
            }
            Changed();
        }
    }
    public string RegionCol { get => _regionCol; set { _regionCol = value ?? ""; Changed(); } }
    public string RegionRow { get => _regionRow; set { _regionRow = value ?? ""; Changed(); } }
    public string RegionWidth { get => _regionWidth; set { _regionWidth = value ?? ""; Changed(); } }
    public string RegionHeight { get => _regionHeight; set { _regionHeight = value ?? ""; Changed(); } }
    public LockRow[] LockRows { get; private set; } = [];
    public LockRow? SelectedLock
    {
        get => _selectedLock;
        set { _selectedLock = value; Changed(); }
    }
    public CapacityRow[] CapacityRows { get; private set; } = [];
    public string CapacityText => CapacityRows.Length == 0
        ? "尚无容量数据；先扫描并分类。"
        : string.Join(Environment.NewLine, CapacityRows.Select(c => c.Text));
    public TemplateIssueRow[] TemplateIssues { get; private set; } = [];
    private TemplateIssue[] DraftIssues => _draft.Validate(Snapshot?.Grid.Columns ?? 12, Snapshot?.Grid.Rows ?? 8, Snapshot);
    public string TemplateIssuesText => TemplateIssues.Length == 0
        ? "区域与锁定校验通过。"
        : string.Join(Environment.NewLine, TemplateIssues.Select(i => $"{i.Severity}：{i.Message}"));
    public bool TemplateValid => TemplateIssues.All(i => i.Severity != "错误");

    public Task ShowHomeAsync() => Run("正在返回扫描首页…", async () =>
    {
        if (coordinator.Plan is not null && !Report(await coordinator.CancelPreviewAsync())) return;
        DisplayPlan = null;
        RebuildItems();
        Page = WorkspacePage.Scan;
    });

    public Task ShowResultAsync() => Run("正在打开执行报告…", async () =>
    {
        if (coordinator.Plan is not null && !Report(await coordinator.CancelPreviewAsync())) return;
        if (ExecutionItems.Length > 0) Page = WorkspacePage.Result;
    });

    public Task ScanAsync() => Run("正在扫描桌面…", async () =>
    {
        await EnsurePreferencesLoadedAsync();
        DisplayPlan = null;
        _restorePreview = false;
        var scan = await coordinator.ScanAsync();
        RebuildItems();
        if (!Report(scan)) return;
        if (!mock && !_initialTemplateSelected)
        {
            var found = await templates.ListTemplatesAsync();
            if (!Report(found)) return;
            EdgeTemplates(found.Data!);
            ApplyPreferredTemplate();
            _initialTemplateSelected = true;
        }
        Page = WorkspacePage.Scan;
        Message = HasUnknownWrite ? UnknownWriteGuidance : Snapshot?.CanWrite == false
            ? "已完成只读扫描。当前桌面条件不允许位置写入，请查看提示。"
            : "扫描完成。下一步查看分类并可按需人工修正。";
        RebuildTemplate();
        RebuildItems();
    });

    public Task ShowClassificationAsync() => Run("正在读取分类…", async () =>
    {
        await EnsurePreferencesLoadedAsync();
        DisplayPlan = null;
        _restorePreview = false;
        if (!Report(await coordinator.ClassifyPreferencesAsync(preferences))) return;
        RebuildItems();
        Page = WorkspacePage.Classification;
        Message = "分类来源：内置规则" + (preferences is null ? "；人工修正未启用。" : "；人工修正以 Manual 来源覆盖。");
    });

    /// <summary>Applies a manual category, persists the override, then invalidates preview and zones.</summary>
    public Task ApplyCategoryAsync() => Run("正在保存人工分类…", async () =>
    {
        if (preferences is null) { Fail(ExtensionErrors.InvalidData, "未配置人工分类存储。", ""); return; }
        if (SelectedItem is null) { Fail(ExtensionErrors.InvalidData, "先在表格中选择一个图标。", ""); return; }
        var item = coordinator.Source?.Items.FirstOrDefault(i => i.ItemId == SelectedItem.ItemId);
        if (item is null) { Fail(ErrorCodes.ScanUnavailable, "当前快照中没有该图标，请重新扫描。", ""); return; }
        var saved = await preferences.SetOverrideAsync(item, SelectedCategoryId);
        if (!Report(saved)) return;
        var invalidated = await coordinator.InvalidateInputsAsync(ZoneInvalidationReason.LayoutChanged);
        if (!Report(invalidated)) return;
        if (!Report(await coordinator.ClassifyPreferencesAsync(preferences))) return;
        DisplayPlan = null;
        RebuildItems();
        Page = WorkspacePage.Classification;
        Message = $"已把 {item.DisplayName} 设为{CategoryLabel(SelectedCategoryId)}（Manual）；旧预览与分区已作废。";
    });

    public Task ClearCategoryAsync() => Run("正在清除人工分类…", async () =>
    {
        if (preferences is null) { Fail(ExtensionErrors.InvalidData, "未配置人工分类存储。", ""); return; }
        if (SelectedItem is null) { Fail(ExtensionErrors.InvalidData, "先在表格中选择一个图标。", ""); return; }
        var key = coordinator.Source?.Items.FirstOrDefault(i => i.ItemId == SelectedItem.ItemId)?.PersistentKey;
        if (key is null) { Fail(ErrorCodes.RestoreIdentityMismatch, "该图标没有持久身份，不能清除人工分类。", ""); return; }
        var cleared = await preferences.ClearOverrideAsync(key);
        if (!Report(cleared)) return;
        if (!Report(await coordinator.InvalidateInputsAsync(ZoneInvalidationReason.LayoutChanged))) return;
        if (!Report(await coordinator.ClassifyPreferencesAsync(preferences))) return;
        DisplayPlan = null;
        RebuildItems();
        Page = WorkspacePage.Classification;
        Message = "已清除人工分类；该图标回到内置规则结果，旧预览与分区已作废。";
    });

    public Task ShowTemplatesAsync() => Run("正在读取模板…", async () =>
    {
        await EnsurePreferencesLoadedAsync();
        if (!await InvalidateInputsCoreAsync()) return;
        _restorePreview = false;
        var result = await templates.ListTemplatesAsync();
        if (!Report(result)) return;
        EdgeTemplates(result.Data!);
        if (Templates.Length == 0) { Fail(ErrorCodes.StorageCorrupt, "未找到可用模板。", result.TraceId); return; }
        var same = Templates.FirstOrDefault(t => t.TemplateId == _selectedTemplate.TemplateId && t.Mode == _selectedTemplate.Mode);
        _selectedTemplate = same ?? Templates.FirstOrDefault(t => t.Mode == _selectedTemplate.Mode) ?? Templates[0];
        _draft = TemplateDraft.FromTemplate(_selectedTemplate);
        RebuildTemplate();
        RebuildItems();
        Page = WorkspacePage.Template;
        Message = "选择预设或自定义模板；保存草稿后才会进入模板列表。";
    });

    public Task PreviewAsync() => Run("正在生成布局预览…", async () =>
    {
        _restorePreview = false;
        if (Snapshot is null) { Fail(ErrorCodes.ScanUnavailable, "请先扫描。", ""); return; }
        await EnsurePreferencesLoadedAsync();
        if (!CanUseZones && _draft.Mode == LayoutMode.Zones)
        { Fail(ErrorCodes.ZonesUnavailable, ZonesInfo, ""); return; }
        var issues = DraftIssues.Where(i => i.IsError).ToArray();
        RebuildTemplate();
        if (issues.Length > 0)
        {
            ErrorCode = ExtensionErrors.InvalidData;
            Message = $"模板未通过校验，未生成预览：{string.Join("；", issues.Select(i => i.Message))}";
            Recovery = "修正区域越界、区域重叠或锁定项后，再次生成预览。";
            Changed();
            return;
        }
        var result = await coordinator.PreviewPreferencesAsync(_draft.ToTemplate(), preferences);
        DisplayPlan = coordinator.LastAttemptedPlan;
        BuildPlanSummary();
        RebuildItems();
        if (!Report(result)) return;
        Page = WorkspacePage.Preview;
        Message = "方案待确认。尚未写入图标坐标；改动任何输入都需要重新预览。";
    });

    public LayoutTemplate CaptureAiTemplate() => _draft.ToTemplate();

    public Task<Result<CategoryAssignment[]>> GetAiBaselineAsync(DesktopSnapshot snapshot, CancellationToken ct) =>
        coordinator.GetAiBaselineAsync(snapshot, preferences, ct);

    public Task PreviewAiAsync(DesktopSnapshot source, LayoutTemplate template,
        CategoryAssignment[] assignments, AiGroup[] groups) => Run("正在生成智能整理预览…", async () =>
    {
        _restorePreview = false;
        if (!CanUseZones && template.Mode == LayoutMode.Zones)
        {
            Fail(ErrorCodes.ZonesUnavailable, ZonesInfo, "");
            return;
        }
        var result = await coordinator.PreviewAcceptedAiAsync(source.SnapshotId, source.Fingerprint, template, assignments, groups);
        DisplayPlan = coordinator.LastAttemptedPlan;
        _aiCategoryLabels = groups.ToDictionary(g => g.Key, g => g.Label, StringComparer.Ordinal);
        BuildPlanSummary();
        RebuildItems();
        if (!Report(result)) return;
        Page = WorkspacePage.Preview;
        Message = "已采纳本次智能整理方案。检查布局后确认整理。";
    });

    private IReadOnlyDictionary<string, string> _aiCategoryLabels = new Dictionary<string, string>();

    public Task CancelAsync() => Run("正在清除预览…", async () =>
    {
        if (!Report(await coordinator.CancelPreviewAsync())) return;
        DisplayPlan = null;
        _restorePreview = false;
        RebuildItems();
        Page = WorkspacePage.Template;
        Message = "已取消预览，未执行位置写入。再次执行需重新预览和确认。";
    });

    public Task ConfirmAsync(bool explicitlyConfirmed) => Run("正在重新校验、备份并执行…", async () =>
    {
        // Dismissing the confirmation dialog is a cancellation, never an approval.
        if (!explicitlyConfirmed)
        {
            if (Report(await coordinator.CancelPreviewAsync()))
            {
                DisplayPlan = null;
                Page = WorkspacePage.Template;
                Message = "已取消确认，未保存快照或执行位置写入。";
                RebuildItems();
            }
            return;
        }
        var before = (Snapshot?.Items ?? []).ToDictionary(i => i.ItemId, i => i.CurrentCell);
        var result = await coordinator.ConfirmAsync(true);
        if (!Report(result)) return;
        var execution = result.Data!;
        var rows = execution.ItemResults.Select(i =>
        {
            before.TryGetValue(i.ItemId, out var origin);
            var name = Snapshot?.Items.FirstOrDefault(s => s.ItemId == i.ItemId)?.DisplayName ?? i.ItemId;
            return new ExecutionRow(i.ItemId, name, Format(i.TargetCell), Format(i.ActualCell),
                StatusLabel(i.Status), i.ErrorCode ?? "—", ChangeLabel(origin, i));
        }).ToArray();
        ExecutionItems = rows;
        var moved = rows.Count(r => r.Change.StartsWith("移动", StringComparison.Ordinal));
        var kept = rows.Count(r => r.Change == "未移动");
        MovedSummary = $"实际移动 {moved} 项 · 保留原位 {kept} 项 · 未完成 {rows.Length - moved - kept} 项";
        ExecutionSummary = $"{StatusLabel(execution.Status)} · {rows.Length} 项逐项报告 · {MovedSummary}";
        TraceId = execution.TraceId;
        Message = execution.Status switch
        {
            ExecutionStatus.Ok => mock ? "图标模拟执行成功。" : "图标执行成功。请分别查看回读坐标与视觉状态。",
            ExecutionStatus.Partial => "仅部分图标完成。请查看逐项报告，可从历史预览恢复。",
            ExecutionStatus.Failed => "图标执行失败。不会自动重复写入，可查看历史。",
            ExecutionStatus.Blocked => "本次执行被阻断，请重新扫描后预览。",
            _ => UnknownWriteGuidance
        };
        Page = WorkspacePage.Result;
        // A history read failure must not overwrite a completed execution report.
        try { await ReadHistory(preserveExecution: true); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            History = [];
            SelectedHistory = null;
            Message += " 历史读取异常；图标执行报告保持不变。";
        }
    });

    public Task ShowHistoryAsync() => Run("正在读取快照历史…", async () =>
    {
        if (coordinator.Plan is not null && !Report(await coordinator.CancelPreviewAsync())) return;
        DisplayPlan = null;
        _restorePreview = false;
        if (await ReadHistory()) Page = WorkspacePage.History;
    });

    public Task DeleteSelectedHistoryAsync(Func<HistoryRow, bool> confirm) =>
        Run("正在核验待删除快照…", async () =>
        {
            if (HasUnknownWrite || historyMaintenance is null || SelectedHistory is not { Available: true } selected)
                return;
            var record = await store.LoadSnapshotAsync(selected.RecordId);
            if (!Report(record)) return;
            if (!confirm(selected)) { Message = "已取消删除快照。"; return; }
            var deleted = await historyMaintenance.DeleteSnapshotAsync(new SnapshotDeletionRequest(
                Guid.NewGuid(), selected.RecordId, record.Data!.Checksum, true));
            if (!Report(deleted)) return;
            if (await ReadHistory()) Message = "已删除所选快照。";
        });

    public Task RecoverWriteAsync(bool confirmedTerminated) => Run("正在复核并解除写入锁…", async () =>
    {
        var unlocked = await coordinator.RecoverWriteAsync(confirmedTerminated);
        if (!Report(unlocked)) return;
        DisplayPlan = null;
        _restorePreview = false;
        RebuildItems();
        Page = WorkspacePage.Scan;
        Message = unlocked.Message;
    });

    public Task PreviewRestoreAsync() => Run("正在核验快照身份并生成恢复预览…", async () =>
    {
        if (SelectedHistory is not { Available: true } selected)
        { Fail(ErrorCodes.StorageCorrupt, RestoreReason, ""); return; }
        var result = await coordinator.PreviewRestoreAsync(selected.RecordId);
        if (!Report(result)) return;
        _restorePreview = true;
        DisplayPlan = coordinator.Plan;
        BuildPlanSummary();
        RebuildItems();
        Page = WorkspacePage.Preview;
        Message = $"已核验 {result.Data!.Matches.Length} 项身份。确认前不会恢复；确认后先备份当前布局。";
    });

    /// <summary>Pure visual show/hide: re-verified against a fresh scan, zero Shell write calls.</summary>
    public Task ShowZonesAsync() => Run("正在复核当前桌面并重新显示分区…", async () =>
    {
        var result = await coordinator.ShowZonesAsync();
        if (Report(result, keepResultPage: true)) Message = "分区已重新显示（仅视觉，未写入图标坐标）。";
    });

    public Task HideZonesAsync() => Run("正在隐藏分区…", async () =>
    {
        var result = await coordinator.HideZonesAsync();
        if (Report(result, keepResultPage: true)) Message = "分区已隐藏，未调用图标位置写入。";
    });

    /// <summary>Input edits (template/category/lock/mode) invalidate the old plan and cached zones.</summary>
    public Task InvalidateInputsAsync() => Run("正在作废旧预览与分区…", async () => await InvalidateInputsCoreAsync());

    public Task InvalidateObservationAsync() => Run("正在清除过期预览…", async () =>
    {
        var invalidated = await coordinator.InvalidateObservationAsync();
        if (!Report(invalidated)) return;
        DisplayPlan = null;
        _restorePreview = false;
        SelectedItem = null;
        RebuildItems();
        Page = WorkspacePage.Scan;
        Message = HasUnknownWrite ? UnknownWriteGuidance : invalidated.Message;
    });

    private async Task<bool> InvalidateInputsCoreAsync()
    {
        var result = await coordinator.InvalidateInputsAsync(ZoneInvalidationReason.LayoutChanged);
        DisplayPlan = null;
        RebuildTemplate();
        RebuildItems();
        if (!Report(result)) return false;
        Message = result.Message;
        return true;
    }

    // ---- template editing ----
    public Task SaveRegionAsync() => Run("正在写入区域矩形…", async () =>
    {
        if (!TryParseRegion(out var col, out var row, out var width, out var height))
        {
            ErrorCode = ExtensionErrors.InvalidData;
            Message = "区域必须填写整数列、行、宽、高（宽高需大于0）。";
            Recovery = "例如列 0、行 0、宽 3、高 2。";
            Changed();
            return;
        }
        _draft.SetRegion(SelectedCategoryId, col, row, width, height);
        await InvalidateInputsCoreAsync();
        RebuildTemplate();
        Message = $"已写入{CategoryLabel(SelectedCategoryId)}的区域 ({col}, {row}) {width}×{height}；旧预览已作废，越界或重叠见下方校验。";
    });

    public Task RemoveRegionAsync() => Run("正在移除区域…", async () =>
    {
        _draft.RemoveRegion(SelectedCategoryId);
        await InvalidateInputsCoreAsync();
        RebuildTemplate();
        Message = $"已移除{CategoryLabel(SelectedCategoryId)}的区域；规划器会自动为该类别选择矩形。";
    });

    public Task MoveCategoryAsync(int delta) => Run("正在调整类别顺序…", async () =>
    {
        if (!_draft.MoveCategory(SelectedCategoryId, delta))
        {
            Message = "类别已在顺序边界，未调整。";
            Changed();
            return;
        }
        await InvalidateInputsCoreAsync();
        RebuildTemplate();
        Message = $"已调整类别顺序：{string.Join(" → ", _draft.CategoryOrder.Select(CategoryLabel))}；旧预览已作废。";
    });

    public Task ToggleLockAsync(bool locked) => Run("正在更新图标锁定…", async () =>
    {
        if (SelectedLock is not { } row) { Fail(ExtensionErrors.InvalidData, "先在锁定列表中选中一个图标。", ""); return; }
        _draft.SetLock(row.PersistentKey, locked);
        await InvalidateInputsCoreAsync();
        RebuildTemplate();
        Message = $"{(locked ? "已锁定" : "已解锁")} {row.Name}；锁定项在规划中保持原位，旧预览已作废。";
    });

    public Task NewTemplateAsync() => Run("正在新建模板草稿…", async () =>
    {
        _draft = TemplateDraft.CreateDefault(_draft.Mode);
        await InvalidateInputsCoreAsync();
        RebuildTemplate();
        Page = WorkspacePage.Template;
        Message = "已新建模板草稿；保存后才会出现在模板列表，使用前必须重新生成预览并确认。";
    });

    public Task SaveTemplateAsync() => Run("正在保存模板…", async () =>
    {
        var issues = DraftIssues;
        RebuildTemplate();
        if (issues.Any(i => i.IsError))
        {
            ErrorCode = ExtensionErrors.InvalidData;
            Message = $"模板未保存：{string.Join("；", issues.Where(i => i.IsError).Select(i => i.Message))}";
            Recovery = "修正错误后重试；警告不阻止保存。";
            Changed();
            return;
        }
        var saved = await templates.SaveTemplateAsync(_draft.ToTemplate());
        if (!Report(saved)) return;
        var list = await templates.ListTemplatesAsync();
        if (!Report(list)) return;
        EdgeTemplates(list.Data!);
        _selectedTemplate = list.Data!.FirstOrDefault(t => t.TemplateId == _draft.TemplateId && t.Mode == _draft.Mode)
            ?? _draft.ToTemplate();
        _draft = TemplateDraft.FromTemplate(_selectedTemplate);
        await coordinator.InvalidateInputsAsync(ZoneInvalidationReason.LayoutChanged);
        DisplayPlan = null;
        RebuildTemplate();
        RebuildItems();
        Page = WorkspacePage.Template;
        Message = "模板已保存；改动输入会立即作废旧预览，使用前请重新生成并确认。";
    });

    public Task ReloadTemplatesAsync() => ShowTemplatesAsync();

    /// <summary>Switches Native/Zones. Zones requires real availability; a mode change needs a new preview.</summary>
    public Task SwitchModeAsync(LayoutMode mode) => Run("正在切换布局模式…", async () =>
    {
        if (_draft.Mode == mode)
        {
            Message = $"当前已是 {mode} 模式；改动输入后仍需重新预览。";
            Changed();
            return;
        }
        if (mode == LayoutMode.Zones && !CanUseZones)
        {
            ErrorCode = ErrorCodes.ZonesUnavailable;
            Message = ZonesInfo;
            Recovery = "当前可选择 Native 模式。";
            Changed();
            return;
        }
        if (preferences is not null)
        {
            var settings = preferences.Settings with { PreferredMode = mode };
            var saved = await preferences.SaveSettingsAsync(settings);
            if (!Report(saved)) return;
        }
        await coordinator.InvalidateInputsAsync(ZoneInvalidationReason.LayoutChanged);
        DisplayPlan = null;
        // A mode is a layout input: reuse an existing same-id template or fork the draft.
        var same = Templates.FirstOrDefault(t => t.TemplateId == _draft.TemplateId && t.Mode == mode);
        if (same is not null) { _selectedTemplate = same; _draft = TemplateDraft.FromTemplate(same); }
        else
        {
            _draft.Mode = mode;
            _draft.TemplateId = StripModeSuffix(_draft.TemplateId) + "-" + mode.ToString().ToLowerInvariant();
            _selectedTemplate = _draft.ToTemplate();
        }
        RebuildTemplate();
        RebuildItems();
        Page = WorkspacePage.Template;
        Message = $"已切换到 {mode}；必须重新生成预览并逐次确认，未调用任何坐标写入。";
    });

    /// <summary>Reads settings/overrides once; failures are warnings, never silent overwrites.</summary>
    public async Task EnsurePreferencesLoadedAsync()
    {
        if (preferences is null || _preferencesLoaded) return;
        _preferencesLoaded = true;
        var loaded = await preferences.LoadAsync();
        _preferenceWarning = loaded.Ok ? null : $"{loaded.Message}";
        if (preferences.LoadWarning is not null) _preferenceWarning = preferences.LoadWarning;
        Changed();
    }

    private void ApplyPreferredTemplate()
    {
        var saved = preferences?.Settings ?? AppSettings.Default();
        var mode = saved.PreferredMode == LayoutMode.Zones && !CanUseZones ? LayoutMode.Native : saved.PreferredMode;
        if (mode != saved.PreferredMode)
            _preferenceWarning = string.Join(" ", new[] { _preferenceWarning, ZonesInfo }.Where(text => !string.IsNullOrWhiteSpace(text)));
        _selectedTemplate = Templates.FirstOrDefault(t => t.Mode == mode && t.TemplateId == saved.PreferredTemplateId)
            ?? Templates.First(t => t.Mode == mode);
        _draft = TemplateDraft.FromTemplate(_selectedTemplate);
    }

    private void EdgeTemplates(LayoutTemplate[] stored)
    {
        var merged = new List<LayoutTemplate>(stored.Select(ContractJson.Clone));
        foreach (var demo in demoTemplates)
            if (!merged.Any(t => t.TemplateId == demo.TemplateId && t.Mode == demo.Mode))
                merged.Add(ContractJson.Clone(demo));
        Templates = [.. merged];
    }

    private void RebuildTemplate()
    {
        if (Snapshot is not null) RebuildItems();
        RegionRows = _draft.CategoryOrder.Select(category =>
        {
            var region = _draft.RegionFor(category);
            if (region is null) return new RegionRow(category, CategoryLabel(category), "未设置", "0", "警告：将自动选择矩形");
            var cells = region.Width * region.Height;
            return new RegionRow(category, CategoryLabel(category), $"({region.Col}, {region.Row}) {region.Width}×{region.Height}",
                $"{cells} 格", ConflictFor(region));
        }).ToArray();

        LockRows = Snapshot?.Items.Select(item => new LockRow(item.PersistentKey ?? "",
            item.DisplayName, item.PersistentKey is not null && _draft.IsLocked(item.PersistentKey),
            item.Movable ? "可移动" : "不可移动")).ToArray() ?? [];

        CapacityRows = _draft.CategoryOrder.Select(category =>
        {
            var needed = coordinator.Assignments.Count(a => string.Equals(a.CategoryId, category, StringComparison.Ordinal));
            var region = _draft.RegionFor(category);
            var available = region is null ? (Snapshot?.Grid.Columns ?? 0) * (Snapshot?.Grid.Rows ?? 0) : region.Width * region.Height;
            var shortage = available > 0 && needed > available;
            return new CapacityRow(category, CategoryLabel(category), needed, available,
                shortage ? $"容量不足：类别 {CategoryLabel(category)} 需 {needed} 格，区域 {available} 格"
                    : $"{CategoryLabel(category)}：需 {needed} 格 / 区域 {available} 格", shortage);
        }).ToArray();

        TemplateIssues = DraftIssues.Select(i => new TemplateIssueRow(i.Severity, i.Message)).ToArray();
        Changed();
    }

    private string ConflictFor(Region region)
    {
        if (Snapshot is not null && (region.Col < 0 || region.Row < 0 ||
            region.Col + region.Width > Snapshot.Grid.Columns || region.Row + region.Height > Snapshot.Grid.Rows))
            return "越界";
        foreach (var other in _draft.Regions)
        {
            if (ReferenceEquals(other, region) || other.CategoryId == region.CategoryId) continue;
            if (region.Col < other.Col + other.Width && other.Col < region.Col + region.Width &&
                region.Row < other.Row + other.Height && other.Row < region.Row + region.Height)
                return $"与{CategoryLabel(other.CategoryId)}重叠";
        }
        return "—";
    }

    private bool TryParseRegion(out int col, out int row, out int width, out int height)
    {
        col = row = width = height = 0;
        return int.TryParse(_regionCol, out col) && int.TryParse(_regionRow, out row) &&
            int.TryParse(_regionWidth, out width) && int.TryParse(_regionHeight, out height) &&
            col >= 0 && row >= 0 && width > 0 && height > 0;
    }

    private static string StripModeSuffix(string id)
    {
        foreach (var suffix in new[] { "-native", "-zones" })
            if (id.EndsWith(suffix, StringComparison.Ordinal)) return id[..^suffix.Length];
        return id;
    }

    private async Task<bool> ReadHistory(bool preserveExecution = false)
    {
        var result = await store.ListSnapshotsAsync();
        SelectedHistory = null;
        if (!result.Ok || result.Data is null)
        {
            History = [];
            if (preserveExecution) Message += $" 历史读取失败：{result.Code}；图标结果保持不变。";
            else Report(result);
            return false;
        }
        History = result.Data.Select(s => new HistoryRow(s.RecordId,
            s.SavedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz"), s.Kind switch
            { SnapshotKind.PreArrange => "整理前备份", SnapshotKind.PreRestore => "恢复前备份", _ => "手动快照" },
            s.Available ? "可预览恢复" : $"不可用：{s.UnavailableReason ?? "原因未知"}", s.Available)).ToArray();
        return true;
    }

    private bool Report<T>(Result<T> result, bool keepResultPage = false)
    {
        ErrorCode = result.Ok ? "" : result.Code;
        TraceId = result.TraceId;
        if (result.Ok && result.Data is not null) return true;
        Fail(result.Code, result.Message, result.TraceId, keepResultPage);
        return false;
    }

    private void Fail(string code, string message, string trace, bool keepResultPage = false)
    {
        ErrorCode = code;
        TraceId = trace;
        Message = message;
        Recovery = code switch
        {
            ErrorCodes.PlanStale => "预览后桌面已变化。重新扫描，再生成并确认新方案。",
            ErrorCodes.SnapshotSaveFailed => "备份保存或复读未通过，未发起新的坐标写入。可返回历史或重新扫描。",
            ErrorCodes.PlanBlocked => "方案不满足约束，不能确认。查看下方阻断原因，返回模板或重新扫描。",
            ErrorCodes.RestoreIdentityMismatch or ErrorCodes.RestoreConflict => "历史身份或显示环境不兼容，未发起恢复。请重新扫描并创建新布局。",
            ErrorCodes.ExecutionUnknown => UnknownWriteGuidance,
            ErrorCodes.StorageCorrupt => "记录或模板不可用。不会用空数据恢复；可返回历史选择其他记录。",
            ErrorCodes.ZonesUnavailable => "仅视觉功能失败，图标执行结果保持不变；可继续使用 Native。",
            ErrorCodes.Cancelled => "写入前操作已取消；需要重新预览和确认。",
            ExtensionErrors.InvalidData => "修正输入后重试；不会用无效输入生成预览或保存。",
            ExtensionErrors.SettingsSaveFailed or ExtensionErrors.SettingsLoadFailed =>
                "设置写入或读取失败：已保留原值并显示原因；修正后可重试，临时修改不会被当作已保存。",
            ExtensionErrors.RulesSaveFailed or ExtensionErrors.RulesLoadFailed =>
                "规则或人工分类写入失败：内存中保留旧值，重启后仍读取已持久化的版本。",
            _ => "操作没有获得成功结果。查看错误码，返回历史或重新扫描。"
        };
        if (!keepResultPage || Page != WorkspacePage.Result) Page = WorkspacePage.Error;
    }

    /// <summary>Per-item diff between the recorded origin cell and the shell's reported actual cell.</summary>
    private static string ChangeLabel(Cell? origin, ItemExecutionResult result)
    {
        if (result.Status != ExecutionStatus.Ok) return $"未完成（{StatusLabel(result.Status)}）";
        if (origin is null || result.ActualCell is null) return "位置未知";
        return origin == result.ActualCell ? "未移动" : $"移动 {Format(origin)} → {Format(result.ActualCell)}";
    }

    private void RebuildItems()
    {
        Items = Snapshot?.Items.Select(item =>
        {
            var assignment = coordinator.Assignments.FirstOrDefault(a => a.ItemId == item.ItemId);
            var target = DisplayPlan?.TargetCells.FirstOrDefault(t => t.ItemId == item.ItemId)?.Cell;
            var locked = (DisplayPlan?.LockedPersistentKeys ?? [.. _draft.LockedPersistentKeys]).Contains(item.PersistentKey, StringComparer.Ordinal);
            return new DesktopRow(item.ItemId, item.DisplayName,
                assignment is not null && _aiCategoryLabels.TryGetValue(assignment.CategoryId, out var aiLabel)
                    ? aiLabel : CategoryLabel(assignment?.CategoryId),
                assignment?.Source.ToString() ?? "尚未分类", assignment?.Reason ?? "查看分类后显示来源与理由。",
                Format(item.CurrentCell), target is null ? "—" : Format(target),
                target is null ? "待预览" : target == item.CurrentCell ? "保留原位" : "拟移动",
                locked ? "锁定" : !item.Movable ? "不可移动" : "可移动");
        }).ToArray() ?? [];
    }

    private void BuildPlanSummary()
    {
        if (DisplayPlan is null || Snapshot is null) { PlanSummary = "无可用方案"; return; }
        var count = DisplayPlan.TargetCells.Count(t => Snapshot.Items.Any(i => i.ItemId == t.ItemId && i.CurrentCell != t.Cell));
        PlanSummary = $"{DisplayPlan.Mode} · 拟移动 {count} 项 / 共 {Snapshot.Items.Length} 项 · {(DisplayPlan.Status == PlanStatus.Valid ? "静态校验有效" : "已阻断")}";
    }

    private async Task Run(string label, Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        BusyText = label;
        ErrorCode = "";
        Changed();
        try { await action(); }
        catch (OperationCanceledException) { Fail(ErrorCodes.Cancelled, "写入前操作已取消。", ""); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { Fail(HasUnknownWrite ? ErrorCodes.ExecutionUnknown : "APPLICATION_ERROR", $"操作未完成（{ex.GetType().Name}）。", ""); }
        finally { _busy = false; BusyText = ""; Changed(); }
    }

    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    public static string Format(Cell? cell) => cell is null ? "未知" : $"({cell.Col}, {cell.Row})";
    public static string CategoryLabel(string? id) => id switch
    { "dev" => "开发", "design" => "设计", "office" => "办公", "project" => "项目", null or "unclassified" => "待分类", _ => id };
    public static string StatusLabel(ExecutionStatus status) => status switch
    {
        ExecutionStatus.Ok => "ok · 成功", ExecutionStatus.Partial => "partial · 部分成功",
        ExecutionStatus.Failed => "failed · 失败", ExecutionStatus.Blocked => "blocked · 已阻断",
        _ => "unknown · 结果待确认"
    };
}
