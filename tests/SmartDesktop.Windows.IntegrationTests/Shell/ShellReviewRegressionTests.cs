using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class ShellReviewRegressionTests
{
    private static WindowsShellAdapter Create(FakeDesktopProbe probe) => new(probe, TimeSpan.FromSeconds(5),
        TimeSpan.FromMilliseconds(50), () => DateTimeOffset.UtcNow, false);
    [Fact]
    public async Task Observed_change_then_restoration_never_revives_the_old_snapshot_version()
    {
        var probe = new FakeDesktopProbe();
        var original = probe.Result;
        await using var adapter = Create(probe);
        var before = (await adapter.ScanDesktopAsync()).Data!;
        probe.Result = Samples.Probe(Samples.Environment(session: "new-session"));
        Assert.True((await adapter.CheckForChangesAsync()).Data!.Changed);
        Assert.True(adapter.IsStateInvalid);
        probe.Result = original;
        var after = (await adapter.ScanDesktopAsync()).Data!;
        Assert.Equal(before.Fingerprint, after.Fingerprint);
        Assert.NotEqual(before.SnapshotId, after.SnapshotId);
    }
    [Fact]
    public async Task Failed_revalidation_invalidates_the_last_successful_state()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var before = (await adapter.ScanDesktopAsync()).Data!;
        probe.Failure = new InvalidOperationException("view unavailable");
        Assert.False((await adapter.CheckForChangesAsync()).Ok);
        Assert.True(adapter.IsStateInvalid);
        probe.Failure = null;
        Assert.NotEqual(before.SnapshotId, (await adapter.ScanDesktopAsync()).Data!.SnapshotId);
    }
    [Fact]
    public async Task Mutating_a_returned_snapshot_does_not_mutate_the_version_cache()
    {
        var probe = new FakeDesktopProbe();
        await using var adapter = Create(probe);
        var snapshot = (await adapter.ScanDesktopAsync()).Data!;
        snapshot.Items[0] = snapshot.Items[0] with { CurrentCell = new Cell(10, 10) };
        Assert.False((await adapter.CheckForChangesAsync()).Data!.Changed);
    }
    [Fact]
    public async Task Concurrent_scans_publish_one_stable_state_version()
    {
        await using var adapter = Create(new FakeDesktopProbe());
        var scans = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => adapter.ScanDesktopAsync()));
        Assert.All(scans, s => Assert.True(s.Ok));
        Assert.Single(scans.Select(s => s.Data!.SnapshotId).Distinct());
    }
    [Fact]
    public async Task Cancelled_queued_sta_work_does_not_start_after_the_caller_has_left()
    {
        await using var dispatcher = new StaDispatcher("review-cancel");
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = dispatcher.InvokeAsync(() => { started.Set(); release.Wait(TimeSpan.FromSeconds(5)); return 1; }, TimeSpan.FromSeconds(6));
        Assert.True(started.Wait(TimeSpan.FromSeconds(2)));
        var calls = 0;
        using var cancel = new CancellationTokenSource();
        var second = dispatcher.InvokeAsync(() => Interlocked.Increment(ref calls), TimeSpan.FromSeconds(5), cancel.Token);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        release.Set();
        await first;
        await dispatcher.InvokeAsync(() => 0, TimeSpan.FromSeconds(5));
        Assert.Equal(0, calls);
    }
}
