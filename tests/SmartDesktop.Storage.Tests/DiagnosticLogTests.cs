using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

public sealed class DiagnosticLogTests
{
    private static DiagnosticEvent Entry(string trace, string operation = "scan") =>
        new(DateTimeOffset.UtcNow, trace, DiagnosticLevel.Information, operation, ErrorCodes.Ok, 8);

    [Fact]
    public async Task One_trace_links_all_stages_and_export_requires_confirmation()
    {
        using var dir = new StorageTestDirectory();
        var log = new LocalDiagnosticLog(dir.Options());
        var trace = Guid.NewGuid().ToString("N");
        foreach (var op in new[] { "scan", "backup", "execute", "restore", "zones" }) Assert.True((await log.WriteAsync(Entry(trace, op))).Ok);
        Assert.True((await log.WriteAsync(Entry(Guid.NewGuid().ToString("N")))).Ok);
        var reopened = new LocalDiagnosticLog(dir.Options());
        Assert.Equal(5, (await reopened.ReadTraceAsync(trace)).Data!.Length);
        Assert.False((await reopened.ExportAsync(false)).Ok);
        Assert.Equal(6, (await reopened.ExportAsync(true)).Data!.Length);
    }

    [Fact]
    public async Task Rotation_is_bounded_and_does_not_delete_snapshots_or_settings()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        await store.SaveSettingsAsync(AppSettings.Default());
        var trace = Guid.NewGuid().ToString("N");
        var log = new LocalDiagnosticLog(dir.Options(), 700, 3);
        for (var i = 0; i < 100; i++) Assert.True((await log.WriteAsync(Entry(trace) with { ItemCount = i })).Ok);
        var files = Directory.GetFiles(Path.Combine(dir.Path, "logs"));
        Assert.Equal(3, files.Length);
        Assert.All(files, f => Assert.InRange(new FileInfo(f).Length, 1, 700));
        Assert.True((await store.LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.False((await store.LoadSettingsAsync()).Data!.UsedDefaults);
        Assert.Contains((await log.ReadTraceAsync(trace)).Data!, e => e.ItemCount == 99);
    }

    [Fact]
    public async Task Rejects_personal_text_in_any_string_slot_and_tampered_export()
    {
        using var dir = new StorageTestDirectory();
        var log = new LocalDiagnosticLog(dir.Options());
        var entry = Entry(Guid.NewGuid().ToString("N"));
        foreach (var bad in new[] { entry with { TraceId = "C:/private/key" }, entry with { Operation = "my desktop name" }, entry with { Code = "sk-secret" } })
            Assert.False((await log.WriteAsync(bad)).Ok);
        Assert.True((await log.WriteAsync(entry)).Ok);
        var path = Path.Combine(dir.Path, "logs", "diagnostics-0.json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        json["events"]![0]!["message"] = "secret";
        await File.WriteAllTextAsync(path, json.ToJsonString());
        Assert.False((await log.ExportAsync(true)).Ok);
    }

    [Fact]
    public async Task Oversized_diagnostic_segment_returns_failure_without_overwriting_it()
    {
        using var dir = new StorageTestDirectory();
        var log = new LocalDiagnosticLog(dir.Options(), 512);
        var path = Path.Combine(dir.Path, "logs", "diagnostics-0.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var original = new string('x', 513);
        await File.WriteAllTextAsync(path, original);
        var trace = Guid.NewGuid().ToString("N");
        Assert.Equal(ErrorCodes.StorageCorrupt, (await log.ReadTraceAsync(trace)).Code);
        Assert.Equal(ExtensionErrors.DiagnosticWriteFailed, (await log.WriteAsync(Entry(trace))).Code);
        Assert.Equal(original, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Log_io_failure_is_separate_from_business_result_and_never_creates_backup()
    {
        using var dir = new StorageTestDirectory();
        var fs = new FaultyFileSystem(new PhysicalStorageFileSystem()) { ThrowOnWriteWhen = _ => true };
        var log = new LocalDiagnosticLog(dir.Options(fs));
        var business = Result<Unit>.Failure(ErrorCodes.SnapshotSaveFailed, "synthetic failure");
        var result = await log.WriteAsync(Entry(business.TraceId, "backup") with { Code = business.Code, Level = DiagnosticLevel.Error });
        Assert.False(result.Ok);
        Assert.Equal(ExtensionErrors.DiagnosticWriteFailed, result.Code);
        Assert.False(business.Ok);
        Assert.Empty((await new JsonStore(dir.Options()).ListSnapshotsAsync()).Data!);
    }
}
