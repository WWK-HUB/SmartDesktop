using SmartDesktop.Contracts;
using SmartDesktop.Zones;

namespace SmartDesktop.Windows.IntegrationTests.Zones;

public sealed class EnvironmentLeaseTests
{
    [Theory]
    [InlineData("shell")]
    [InlineData("process")]
    [InlineData("dpi")]
    [InlineData("size")]
    [InlineData("unavailable")]
    public void Changed_observation_invalidates_once_and_never_auto_rearms(string change)
    {
        var notifications = 0;
        var lease = new ZoneEnvironmentLease(() => notifications++);
        var initial = new ZoneEnvironment(10, 20, 1920, 1080, 96, true);
        lease.Arm(initial, ZonesFixture.Snapshot().Grid.Display);
        lease.Observe(initial);
        Assert.Equal(0, notifications);
        var changed = change switch
        {
            "shell" => initial with { Shell = 11 },
            "process" => initial with { Process = 21 },
            "dpi" => initial with { Dpi = 120 },
            "size" => initial with { Width = 1600 },
            _ => initial with { Available = false }
        };
        lease.Observe(changed); lease.Observe(initial); lease.Invalidate();
        Assert.Equal(1, notifications);
        Assert.False(lease.IsArmed);
    }

    [Fact]
    public void Display_mismatch_fails_before_acquiring_a_lease_and_rearm_requires_explicit_validation()
    {
        var notifications = 0;
        var lease = new ZoneEnvironmentLease(() => notifications++);
        var initial = new ZoneEnvironment(10, 20, 1920, 1080, 96, true);
        var display = ZonesFixture.Snapshot().Grid.Display;
        Assert.Throws<InvalidOperationException>(() => lease.Arm(initial, display with { DpiX = 120, DpiY = 120 }));
        Assert.False(lease.IsArmed);
        lease.Arm(initial, display);
        Assert.Throws<InvalidOperationException>(() => lease.Arm(initial with { Shell = 11 }, display));
        Assert.Equal(1, notifications);
        Assert.False(lease.IsArmed);
        lease.Arm(initial with { Shell = 11 }, display);
        Assert.True(lease.IsArmed);
        lease.Clear(); lease.Invalidate();
        Assert.Equal(1, notifications);
    }
}
