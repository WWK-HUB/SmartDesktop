using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

/// <summary>D-local backup metadata; does not extend any shared DTO or interface.</summary>
public sealed record LocalBackupInfo(StoredDataKind Kind, DateTimeOffset SavedAtUtc, string Checksum, bool CanRestore);

public sealed partial class JsonStore
{
    public Task<Result<DataVersionInfo>> InspectVersionAsync(StoredDataKind kind, CancellationToken cancellationToken = default) =>
        GuardedAsync(() => InspectVersionCoreAsync(kind, cancellationToken), ErrorCodes.StorageCorrupt, cancellationToken);

    public Task<Result<DataMigrationReport>> MigrateAsync(DataMigrationRequest request, CancellationToken cancellationToken = default) =>
        GuardedAsync(async () =>
        {
            if (request is null || !request.ExplicitlyConfirmed) throw new StoreDataException(ErrorCodes.ApprovalInvalid);
            var info = await InspectVersionCoreAsync(request.Kind, cancellationToken);
            // There is no published older schema to convert. Current-version verification is a
            // genuine no-op; never invent a migration or a backup for unchanged bytes.
            if (!info.CanRead || request.FromVersion != info.DetectedVersion || request.ToVersion != info.SupportedVersion)
                throw new StoreDataException(ExtensionErrors.UnsupportedVersion);
            return new DataMigrationReport(request.Kind, request.FromVersion, request.ToVersion, false, true, null);
        }, ExtensionErrors.MigrationFailed, cancellationToken);

    public Task<Result<IndexRebuildReport>> RebuildSnapshotIndexAsync(bool explicitlyConfirmed,
        CancellationToken cancellationToken = default) => GuardedAsync(async () =>
    {
        if (!explicitlyConfirmed) throw new StoreDataException(ErrorCodes.ApprovalInvalid);
        var existed = _fs.FileExists(_paths.Index);
        if (existed) RequireKnownIndexVersion(await _fs.ReadAllBytesAsync(_paths.Index, _options.MaxIndexBytes, cancellationToken));
        var old = await ReadIndexAsync(cancellationToken);
        var rebuilt = await RebuildIndexAsync(cancellationToken);
        if (rebuilt.Records.Length > _options.MaxSnapshots) throw new InvalidDataException();
        var known = rebuilt.Records.Select(e => e.RecordId).ToHashSet();
        var unavailable = new HashSet<Guid>(old?.Records.Where(e => !known.Contains(e.RecordId) && !IsDeleted(e.RecordId))
            .Select(e => e.RecordId) ?? []);
        foreach (var file in _fs.EnumerateFiles(_paths.Snapshots, SnapshotPattern))
            if (TryParseSnapshotFileName(Path.GetFileName(file), out var id) && !known.Contains(id) && !IsDeleted(id)) unavailable.Add(id);
        await WriteIndexAsync(rebuilt, cancellationToken);
        return new IndexRebuildReport(known.Count, unavailable.Order().ToArray(), existed);
    }, ExtensionErrors.MigrationFailed, cancellationToken);

    /// <summary>Explicit D-local recovery seam; A may adopt in its later integration stage.</summary>
    public Task<Result<LocalBackupInfo>> InspectBackupAsync(StoredDataKind kind, CancellationToken cancellationToken = default) =>
        GuardedAsync(async () =>
        {
            var path = DataPath(kind);
            var bytes = await _fs.ReadAllBytesAsync(path + ".bak", Limit(kind), cancellationToken);
            var canRestore = true;
            try { await ValidateDocumentAsync(kind, bytes, cancellationToken); }
            catch (Exception ex) when (IsDataFailure(ex)) { canRestore = false; }
            // A future current document must never be overwritten by an older backup; report it here so
            // the UI does not offer a restore that will certainly fail.
            if (canRestore && _fs.FileExists(path))
            {
                try { RequireKnownVersion(await _fs.ReadAllBytesAsync(path, Limit(kind), cancellationToken), kind); }
                catch (Exception ex) when (IsDataFailure(ex)) { canRestore = false; }
            }
            return new LocalBackupInfo(kind, _fs.GetLastWriteTimeUtc(path + ".bak"), ByteChecksum(bytes), canRestore);
        }, ErrorCodes.StorageCorrupt, cancellationToken);

    public Task<Result<Unit>> RestoreBackupAsync(StoredDataKind kind, string expectedChecksum, bool explicitlyConfirmed,
        CancellationToken cancellationToken = default) => GuardedAsync(async () =>
    {
        if (!explicitlyConfirmed) throw new StoreDataException(ErrorCodes.ApprovalInvalid);
        var path = DataPath(kind);
        var bytes = await _fs.ReadAllBytesAsync(path + ".bak", Limit(kind), cancellationToken);
        if (ByteChecksum(bytes) != expectedChecksum) throw new StoreDataException(ErrorCodes.StorageCorrupt);
        await ValidateDocumentAsync(kind, bytes, cancellationToken);
        if (_fs.FileExists(path))
        {
            var current = await _fs.ReadAllBytesAsync(path, Limit(kind), cancellationToken);
            RequireKnownVersion(current, kind); // A malformed current file can be repaired, a future version cannot.
        }
        // Commit preserves the displaced file in .bak. The selected source is already in memory
        // and validated; if rollback fails both old and selected bytes must remain available.
        var recovery = path + ".recovery";
        await _fs.WriteAtomicAsync(recovery, bytes, cancellationToken);
        await RequireBytesAsync(recovery, bytes, Limit(kind), cancellationToken);
        await CommitVerifiedAsync(path, bytes, Limit(kind), cancellationToken);
        return new Unit();
    }, ExtensionErrors.MigrationFailed, cancellationToken);

    private async Task<DataVersionInfo> InspectVersionCoreAsync(StoredDataKind kind, CancellationToken ct)
    {
        if (!Enum.IsDefined(kind)) throw new StoreDataException(ExtensionErrors.InvalidData);
        var supported = PreferenceGuard.VersionFor(kind);
        var files = kind switch
        {
            StoredDataKind.Snapshot => _fs.EnumerateFiles(_paths.Snapshots, SnapshotPattern)
                .Where(f => TryParseSnapshotFileName(Path.GetFileName(f), out var id) && !IsDeleted(id)).ToArray(),
            StoredDataKind.Template => _fs.EnumerateFiles(_paths.Templates, TemplatePattern).ToArray(),
            StoredDataKind.Diagnostics => _fs.EnumerateFiles(Path.Combine(_paths.Root, "logs"), "diagnostics-*.json").ToArray(),
            _ => _fs.FileExists(DataPath(kind)) ? new[] { DataPath(kind) } : []
        };
        var versions = new HashSet<int>();
        var canRead = true;
        foreach (var file in files)
        {
            var bytes = await _fs.ReadAllBytesAsync(file, Limit(kind), ct);
            CheckJson(bytes);
            using var json = JsonDocument.Parse(bytes);
            var version = json.RootElement.GetProperty(kind == StoredDataKind.SnapshotIndex ? "indexSchemaVersion" : "schemaVersion").GetInt32();
            versions.Add(version);
            if (version != supported) { canRead = false; continue; }
            if (kind == StoredDataKind.Snapshot)
            {
                TryParseSnapshotFileName(Path.GetFileName(file), out var id);
                canRead &= (await InspectSnapshotFileAsync(file, id, ct)).Record is not null;
            }
            else if (kind == StoredDataKind.Template)
                canRead &= (await ReadTemplateFileAsync(file, null, ct)).Template is not null;
            else if (kind == StoredDataKind.Diagnostics)
            {
                // Logs have their own bounded validation and no legacy migration.
                LocalDiagnosticLog.ValidateBytes(bytes);
            }
            else await ValidateDocumentAsync(kind, bytes, ct);
        }
        return new DataVersionInfo(kind, versions.Count == 0 ? supported : versions.Count == 1 ? versions.Single() : -1,
            supported, canRead && versions.Count <= 1, false);
    }

    private async Task ValidateDocumentAsync(StoredDataKind kind, byte[] bytes, CancellationToken ct)
    {
        switch (kind)
        {
            case StoredDataKind.Settings: ValidatePreferenceBytes<AppSettings>(bytes, PreferenceGuard.Validate); break;
            case StoredDataKind.Rules: ValidatePreferenceBytes<UserRuleSet>(bytes, PreferenceGuard.Validate); break;
            case StoredDataKind.Overrides: ValidatePreferenceBytes<ManualOverrideSet>(bytes, PreferenceGuard.Validate); break;
            case StoredDataKind.SnapshotIndex:
                CheckJson(bytes);
                var index = JsonSerializer.Deserialize<SnapshotIndexDocument>(bytes, StorageJson);
                if (index is null || index.IndexSchemaVersion != 1 || index.Records is null || index.Records.Length > _options.MaxSnapshots ||
                    index.Records.Any(e => !IsConsistentEntry(e)) || index.Records.Select(e => e.RecordId).Distinct().Count() != index.Records.Length)
                    throw new InvalidDataException();
                foreach (var entry in index.Records)
                {
                    if (IsDeleted(entry.RecordId)) throw new InvalidDataException();
                    var inspected = await InspectSnapshotFileAsync(Path.Combine(_paths.Snapshots, SnapshotFileName(entry.RecordId)), entry.RecordId, ct);
                    if (inspected.Record is null || !EntryMatchesRecord(entry, inspected.Record)) throw new InvalidDataException();
                }
                break;
            default: throw new StoreDataException(ExtensionErrors.InvalidData);
        }
    }

    private int Limit(StoredDataKind kind) => kind switch
    {
        StoredDataKind.SnapshotIndex => _options.MaxIndexBytes,
        StoredDataKind.Snapshot => _options.MaxSnapshotBytes,
        StoredDataKind.Template => _options.MaxTemplateBytes,
        _ => MaxPreferenceBytes
    };
    private static string ByteChecksum(byte[] bytes) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
    private static void RequireKnownIndexVersion(byte[] bytes) => RequireKnownVersion(bytes, StoredDataKind.SnapshotIndex);
    private static void RequireKnownVersion(byte[] bytes, StoredDataKind kind)
    {
        try
        {
            using var json = JsonDocument.Parse(bytes);
            if (json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty(kind == StoredDataKind.SnapshotIndex ? "indexSchemaVersion" : "schemaVersion", out var value) &&
                value.TryGetInt32(out var version) && version != PreferenceGuard.VersionFor(kind))
                throw new StoreDataException(ExtensionErrors.UnsupportedVersion);
        }
        catch (JsonException) { /* Bad JSON can be preserved then explicitly repaired. */ }
    }
}
