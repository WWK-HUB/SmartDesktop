using System.Text.Json;
using System.Text.Json.Nodes;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

public sealed class ReviewRegressionTests
{
    [Theory]
    [InlineData("sourceSnapshotId", "00000000-0000-0000-0000-000000000001")]
    [InlineData("kind", "preRestore")]
    [InlineData("schemaVersion", "999")]
    public async Task Index_metadata_mismatch_is_unavailable_for_both_list_and_load(string property, string value)
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var json = JsonNode.Parse(await File.ReadAllTextAsync(dir.Index))!;
        json["records"]![0]![property] = property == "schemaVersion" ? JsonValue.Create(int.Parse(value)) : JsonValue.Create(value);
        await File.WriteAllTextAsync(dir.Index, json.ToJsonString());
        Assert.False((await store.LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.False(Assert.Single((await store.ListSnapshotsAsync()).Data!).Available);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Load_rejects_a_valid_file_not_matching_the_valid_index(bool missing)
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var json = JsonNode.Parse(await File.ReadAllTextAsync(dir.Index))!;
        if (missing) json["records"] = new JsonArray();
        else json["records"]![0]!["checksum"] = "bad";
        await File.WriteAllTextAsync(dir.Index, json.ToJsonString());
        Assert.False((await store.LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.False(Assert.Single((await store.ListSnapshotsAsync()).Data!).Available);
    }
    [Theory]
    [InlineData("snapshot", true)]
    [InlineData("kind", false)]
    [InlineData("savedAtUtc", false)]
    public async Task Structurally_damaged_records_fail_without_throwing(string property, bool setNull)
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var path = Directory.GetFiles(dir.Snapshots).Single();
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        if (setNull) json[property] = null; else json.Remove(property);
        await File.WriteAllTextAsync(path, json.ToJsonString());
        Assert.False((await store.LoadSnapshotAsync(saved.RecordId)).Ok);
        Assert.False(Assert.Single((await store.ListSnapshotsAsync()).Data!).Available);
    }
    [Fact]
    public async Task Templates_renamed_to_another_hashed_filename_are_not_listed()
    {
        using var dir = new StorageTestDirectory();
        var store = new JsonStore(dir.Options());
        Assert.True((await store.SaveTemplateAsync(DemoFixture.Template())).Ok);
        var path = Directory.GetFiles(dir.Templates).Single();
        File.Move(path, Path.Combine(dir.Templates, "tpl-" + new string('0', 64) + ".json"));
        Assert.Empty((await store.ListTemplatesAsync()).Data!);
    }
    [Fact]
    public async Task Post_commit_template_corruption_restores_the_previous_version()
    {
        using var dir = new StorageTestDirectory();
        var healthy = new JsonStore(dir.Options());
        var old = DemoFixture.Template();
        Assert.True((await healthy.SaveTemplateAsync(old)).Ok);
        var corrupted = false;
        var fs = new FaultyFileSystem(new PhysicalStorageFileSystem())
        {
            CorruptAfterWriteWhen = p => p.Contains("templates", StringComparison.Ordinal) && !corrupted && (corrupted = true)
        };
        var faulty = new JsonStore(dir.Options(fs));
        Assert.False((await faulty.SaveTemplateAsync(old with { Name = "new" })).Ok);
        var loaded = await healthy.LoadTemplateAsync(old.TemplateId);
        Assert.True(loaded.Ok);
        Assert.Equal(old.Name, loaded.Data!.Name);
    }
}
