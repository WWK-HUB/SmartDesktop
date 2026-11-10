using SmartDesktop.Zones;

namespace SmartDesktop.Windows.IntegrationTests.Zones;

/// <summary>
/// D: host selection is pure logic over a z-ordered candidate list, so 125% and 150% DPI layouts can be
/// checked without a real desktop. It never creates a WorkerW; a missing host must yield 0 (hide).
/// </summary>
public sealed class DesktopHostSelectionTests
{
    private static DesktopHostWindow Worker(nint handle, uint dpi = 120) =>
        new(handle, Worker: true, Visible: true, Width: 3840, Height: 2160, Dpi: dpi, Process: 42);

    private static DesktopHostWindow IconView(nint handle) =>
        new(handle, Worker: false, Visible: true, Width: 3840, Height: 2160, Dpi: 120, Process: 42);

    [Theory]
    [InlineData(120)] // 125%
    [InlineData(144)] // 150%
    public void Selects_the_worker_behind_the_icon_view(int dpi)
    {
        DesktopHostWindow[] siblings =
        [
            Worker(1, (uint)dpi),
            Worker(2, (uint)dpi) with { Worker = false },
            Worker(3, (uint)dpi)
        ];

        Assert.Equal((nint)3, DesktopHostSelection.Select(siblings, 2, 3840, 2160, (uint)dpi, 42));
    }

    [Fact]
    public void Returns_zero_when_there_is_no_worker_behind_the_anchor()
    {
        DesktopHostWindow[] siblings = [Worker(1), IconView(2), Worker(3) with { Visible = false }];

        Assert.Equal((nint)0, DesktopHostSelection.Select(siblings, 2, 3840, 2160, 120, 42));
        Assert.Equal((nint)0, DesktopHostSelection.Select(siblings, 99, 3840, 2160, 120, 42));
        Assert.Equal((nint)0, DesktopHostSelection.Select(siblings.Take(2).ToArray(), 2, 3840, 2160, 120, 42));
    }

    [Fact]
    public void Skips_invisible_wrong_size_wrong_dpi_and_foreign_process_workers()
    {
        DesktopHostWindow[] siblings =
        [
            Worker(1) with { Visible = false },
            Worker(2) with { Width = 0, Height = 0 },
            Worker(3) with { Dpi = 144 },
            Worker(4) with { Process = 99 },
            Worker(5) with { Dpi = 96 },
            IconView(6),
            Worker(7)
        ];

        Assert.Equal((nint)7, DesktopHostSelection.Select(siblings, 6, 3840, 2160, 120, 42));
        Assert.Equal((nint)0, DesktopHostSelection.Select(siblings.Take(6).ToArray(), 6, 3840, 2160, 120, 42));
    }

    [Fact]
    public void Rejects_invalid_inputs_instead_of_guessing_a_host()
    {
        DesktopHostWindow[] siblings = [IconView(1), Worker(2)];

        Assert.Equal((nint)0, DesktopHostSelection.Select(siblings, 0, 3840, 2160, 120, 42));
        Assert.Equal((nint)0, DesktopHostSelection.Select(siblings, 1, 0, 2160, 120, 42));
        Assert.Equal((nint)0, DesktopHostSelection.Select(siblings, 1, 3840, 2160, 0, 42));
        Assert.Equal((nint)0, DesktopHostSelection.Select(siblings, 1, 3840, 2160, 120, 0));
    }
}
