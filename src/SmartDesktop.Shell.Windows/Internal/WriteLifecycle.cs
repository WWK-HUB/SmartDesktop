using SmartDesktop.Contracts;

namespace SmartDesktop.Shell.Windows;

/// <summary>写入会话的状态（B-07）。</summary>
internal enum ShellWriteState
{
    Idle,
    Sending,
    InFlight,
    Blocked
}

/// <summary>
/// 一次写入尝试的追踪：区分「STA 任务已开始」「COM 调用已发出」「已完成/超时」。
/// 只有 Sent=true 之后的超时/异常才是「结果未知」，必须锁住会话。
/// </summary>
internal sealed class WriteAttempt
{
    private static long _nextId;

    internal WriteAttempt(string operation, string traceId, DateTimeOffset startedUtc, Guid sourceSnapshotId)
    {
        CallId = Interlocked.Increment(ref _nextId);
        Operation = operation;
        TraceId = traceId;
        StartedUtc = startedUtc;
        SourceSnapshotId = sourceSnapshotId;
    }

    internal long CallId { get; }

    internal string Operation { get; }

    internal string TraceId { get; }

    internal DateTimeOffset StartedUtc { get; }

    internal Guid SourceSnapshotId { get; }

    /// <summary>STA 线程已经取到这个任务并开始执行。</summary>
    internal bool Started { get; private set; }

    /// <summary>写调用（SelectAndPositionItems）已经发出；此后失败都属于结果未知。</summary>
    internal bool Sent { get; private set; }

    internal void MarkStarted() => Started = true;

    internal void MarkSent() => Sent = true;
}

/// <summary>供调用方（阶段 3 先给测试与诊断用）读取的写入状态。</summary>
internal sealed record ShellWriteStatus(
    ShellWriteState State,
    long? CallId,
    string? TraceId,
    DateTimeOffset? StartedUtc,
    bool Sent,
    string? LastCode,
    string Guidance);

/// <summary>写诊断不抛异常，失败不影响主流程。</summary>
internal sealed class WriteDiagnostics
{
    private readonly IDiagnosticLog? _log;

    internal WriteDiagnostics(IDiagnosticLog? log) => _log = log;

    internal async Task WriteAsync(string traceId, DiagnosticLevel level, string operation, string code,
        int? itemCount, CancellationToken cancellationToken = default)
    {
        if (_log is null)
        {
            return;
        }

        try
        {
            await _log.WriteAsync(new DiagnosticEvent(DateTimeOffset.UtcNow, traceId, level, operation, code,
                itemCount), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 诊断失败不得改变写入结果。
        }
    }
}
