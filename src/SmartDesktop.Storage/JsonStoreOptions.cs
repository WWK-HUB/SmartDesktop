namespace SmartDesktop.Storage;

/// <summary>D: storage root and hard limits. The production default is %LOCALAPPDATA%\SmartDesktop.</summary>
public sealed record JsonStoreOptions
{
    public const int DefaultMaxSnapshotBytes = 8 * 1024 * 1024;
    public const int DefaultMaxTemplateBytes = 1024 * 1024;
    public const int DefaultMaxIndexBytes = 16 * 1024 * 1024;
    public const int DefaultMaxSnapshots = 10_000;
    public const int DefaultMaxTemplates = 1_000;

    /// <summary>Absolute directory that owns settings.json, snapshots/, templates/ and index.json.</summary>
    public string RootPath { get; init; } = ProductionRoot;

    /// <summary>Only tests replace this; production always uses the real file system.</summary>
    public IStorageFileSystem? FileSystem { get; init; }

    public int MaxSnapshotBytes { get; init; } = DefaultMaxSnapshotBytes;
    public int MaxTemplateBytes { get; init; } = DefaultMaxTemplateBytes;
    public int MaxIndexBytes { get; init; } = DefaultMaxIndexBytes;
    public int MaxSnapshots { get; init; } = DefaultMaxSnapshots;
    public int MaxTemplates { get; init; } = DefaultMaxTemplates;

    public static string ProductionRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartDesktop");

    public static JsonStoreOptions Default => new();

    internal JsonStoreOptions Validate()
    {
        if (string.IsNullOrWhiteSpace(RootPath) || !Path.IsPathFullyQualified(RootPath))
            throw new ArgumentException("存储根目录必须是绝对路径。", nameof(RootPath));
        if (MaxSnapshotBytes <= 0 || MaxTemplateBytes <= 0 || MaxIndexBytes <= 0 ||
            MaxSnapshots <= 0 || MaxTemplates <= 0)
            throw new ArgumentException("存储上限必须为正数。", nameof(MaxSnapshotBytes));
        return this;
    }
}
