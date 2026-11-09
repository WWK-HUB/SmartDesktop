using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class DesktopSnapshotFactoryTests
{
    [Fact]
    public void Builds_a_writable_snapshot_from_a_healthy_probe()
    {
        var result = DesktopSnapshotFactory.Build(Samples.Probe(), new CalibrationCache());

        Assert.True(result.Ok);
        var snapshot = result.Data!.Snapshot;
        Assert.True(snapshot.CanWrite);
        Assert.True(snapshot.Grid.Calibrated);
        Assert.Equal(ContractVersion.Schema, snapshot.SchemaVersion);
        Assert.Equal(ContractJson.ComputeFingerprint(snapshot), snapshot.Fingerprint);
        Assert.All(snapshot.Items, item => Assert.NotNull(item.CurrentCell));
        Assert.Equal(ContractJson.ComputeFingerprint(snapshot), ContractJson.ComputeFingerprint(snapshot with { SnapshotId = Guid.NewGuid() }));
    }

    [Fact]
    public void Marks_special_shell_items_as_immovable()
    {
        var snapshot = Build(Samples.Probe());

        var recycleBin = snapshot.Items.Single(item => item.ItemId.StartsWith("::{", StringComparison.Ordinal));
        Assert.Equal(ItemKind.Special, recycleBin.Kind);
        Assert.False(recycleBin.Movable);
        Assert.True(snapshot.CanWrite);
    }

    [Fact]
    public void Refuses_to_scan_when_desktop_icons_are_hidden()
    {
        var result = DesktopSnapshotFactory.Build(
            Samples.Probe(Samples.Environment(iconsVisible: false)), new CalibrationCache());

        Assert.False(result.Ok);
        Assert.Equal(ErrorCodes.ScanUnavailable, result.Code);
    }

    [Fact]
    public void Blocks_writes_when_auto_arrange_is_enabled()
    {
        var snapshot = Build(Samples.Probe(Samples.Environment(autoArrange: true)));

        Assert.False(snapshot.CanWrite);
        Assert.Contains(snapshot.Warnings, warning => warning.StartsWith("AUTO_ARRANGE_ENABLED", StringComparison.Ordinal));
        Assert.True(snapshot.Grid.Display.AutoArrange);
    }

    [Fact]
    public void Blocks_writes_when_view_flags_are_unknown()
    {
        var snapshot = Build(Samples.Probe(Samples.Environment(flagsKnown: false)));

        Assert.False(snapshot.CanWrite);
        Assert.Contains(snapshot.Warnings, warning => warning.StartsWith("FLAGS_UNKNOWN", StringComparison.Ordinal));
    }

    [Fact]
    public void Blocks_writes_on_multi_monitor_desktops()
    {
        var snapshot = Build(Samples.Probe(Samples.Environment(monitors: 2)));

        Assert.False(snapshot.CanWrite);
        Assert.Contains(snapshot.Warnings, warning => warning.StartsWith("MULTI_MONITOR", StringComparison.Ordinal));
        Assert.Equal(2, snapshot.Grid.Display.MonitorCount);
    }

    [Fact]
    public void Blocks_writes_when_an_item_position_is_unreadable()
    {
        var items = new[]
        {
            Samples.Item(@"C:\d\a.lnk", 0, 0),
            Samples.Item(@"C:\d\b.lnk", 0, 0, positionKnown: false)
        };

        var snapshot = Build(Samples.Probe(null, items));

        Assert.False(snapshot.CanWrite);
        Assert.Null(snapshot.Items[1].CurrentCell);
        Assert.Contains(snapshot.Warnings, warning => warning.StartsWith("SCAN_INCOMPLETE", StringComparison.Ordinal));
    }

    [Fact]
    public void Blocks_writes_when_two_icons_share_one_cell()
    {
        var items = new[]
        {
            Samples.Item(@"C:\d\a.lnk", 0, 0),
            Samples.Item(@"C:\d\b.lnk", 0, 0)
        };

        var snapshot = Build(Samples.Probe(null, items));

        Assert.False(snapshot.CanWrite);
        Assert.Contains(snapshot.Warnings, warning => warning.Contains("同一格点", StringComparison.Ordinal));
    }

    [Fact]
    public void Blocks_writes_when_the_grid_cannot_be_calibrated()
    {
        var snapshot = Build(Samples.Probe(Samples.Environment(spacingX: 0, spacingY: 0)));

        Assert.False(snapshot.CanWrite);
        Assert.False(snapshot.Grid.Calibrated);
    }

    [Fact]
    public void Accepts_an_empty_desktop_as_writable()
    {
        var empty = new ProbeResult(Samples.Environment(), [], []);
        var snapshot = Build(empty);

        Assert.True(snapshot.CanWrite);
        Assert.Empty(snapshot.Items);
    }

    [Fact]
    public void Reports_recalibration_when_the_display_environment_changes()
    {
        var cache = new CalibrationCache();
        var first = DesktopSnapshotFactory.Build(Samples.Probe(), cache);
        Assert.True(first.Ok);
        Assert.False(first.Data!.Recalibrated);

        var changed = DesktopSnapshotFactory.Build(
            Samples.Probe(Samples.Environment(dpi: 120, session: "explorer-2-200")), cache);

        Assert.True(changed.Ok);
        Assert.True(changed.Data!.Recalibrated);
    }

    [Fact]
    public void Produces_a_new_fingerprint_when_a_position_changes()
    {
        var before = Build(Samples.Probe());
        var after = Build(Samples.Probe(null, [Samples.Item(@"C:\d\a.lnk", 96, 0)]));

        Assert.NotEqual(before.Fingerprint, after.Fingerprint);
    }

    private static DesktopSnapshot Build(ProbeResult probe)
    {
        var result = DesktopSnapshotFactory.Build(probe, new CalibrationCache());
        Assert.True(result.Ok, result.Message);
        return result.Data!.Snapshot;
    }
}
