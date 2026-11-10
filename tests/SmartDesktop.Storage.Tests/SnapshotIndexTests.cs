using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

public sealed class SnapshotIndexTests
{
    [Fact]
    public async Task List_rebuilds_when_the_index_is_corrupt_without_rewriting_it()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual);
        await File.WriteAllTextAsync(directory.Index, "not an index");

        var summaries = (await store.ListSnapshotsAsync()).Data!;

        Assert.True(Assert.Single(summaries).Available);
        Assert.Equal("not an index", await File.ReadAllTextAsync(directory.Index));
    }

    [Fact]
    public async Task List_and_load_rebuild_from_snapshot_files_when_the_index_is_missing()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var reference = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        File.Delete(directory.Index);

        var summaries = (await store.ListSnapshotsAsync()).Data!;
        var loaded = await store.LoadSnapshotAsync(reference.RecordId);

        Assert.True(Assert.Single(summaries).Available);
        Assert.True(loaded.Ok, loaded.Message);
        Assert.Equal(reference.Checksum, loaded.Data!.Checksum);
    }

    [Fact]
    public async Task Save_merges_a_corrupt_index_from_the_snapshot_directory()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var first = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreArrange)).Data!;
        await File.WriteAllTextAsync(directory.Index, "broken");

        var second = await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreRestore);

        Assert.True(second.Ok, second.Message);
        var summaries = (await store.ListSnapshotsAsync()).Data!;
        Assert.Equal(2, summaries.Length);
        Assert.Contains(summaries, s => s.RecordId == first.RecordId && s.Available);
        Assert.Contains(summaries, s => s.RecordId == second.Data!.RecordId && s.Available);
    }

    [Fact]
    public async Task Snapshot_file_that_the_index_does_not_know_is_listed_as_unavailable()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual);
        var source = Directory.GetFiles(directory.Snapshots).Single();
        var orphanId = Guid.NewGuid();
        var orphan = Path.Combine(directory.Snapshots, $"snap-{orphanId:N}.json");
        File.Copy(source, orphan);

        var summaries = (await store.ListSnapshotsAsync()).Data!;

        Assert.Equal(2, summaries.Length);
        var orphanSummary = Assert.Single(summaries, s => s.RecordId == orphanId);
        Assert.False(orphanSummary.Available);
        Assert.Contains("编号", orphanSummary.UnavailableReason);
    }

    [Fact]
    public async Task Index_entry_that_points_outside_the_snapshot_directory_is_ignored()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var escaped = Path.Combine(directory.Path, "evil.json");
        await File.WriteAllTextAsync(escaped, "{}");
        var recordId = Guid.NewGuid();
        await File.WriteAllTextAsync(directory.Index, $$"""
            {
              "indexSchemaVersion": 1,
              "updatedAtUtc": "2026-11-04T05:00:00+00:00",
              "records": [
                {
                  "recordId": "{{recordId}}",
                  "fileName": "../../evil.json",
                  "schemaVersion": 2,
                  "kind": "manual",
                  "savedAtUtc": "2026-11-04T05:00:00+00:00",
                  "sourceSnapshotId": "{{Guid.NewGuid()}}",
                  "checksum": "abc",
                  "bytes": 10
                }
              ]
            }
            """);

        var summaries = (await store.ListSnapshotsAsync()).Data!;

        Assert.Empty(summaries);
        Assert.True(File.Exists(escaped));
    }

    [Fact]
    public async Task Previous_index_is_kept_as_a_backup()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreArrange);
        await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreRestore);

        var backup = Path.Combine(directory.Path, "index.json.bak");
        Assert.True(File.Exists(backup));
        Assert.NotEqual(await File.ReadAllTextAsync(directory.Index), await File.ReadAllTextAsync(backup));
    }

    [Fact]
    public async Task Empty_store_lists_no_snapshots_and_creates_no_index()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());

        var summaries = await store.ListSnapshotsAsync();

        Assert.True(summaries.Ok);
        Assert.Empty(summaries.Data!);
        Assert.False(File.Exists(directory.Index));
    }
}
