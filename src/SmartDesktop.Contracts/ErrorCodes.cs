namespace SmartDesktop.Contracts;

public static class ErrorCodes
{
    public const string Ok = "OK";
    public const string ScanUnavailable = "SCAN_UNAVAILABLE";
    public const string ScanIncomplete = "SCAN_INCOMPLETE";
    public const string GridUncalibrated = "GRID_UNCALIBRATED";
    public const string AutoArrangeEnabled = "AUTO_ARRANGE_ENABLED";
    public const string PlanBlocked = "PLAN_BLOCKED";
    public const string PlanStale = "PLAN_STALE";
    public const string ApprovalInvalid = "APPROVAL_INVALID";
    public const string SnapshotSaveFailed = "SNAPSHOT_SAVE_FAILED";
    public const string ShellWriteFailed = "SHELL_WRITE_FAILED";
    public const string ExecutionUnknown = "EXECUTION_UNKNOWN";
    public const string RestoreIdentityMismatch = "RESTORE_IDENTITY_MISMATCH";
    public const string RestoreConflict = "RESTORE_CONFLICT";
    public const string ZonesUnavailable = "ZONES_UNAVAILABLE";
    public const string StorageCorrupt = "STORAGE_CORRUPT";
    public const string NotImplemented = "NOT_IMPLEMENTED";
    public const string Busy = "BUSY";
    public const string Cancelled = "CANCELLED";
}
