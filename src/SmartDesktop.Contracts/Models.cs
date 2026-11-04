namespace SmartDesktop.Contracts;

public static class ContractVersion
{
    public const int Schema = 2;
    public const string Baseline = "2.0-predev.1";
}

public enum ItemKind { Shortcut, File, Folder, Special, Unsupported }
public enum AssignmentSource { Manual, UserRule, BuiltinRule, Ai, Unclassified }
public enum LayoutMode { Native, Zones }
public enum PlanStatus { Valid, Blocked }
public enum ApprovalAction { Arrange, Restore }
public enum SnapshotKind { PreArrange, PreRestore, Manual }
public enum ExecutionStatus { Ok, Partial, Failed, Blocked, Unknown }
public enum VisualState { N, P, Z, F }
public enum AppState { Idle, Scanned, Editing, Preview, Committing, Result, Restoring }

public sealed record Cell(int Col, int Row);
public sealed record Point(int X, int Y);
public sealed record ItemMeta(string? Extension = null, string? AppName = null);
public sealed record DisplayInfo(int MonitorCount, int WidthPixels, int HeightPixels,
    int DpiX, int DpiY, string ShellSessionId, bool AutoArrange, bool IconsVisible);
public sealed record DesktopItem(string ItemId, string DisplayName, ItemKind Kind,
    Cell? CurrentCell, Point? ViewPoint, string? PersistentKey, ItemMeta? Metadata, bool Movable);
public sealed record DesktopGrid(int Columns, int Rows, int SpacingX, int SpacingY,
    Point? Origin, DisplayInfo Display, bool Calibrated);
public sealed record DesktopSnapshot(int SchemaVersion, Guid SnapshotId, DateTimeOffset CapturedAt,
    DesktopItem[] Items, DesktopGrid Grid, string Fingerprint, bool CanWrite, string[] Warnings);
public sealed record CategoryAssignment(string ItemId, string CategoryId,
    AssignmentSource Source, string Reason, bool Confirmed);
public sealed record ClassificationRule(string CategoryId, string Pattern, bool MatchExtension);
public sealed record ClassificationOptions(bool AiEnabled, ClassificationRule[] UserRules);
public sealed record Region(string CategoryId, int Col, int Row, int Width, int Height);
public sealed record LayoutTemplate(string TemplateId, string Name, LayoutMode Mode,
    string[] CategoryOrder, Region[] Regions, string[] LockedPersistentKeys, int SchemaVersion);
public sealed record TargetCell(string ItemId, Cell Cell);
public sealed record Zone(string ZoneId, string CategoryId, string Title,
    int Col, int Row, int Width, int Height, bool VisualEnabled);
public sealed record LayoutPlan(Guid PlanId, Guid SourceSnapshotId, string SourceFingerprint,
    LayoutMode Mode, TargetCell[] TargetCells, Zone[] Zones, PlanStatus Status,
    string[] BlockingIssues, string[] Warnings, string Digest, string[] LockedPersistentKeys);
public sealed record Approval(Guid ApprovalId, ApprovalAction Action, Guid PlanId,
    Guid SourceSnapshotId, string Digest, DateTimeOffset ApprovedAtUtc, bool Used);
public sealed record SnapshotRecord(Guid RecordId, int SchemaVersion, DesktopSnapshot Snapshot,
    DateTimeOffset SavedAtUtc, SnapshotKind Kind, string Checksum);
public sealed record SnapshotRef(Guid RecordId, Guid SourceSnapshotId, DateTimeOffset SavedAtUtc, string Checksum);
public sealed record SnapshotSummary(Guid RecordId, DateTimeOffset SavedAtUtc,
    SnapshotKind Kind, bool Available, string? UnavailableReason);
public sealed record ItemExecutionResult(string ItemId, Cell TargetCell, Cell? ActualCell,
    ExecutionStatus Status, string? ErrorCode);
public sealed record ExecutionResult(Guid PlanId, ExecutionStatus Status,
    ItemExecutionResult[] ItemResults, string TraceId, string? ActualFingerprint);
public sealed record RestoreMatch(string HistoricalItemId, string CurrentItemId, string PersistentKey);
public sealed record RestorePreview(Guid TargetRecordId, LayoutPlan Plan, RestoreMatch[] Matches);
public sealed record VerifiedActualState(DesktopSnapshot Snapshot, ExecutionResult Execution);
public sealed record Unit;

public sealed record Result<T>
{
    public bool Ok { get; }
    public string Code { get; }
    public string Message { get; }
    public T? Data { get; }
    public string TraceId { get; }

    private Result(bool ok, string code, string message, T? data, string traceId)
        => (Ok, Code, Message, Data, TraceId) = (ok, code, message, data, traceId);

    public static Result<T> Success(T data, string message = "", string? traceId = null)
        => new(true, ErrorCodes.Ok, message, data ?? throw new ArgumentNullException(nameof(data)),
            traceId ?? Guid.NewGuid().ToString("N"));

    public static Result<T> Failure(string code, string message, string? traceId = null)
        => new(false, code, message, default, traceId ?? Guid.NewGuid().ToString("N"));
}
