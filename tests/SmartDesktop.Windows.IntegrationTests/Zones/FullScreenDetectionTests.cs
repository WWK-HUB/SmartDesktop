using SmartDesktop.Zones;

namespace SmartDesktop.Windows.IntegrationTests.Zones;

/// <summary>
/// The overlay must appear over our own window, so the full-screen detector must ignore
/// every window of this process. At 125% a 1000x720 logical window becomes 1300x900 physical,
/// which used to hide the desktop rectangle and suppress the zones overlay entirely.
/// </summary>
public sealed class FullScreenDetectionTests
{
    private const uint Shell = 900;
    private const uint Own = 901;
    private const uint Foreign = 902;

    private static bool Detect(
        nint foreground,
        uint foregroundProcess,
        int frontLeft = 0,
        int frontTop = 0,
        int frontRight = 1024,
        int frontBottom = 768,
        bool hasRect = true,
        nint ownWindow = 77)
        => ZoneEnvironmentMonitor.IsForeignFullScreen(
            foreground, ownWindow, foregroundProcess, Shell, Own,
            hasRect, frontLeft, frontTop, frontRight, frontBottom,
            0, 0, 1024, 768);

    [Fact]
    public void Own_window_covering_the_whole_desktop_is_not_a_foreign_full_screen_app()
    {
        Assert.False(Detect(4242, Own));
    }

    [Fact]
    public void Own_window_larger_than_the_desktop_at_125_percent_is_not_a_foreign_full_screen_app()
    {
        // 1000x720 logical at 1.25 scale lands on 1300x900 physical, beyond the 1024x768 desktop.
        Assert.False(Detect(4242, Own, 0, 0, 1300, 900));
    }

    [Fact]
    public void The_overlay_window_itself_never_counts()
    {
        Assert.False(Detect(77, Foreign));
    }

    [Fact]
    public void Shell_windows_never_count()
    {
        Assert.False(Detect(5000, Shell));
    }

    [Fact]
    public void Foreign_window_covering_the_desktop_counts()
    {
        Assert.True(Detect(6000, Foreign));
    }

    [Fact]
    public void Foreign_window_covering_more_than_the_desktop_counts()
    {
        Assert.True(Detect(6000, Foreign, -8, -8, 1032, 776));
    }

    [Fact]
    public void Foreign_window_that_covers_only_part_of_the_desktop_does_not_count()
    {
        Assert.False(Detect(6000, Foreign, 100, 100, 900, 700));
    }

    [Fact]
    public void A_window_that_starts_off_desktop_but_ends_inside_does_not_count()
    {
        Assert.False(Detect(6000, Foreign, -50, -50, 512, 384));
    }

    [Fact]
    public void Missing_foreground_or_rectangle_does_not_count()
    {
        Assert.False(Detect(0, Foreign));
        Assert.False(Detect(6000, Foreign, hasRect: false));
    }
}
