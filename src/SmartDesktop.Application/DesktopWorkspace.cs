using System.ComponentModel;
using SmartDesktop.Contracts;

namespace SmartDesktop.Application;

public enum WorkspacePage { Scan, Classification, Template, Preview, Result, History, Error }

public sealed record DesktopRow(string ItemId, string Name, string Category, string CategorySource,
    string Reason, string Current, string Target, string Change, string Constraint);
public sealed record ExecutionRow(string ItemId, string Name, string Target, string Actual, string Status, string Error);
public sealed record HistoryRow(Guid RecordId, string SavedAt, string Kind, string Availability, bool Available);

/// <summary>UI-independent presentation of the phase-one workflow. Uses only the frozen interfaces.</summary>
public sealed class DesktopWorkspace(AppCoordinator coordinator, ISnapshotStore store,
    ITemplateStore templates, LayoutTemplate[] demoTemplates) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool _busy;
    private HistoryRow? _selectedHistory;
    private LayoutTemplate _selectedTemplate = demoTemplates[0];
    private bool _restorePreview;
    public WorkspacePage Page { get; private set; } = WorkspacePage.Scan;
    public AppState State => coordinator.State;
    public bool IsBusy => _busy;
    public string BusyText { get; private set; } = "";
    public bool HasUnknownWrite => coordinator.HasUnknownWrite;
    public bool CanScan => !IsBusy && !HasUnknownWrite;
    public bool CanClassify => CanScan && coordinator.Source is not null;
    public bool CanPreview => CanClassify && Page == WorkspacePage.Template;
    public bool CanConfirm => !IsBusy && !HasUnknownWrite && coordinator.Plan is { Status: PlanStatus.Valid } &&
        coordinator.State is AppState.Preview or AppState.Restoring;
    public bool CanCancel => !IsBusy && coordinator.Plan is not null && !HasUnknownWrite;
    public bool CanBrowse => !IsBusy;
    public bool CanViewResult => !IsBusy && ExecutionItems.Length > 0;
    public bool CanRestore => CanScan && SelectedHistory is { Available: true };
    public string DisabledReason => IsBusy ? BusyText : HasUnknownWrite
        ? "执行结果待确认：本会话已阻断扫描、预览与新写入。仍可查看历史和隐藏分区；本阶段没有解锁入口。"
        : coordinator.Source is null ? "请先扫描演示桌面。"
        : coordinator.Plan is null ? "先生成有效预览，再确认；每份预览仅可执行一次。"
        : "确认后将重新扫描，并保存、复读当前快照；任一步失败都停止写入。";
    public string RestoreReason => SelectedHistory is null ? "先选择一条历史记录。" : !SelectedHistory.Available
        ? "所选记录不可用，请查看记录原因；不会使用空布局恢复。" : HasUnknownWrite
        ? DisabledReason : "先核验身份并预览；确认恢复前会另存当前布局。";
    public string Title => Page switch
    {
        WorkspacePage.Scan => "扫描演示桌面",
        WorkspacePage.Classification => "查看分类",
        WorkspacePage.Template => "选择布局模板",
        WorkspacePage.Preview => _restorePreview ? "恢复方案预览" : "整理方案预览",
        WorkspacePage.Result => "查看执行结果",
        WorkspacePage.History => "历史与布局恢复",
        _ => "操作提示"
    };
    public string PageHint => Page switch
    {
        WorkspacePage.Scan => "从8个合成图标开始。扫描不会读取真实桌面。",
        WorkspacePage.Classification => "本阶段展示固定Mock分类及理由；人工修正后续实现。",
        WorkspacePage.Template => "仅提供已合并的演示模板。自定义区域、规则与设置后续实现。",
        WorkspacePage.Preview => "比较当前位置与目标位置。预览和取消都不会写入坐标。",
        WorkspacePage.Result => "图标执行与分区视觉分别报告；部分成功或未知不能当作全部成功。",
        WorkspacePage.History => "仅列出当前Mock会话中的快照，退出后丢失。恢复需要再次确认。",
        _ => "查看具体原因与下一步。未完成的写入不会被显示为取消成功。"
    };
    public string Message { get; private set; } = "就绪。先扫描，再查看分类与布局。";
    public string ErrorCode { get; private set; } = "";
    public string TraceId { get; private set; } = "";
    public string Recovery { get; private set; } = "";
    public string ExecutionSummary { get; private set; } = "尚无执行结果";
    public string VisualSummary => coordinator.VisualState switch
    {
        VisualState.Z => "Z · 分区显示（仅模拟）",
        VisualState.P => "P · 分区准备中（仅模拟）",
        VisualState.F => $"F · 视觉失败，已请求隐藏；{coordinator.VisualError ?? ErrorCodes.ZonesUnavailable}",
        _ => "N · 分区隐藏"
    };
    public DesktopSnapshot? Snapshot => coordinator.Source;
    public LayoutPlan? DisplayPlan { get; private set; }
    public DesktopRow[] Items { get; private set; } = [];
    public ExecutionRow[] ExecutionItems { get; private set; } = [];
    public HistoryRow[] History { get; private set; } = [];
    public string HistorySummary => History.Length == 0 ? "还没有快照。确认执行前会自动保存；取消不会产生历史。" : $"本会话共 {History.Length} 条快照";
    public string PlanSummary { get; private set; } = "尚未生成方案";
    public string ScanSummary => Snapshot is null ? "尚未扫描" : $"{Snapshot.Items.Length} 个合成图标 · {Snapshot.Grid.Columns} × {Snapshot.Grid.Rows} 格点 · {(Snapshot.CanWrite ? "可模拟规划" : "仅只读")} ";
    public string Warnings => string.Join(Environment.NewLine, (Snapshot?.Warnings ?? [])
        .Concat(DisplayPlan?.BlockingIssues ?? []).Concat(DisplayPlan?.Warnings ?? []));
    public LayoutTemplate[] Templates { get; private set; } = demoTemplates.Select(ContractJson.Clone).ToArray();
    public LayoutTemplate SelectedTemplate
    {
        get => _selectedTemplate;
        set { if (value is not null) { _selectedTemplate = value; Changed(); } }
    }
    public HistoryRow? SelectedHistory
    {
        get => _selectedHistory;
        set { _selectedHistory = value; Changed(); }
    }
    public string ConfirmLabel => _restorePreview ? "确认恢复（仅模拟）" : "确认整理（仅模拟）";
    public string ConfirmationText => $"{ConfirmLabel}？\n\n{PlanSummary}\n将重新扫描并保存、复读{(_restorePreview ? "恢复前" : "整理前")}快照。\n仅改变内存合成数据，不操作真实桌面。";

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

    public Task ScanAsync() => Run("正在扫描合成桌面…", async () =>
    {
        DisplayPlan = null;
        _restorePreview = false;
        var scan = await coordinator.ScanAsync();
        RebuildItems();
        if (!Report(scan)) return;
        Page = WorkspacePage.Scan;
        Message = "扫描完成。下一步查看固定分类及其理由。";
        RebuildItems();
    });

    public Task ShowClassificationAsync() => Run("正在读取固定分类…", async () =>
    {
        DisplayPlan = null;
        _restorePreview = false;
        if (!Report(await coordinator.ClassifyAsync())) return;
        RebuildItems();
        Page = WorkspacePage.Classification;
        Message = "分类来自固定Mock；未执行真实分类算法。";
    });

    public Task ShowTemplatesAsync() => Run("正在读取演示模板…", async () =>
    {
        if (!Report(await coordinator.CancelPreviewAsync())) return;
        DisplayPlan = null;
        _restorePreview = false;
        var result = await templates.ListTemplatesAsync();
        if (!Report(result)) return;
        // Mode variants reference the same frozen template. No custom-template implementation here.
        var ids = result.Data!.Select(t => t.TemplateId).ToHashSet(StringComparer.Ordinal);
        Templates = demoTemplates.Where(t => ids.Contains(t.TemplateId)).Select(ContractJson.Clone).ToArray();
        if (Templates.Length == 0) { Fail(ErrorCodes.StorageCorrupt, "未找到可用演示模板。", result.TraceId); return; }
        SelectedTemplate = Templates.FirstOrDefault(t => t.Mode == SelectedTemplate.Mode) ?? Templates[0];
        RebuildItems();
        Page = WorkspacePage.Template;
        Message = "选择Native或Zones演示模板，再生成预览。";
    });

    public Task PreviewAsync() => Run("正在生成布局预览…", async () =>
    {
        _restorePreview = false;
        var result = await coordinator.PreviewAsync(SelectedTemplate);
        DisplayPlan = coordinator.LastAttemptedPlan;
        BuildPlanSummary();
        RebuildItems();
        if (!Report(result)) return;
        Page = WorkspacePage.Preview;
        Message = "方案待确认。尚未写入图标坐标。";
    });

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
        var result = await coordinator.ConfirmAsync(true);
        if (!Report(result)) return;
        var execution = result.Data!;
        ExecutionSummary = $"{StatusLabel(execution.Status)} · {execution.ItemResults.Length} 项逐项报告";
        ExecutionItems = execution.ItemResults.Select(i => new ExecutionRow(i.ItemId,
            Snapshot?.Items.FirstOrDefault(s => s.ItemId == i.ItemId)?.DisplayName ?? i.ItemId,
            Format(i.TargetCell), Format(i.ActualCell), StatusLabel(i.Status), i.ErrorCode ?? "—")).ToArray();
        TraceId = execution.TraceId;
        Message = execution.Status switch
        {
            ExecutionStatus.Ok => "图标模拟执行成功。请分别查看逐项坐标与视觉状态。",
            ExecutionStatus.Partial => "仅部分图标完成。请查看逐项报告，可从历史预览恢复。",
            ExecutionStatus.Failed => "图标执行失败。不会自动重复写入，可查看历史。",
            ExecutionStatus.Blocked => "本次执行被阻断，请重新扫描后预览。",
            _ => DisabledReason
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

    public Task ShowHistoryAsync() => Run("正在读取本会话快照…", async () =>
    {
        if (coordinator.Plan is not null && !Report(await coordinator.CancelPreviewAsync())) return;
        DisplayPlan = null;
        _restorePreview = false;
        if (await ReadHistory()) Page = WorkspacePage.History;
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

    public Task HideZonesAsync() => Run("正在隐藏模拟分区…", async () =>
    {
        var result = await coordinator.HideZonesAsync();
        if (Report(result)) Message = "仅隐藏模拟分区，未调用图标位置写入。";
    });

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

    private bool Report<T>(Result<T> result)
    {
        ErrorCode = result.Ok ? "" : result.Code;
        TraceId = result.TraceId;
        if (result.Ok && result.Data is not null) return true;
        Fail(result.Code, result.Message, result.TraceId);
        return false;
    }

    private void Fail(string code, string message, string trace)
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
            ErrorCodes.ExecutionUnknown => DisabledReason,
            ErrorCodes.StorageCorrupt => "记录或模板不可用。不会用空数据恢复；可返回历史选择其他记录。",
            ErrorCodes.Cancelled => "写入前操作已取消；需要重新预览和确认。",
            _ => "操作没有获得成功结果。查看错误码，返回历史或重新扫描。"
        };
        Page = WorkspacePage.Error;
    }

    private void RebuildItems()
    {
        Items = Snapshot?.Items.Select(item =>
        {
            var assignment = coordinator.Assignments.FirstOrDefault(a => a.ItemId == item.ItemId);
            var target = DisplayPlan?.TargetCells.FirstOrDefault(t => t.ItemId == item.ItemId)?.Cell;
            var locked = (DisplayPlan?.LockedPersistentKeys ?? SelectedTemplate.LockedPersistentKeys).Contains(item.PersistentKey, StringComparer.Ordinal);
            return new DesktopRow(item.ItemId, item.DisplayName, CategoryLabel(assignment?.CategoryId),
                assignment?.Source.ToString() ?? "尚未分类", assignment?.Reason ?? "查看分类后显示来源与理由。",
                Format(item.CurrentCell), target is null ? "—" : Format(target),
                target is null ? "待预览" : target == item.CurrentCell ? "保留原位" : "拟移动",
                locked ? "锁定" : !item.Movable ? "不可移动" : "可模拟移动");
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
    { "dev" => "开发", "design" => "设计", "office" => "办公", "project" => "项目", null => "待分类", _ => id };
    public static string StatusLabel(ExecutionStatus status) => status switch
    {
        ExecutionStatus.Ok => "ok · 成功", ExecutionStatus.Partial => "partial · 部分成功",
        ExecutionStatus.Failed => "failed · 失败", ExecutionStatus.Blocked => "blocked · 已阻断",
        _ => "unknown · 结果待确认"
    };
}
