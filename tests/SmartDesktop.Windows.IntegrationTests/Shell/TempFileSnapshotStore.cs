using System.Text.Json;
using SmartDesktop.Contracts;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

/// <summary>
/// G2 关卡专用的临时文件快照存储：真正的执行前快照要能「写入 + 复读 + 校验」，
/// 不能用内存替身冒充。只写到 %TEMP%，不进入仓库。
/// </summary>
internal sealed class TempFileSnapshotStore : ISnapshotStore
{
    private readonly string _directory;

    internal TempFileSnapshotStore()
    {
        _directory = Path.Combine(Path.GetTempPath(), "smartdesktop-g2-snapshots");
        Directory.CreateDirectory(_directory);
    }

    internal string DirectoryPath => _directory;

    public async Task<Result<SnapshotRef>> SaveSnapshotAsync(DesktopSnapshot snapshot, SnapshotKind kind,
        CancellationToken cancellationToken = default)
    {
        var record = new SnapshotRecord(Guid.NewGuid(), ContractVersion.Schema, snapshot, DateTimeOffset.UtcNow, kind,
            string.Empty);
        record = record with { Checksum = ContractJson.Checksum(record) };
        var path = Path.Combine(_directory, $"{record.RecordId:N}.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(record, ContractJson.Options), cancellationToken)
            .ConfigureAwait(false);

        // 写完立刻复读一次，证明落盘可读再返回引用。
        var reloaded = await LoadSnapshotAsync(record.RecordId, cancellationToken).ConfigureAwait(false);
        if (!reloaded.Ok || reloaded.Data is null ||
            !string.Equals(reloaded.Data.Checksum, record.Checksum, StringComparison.Ordinal))
        {
            return Result<SnapshotRef>.Failure(ErrorCodes.SnapshotSaveFailed, "快照写入后复读校验失败。");
        }

        return Result<SnapshotRef>.Success(
            new SnapshotRef(record.RecordId, snapshot.SnapshotId, record.SavedAtUtc, record.Checksum));
    }

    public Task<Result<SnapshotSummary[]>> ListSnapshotsAsync(CancellationToken cancellationToken = default)
    {
        var summaries = Directory.EnumerateFiles(_directory, "*.json")
            .Select(path => (Path: path, Record: TryRead(path)))
            .Where(pair => pair.Record is not null)
            .Select(pair => new SnapshotSummary(pair.Record!.RecordId, pair.Record.SavedAtUtc, pair.Record.Kind, true,
                null))
            .ToArray();
        return Task.FromResult(Result<SnapshotSummary[]>.Success(summaries));
    }

    public async Task<Result<SnapshotRecord>> LoadSnapshotAsync(Guid recordId,
        CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(_directory, $"{recordId:N}.json");
        if (!File.Exists(path))
        {
            return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "快照文件不存在。");
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var record = await JsonSerializer.DeserializeAsync<SnapshotRecord>(stream, ContractJson.Options,
                cancellationToken).ConfigureAwait(false);
            if (record is null)
            {
                return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "快照文件为空。");
            }

            return Result<SnapshotRecord>.Success(record);
        }
        catch (JsonException)
        {
            return Result<SnapshotRecord>.Failure(ErrorCodes.StorageCorrupt, "快照文件不是合法 JSON。");
        }
    }

    private static SnapshotRecord? TryRead(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<SnapshotRecord>(File.ReadAllText(path), ContractJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
