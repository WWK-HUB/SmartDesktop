namespace SmartDesktop.Shell.Windows;

/// <summary>
/// 状态版本：同一 Shell 会话内，内容完全一致的重扫复用 snapshotId；
/// 集合/身份/坐标/环境任一变化都换成新版本（ADR-0001 第 4 条）。
/// </summary>
internal sealed class SnapshotVersionCache
{
    private readonly object _gate = new();
    private string? _fingerprint;
    private Guid _snapshotId;

    internal string? Fingerprint
    {
        get { lock (_gate) { return _fingerprint; } }
    }

    internal Guid? SnapshotId
    {
        get { lock (_gate) { return _snapshotId == Guid.Empty ? null : _snapshotId; } }
    }

    internal Guid Resolve(string fingerprint)
    {
        lock (_gate)
        {
            if (_fingerprint == fingerprint && _snapshotId != Guid.Empty)
            {
                return _snapshotId;
            }

            _fingerprint = fingerprint;
            _snapshotId = Guid.NewGuid();
            return _snapshotId;
        }
    }

    internal void Invalidate()
    {
        lock (_gate) { _fingerprint = null; _snapshotId = Guid.Empty; }
    }

    /// <summary>只读预演：不改变当前版本，供变更检测使用。</summary>
    internal Guid Peek(string fingerprint)
    {
        lock (_gate)
        {
            return _fingerprint == fingerprint && _snapshotId != Guid.Empty ? _snapshotId : Guid.NewGuid();
        }
    }
}
