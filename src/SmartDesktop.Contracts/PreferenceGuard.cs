using System.Text.RegularExpressions;

namespace SmartDesktop.Contracts;

/// <summary>Shared admission rules for both in-memory and future disk/Windows implementations.</summary>
public static class PreferenceGuard
{
    public const int MaxRules = 1000;
    public const int MaxOverrides = 10000;
    public static Result<Unit> Validate(AppSettings value)
    {
        if (value.SchemaVersion != ExtensionVersion.Schema) return Version();
        return Enum.IsDefined(value.PreferredMode) && (value.PreferredTemplateId is null || Identifier(value.PreferredTemplateId))
            ? Ok() : Invalid("设置包含无效模式或模板标识。");
    }

    public static Result<Unit> Validate(UserRuleSet value)
    {
        if (value.SchemaVersion != ExtensionVersion.Schema) return Version();
        if (value.Rules is null || value.Rules.Length > MaxRules) return Invalid("规则集合缺失或过大。");
        var ids = new HashSet<Guid>();
        foreach (var rule in value.Rules)
        {
            if (rule is null || rule.RuleId == Guid.Empty || !ids.Add(rule.RuleId) || !Identifier(rule.CategoryId) ||
                !Enum.IsDefined(rule.MatchKind) || rule.Priority < 0 || rule.Priority > 1000000 ||
                string.IsNullOrWhiteSpace(rule.Pattern) || rule.Pattern.Length > 128 || rule.Pattern != rule.Pattern.Trim() ||
                rule.Pattern.Any(char.IsControl)) return Invalid("规则ID、类别、次序或匹配文本无效。");
            // Exact name/keyword are literal case-insensitive text, never regex or shell commands.
            if (rule.Pattern.IndexOfAny(['/', '\\', ':', '*', '?']) >= 0) return Invalid("规则只接受名称文本或扩展名，不接受路径或通配符。");
            if (rule.MatchKind == RuleMatchKind.Extension && !Regex.IsMatch(rule.Pattern, @"^\.[A-Za-z0-9]{1,16}$", RegexOptions.CultureInvariant))
                return Invalid("扩展名需形如 .txt；不接受路径、通配符或正则。");
        }
        return Ok();
    }

    public static Result<Unit> Validate(ManualOverrideSet value)
    {
        if (value.SchemaVersion != ExtensionVersion.Schema) return Version();
        if (value.Overrides is null || value.Overrides.Length > MaxOverrides) return Invalid("人工覆盖集合缺失或过大。");
        var ids = new HashSet<Guid>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in value.Overrides)
        {
            if (item is null || item.OverrideId == Guid.Empty || !ids.Add(item.OverrideId) ||
                string.IsNullOrWhiteSpace(item.PersistentKey) || item.PersistentKey.Length > 4096 || item.PersistentKey.Any(char.IsControl) ||
                !Identifier(item.CategoryId) || !Enum.IsDefined(item.Kind) || item.Kind == ItemKind.Unsupported ||
                (item.Enabled && !keys.Add(item.PersistentKey))) return Invalid("人工覆盖身份、类别或唯一性无效。");
        }
        return Ok();
    }

    public static Result<OverrideResolution> Resolve(ManualOverrideSet value, DesktopSnapshot current)
    {
        var valid = Validate(value);
        if (!valid.Ok) return Result<OverrideResolution>.Failure(valid.Code, valid.Message);
        if (current.SchemaVersion != ContractVersion.Schema || current.Fingerprint != ContractJson.ComputeFingerprint(current) ||
            current.Items.Select(i => i.ItemId).Distinct(StringComparer.Ordinal).Count() != current.Items.Length)
            return Result<OverrideResolution>.Failure(ErrorCodes.PlanStale, "快照版本、指纹或项目ID无效。");
        var assignments = new List<CategoryAssignment>();
        var rejected = new List<OverrideRejection>();
        foreach (var item in value.Overrides.Where(o => o.Enabled))
        {
            var matches = current.Items.Where(i => i.PersistentKey == item.PersistentKey).ToArray();
            if (matches.Length != 1 || matches[0].Kind != item.Kind || matches[0].Kind == ItemKind.Unsupported)
            { rejected.Add(new(item.OverrideId, ErrorCodes.RestoreIdentityMismatch)); continue; }
            assignments.Add(new(matches[0].ItemId, item.CategoryId, AssignmentSource.Manual, "经唯一持久身份与类型复核的人工覆盖。", true));
        }
        return Result<OverrideResolution>.Success(new(current.SnapshotId, current.Fingerprint, assignments.ToArray(), rejected.ToArray()));
    }

    public static Result<Unit> Validate(SnapshotDeletionRequest value)
    {
        if (!value.ExplicitlyConfirmed || value.RequestId == Guid.Empty || value.RecordId == Guid.Empty)
            return Result<Unit>.Failure(ErrorCodes.ApprovalInvalid, "删除需真实用户明确确认，并绑定指定记录。");
        return value.ExpectedChecksum is not null && Regex.IsMatch(value.ExpectedChecksum, "^[a-f0-9]{64}$", RegexOptions.CultureInvariant)
            ? Ok() : Invalid("删除请求必须绑定已核验记录的校验和。");
    }

    public static Result<Unit> Validate(DiagnosticEvent value)
    {
        string[] operations = ["scan", "classify", "plan", "backup", "execute", "restore", "zones", "settings", "rules", "history", "migration", "lifecycle"];
        string[] codes = [ErrorCodes.Ok, ErrorCodes.ScanUnavailable, ErrorCodes.ScanIncomplete, ErrorCodes.GridUncalibrated,
            ErrorCodes.AutoArrangeEnabled, ErrorCodes.PlanBlocked, ErrorCodes.PlanStale, ErrorCodes.ApprovalInvalid,
            ErrorCodes.SnapshotSaveFailed, ErrorCodes.ShellWriteFailed, ErrorCodes.ExecutionUnknown, ErrorCodes.RestoreIdentityMismatch,
            ErrorCodes.RestoreConflict, ErrorCodes.ZonesUnavailable, ErrorCodes.StorageCorrupt, ErrorCodes.NotImplemented,
            ErrorCodes.Busy, ErrorCodes.Cancelled, ExtensionErrors.InvalidData, ExtensionErrors.UnsupportedVersion,
            ExtensionErrors.SettingsLoadFailed, ExtensionErrors.SettingsSaveFailed, ExtensionErrors.RulesLoadFailed,
            ExtensionErrors.RulesSaveFailed, ExtensionErrors.HistoryDeleteFailed, ExtensionErrors.DiagnosticWriteFailed, ExtensionErrors.MigrationFailed];
        return ValidTraceId(value.TraceId) && Enum.IsDefined(value.Level) && value.TimestampUtc.Offset == TimeSpan.Zero &&
            operations.Contains(value.Operation, StringComparer.Ordinal) && codes.Contains(value.Code, StringComparer.Ordinal) &&
            (value.ItemCount is null or >= 0 and <= 1000000) ? Ok() : Invalid("诊断只接受UTC、traceId、白名单操作/错误码与数量，不接受个人文本。");
    }

    public static bool ValidTraceId(string? value) => value is not null && Regex.IsMatch(value, "^[a-f0-9]{32}$", RegexOptions.CultureInvariant);
    public static bool Identifier(string? value) => value is not null && Regex.IsMatch(value, "^[a-zA-Z0-9][a-zA-Z0-9._-]{0,79}$", RegexOptions.CultureInvariant) && value is not "." and not "..";
    public static int VersionFor(StoredDataKind kind) => kind is StoredDataKind.Snapshot or StoredDataKind.Template ? ContractVersion.Schema : ExtensionVersion.Schema;
    private static Result<Unit> Ok() => Result<Unit>.Success(new());
    private static Result<Unit> Version() => Result<Unit>.Failure(ExtensionErrors.UnsupportedVersion, "不支持的数据版本；保留原数据，不以默认值覆盖。");
    private static Result<Unit> Invalid(string message) => Result<Unit>.Failure(ExtensionErrors.InvalidData, message);
}
