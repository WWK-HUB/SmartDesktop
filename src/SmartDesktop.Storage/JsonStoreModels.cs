using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

/// <summary>D: paths owned by the store. File names are always produced by the application, never by user text.</summary>
internal sealed record JsonStorePaths(string Root)
{
    public string Snapshots => Path.Combine(Root, "snapshots");
    public string Templates => Path.Combine(Root, "templates");
    public string Index => Path.Combine(Root, "index.json");
    public string IndexBackup => Path.Combine(Root, "index.json.bak");
}

/// <summary>D: one entry of index.json. The index mirrors the snapshot files; it is never the only truth.</summary>
internal sealed record SnapshotIndexEntry(
    Guid RecordId,
    string FileName,
    int SchemaVersion,
    SnapshotKind Kind,
    DateTimeOffset SavedAtUtc,
    Guid SourceSnapshotId,
    string Checksum,
    long Bytes);

internal sealed record SnapshotIndexDocument(
    int IndexSchemaVersion,
    DateTimeOffset UpdatedAtUtc,
    SnapshotIndexEntry[] Records);

/// <summary>D: templates are stored inside a checksum envelope so a truncated file is never accepted.</summary>
internal sealed record TemplateEnvelope(int SchemaVersion, string Checksum, LayoutTemplate Template);
