using SmartDesktop.Contracts;

namespace SmartDesktop.Mocks;

/// <summary>Bounded synthetic events in memory. No disk, export, shell or snapshot cleanup.</summary>
public sealed class MockDiagnosticLog(int capacity = 1000) : IDiagnosticLog
{
    private readonly int _capacity = capacity is > 0 and <= 100000 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
    private readonly Queue<DiagnosticEvent> _events = [];
    public bool FailWrite { get; set; }
    public Task<Result<Unit>> WriteAsync(DiagnosticEvent entry, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var valid = PreferenceGuard.Validate(entry);
        if (!valid.Ok) return Task.FromResult(valid);
        if (FailWrite) return Task.FromResult(Result<Unit>.Failure(ExtensionErrors.DiagnosticWriteFailed, "模拟诊断写入失败；不代表业务成功。"));
        _events.Enqueue(ContractJson.Clone(entry));
        while (_events.Count > _capacity) _events.Dequeue();
        return Task.FromResult(Result<Unit>.Success(new(), "Mock：仅内存诊断。"));
    }
    public Task<Result<DiagnosticEvent[]>> ReadTraceAsync(string traceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(PreferenceGuard.ValidTraceId(traceId)
            ? Result<DiagnosticEvent[]>.Success(_events.Where(e => e.TraceId == traceId).Select(ContractJson.Clone).ToArray())
            : Result<DiagnosticEvent[]>.Failure(ExtensionErrors.InvalidData, "traceId必须是32位小写GUID十六进制。"));
    }
}
