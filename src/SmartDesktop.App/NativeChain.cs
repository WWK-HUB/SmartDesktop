using System.IO;
using System.Text.Json;
using SmartDesktop.Application;
using SmartDesktop.Contracts;

namespace SmartDesktop.App;

/// <summary>
/// Exercises scan, classify, arrange, restore and the cancelled/stale preview checks through the same
/// DesktopWorkspace/AppCoordinator surfaces the UI uses, so the recorded numbers are product numbers.
/// Real writes stay gated behind SMARTDESKTOP_A09_ALLOW_REAL_WRITE=1 in an isolated session.
/// </summary>
public static class NativeChain
{
    public const string RealWriteGate = "SMARTDESKTOP_A09_ALLOW_REAL_WRITE";

    public static async Task<int> RunAsync(IAppSession session, string reportPath, TextWriter log,
        Func<bool>? confirmManualDesktopChange = null, Func<string, bool>? confirmWrite = null)
    {
        var real = session.Mode == AdapterMode.Native;
        if (real && (Environment.GetEnvironmentVariable(RealWriteGate) != "1" || confirmWrite is null)) return 3;
        var steps = new List<ChainStep>();
        var report = new ChainReport
        {
            StartedAt = DateTimeOffset.Now,
            Mode = session.Mode.ToString(),
            AdapterSummary = real ? "Windows Shell / JSON / real Zones" : session.AdapterSummary,
            Os = Environment.OSVersion.VersionString,
        };
        var ws = session.Workspace;
        var coordinator = session.Coordinator;

        async Task<bool> StepAsync(string name, Func<Task> action, Func<string?>? detail = null, Func<bool>? passed = null)
        {
            var before = Writes(session);
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                steps.Add(new ChainStep(name, false, "EXCEPTION", ex.GetType().Name, before, Writes(session)));
                return false;
            }
            var code = ws.ErrorCode;
            var ok = string.IsNullOrEmpty(code) && ws.Page != WorkspacePage.Error && (passed?.Invoke() ?? true);
            steps.Add(new ChainStep(name, ok, code, detail?.Invoke() ?? (real ? "" : ws.Message), before, Writes(session)));
            log.WriteLine($"{name}: {(ok ? "ok" : "FAIL " + code)}");
            return ok;
        }

        var ok = await StepAsync("scan", ws.ScanAsync);
        var originalFingerprint = ws.Snapshot?.Fingerprint;
        if (ws.Snapshot?.Grid.Display is { } display)
            report.Display = new(display.WidthPixels, display.HeightPixels, display.DpiX, display.DpiY, display.MonitorCount);
        if (ok) ok = await StepAsync("classify", ws.ShowClassificationAsync);
        if (ok) ok = await StepAsync("templates", ws.ShowTemplatesAsync);
        if (ok && ws.Templates.Length == 0)
        {
            steps.Add(new ChainStep("template", false, "NO_TEMPLATE", "没有可用模板。", Writes(session), Writes(session)));
            ok = false;
        }

        var template = ws.Templates.FirstOrDefault(t => t.Mode == LayoutMode.Native) ?? ws.Templates.FirstOrDefault();
        if (template is not null) await ws.SelectTemplateAsync(template);

        if (ok) ok = await StepAsync("preview", ws.PreviewAsync, () => ws.PlanSummary);

        if (ok)
        {
            // Refusal 1: an unconfirmed preview must not write.
            var before = Writes(session);
            await ws.CancelAsync();
            var writes = Writes(session);
            steps.Add(new ChainStep("refuse-without-approval", writes == before, null,
                $"预览取消后写入批次 {before}→{writes}（必须为 0 增量）。", before, writes));
            ok = writes == before;
        }

        if (ok) ok = await StepAsync("preview-again", ws.PreviewAsync, () => ws.PlanSummary);

        if (ok)
        {
            ok = await ConfirmAndVerifyAsync("confirm-arrange");
            report.Arrange = Report(session);
        }

        if (ok)
        {
            var listed = await StepAsync("history", ws.ShowHistoryAsync);
            var target = listed ? ws.History.FirstOrDefault(h => h.Available && h.RecordId == coordinator.LastBackupId) : null;
            if (target is null)
            {
                steps.Add(new ChainStep("restore-preview", false, "NO_RECORD", "历史中没有可恢复的整理前快照。", Writes(session), Writes(session)));
                ok = false;
            }
            else
            {
                ws.SelectedHistory = target;
                ok = await StepAsync("restore-preview", ws.PreviewRestoreAsync, () => ws.PlanSummary);
                if (ok) ok = await ConfirmAndVerifyAsync("confirm-restore");
                report.Restore = Report(session);
            }
        }

        // Refusal 2: a stale plan is rejected after the desktop changes underneath it.
        if (ok)
        {
            ok = await StepAsync("verify-restored-layout", ws.ScanAsync,
                passed: () => ws.Snapshot?.Fingerprint == originalFingerprint);
            if (ok) await ws.SelectTemplateAsync(template ?? ws.SelectedTemplate);
            if (ok) ok = await StepAsync("preview-before-stale", ws.PreviewAsync);
            if (ok)
            {
                var before = Writes(session);
                var previewFingerprint = ws.Snapshot?.Fingerprint;
                var change = session.EnvironmentChange;
                var changed = change is not null || confirmManualDesktopChange?.Invoke() == true;
                change?.Invoke();
                var stale = new ChainStep("refuse-stale-plan", false, "NOT_RUN", "未观察到测试环境变化，无法验证过期拒绝。", before, Writes(session));
                if (changed)
                {
                    var observed = await session.Shell.ScanDesktopAsync();
                    if (observed.Ok && observed.Data is { } fresh && fresh.Fingerprint != previewFingerprint)
                    {
                        var approved = !real || confirmWrite!(ws.ConfirmationText);
                        await ws.ConfirmAsync(approved);
                        var writes = Writes(session);
                        var refused = before >= 0 && writes == before && ws.ErrorCode == ErrorCodes.PlanStale;
                        stale = new ChainStep("refuse-stale-plan", refused, ws.ErrorCode,
                            $"环境变化后确认：{ws.ErrorCode}，写入批次 {before}→{writes}。", before, writes);
                    }
                }
                steps.Add(stale);
                ok = stale.Ok;
            }
        }

        report.Steps = steps.ToArray();
        report.FinishedAt = DateTimeOffset.Now;
        report.Passed = ok && steps.All(s => s.Ok);
        report.Conclusion = report.Passed ? "PASS" : "FAIL";
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        var full = Path.GetFullPath(reportPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full) ?? ".");
        await File.WriteAllTextAsync(full, json);
        log.WriteLine($"{report.Conclusion}: {steps.Count(s => s.Ok)}/{steps.Count} steps, {Writes(session)} writes, report {full}");
        return report.Passed ? 0 : 1;

        async Task<bool> ConfirmAndVerifyAsync(string name)
        {
            var before = Writes(session);
            if (!ws.CanConfirm || ws.DisplayPlan is not { } plan || ws.Snapshot is not { } source ||
                !plan.TargetCells.Any(target => source.Items.Any(item =>
                    item.ItemId == target.ItemId && item.CurrentCell != target.Cell)))
            {
                steps.Add(new ChainStep(name, false, "NO_MOVE", "需准备至少一个与当前布局不同的目标格点。", before, before));
                return false;
            }
            if (real && !confirmWrite!(ws.ConfirmationText))
            {
                steps.Add(new ChainStep(name, false, ErrorCodes.Cancelled, "测试者未确认，未派发写入。", before, before));
                return false;
            }
            return await StepAsync(name, () => ws.ConfirmAsync(true), () => ws.ExecutionSummary, () =>
                Writes(session) > before && coordinator.LastExecution is { Status: ExecutionStatus.Ok } execution &&
                execution.ItemResults.Length > 0 &&
                execution.ItemResults.All(item => item.Status == ExecutionStatus.Ok && item.ActualCell == item.TargetCell));
        }
    }

    private static long Writes(IAppSession session) => session switch
    {
        DemoSession demo => demo.Shell.WriteCalls,
        NativeSession native => native.DispatchedWriteBatches,
        _ => -1
    };

    private static object? Report(IAppSession session) => session.Coordinator.LastExecution is { } execution
        ? new
        {
            status = execution.Status.ToString(),
            items = execution.ItemResults.Length,
            ok = execution.ItemResults.Count(i => i.Status == ExecutionStatus.Ok),
            traceId = execution.TraceId,
            failures = execution.ItemResults.Where(i => i.Status != ExecutionStatus.Ok).Select(i => new { status = i.Status.ToString(), error = i.ErrorCode }).ToArray()
        }
        : null;

    public sealed record ChainStep(string Name, bool Ok, string? Code, string Detail, long WritesBefore, long WritesAfter);
    public sealed record ChainDisplay(int Width, int Height, int DpiX, int DpiY, int Monitors);

    public sealed class ChainReport
    {
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset FinishedAt { get; set; }
        public string Mode { get; set; } = "";
        public string AdapterSummary { get; set; } = "";
        public string Os { get; set; } = "";
        public ChainDisplay? Display { get; set; }
        public ChainStep[] Steps { get; set; } = [];
        public object? Arrange { get; set; }
        public object? Restore { get; set; }
        public bool Passed { get; set; }
        public string Conclusion { get; set; } = "";
    }
}
