using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Storage;

public sealed partial class JsonStore
{
    private const int MaxPreferenceBytes = 8 * 1024 * 1024;

    public Task<Result<SettingsLoadResult>> LoadSettingsAsync(CancellationToken cancellationToken = default) =>
        GuardedAsync(async () =>
        {
            var path = DataPath(StoredDataKind.Settings);
            if (!_fs.FileExists(path)) return new SettingsLoadResult(AppSettings.Default(), true);
            return new SettingsLoadResult(await ReadPreferenceAsync<AppSettings>(path, PreferenceGuard.Validate, cancellationToken), false);
        }, ExtensionErrors.SettingsLoadFailed, cancellationToken);

    public Task<Result<Unit>> SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
        SavePreferenceAsync(settings, StoredDataKind.Settings, PreferenceGuard.Validate, ExtensionErrors.SettingsSaveFailed, cancellationToken);

    // Overrides intentionally reuse the frozen RULES_* codes: Contracts has no override-specific error
    // code (A-03 boundary), and adding one is a contract change for A. UI may distinguish by operation.
    public Task<Result<UserRuleSet>> LoadRulesAsync(CancellationToken cancellationToken = default) =>
        LoadPreferenceAsync(StoredDataKind.Rules, new UserRuleSet(1, []), PreferenceGuard.Validate, cancellationToken);

    public Task<Result<ManualOverrideSet>> LoadOverridesAsync(CancellationToken cancellationToken = default) =>
        LoadPreferenceAsync(StoredDataKind.Overrides, new ManualOverrideSet(1, []), PreferenceGuard.Validate, cancellationToken);

    public Task<Result<Unit>> SaveRulesAsync(UserRuleSet rules, CancellationToken cancellationToken = default) =>
        SavePreferenceAsync(rules, StoredDataKind.Rules, PreferenceGuard.Validate, ExtensionErrors.RulesSaveFailed, cancellationToken);

    public Task<Result<Unit>> SaveOverridesAsync(ManualOverrideSet overrides, CancellationToken cancellationToken = default) =>
        SavePreferenceAsync(overrides, StoredDataKind.Overrides, PreferenceGuard.Validate, ExtensionErrors.RulesSaveFailed, cancellationToken);

    private Task<Result<T>> LoadPreferenceAsync<T>(StoredDataKind kind, T defaults, Func<T, Result<Unit>> validate, CancellationToken ct) =>
        GuardedAsync(async () => !_fs.FileExists(DataPath(kind)) ? defaults :
            await ReadPreferenceAsync(DataPath(kind), validate, ct), ExtensionErrors.RulesLoadFailed, ct);

    private Task<Result<Unit>> SavePreferenceAsync<T>(T value, StoredDataKind kind, Func<T, Result<Unit>> validate,
        string error, CancellationToken ct) => GuardedAsync(async () =>
    {
        if (value is null) throw new StoreDataException(ExtensionErrors.InvalidData);
        // Freeze caller-owned arrays before the first disk await.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, StorageJson);
        ValidatePreferenceBytes(bytes, validate);
        var path = DataPath(kind);
        if (_fs.FileExists(path)) await ReadPreferenceAsync(path, validate, ct); // Never overwrite corrupt/unknown data.
        await CommitVerifiedAsync(path, bytes, MaxPreferenceBytes, ct);
        return new Unit();
    }, error, ct);

    private async Task<T> ReadPreferenceAsync<T>(string path, Func<T, Result<Unit>> validate, CancellationToken ct) =>
        ValidatePreferenceBytes(await _fs.ReadAllBytesAsync(path, MaxPreferenceBytes, ct), validate);

    private static T ValidatePreferenceBytes<T>(byte[] bytes, Func<T, Result<Unit>> validate)
    {
        if (bytes.Length > MaxPreferenceBytes) throw new InvalidDataException();
        CheckJson(bytes);
        using var json = JsonDocument.Parse(bytes);
        if (json.RootElement.TryGetProperty("schemaVersion", out var version) && version.GetInt32() != ExtensionVersion.Schema)
            throw new StoreDataException(ExtensionErrors.UnsupportedVersion);
        var value = JsonSerializer.Deserialize<T>(bytes, StorageJson) ?? throw new InvalidDataException();
        var valid = validate(value);
        if (!valid.Ok) throw new StoreDataException(valid.Code);
        return value;
    }

    // Used for every new mutable document: bounded read, previous-byte backup, atomic commit,
    // exact re-read, and rollback. Cancellation is honored before commit; recovery cannot be cancelled.
    private async Task CommitVerifiedAsync(string path, byte[] bytes, int limit, CancellationToken ct)
    {
        if (bytes.Length > limit) throw new InvalidDataException();
        var previous = _fs.FileExists(path) ? await _fs.ReadAllBytesAsync(path, limit, ct) : null;
        if (previous is not null)
        {
            await _fs.WriteAtomicAsync(path + ".bak", previous, ct);
            await RequireBytesAsync(path + ".bak", previous, limit, ct);
        }
        ct.ThrowIfCancellationRequested();
        try
        {
            await _fs.WriteAtomicAsync(path, bytes, CancellationToken.None);
            await RequireBytesAsync(path, bytes, limit, CancellationToken.None);
        }
        catch (Exception ex) when (IsDataFailure(ex))
        {
            // Even if rollback fails, the independently re-read .bak is retained.
            if (previous is not null)
            {
                await _fs.WriteAtomicAsync(path, previous, CancellationToken.None);
                await RequireBytesAsync(path, previous, limit, CancellationToken.None);
            }
            else if (_fs.FileExists(path)) _fs.Delete(path);
            throw;
        }
    }

    private async Task RequireBytesAsync(string path, byte[] expected, int limit, CancellationToken ct)
    {
        var actual = await _fs.ReadAllBytesAsync(path, limit, ct);
        if (!actual.AsSpan().SequenceEqual(expected)) throw new InvalidDataException("提交复读不一致。");
    }

    private async Task<Result<T>> GuardedAsync<T>(Func<Task<T>> action, string error, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { ct.ThrowIfCancellationRequested(); return Result<T>.Success(await action()); }
        catch (StoreDataException ex) { return Result<T>.Failure(ex.Code, ex.Message); }
        catch (Exception ex) when (IsDataFailure(ex))
        { return Result<T>.Failure(error, "本地数据操作失败；请检查文件完整性、权限与剩余空间。备份不会因失败自动删除。"); }
        finally { _gate.Release(); }
    }

    private static bool IsDataFailure(Exception ex) => IsStorageFailure(ex) || ex is JsonException or FormatException or OverflowException or InvalidOperationException or KeyNotFoundException;
    private sealed class StoreDataException(string code, string message = "数据版本、内容或确认不符合约定；未报告成功。") : IOException(message)
    { public string Code { get; } = code; }

    private string DataPath(StoredDataKind kind) => Path.Combine(_paths.Root, kind switch
    {
        StoredDataKind.Settings => "settings.json",
        StoredDataKind.Rules => "rules.json",
        StoredDataKind.Overrides => "overrides.json",
        StoredDataKind.SnapshotIndex => "index.json",
        _ => throw new StoreDataException(ExtensionErrors.InvalidData)
    });

    internal static void CheckJson(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes);
        CheckElement(document.RootElement);
        static void CheckElement(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw new InvalidDataException("重复的JSON字段。");
                    CheckElement(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (var item in element.EnumerateArray()) CheckElement(item);
        }
    }
}
