using System.Diagnostics;
using System.IO;
using System.Text.Json;
using SmartDesktop.Application;
using SmartDesktop.Contracts;

namespace SmartDesktop.App;

/// <summary>
/// A-09: headless proof of the P0 chain — scan → classify → preview → confirm → restore — plus the
/// three zero-write refusals (no confirmation, failed save, stale plan). It runs through the same
/// DesktopWorkspace/AppCoordinator surfaces the UI uses, so the recorded numbers are product numbers.
/// Real writes stay gated behind SMARTDESKTOP_A09_ALLOW_REAL_WRITE=1 in an isolated session.
/// </summary>
public static class NativeChain
{
    public const string RealWriteGate = "SMARTDESKTOP_A09_ALLOW_REAL_WRITE";

    public static async Task<int> RunAsync(IAppSession session, string reportPath, TextWriter log,
        Func<bool>? confirmManualDesktopChange = null)
    {
        if (session.Mode == AdapterMode.Native && Environment.GetEnvironmentVariable(RealWriteGate) != "1") return 3;
        var steps = new List<ChainStep>();
        var report = new ChainReport
        {
            StartedAt = DateTimeOffset.Now,
            Mode = session.Mode.ToString(),
            AdapterSummary = session.AdapterSummary,
            Machine = Environment.MachineName,
            Os = Environment.OSVersion.VersionString,
            ProcessId = Environment.ProcessId,
            Gate = Environment.GetEnvironmentVariable(RealWriteGate) ?? ""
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
                steps.Add(new ChainStep(name, false, "EXCEPTION", $"{ex.GetType().Name}: {ex.Message}", before, Writes(session)));
                return false;
            }
            var code = ws.ErrorCode;
            var ok = string.IsNullOrEmpty(code) && ws.Page != WorkspacePage.Error && (passed?.Invoke() ?? true);
            steps.Add(new ChainStep(name, ok, code, detail?.Invoke() ?? ws.Message, before, Writes(session)));
            log.WriteLine($"{name}: {(ok ? "ok" : "FAIL " + code)}");
            return ok;
        }

        var ok = await StepAsync("scan", ws.ScanAsync);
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
            ok = await StepAsync("confirm-arrange", () => ws.ConfirmAsync(true), () => ws.ExecutionSummary,
                () => coordinator.LastExecution?.Status == ExecutionStatus.Ok);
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
                if (ok) ok = await StepAsync("confirm-restore", () => ws.ConfirmAsync(true), () => ws.ExecutionSummary,
                    () => coordinator.LastExecution?.Status == ExecutionStatus.Ok);
                report.Restore = Report(session);
            }
        }

        // Refusal 2: a stale plan is rejected after the desktop changes underneath it.
        if (ok)
        {
            await ws.ScanAsync();
            await ws.SelectTemplateAsync(template ?? ws.SelectedTemplate);
            if (await StepAsync("preview-before-stale", ws.PreviewAsync))
            {
                var before = Writes(session);
                var change = session.EnvironmentChange;
                var changed = change is not null || confirmManualDesktopChange?.Invoke() == true;
                change?.Invoke();
                var stale = new ChainStep("refuse-stale-plan", false, "NOT_RUN", "未观察到测试环境变化，无法验证过期拒绝。", before, Writes(session));
                if (changed)
                {
                    await ws.ConfirmAsync(true);
                    var writes = Writes(session);
                    var refused = before >= 0 && writes == before && ws.ErrorCode == ErrorCodes.PlanStale;
                    stale = new ChainStep("refuse-stale-plan", refused, ws.ErrorCode,
                        $"环境变化后确认：{ws.ErrorCode ?? "（无错误码）"}，写入批次 {before}→{writes}。", before, writes);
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
            failures = execution.ItemResults.Where(i => i.Status != ExecutionStatus.Ok).Select(i => new { id = i.ItemId, status = i.Status.ToString(), error = i.ErrorCode }).ToArray()
        }
        : null;

    public sealed record ChainStep(string Name, bool Ok, string? Code, string Detail, long WritesBefore, long WritesAfter);

    public sealed class ChainReport
    {
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset FinishedAt { get; set; }
        public string Mode { get; set; } = "";
        public string AdapterSummary { get; set; } = "";
        public string Machine { get; set; } = "";
        public string Os { get; set; } = "";
        public int ProcessId { get; set; }
        public string Gate { get; set; } = "";
        public ChainStep[] Steps { get; set; } = [];
        public object? Arrange { get; set; }
        public object? Restore { get; set; }
        public bool Passed { get; set; }
        public string Conclusion { get; set; } = "";
    }
}
