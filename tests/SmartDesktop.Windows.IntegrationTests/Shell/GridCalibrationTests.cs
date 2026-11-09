using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

public sealed class GridCalibrationTests
{
    [Fact]
    public void Maps_pixels_to_cells_when_positions_sit_on_cell_corners()
    {
        var items = new[]
        {
            Samples.Item(@"C:\d\a.lnk", 0, 0),
            Samples.Item(@"C:\d\b.lnk", 96, 106),
            Samples.Item(@"C:\d\c.lnk", 288, 212)
        };

        var result = GridCalibration.Compute(Samples.Environment(), items, null);

        Assert.True(result.Calibrated);
        Assert.Empty(result.Issues);
        Assert.Equal(new SmartDesktop.Contracts.Cell(0, 0), result.Cells[0]);
        Assert.Equal(new SmartDesktop.Contracts.Cell(1, 1), result.Cells[1]);
        Assert.Equal(new SmartDesktop.Contracts.Cell(3, 2), result.Cells[2]);
        Assert.Equal(20, result.Columns); // 1920 / 96
        Assert.Equal(10, result.Rows);    // 1080 / 106
    }

    [Fact]
    public void Maps_pixels_to_cells_when_positions_sit_on_cell_centres()
    {
        var items = new[]
        {
            Samples.Item(@"C:\d\a.lnk", 48, 53),
            Samples.Item(@"C:\d\b.lnk", 144, 159)
        };

        var result = GridCalibration.Compute(Samples.Environment(), items, null);

        Assert.True(result.Calibrated);
        Assert.Equal(new SmartDesktop.Contracts.Cell(0, 0), result.Cells[0]);
        Assert.Equal(new SmartDesktop.Contracts.Cell(1, 1), result.Cells[1]);
        Assert.Equal(48, result.OriginX);
        Assert.Equal(53, result.OriginY);
    }

    [Fact]
    public void Rejects_positions_that_do_not_share_one_grid_phase()
    {
        var items = new[]
        {
            Samples.Item(@"C:\d\a.lnk", 0, 0),
            Samples.Item(@"C:\d\b.lnk", 50, 0)
        };

        var result = GridCalibration.Compute(Samples.Environment(), items, null);

        Assert.False(result.Calibrated);
        Assert.Contains(result.Issues, issue => issue.StartsWith("GRID_UNCALIBRATED", StringComparison.Ordinal));
    }

    [Fact]
    public void Clamps_cells_outside_the_calibrated_grid()
    {
        var items = new[]
        {
            Samples.Item(@"C:\d\a.lnk", 0, 0),
            Samples.Item(@"C:\d\b.lnk", 4000, 4000)
        };

        var result = GridCalibration.Compute(Samples.Environment(), items, null);

        Assert.Contains(result.Issues, issue => issue.StartsWith("OUT_OF_GRID", StringComparison.Ordinal));
        var clamped = result.Cells[1];
        Assert.NotNull(clamped);
        Assert.Equal(result.Columns - 1, clamped!.Col);
        Assert.Equal(result.Rows - 1, clamped.Row);
    }

    [Fact]
    public void Leaves_unknown_positions_unmapped()
    {
        var items = new[]
        {
            Samples.Item(@"C:\d\a.lnk", 0, 0),
            Samples.Item("", 0, 0, positionKnown: false)
        };

        var result = GridCalibration.Compute(Samples.Environment(), items, null);

        Assert.NotNull(result.Cells[0]);
        Assert.Null(result.Cells[1]);
    }

    [Fact]
    public void Reuses_cached_origin_when_the_environment_is_unchanged()
    {
        var items = new[] { Samples.Item(@"C:\d\a.lnk", 48, 53) };
        var cache = new CalibrationCache();
        var environment = Samples.Environment();
        var key = DesktopSnapshotFactory.EnvironmentKey(environment);

        var first = GridCalibration.Compute(environment, items, null);
        cache.Store(key, new SmartDesktop.Contracts.Point(first.OriginX, first.OriginY));

        Assert.True(cache.TryUse(key, out var cached));
        var second = GridCalibration.Compute(environment, items, cached);

        Assert.True(second.OriginReused);
        Assert.Equal(first.OriginX, second.OriginX);
    }

    [Fact]
    public void Ignores_a_stale_origin_hint_after_the_environment_changes()
    {
        var items = new[] { Samples.Item(@"C:\d\a.lnk", 48, 53) };
        var cached = new SmartDesktop.Contracts.Point(5, 7);

        var result = GridCalibration.Compute(Samples.Environment(), items, cached);

        Assert.False(result.OriginReused);
        Assert.Equal(48, result.OriginX);
    }

    [Fact]
    public void Returns_uncalibrated_when_spacing_is_unavailable()
    {
        var result = GridCalibration.Compute(Samples.Environment(spacingX: 0, spacingY: 0),
            [Samples.Item(@"C:\d\a.lnk", 0, 0)], null);

        Assert.False(result.Calibrated);
        Assert.Contains(result.Issues, issue => issue.StartsWith("GRID_UNCALIBRATED", StringComparison.Ordinal));
    }
}
