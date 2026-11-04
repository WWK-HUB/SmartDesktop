using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

public sealed class StorageSeamTests
{
    [Fact]
    public async Task Production_placeholder_does_not_claim_disk_persistence()
    {
        var store = new JsonStore();
        Assert.Equal(ErrorCodes.NotImplemented, (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Code);
    }

    [Fact]
    public async Task Mock_detects_corruption_and_does_not_return_a_restorable_record()
    {
        var store = new MockStore();
        var reference = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        store.CorruptForTest(reference.RecordId);
        Assert.False((await store.LoadSnapshotAsync(reference.RecordId)).Ok);
        Assert.False((await store.ListSnapshotsAsync()).Data!.Single().Available);
    }

    [Fact]
    public async Task Mock_snapshot_is_a_copy_and_cannot_be_changed_through_the_original_array()
    {
        var store = new MockStore();
        var source = DemoFixture.Snapshot();
        var reference = (await store.SaveSnapshotAsync(source, SnapshotKind.Manual)).Data!;
        source.Items[0] = source.Items[0] with { DisplayName = "mutated" };
        Assert.Equal("VS Code", (await store.LoadSnapshotAsync(reference.RecordId)).Data!.Snapshot.Items[0].DisplayName);
    }
}
