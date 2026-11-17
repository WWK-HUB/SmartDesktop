using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

public sealed class HistoryMaintenanceTests
{
    private static SnapshotDeletionRequest Request(SnapshotRef reference) => new(Guid.NewGuid(), reference.RecordId, reference.Checksum, true);

    [Fact]
    public async Task Only_confirmed_matching_record_is_deleted_and_request_cannot_be_reused()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var first = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var other = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.PreArrange)).Data!;
        var request = Request(first);
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await store.DeleteSnapshotAsync(request with { ExplicitlyConfirmed = false })).Code);
        Assert.Equal(ErrorCodes.StorageCorrupt, (await store.DeleteSnapshotAsync(request with { ExpectedChecksum = new string('0', 64) })).Code);
        Assert.True((await store.LoadSnapshotAsync(first.RecordId)).Ok);
        Assert.True((await store.DeleteSnapshotAsync(request)).Data!.Deleted);
        store = new JsonStore(dir.Options());
        Assert.False((await store.LoadSnapshotAsync(first.RecordId)).Ok);
        Assert.True((await store.LoadSnapshotAsync(other.RecordId)).Ok);
        Assert.Equal(other.RecordId, Assert.Single((await store.ListSnapshotsAsync()).Data!).RecordId);
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await store.DeleteSnapshotAsync(request with { RecordId = other.RecordId, ExpectedChecksum = other.Checksum })).Code);
        Assert.True((await store.LoadSnapshotAsync(other.RecordId)).Ok);
    }

    [Fact]
    public async Task Partial_delete_is_unavailable_after_restart_rebuild_and_requires_new_confirmation_to_finish()
    {
        using var dir = new StorageTestDirectory();
        var clean = new JsonStore(dir.Options());
        var saved = (await clean.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var fs = new FaultyFileSystem(new PhysicalStorageFileSystem()) { ThrowOnWriteWhen = p => p.EndsWith("index.json", StringComparison.Ordinal) };
        var request = Request(saved);
        Assert.Equal(ExtensionErrors.HistoryDeleteFailed, (await new JsonStore(dir.Options(fs)).DeleteSnapshotAsync(request)).Code);
        Assert.False(File.Exists(Path.Combine(dir.Snapshots, $"snap-{saved.RecordId:N}.json")));
        clean = new JsonStore(dir.Options());
        Assert.False((await clean.LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.Empty((await clean.ListSnapshotsAsync()).Data!);
        Assert.True((await clean.RebuildSnapshotIndexAsync(true)).Ok);
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await clean.DeleteSnapshotAsync(request)).Code);
        Assert.True((await clean.DeleteSnapshotAsync(request with { RequestId = Guid.NewGuid() })).Ok);
    }

    [Fact]
    public async Task Interrupted_delete_before_file_removal_never_resurrects_record()
    {
        using var dir = new StorageTestDirectory();
        var clean = new JsonStore(dir.Options());
        var saved = (await clean.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(dir.Snapshots, $"snap-{saved.RecordId:N}.json"));
        Assert.True((await clean.DeleteSnapshotAsync(Request(saved))).Ok);
        // Simulate a crash image in which the marker reached disk but the file deletion did not.
        await File.WriteAllBytesAsync(Path.Combine(dir.Snapshots, $"snap-{saved.RecordId:N}.json"), bytes);
        await File.WriteAllTextAsync(dir.Index, "bad index");
        clean = new JsonStore(dir.Options());
        Assert.False((await clean.LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.Equal(0, (await clean.RebuildSnapshotIndexAsync(true)).Data!.VerifiedRecords);
    }

    [Fact]
    public async Task Concurrent_instances_serialize_saves_reads_and_deletion_without_losing_records()
    {
        using var dir = new StorageTestDirectory();
        var options = dir.Options();
        var saved = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => new JsonStore(options).SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)));
        Assert.All(saved, s => Assert.True(s.Ok, s.Message));
        var operations = saved.Take(12).Select(async s => Assert.True((await new JsonStore(options).DeleteSnapshotAsync(Request(s.Data!))).Ok));
        await Task.WhenAll(operations);
        var survivors = (await new JsonStore(options).ListSnapshotsAsync()).Data!;
        Assert.Equal(12, survivors.Length);
        Assert.All(survivors, s => Assert.True(s.Available));
        foreach (var s in saved.Skip(12)) Assert.True((await new JsonStore(options).LoadSnapshotAsync(s.Data!.RecordId)).Ok);
    }

    [Fact]
    public async Task Capacity_never_auto_prunes_and_explicit_deletion_frees_one_slot()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options() with { MaxSnapshots = 3 });
        var refs = new List<SnapshotRef>();
        for (var i = 0; i < 3; i++) refs.Add((await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!);
        Assert.False((await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Ok);
        Assert.Equal(3, (await store.ListSnapshotsAsync()).Data!.Length);
        Assert.True((await store.DeleteSnapshotAsync(Request(refs[1]))).Ok);
        Assert.True((await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Ok);
        Assert.True((await store.LoadSnapshotAsync(refs[0].RecordId)).Ok);
    }

    [Fact]
    public async Task Cancellation_missing_and_corrupt_records_do_not_consume_or_delete_other_data()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        using var ct = new CancellationTokenSource(); ct.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.DeleteSnapshotAsync(Request(saved), ct.Token));
        Assert.True((await store.LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.False((await store.DeleteSnapshotAsync(Request(saved) with { RecordId = Guid.NewGuid() })).Ok);
        await File.WriteAllTextAsync(Path.Combine(dir.Snapshots, $"snap-{saved.RecordId:N}.json"), "bad");
        Assert.Equal(ErrorCodes.StorageCorrupt, (await store.DeleteSnapshotAsync(Request(saved))).Code);
        Assert.Equal("bad", await File.ReadAllTextAsync(Path.Combine(dir.Snapshots, $"snap-{saved.RecordId:N}.json")));
    }

    [Fact]
    public async Task Readonly_record_keeps_file_but_tombstone_blocks_restore_until_new_confirmed_retry()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var fs = new FaultyFileSystem(new PhysicalStorageFileSystem()) { ThrowOnDeleteWhen = _ => true };
        var result = await new JsonStore(dir.Options(fs)).DeleteSnapshotAsync(Request(saved));
        Assert.False(result.Ok);
        Assert.Contains("记录文件存在", result.Message);
        Assert.Contains("删除标记存在", result.Message);
        Assert.Contains("索引提交未确认", result.Message);
        Assert.False((await new JsonStore(dir.Options()).LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.True((await store.DeleteSnapshotAsync(Request(saved))).Ok);
        Assert.Empty(Directory.GetFiles(dir.Snapshots));
    }

    [Fact]
    public async Task Retrying_an_interrupted_delete_rejects_a_replaced_record()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var record = (await store.LoadSnapshotAsync(saved.RecordId)).Data!;
        var fs = new FaultyFileSystem(new PhysicalStorageFileSystem()) { ThrowOnDeleteWhen = _ => true };
        Assert.False((await new JsonStore(dir.Options(fs)).DeleteSnapshotAsync(Request(saved))).Ok);

        var replacement = record with { Kind = SnapshotKind.PreRestore, Checksum = "" };
        replacement = replacement with { Checksum = ContractJson.Checksum(replacement) };
        var file = Directory.GetFiles(dir.Snapshots).Single();
        var bytes = System.Text.Json.JsonSerializer.Serialize(replacement, ContractJson.Options);
        await File.WriteAllTextAsync(file, bytes);

        Assert.Equal(ErrorCodes.StorageCorrupt, (await store.DeleteSnapshotAsync(Request(saved))).Code);
        Assert.Equal(bytes, await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task Large_history_delete_and_rebuild_remain_consistent()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var refs = new List<SnapshotRef>();
        for (var i = 0; i < 200; i++)
            refs.Add((await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!);
        foreach (var reference in refs.Where((_, index) => index % 2 == 0))
            Assert.True((await store.DeleteSnapshotAsync(
                new(Guid.NewGuid(), reference.RecordId, reference.Checksum, true))).Ok);
        var rebuilt = await store.RebuildSnapshotIndexAsync(true);
        Assert.True(rebuilt.Ok, rebuilt.Message);
        Assert.Equal(100, rebuilt.Data!.VerifiedRecords);
        Assert.Equal(100, (await store.ListSnapshotsAsync()).Data!.Length);
    }
}
