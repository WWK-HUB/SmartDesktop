using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

public sealed class SnapshotStoreTests
{
    [Fact]
    public async Task Save_then_load_roundtrips_the_verified_record()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var snapshot = DemoFixture.Snapshot();

        var saved = await store.SaveSnapshotAsync(snapshot, SnapshotKind.PreArrange);
        Assert.True(saved.Ok, saved.Message);
        var reference = saved.Data!;
        Assert.Equal(snapshot.SnapshotId, reference.SourceSnapshotId);
        Assert.NotEqual(Guid.Empty, reference.RecordId);

        var loaded = await store.LoadSnapshotAsync(reference.RecordId);
        Assert.True(loaded.Ok, loaded.Message);
        Assert.Equal(reference.Checksum, loaded.Data!.Checksum);
        Assert.Equal(SnapshotKind.PreArrange, loaded.Data.Kind);
        Assert.Equal(ContractVersion.Schema, loaded.Data.SchemaVersion);
        // B's restore path relies on this: the saved state is byte-for-byte the same version it previewed.
        Assert.True(PlanGuard.SameState(snapshot, loaded.Data.Snapshot));

        var summaries = await store.ListSnapshotsAsync();
        var summary = Assert.Single(summaries.Data!);
        Assert.True(summary.Available);
        Assert.Equal(reference.RecordId, summary.RecordId);
    }

    [Fact]
    public async Task Saved_file_is_named_from_the_record_id_and_ignores_display_text()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var snapshot = DemoFixture.Snapshot();
        snapshot = snapshot with
        {
            Items = [.. snapshot.Items.Select(i => i with { DisplayName = "../../evil:name" })]
        };
        snapshot = snapshot with { Fingerprint = ContractJson.ComputeFingerprint(snapshot) };

        var saved = await store.SaveSnapshotAsync(snapshot, SnapshotKind.Manual);
        Assert.True(saved.Ok, saved.Message);

        var files = Directory.GetFiles(directory.Snapshots);
        var file = Assert.Single(files);
        Assert.Matches("^snap-[0-9a-f]{32}\\.json$", Path.GetFileName(file));
        Assert.Equal(["index.json"], Directory.GetFiles(directory.Path).Select(f => Path.GetFileName(f)!).ToArray());
        Assert.Equal(["snapshots"], Directory.GetDirectories(directory.Path).Select(f => Path.GetFileName(f)!).ToArray());
    }

    [Fact]
    public async Task Save_rejects_a_snapshot_whose_fingerprint_does_not_match()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var snapshot = DemoFixture.Snapshot() with { Fingerprint = "stale" };

        var saved = await store.SaveSnapshotAsync(snapshot, SnapshotKind.Manual);

        Assert.False(saved.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, saved.Code);
        Assert.Null(saved.Data);
        Assert.False(Directory.Exists(directory.Snapshots) && Directory.GetFiles(directory.Snapshots).Length > 0);
    }

    [Fact]
    public async Task Save_rejects_an_unsupported_schema_version()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var snapshot = DemoFixture.Snapshot() with { SchemaVersion = 1 };

        var saved = await store.SaveSnapshotAsync(snapshot, SnapshotKind.Manual);

        Assert.False(saved.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, saved.Code);
    }

    [Fact]
    public async Task Save_rejects_duplicate_item_identities()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var snapshot = DemoFixture.Snapshot();
        snapshot = snapshot with { Items = [snapshot.Items[0], snapshot.Items[0]] };
        snapshot = snapshot with { Fingerprint = ContractJson.ComputeFingerprint(snapshot) };

        var saved = await store.SaveSnapshotAsync(snapshot, SnapshotKind.Manual);

        Assert.False(saved.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, saved.Code);
    }

    [Fact]
    public async Task Save_returns_no_reference_when_the_read_back_checksum_differs()
    {
        using var directory = new StorageTestDirectory();
        var fileSystem = new FaultyFileSystem(new PhysicalStorageFileSystem())
        {
            CorruptAfterWriteWhen = path => path.Contains("snapshots", StringComparison.Ordinal)
        };
        var store = new JsonStore(directory.Options(fileSystem));

        var saved = await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreRestore);

        Assert.False(saved.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, saved.Code);
        Assert.Null(saved.Data);
        Assert.Contains("复读", saved.Message);
        Assert.Empty(Directory.GetFiles(directory.Snapshots));
        Assert.Empty((await store.ListSnapshotsAsync()).Data!);
    }

    [Fact]
    public async Task Save_returns_no_reference_when_the_disk_write_throws()
    {
        using var directory = new StorageTestDirectory();
        var fileSystem = new FaultyFileSystem(new PhysicalStorageFileSystem())
        {
            ThrowOnWriteWhen = _ => true
        };
        var store = new JsonStore(directory.Options(fileSystem));

        var saved = await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual);

        Assert.False(saved.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, saved.Code);
        Assert.Null(saved.Data);
        Assert.Empty((await store.ListSnapshotsAsync()).Data!);
    }

    [Fact]
    public async Task Save_returns_no_reference_when_the_index_cannot_be_written()
    {
        using var directory = new StorageTestDirectory();
        var fileSystem = new FaultyFileSystem(new PhysicalStorageFileSystem())
        {
            ThrowOnWriteWhen = path => Path.GetFileName(path) == "index.json"
        };
        var store = new JsonStore(directory.Options(fileSystem));

        var saved = await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreRestore);

        Assert.False(saved.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, saved.Code);
        Assert.Null(saved.Data);
        Assert.Empty(Directory.GetFiles(directory.Snapshots));
    }

    [Fact]
    public async Task Save_rejects_a_snapshot_over_the_configured_size_limit()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options() with { MaxSnapshotBytes = 256 });

        var saved = await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual);

        Assert.False(saved.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, saved.Code);
        Assert.Contains("上限", saved.Message);
    }

    [Fact]
    public async Task Load_reports_json_corruption_and_list_marks_the_record_unavailable()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var reference = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var file = Directory.GetFiles(directory.Snapshots).Single();
        await File.WriteAllTextAsync(file, "{ this is not a snapshot");

        var loaded = await store.LoadSnapshotAsync(reference.RecordId);

        Assert.False(loaded.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, loaded.Code);
        Assert.Null(loaded.Data);

        var summary = Assert.Single((await store.ListSnapshotsAsync()).Data!);
        Assert.False(summary.Available);
        Assert.Contains("JSON", summary.UnavailableReason);
    }

    [Fact]
    public async Task Load_reports_an_unsupported_version_without_returning_a_record()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var reference = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var file = Directory.GetFiles(directory.Snapshots).Single();
        var json = await File.ReadAllTextAsync(file);
        await File.WriteAllTextAsync(file, json.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 1",
            StringComparison.Ordinal));

        var loaded = await store.LoadSnapshotAsync(reference.RecordId);

        Assert.False(loaded.Ok);
        Assert.Contains("版本", loaded.Message);
        Assert.Null(loaded.Data);
    }

    [Fact]
    public async Task Load_reports_a_checksum_mismatch_without_returning_a_record()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var reference = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var file = Directory.GetFiles(directory.Snapshots).Single();
        var json = await File.ReadAllTextAsync(file);
        await File.WriteAllTextAsync(file, json.Replace("\"VS Code\"", "\"VS Codf\"", StringComparison.Ordinal));

        var loaded = await store.LoadSnapshotAsync(reference.RecordId);

        Assert.False(loaded.Ok);
        Assert.Contains("校验和", loaded.Message);
        Assert.Null(loaded.Data);
    }

    [Fact]
    public async Task Load_reports_a_missing_file()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var reference = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        File.Delete(Directory.GetFiles(directory.Snapshots).Single());

        var loaded = await store.LoadSnapshotAsync(reference.RecordId);

        Assert.False(loaded.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, loaded.Code);
        var summary = Assert.Single((await store.ListSnapshotsAsync()).Data!);
        Assert.False(summary.Available);
        Assert.Contains("缺失", summary.UnavailableReason);
    }

    [Fact]
    public async Task Load_rejects_an_empty_record_id()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());

        var loaded = await store.LoadSnapshotAsync(Guid.Empty);

        Assert.False(loaded.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, loaded.Code);
    }

    [Fact]
    public async Task List_orders_snapshots_from_newest_to_oldest()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var first = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreArrange)).Data!;
        await Task.Delay(5);
        var second = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreRestore)).Data!;

        var summaries = (await store.ListSnapshotsAsync()).Data!;

        Assert.Equal(2, summaries.Length);
        Assert.Equal(second.RecordId, summaries[0].RecordId);
        Assert.Equal(first.RecordId, summaries[1].RecordId);
        Assert.All(summaries, s => Assert.True(s.Available));
    }

    [Fact]
    public async Task Save_rejects_more_snapshots_than_the_configured_limit()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options() with { MaxSnapshots = 1 });
        Assert.True((await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Ok);

        var second = await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual);

        Assert.False(second.Ok);
        Assert.Equal(ErrorCodes.SnapshotSaveFailed, second.Code);
        Assert.Contains("上限", second.Message);
        Assert.Single(Directory.GetFiles(directory.Snapshots));
    }

    [Fact]
    public async Task Concurrent_saves_produce_two_distinct_available_records()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());

        var results = await Task.WhenAll(
            store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreArrange),
            store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreRestore));

        Assert.All(results, r => Assert.True(r.Ok, r.Message));
        Assert.NotEqual(results[0].Data!.RecordId, results[1].Data!.RecordId);
        Assert.Equal(2, Directory.GetFiles(directory.Snapshots).Length);
        Assert.Equal(2, (await store.ListSnapshotsAsync()).Data!.Count(s => s.Available));
    }
}
