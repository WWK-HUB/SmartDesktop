using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class SnapshotVersionCacheTests
{
    [Fact]
    public void Reuses_the_version_when_the_fingerprint_is_unchanged()
    {
        var cache = new SnapshotVersionCache();

        var first = cache.Resolve("fp-1");
        var second = cache.Resolve("fp-1");

        Assert.Equal(first, second);
        Assert.NotEqual(Guid.Empty, first);
    }

    [Fact]
    public void Issues_a_new_version_when_the_fingerprint_changes()
    {
        var cache = new SnapshotVersionCache();

        var first = cache.Resolve("fp-1");
        var second = cache.Resolve("fp-2");

        Assert.NotEqual(first, second);
        Assert.Equal("fp-2", cache.Fingerprint);
    }

    [Fact]
    public void Peek_does_not_commit_a_new_version()
    {
        var cache = new SnapshotVersionCache();
        var committed = cache.Resolve("fp-1");

        var peeked = cache.Peek("fp-2");

        Assert.NotEqual(committed, peeked);
        Assert.Equal("fp-1", cache.Fingerprint);
        Assert.Equal(committed, cache.SnapshotId);
    }
}

public sealed class EnvironmentChangeMonitorTests
{
    private DateTimeOffset _now = new(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);

    private EnvironmentChangeMonitor CreateMonitor(TimeSpan? debounce = null) =>
        new(() => _now, debounce ?? TimeSpan.FromMilliseconds(300));

    [Fact]
    public void Holds_the_signal_until_the_debounce_window_elapses()
    {
        var monitor = CreateMonitor();

        monitor.Signal();
        Assert.True(monitor.IsDirty);
        Assert.False(monitor.TryInvalidate());

        _now = _now.AddMilliseconds(301);
        Assert.True(monitor.TryInvalidate());
        Assert.False(monitor.IsDirty);
    }

    [Fact]
    public void Coalesces_repeated_signals_into_one_invalidation()
    {
        var monitor = CreateMonitor();
        for (var index = 0; index < 10; index++)
        {
            monitor.Signal();
            _now = _now.AddMilliseconds(20);
        }

        Assert.Equal(10, monitor.SignalCount);
        _now = _now.AddMilliseconds(400);
        Assert.True(monitor.TryInvalidate());
        Assert.False(monitor.TryInvalidate());
        Assert.Equal(1, monitor.InvalidationCount);
    }

    [Fact]
    public void Does_nothing_when_no_signal_arrived()
    {
        var monitor = CreateMonitor();
        _now = _now.AddSeconds(5);

        Assert.False(monitor.TryInvalidate());
        Assert.Equal(0, monitor.InvalidationCount);
    }

    [Fact]
    public void Clear_drops_pending_signals_after_a_successful_rescan()
    {
        var monitor = CreateMonitor();
        monitor.Signal();
        monitor.Clear();

        _now = _now.AddSeconds(1);
        Assert.False(monitor.TryInvalidate());
    }

    [Fact]
    public void Ignores_signals_and_invalidation_after_disposal()
    {
        var monitor = CreateMonitor();
        monitor.Dispose();

        monitor.Signal();
        _now = _now.AddSeconds(1);

        Assert.True(monitor.IsDisposed);
        Assert.False(monitor.IsDirty);
        Assert.False(monitor.TryInvalidate());
        Assert.Equal(0, monitor.SignalCount);
    }
}
