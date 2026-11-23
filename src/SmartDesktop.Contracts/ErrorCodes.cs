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

    // 模型整理相关错误码。文字值与此前 AiOrganizer 内联使用的字面量一致，仅集中登记，
    // 不改变既有 JSON、DTO 或日志格式；新增项只用于区分此前被合并的失败原因。
    public const string AiConsentRequired = "AI_CONSENT_REQUIRED";
    public const string AiBadProfile = "AI_BAD_PROFILE";
    public const string AiInputLimit = "AI_INPUT_LIMIT";
    public const string AiBadOutput = "AI_BAD_OUTPUT";
    public const string AiTruncated = "AI_TRUNCATED";
    public const string AiRefused = "AI_REFUSED";
    public const string AiToolCalls = "AI_TOOL_CALLS";
    public const string AiOutputModeUnsupported = "AI_OUTPUT_MODE_UNSUPPORTED";
    public const string AiTimeout = "AI_TIMEOUT";
    public const string AiNetwork = "AI_NETWORK";
    public const string AiAuth = "AI_AUTH";
    public const string AiNotFound = "AI_NOT_FOUND";
    public const string AiRateLimit = "AI_RATE_LIMIT";
    public const string AiRequestRejected = "AI_REQUEST_REJECTED";
    public const string AiRedirect = "AI_REDIRECT";
    public const string AiService = "AI_SERVICE";
}
