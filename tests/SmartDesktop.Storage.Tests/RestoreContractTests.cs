using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

/// <summary>
/// D-02 acceptance: the snapshot that D writes must be the one B's restore path accepts.
/// Uses B's contract stand-in (MockShellAdapter), not a D-local reimplementation.
/// </summary>
public sealed class RestoreContractTests
{
    [Fact]
    public async Task Saved_pre_restore_snapshot_is_accepted_by_the_shell_restore_contract()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var current = DemoFixture.Snapshot();

        var reference = (await store.SaveSnapshotAsync(current, SnapshotKind.PreRestore)).Data!;
        var loaded = await store.LoadSnapshotAsync(reference.RecordId);
        Assert.True(loaded.Ok, loaded.Message);

        var preview = await new MockShellAdapter(store).PrepareRestoreAsync(loaded.Data!, current);

        Assert.True(preview.Ok, preview.Message);
        Assert.Equal(reference.RecordId, preview.Data!.TargetRecordId);
        Assert.Equal(loaded.Data!.Snapshot.Items.Length, preview.Data.Matches.Length);
        Assert.All(preview.Data.Matches, match => Assert.Equal(match.HistoricalItemId, match.CurrentItemId));
        Assert.Equal(current.SnapshotId, preview.Data.Plan.SourceSnapshotId);
    }

    [Fact]
    public async Task Restore_preview_rejects_a_record_whose_checksum_no_longer_matches()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var current = DemoFixture.Snapshot();
        var reference = (await store.SaveSnapshotAsync(current, SnapshotKind.PreRestore)).Data!;
        var loaded = (await store.LoadSnapshotAsync(reference.RecordId)).Data!;
        var tampered = loaded with { Checksum = new string('0', 64) };

        var preview = await new MockShellAdapter(store).PrepareRestoreAsync(tampered, current);

        Assert.False(preview.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, preview.Code);
    }
}
