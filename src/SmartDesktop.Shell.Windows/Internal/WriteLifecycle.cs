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
    private readonly object _gate = new();
    private bool _sent;
    private bool _abandoned;
    private volatile bool _started;
    private volatile bool _finished;
    private readonly Action? _onDispatch;

    internal WriteAttempt(string operation, string traceId, DateTimeOffset startedUtc, Guid sourceSnapshotId,
        Action? onDispatch = null)
    {
        CallId = Interlocked.Increment(ref _nextId);
        Operation = operation;
        TraceId = traceId;
        StartedUtc = startedUtc;
        SourceSnapshotId = sourceSnapshotId;
        _onDispatch = onDispatch;
    }

    internal long CallId { get; }

    internal string Operation { get; }

    internal string TraceId { get; }

    internal DateTimeOffset StartedUtc { get; }

    internal Guid SourceSnapshotId { get; }

    /// <summary>STA 线程已经取到这个任务并开始执行。</summary>
    internal bool Started => _started;

    internal bool InFlight => _started && !_finished;

    /// <summary>写调用（SelectAndPositionItems）已经发出；此后失败都属于结果未知。</summary>
    internal bool Sent { get { lock (_gate) { return _sent; } } }

    internal void MarkStarted() => _started = true;

    internal void MarkFinished() => _finished = true;

    internal void Abandon()
    {
        lock (_gate) { _abandoned = true; }
    }

    // A timed-out preparation must never send the first or any subsequent batch.
    internal void MarkSent()
    {
        lock (_gate)
        {
            if (_abandoned)
            {
                throw new OperationCanceledException("写入等待已结束，不再发送后续调用。");
            }

            _sent = true;
            _onDispatch?.Invoke();
        }
    }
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
