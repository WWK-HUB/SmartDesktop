using System.Text.Json.Nodes;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

public sealed class DataRecoveryTests
{
    [Fact]
    public async Task Only_actual_current_schemas_are_supported_and_noop_migration_preserves_bytes()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        await store.SaveSettingsAsync(AppSettings.Default());
        await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual);
        Assert.Equal(2, (await store.InspectVersionAsync(StoredDataKind.Snapshot)).Data!.SupportedVersion);
        Assert.Equal(1, (await store.InspectVersionAsync(StoredDataKind.Settings)).Data!.DetectedVersion);
        var before = await File.ReadAllBytesAsync(Path.Combine(dir.Path, "settings.json"));
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await store.MigrateAsync(new(StoredDataKind.Settings, 1, 1, false))).Code);
        var noop = (await store.MigrateAsync(new(StoredDataKind.Settings, 1, 1, true))).Data!;
        Assert.False(noop.Changed); Assert.True(noop.OriginalPreserved); Assert.Null(noop.BackupId);
        Assert.Equal(ExtensionErrors.UnsupportedVersion, (await store.MigrateAsync(new(StoredDataKind.Settings, 0, 1, true))).Code);
        Assert.Equal(before, await File.ReadAllBytesAsync(Path.Combine(dir.Path, "settings.json")));
    }

    [Fact]
    public async Task Future_index_is_never_overwritten_by_save_rebuild_or_migration()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(dir.Index))!;
        json["indexSchemaVersion"] = 999;
        var future = json.ToJsonString();
        await File.WriteAllTextAsync(dir.Index, future);
        var info = (await store.InspectVersionAsync(StoredDataKind.SnapshotIndex)).Data!;
        Assert.False(info.CanRead); Assert.Equal(999, info.DetectedVersion);
        Assert.False((await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Ok);
        Assert.Equal(ExtensionErrors.UnsupportedVersion, (await store.RebuildSnapshotIndexAsync(true)).Code);
        Assert.False((await store.MigrateAsync(new(StoredDataKind.SnapshotIndex, 999, 1, true))).Ok);
        Assert.Equal(future, await File.ReadAllTextAsync(dir.Index));
        Assert.Single(Directory.GetFiles(dir.Snapshots));
    }

    [Fact]
    public async Task Rebuild_finds_valid_orphans_ignores_temp_files_and_reports_bad_records()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var good = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var corrupt = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        await File.WriteAllTextAsync(Path.Combine(dir.Snapshots, $"snap-{corrupt.RecordId:N}.json"), "bad");
        await File.WriteAllTextAsync(Path.Combine(dir.Snapshots, ".snap-orphan.tmp"), "partial");
        await File.WriteAllTextAsync(dir.Index, "interrupted index");
        Assert.False((await store.RebuildSnapshotIndexAsync(false)).Ok);
        Assert.Equal("interrupted index", await File.ReadAllTextAsync(dir.Index));
        var result = await new JsonStore(dir.Options()).RebuildSnapshotIndexAsync(true);
        Assert.True(result.Ok, result.Message);
        Assert.Equal(1, result.Data!.VerifiedRecords);
        Assert.Equal([corrupt.RecordId], result.Data.UnavailableRecords);
        Assert.True(result.Data.OriginalIndexPreserved);
        Assert.Equal("interrupted index", await File.ReadAllTextAsync(dir.Index + ".bak"));
        Assert.True((await store.LoadSnapshotAsync(good.RecordId)).Ok);
        Assert.False((await store.LoadSnapshotAsync(corrupt.RecordId)).Ok);
        Assert.False((await store.ListSnapshotsAsync()).Data!.Single(s => s.RecordId == corrupt.RecordId).Available);
    }

    [Fact]
    public async Task Rebuild_commit_failure_keeps_old_index_and_snapshots()
    {
        using var dir = new StorageTestDirectory();
        var clean = new JsonStore(dir.Options());
        var saved = (await clean.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var before = await File.ReadAllBytesAsync(dir.Index);
        var count = 0;
        var fs = new FaultyFileSystem(new PhysicalStorageFileSystem())
        { CorruptAfterWriteWhen = p => p == dir.Index && ++count == 1 };
        Assert.False((await new JsonStore(dir.Options(fs)).RebuildSnapshotIndexAsync(true)).Ok);
        Assert.Equal(before, await File.ReadAllBytesAsync(dir.Index));
        Assert.True((await clean.LoadSnapshotAsync(saved.RecordId)).Ok);
    }

    [Fact]
    public async Task Explicit_backup_restore_verifies_selected_bytes_and_preserves_displaced_data()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        await store.SaveSettingsAsync(AppSettings.Default());
        await store.SaveSettingsAsync(AppSettings.Default() with { AiEnabled = true });
        var backup = (await store.InspectBackupAsync(StoredDataKind.Settings)).Data!;
        Assert.True(backup.CanRestore);
        Assert.NotEqual(default, backup.SavedAtUtc);
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "settings.json"), "damaged current");
        Assert.False((await store.RestoreBackupAsync(StoredDataKind.Settings, backup.Checksum, false)).Ok);
        Assert.False((await store.RestoreBackupAsync(StoredDataKind.Settings, "wrong", true)).Ok);
        Assert.True((await store.RestoreBackupAsync(StoredDataKind.Settings, backup.Checksum, true)).Ok);
        Assert.Equal(AppSettings.Default(), (await new JsonStore(dir.Options()).LoadSettingsAsync()).Data!.Settings);
        Assert.Equal("damaged current", await File.ReadAllTextAsync(Path.Combine(dir.Path, "settings.json.bak")));
        Assert.False((await store.InspectBackupAsync(StoredDataKind.Settings)).Data!.CanRestore);
    }

    [Fact]
    public async Task Restoring_old_index_cannot_resurrect_deleted_record()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        await store.DeleteSnapshotAsync(new(Guid.NewGuid(), saved.RecordId, saved.Checksum, true));
        var backup = (await store.InspectBackupAsync(StoredDataKind.SnapshotIndex)).Data!;
        Assert.False(backup.CanRestore);
        Assert.False((await store.RestoreBackupAsync(StoredDataKind.SnapshotIndex, backup.Checksum, true)).Ok);
        Assert.False((await store.LoadSnapshotAsync(saved.RecordId)).Ok);
    }

    [Fact]
    public async Task Missing_index_and_application_recreation_preserve_data_but_no_temp_file_is_promoted()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        await store.SaveSettingsAsync(AppSettings.Default() with { PreferredTemplateId = "custom" });
        File.Delete(dir.Index);
        await File.WriteAllTextAsync(Path.Combine(dir.Path, ".settings.json.interrupted.tmp"), "partial");
        var replacement = new JsonStore(dir.Options()); // No dependency on executable/application directory.
        Assert.True((await replacement.LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.False(File.Exists(dir.Index)); // Read-only recovery does not mutate disk.
        Assert.Equal("custom", (await replacement.LoadSettingsAsync()).Data!.Settings.PreferredTemplateId);
        Assert.True((await replacement.RebuildSnapshotIndexAsync(true)).Ok);
        Assert.True(File.Exists(Path.Combine(dir.Path, ".settings.json.interrupted.tmp")));
    }

    [Fact]
    public async Task Valid_backup_does_not_authorize_overwriting_future_settings()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        await store.SaveSettingsAsync(AppSettings.Default());
        await store.SaveSettingsAsync(AppSettings.Default() with { AiEnabled = true });
        var backup = (await store.InspectBackupAsync(StoredDataKind.Settings)).Data!;
        var path = Path.Combine(dir.Path, "settings.json");
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        json["schemaVersion"] = 999;
        var future = json.ToJsonString();
        await File.WriteAllTextAsync(path, future);
        Assert.False((await store.InspectBackupAsync(StoredDataKind.Settings)).Data!.CanRestore);
        Assert.Equal(ExtensionErrors.UnsupportedVersion, (await store.RestoreBackupAsync(StoredDataKind.Settings, backup.Checksum, true)).Code);
        Assert.Equal(future, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Mixed_snapshot_versions_are_reported_as_unknown_and_unreadable()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var path = Path.Combine(dir.Snapshots, $"snap-{saved.RecordId:N}.json");
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        json["schemaVersion"] = 999;
        var otherId = Guid.NewGuid();
        json["recordId"] = otherId.ToString();
        await File.WriteAllTextAsync(Path.Combine(dir.Snapshots, $"snap-{otherId:N}.json"), json.ToJsonString());
        var info = (await store.InspectVersionAsync(StoredDataKind.Snapshot)).Data!;
        Assert.Equal(-1, info.DetectedVersion);
        Assert.False(info.CanRead);
        Assert.Equal(2, info.SupportedVersion);
    }
}
