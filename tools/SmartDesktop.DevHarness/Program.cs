using System.Text.Json;
using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

if (args.Contains("--export-fixtures", StringComparer.Ordinal))
{
    Directory.CreateDirectory("fixtures");
    var snapshot = DemoFixture.Snapshot();
    var plan = DemoFixture.Plan(snapshot) with { PlanId = Guid.Parse("11111111-1111-4111-8111-111111111111") };
    File.WriteAllText("fixtures/desktop-12x8.json", JsonSerializer.Serialize(snapshot, ContractJson.Options) + "\n");
    File.WriteAllText("fixtures/template-left-blocks.json", JsonSerializer.Serialize(DemoFixture.Template(), ContractJson.Options) + "\n");
    File.WriteAllText("fixtures/assignments.json", JsonSerializer.Serialize(DemoFixture.Assignments(), ContractJson.Options) + "\n");
    File.WriteAllText("fixtures/expected-native-plan.json", JsonSerializer.Serialize(plan, ContractJson.Options) + "\n");
    File.WriteAllBytes("fixtures/plan-digest-input.json", ContractJson.CanonicalBytes(new
    {
        plan.SourceSnapshotId, plan.SourceFingerprint, plan.Mode,
        TargetCells = plan.TargetCells.OrderBy(t => t.ItemId, StringComparer.Ordinal).ToArray(), plan.Zones,
        plan.LockedPersistentKeys
    }));
    Console.WriteLine("Exported synthetic fixtures. Do not use against Explorer.");
    return 0;
}

var scenarios = new[] { "normal", "cancel", "save-failure", "stale", "partial", "unknown", "zones-failure", "blocked", "restore" };
var selected = args.Length == 0 || args[0] == "all" ? scenarios : [args[0]];
if (selected.Any(s => !scenarios.Contains(s, StringComparer.Ordinal)))
{
    Console.Error.WriteLine("Usage: all | " + string.Join(" | ", scenarios) + " | --export-fixtures");
    return 2;
}
var reports = new List<object>();
var failures = 0;
foreach (var scenario in selected)
{
    var store = new MockStore { FailSave = scenario == "save-failure" };
    var planner = new MockPlanner { BlockPlan = scenario == "blocked" };
    await using var zones = new MockZones { FailShow = scenario == "zones-failure" };
    var shell = new MockShellAdapter(store)
    {
        NextExecutionStatus = scenario switch { "partial" => ExecutionStatus.Partial, "unknown" => ExecutionStatus.Unknown, _ => ExecutionStatus.Ok }
    };
    var app = new AppCoordinator(shell, planner, store, zones);
    await app.ScanAsync();
    var preview = await app.PreviewAsync(DemoFixture.Template(scenario == "zones-failure" ? LayoutMode.Zones : LayoutMode.Native));
    if (scenario == "stale") shell.SimulateExternalChange();
    if (scenario == "cancel") await app.CancelPreviewAsync();
    var result = await app.ConfirmAsync(scenario != "cancel");
    var pass = scenario switch
    {
        "cancel" => !result.Ok && shell.WriteCalls == 0,
        "save-failure" => result.Code == ErrorCodes.SnapshotSaveFailed && shell.WriteCalls == 0,
        "stale" => result.Code == ErrorCodes.PlanStale && shell.WriteCalls == 0,
        "partial" => result.Data?.Status == ExecutionStatus.Partial,
        "unknown" => result.Data?.Status == ExecutionStatus.Unknown && app.HasUnknownWrite,
        "zones-failure" => result.Data?.Status == ExecutionStatus.Ok && app.VisualState == VisualState.F,
        "blocked" => preview.Code == ErrorCodes.PlanBlocked && shell.WriteCalls == 0,
        _ => result.Data?.Status == ExecutionStatus.Ok
    };
    if (scenario == "restore" && pass)
    {
        var history = (await store.ListSnapshotsAsync()).Data!;
        var restore = await app.PreviewRestoreAsync(history.Single().RecordId);
        var restored = await app.ConfirmAsync(true);
        var actual = (await shell.ScanDesktopAsync()).Data!;
        pass = restore.Ok && restored.Data?.Status == ExecutionStatus.Ok &&
            actual.Items.All(i => i.CurrentCell == DemoFixture.Snapshot().Items.Single(j => j.ItemId == i.ItemId).CurrentCell) && store.SaveCalls == 2;
    }
    if (!pass) failures++;
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} [Mock] {scenario}: {result.Code}, status={result.Data?.Status}, writeBatches={shell.WriteCalls}");
    reports.Add(new { scenario, passed = pass, evidence = "Mock only", code = result.Code,
        executionStatus = result.Data?.Status.ToString(), writeBatches = shell.WriteCalls, visual = app.VisualState.ToString() });
}
Directory.CreateDirectory("artifacts");
File.WriteAllText("artifacts/mock-harness.json", JsonSerializer.Serialize(new
{
    baseline = ContractVersion.Baseline, generatedAtUtc = DateTimeOffset.UtcNow,
    evidence = "Synthetic in-memory adapters; not Windows G1/G2/G3 acceptance.", reports
}, ContractJson.Options));
return failures == 0 ? 0 : 1;
