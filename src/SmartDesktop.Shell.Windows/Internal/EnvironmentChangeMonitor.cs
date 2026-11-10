namespace SmartDesktop.Shell.Windows;

/// <summary>
/// 环境变化去抖：短时间内多条系统事件合并成一次失效通知；释放后不再响应。
/// 时钟可注入，便于确定性地测试去抖窗口。
/// </summary>
internal sealed class EnvironmentChangeMonitor
{
    private readonly object _gate = new();
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeSpan _debounce;
    private DateTimeOffset? _windowStart;
    private bool _dirty;
    private bool _disposed;

    internal EnvironmentChangeMonitor(Func<DateTimeOffset> clock, TimeSpan debounce)
    {
        _clock = clock;
        _debounce = debounce;
    }

    internal long SignalCount { get; private set; }

    internal long InvalidationCount { get; private set; }

    internal bool IsDirty
    {
        get { lock (_gate) { return _dirty; } }
    }

    internal bool IsDisposed
    {
        get { lock (_gate) { return _disposed; } }
    }

    internal void Signal()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            SignalCount++;
            _dirty = true;
            _windowStart ??= _clock();
        }
    }

    /// <summary>去抖窗口结束后返回一次 true；同一窗口内的重复事件不会重复通知。</summary>
    internal bool TryInvalidate()
    {
        lock (_gate)
        {
            if (_disposed || !_dirty || _windowStart is null)
            {
                return false;
            }

            if (_clock() - _windowStart.Value < _debounce)
            {
                return false;
            }

            _dirty = false;
            _windowStart = null;
            InvalidationCount++;
            return true;
        }
    }

    /// <summary>一次成功重核验后清空待处理信号。</summary>
    internal void Clear()
    {
        lock (_gate)
        {
            _dirty = false;
            _windowStart = null;
        }
    }

    internal void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _dirty = false;
            _windowStart = null;
        }
    }
}
