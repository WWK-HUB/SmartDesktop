using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class StaDispatcherTests
{
    [Fact]
    public async Task Runs_work_on_a_dedicated_sta_thread()
    {
        await using var dispatcher = new StaDispatcher("test-sta");

        var apartment = await dispatcher.InvokeAsync(() => Thread.CurrentThread.GetApartmentState(),
            TimeSpan.FromSeconds(5));

        Assert.Equal(ApartmentState.STA, apartment);
    }

    [Fact]
    public async Task Serializes_concurrent_invocations()
    {
        await using var dispatcher = new StaDispatcher("test-serial");
        var active = 0;
        var maxActive = 0;

        var work = Enumerable.Range(0, 3).Select(_ => dispatcher.InvokeAsync(() =>
        {
            var current = Interlocked.Increment(ref active);
            InterlockedMax(ref maxActive, current);
            Thread.Sleep(60);
            Interlocked.Decrement(ref active);
            return current;
        }, TimeSpan.FromSeconds(5))).ToArray();

        await Task.WhenAll(work);

        Assert.Equal(1, maxActive);
    }

    [Fact]
    public async Task Times_out_slow_work()
    {
        await using var dispatcher = new StaDispatcher("test-timeout");

        await Assert.ThrowsAsync<TimeoutException>(() => dispatcher.InvokeAsync(() =>
        {
            Thread.Sleep(300);
            return 1;
        }, TimeSpan.FromMilliseconds(40)));
    }

    [Fact]
    public async Task Rejects_work_after_disposal()
    {
        var dispatcher = new StaDispatcher("test-dispose");
        await dispatcher.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            dispatcher.InvokeAsync(() => 1, TimeSpan.FromSeconds(1)));
    }

    private static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);
        while (value > current)
        {
            var observed = Interlocked.CompareExchange(ref target, value, current);
            if (observed == current)
            {
                return;
            }

            current = observed;
        }
    }
}
