using System.Text.Json.Serialization;

namespace SmartDesktop.Contracts;

/// <summary>Additive phase-one extensions. Does not change baseline schema 2 or any old wire type.</summary>
public static class ExtensionVersion
{
    public const int Schema = 1;
    public const string Baseline = "2.0-predev.1+preferences.1";
}

public static class ExtensionErrors
{
    public const string InvalidData = "INVALID_DATA";
    public const string UnsupportedVersion = "UNSUPPORTED_DATA_VERSION";
    public const string SettingsLoadFailed = "SETTINGS_LOAD_FAILED";
    public const string SettingsSaveFailed = "SETTINGS_SAVE_FAILED";
    public const string RulesLoadFailed = "RULES_LOAD_FAILED";
    public const string RulesSaveFailed = "RULES_SAVE_FAILED";
    public const string HistoryDeleteFailed = "HISTORY_DELETE_FAILED";
    public const string DiagnosticWriteFailed = "DIAGNOSTIC_WRITE_FAILED";
    public const string MigrationFailed = "MIGRATION_FAILED";
}

public sealed record AppSettings([property: JsonRequired] int SchemaVersion,
    [property: JsonRequired] LayoutMode PreferredMode, [property: JsonRequired] string? PreferredTemplateId,
    [property: JsonRequired] bool AiEnabled, [property: JsonRequired] bool ShowZonesWhenValid)
{
    // Preferences never constitute an Approval, verified layout or permission to write.
    public static AppSettings Default() => new(ExtensionVersion.Schema, LayoutMode.Native, null, false, false);
}
public sealed record SettingsLoadResult(AppSettings Settings, bool UsedDefaults);

public enum RuleMatchKind { ExactName, Keyword, Extension }
public sealed record UserClassificationRule([property: JsonRequired] Guid RuleId, [property: JsonRequired] string CategoryId,
    [property: JsonRequired] RuleMatchKind MatchKind, [property: JsonRequired] string Pattern,
    [property: JsonRequired] int Priority, [property: JsonRequired] bool Enabled);
public sealed record UserRuleSet([property: JsonRequired] int SchemaVersion, [property: JsonRequired] UserClassificationRule[] Rules);

// No temporary itemId or display name is used as persistent identity.
public sealed record ManualCategoryOverride([property: JsonRequired] Guid OverrideId, [property: JsonRequired] string PersistentKey,
    [property: JsonRequired] ItemKind Kind, [property: JsonRequired] string CategoryId, [property: JsonRequired] bool Enabled);
public sealed record ManualOverrideSet([property: JsonRequired] int SchemaVersion, [property: JsonRequired] ManualCategoryOverride[] Overrides);
public sealed record OverrideRejection(Guid OverrideId, string Code);
public sealed record OverrideResolution(Guid SourceSnapshotId, string SourceFingerprint,
    CategoryAssignment[] Assignments, OverrideRejection[] Rejected);

public interface ISettingsStore
{
    Task<Result<SettingsLoadResult>> LoadSettingsAsync(CancellationToken cancellationToken = default);
    Task<Result<Unit>> SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
public interface IUserRuleStore
{
    Task<Result<UserRuleSet>> LoadRulesAsync(CancellationToken cancellationToken = default);
    Task<Result<Unit>> SaveRulesAsync(UserRuleSet rules, CancellationToken cancellationToken = default);
    Task<Result<ManualOverrideSet>> LoadOverridesAsync(CancellationToken cancellationToken = default);
    Task<Result<Unit>> SaveOverridesAsync(ManualOverrideSet overrides, CancellationToken cancellationToken = default);
}

public sealed record SnapshotDeletionRequest(Guid RequestId, Guid RecordId, string ExpectedChecksum, bool ExplicitlyConfirmed);
public sealed record SnapshotDeletionResult(Guid RecordId, bool Deleted);
public interface ISnapshotHistoryMaintenance
{
    Task<Result<SnapshotDeletionResult>> DeleteSnapshotAsync(SnapshotDeletionRequest request,
        CancellationToken cancellationToken = default);
}

public enum DiagnosticLevel { Information, Warning, Error }
// Deliberately has no free-form message, file name, path, model prompt or exception payload.
public sealed record DiagnosticEvent(DateTimeOffset TimestampUtc, string TraceId, DiagnosticLevel Level,
    string Operation, string Code, int? ItemCount);
public interface IDiagnosticLog
{
    Task<Result<Unit>> WriteAsync(DiagnosticEvent entry, CancellationToken cancellationToken = default);
    Task<Result<DiagnosticEvent[]>> ReadTraceAsync(string traceId, CancellationToken cancellationToken = default);
}

public enum StoredDataKind { Settings, Rules, Overrides, Snapshot, Template, SnapshotIndex, Diagnostics }
public sealed record DataVersionInfo(StoredDataKind Kind, int DetectedVersion, int SupportedVersion,
    bool CanRead, bool MigrationRequired);
public sealed record DataMigrationRequest(StoredDataKind Kind, int FromVersion, int ToVersion, bool ExplicitlyConfirmed);
public sealed record DataMigrationReport(StoredDataKind Kind, int FromVersion, int ToVersion,
    bool Changed, bool OriginalPreserved, string? BackupId);
public sealed record IndexRebuildReport(int VerifiedRecords, Guid[] UnavailableRecords, bool OriginalIndexPreserved);
public interface IDataMaintenance
{
    Task<Result<DataVersionInfo>> InspectVersionAsync(StoredDataKind kind, CancellationToken cancellationToken = default);
    Task<Result<DataMigrationReport>> MigrateAsync(DataMigrationRequest request, CancellationToken cancellationToken = default);
    Task<Result<IndexRebuildReport>> RebuildSnapshotIndexAsync(bool explicitlyConfirmed,
        CancellationToken cancellationToken = default);
}

public enum ZoneInvalidationReason { LayoutChanged, ExecutionIncomplete, Restore, EnvironmentChanged, SessionEnded }
public sealed record EffectiveZonesState(VisualState State, LayoutPlan? ConfirmedPlan,
    Guid? ActualSnapshotId, string? ActualFingerprint, string? UnavailableCode);
public interface IZonesStateProvider
{
    Task<Result<EffectiveZonesState>> GetEffectiveStateAsync(CancellationToken cancellationToken = default);
    Task<Result<VisualState>> InvalidateAsync(ZoneInvalidationReason reason, CancellationToken cancellationToken = default);
}
