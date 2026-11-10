using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Storage;

namespace SmartDesktop.Storage.Tests;

public sealed class TemplateStoreTests
{
    [Fact]
    public async Task Save_load_and_list_roundtrip_a_template()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var template = DemoFixture.Template();

        var saved = await store.SaveTemplateAsync(template);
        var loaded = await store.LoadTemplateAsync(template.TemplateId);
        var listed = await store.ListTemplatesAsync();

        Assert.True(saved.Ok, saved.Message);
        Assert.True(loaded.Ok, loaded.Message);
        Assert.Equal(template.TemplateId, loaded.Data!.TemplateId);
        Assert.Equal(template.Name, loaded.Data.Name);
        Assert.Equal(template.Mode, loaded.Data.Mode);
        Assert.Equal(template.CategoryOrder, loaded.Data.CategoryOrder);
        Assert.Equal(ContractJson.Checksum(template), ContractJson.Checksum(loaded.Data));
        var only = Assert.Single(listed.Data!);
        Assert.Equal(template.TemplateId, only.TemplateId);
    }

    [Fact]
    public async Task Template_id_with_path_characters_never_escapes_the_root()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        const string hostileId = "../../evil\\..\\tpl";
        var template = DemoFixture.Template() with { TemplateId = hostileId };

        var saved = await store.SaveTemplateAsync(template);
        var loaded = await store.LoadTemplateAsync(hostileId);

        Assert.True(saved.Ok, saved.Message);
        Assert.True(loaded.Ok, loaded.Message);
        Assert.Equal(hostileId, loaded.Data!.TemplateId);

        var files = Directory.GetFiles(directory.Templates);
        var name = Path.GetFileName(Assert.Single(files));
        Assert.Matches("^tpl-[0-9a-f]{64}\\.json$", name);
        Assert.Empty(Directory.GetFiles(directory.Path));
        Assert.Equal(["templates"], Directory.GetDirectories(directory.Path).Select(f => Path.GetFileName(f)!).ToArray());
        Assert.False(File.Exists(Path.Combine(directory.Path, "..", "..", "evil.json")));
    }

    [Fact]
    public async Task Corrupt_template_is_skipped_by_list_and_rejected_by_load()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var template = DemoFixture.Template();
        await store.SaveTemplateAsync(template);
        var file = Directory.GetFiles(directory.Templates).Single();
        await File.WriteAllTextAsync(file, "{ broken");

        var listed = await store.ListTemplatesAsync();
        var loaded = await store.LoadTemplateAsync(template.TemplateId);

        Assert.Empty(listed.Data!);
        Assert.False(loaded.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, loaded.Code);
    }

    [Fact]
    public async Task Failed_template_save_keeps_the_previous_version()
    {
        using var directory = new StorageTestDirectory();
        var fileSystem = new FaultyFileSystem(new PhysicalStorageFileSystem())
        {
            ThrowOnWriteWhen = path => path.Contains("templates", StringComparison.Ordinal)
        };
        var store = new JsonStore(directory.Options());
        var template = DemoFixture.Template();
        Assert.True((await store.SaveTemplateAsync(template)).Ok);

        var failingStore = new JsonStore(directory.Options(fileSystem));
        var replaced = await failingStore.SaveTemplateAsync(template with { Name = "新的名称" });
        var loaded = await store.LoadTemplateAsync(template.TemplateId);

        Assert.False(replaced.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, replaced.Code);
        Assert.Equal(template.Name, loaded.Data!.Name);
    }

    [Fact]
    public async Task Unsupported_envelope_version_is_rejected()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var template = DemoFixture.Template();
        await store.SaveTemplateAsync(template);
        var file = Directory.GetFiles(directory.Templates).Single();
        var json = await File.ReadAllTextAsync(file);
        await File.WriteAllTextAsync(file, json.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 1",
            StringComparison.Ordinal));

        var loaded = await store.LoadTemplateAsync(template.TemplateId);

        Assert.False(loaded.Ok);
        Assert.Contains("版本", loaded.Message);
    }

    [Fact]
    public async Task Invalid_template_is_rejected_before_anything_is_written()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var template = DemoFixture.Template() with
        {
            Regions = [new Region("dev", 0, 0, 0, 2)]
        };

        var saved = await store.SaveTemplateAsync(template);

        Assert.False(saved.Ok);
        Assert.Equal(ErrorCodes.StorageCorrupt, saved.Code);
        Assert.False(Directory.Exists(directory.Templates) &&
                     Directory.GetFiles(directory.Templates).Length > 0);
    }

    [Fact]
    public async Task Saving_the_same_template_replaces_the_previous_content()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        var template = DemoFixture.Template();
        Assert.True((await store.SaveTemplateAsync(template with { Name = "旧名称" })).Ok);

        var second = await store.SaveTemplateAsync(template with { Name = "新名称" });

        Assert.True(second.Ok, second.Message);
        Assert.Equal("新名称", (await store.LoadTemplateAsync(template.TemplateId)).Data!.Name);
        Assert.Single(Directory.GetFiles(directory.Templates));
        Assert.Single((await store.ListTemplatesAsync()).Data!);
    }

    [Fact]
    public async Task List_is_sorted_by_template_id()
    {
        using var directory = new StorageTestDirectory();
        var store = new JsonStore(directory.Options());
        await store.SaveTemplateAsync(DemoFixture.Template() with { TemplateId = "b-template", Name = "B" });
        await store.SaveTemplateAsync(DemoFixture.Template() with { TemplateId = "a-template", Name = "A" });

        var listed = (await store.ListTemplatesAsync()).Data!;

        Assert.Equal(["a-template", "b-template"], listed.Select(t => t.TemplateId).ToArray());
    }
}
