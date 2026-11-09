using SmartDesktop.Contracts;
using SmartDesktop.Shell.Windows;

namespace SmartDesktop.Windows.IntegrationTests.Shell;

internal sealed class FakeDesktopProbe : IDesktopProbe
{
    internal ProbeResult Result { get; set; } = Samples.Probe();

    internal Exception? Failure { get; set; }

    internal TimeSpan Delay { get; set; }

    internal int Calls { get; private set; }

    internal int Disposals { get; private set; }

    public ProbeResult Probe()
    {
        Calls++;
        if (Delay > TimeSpan.Zero)
        {
            Thread.Sleep(Delay);
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        return Result;
    }

    public void Dispose() => Disposals++;
}

internal static class Samples
{
    internal static ProbeEnvironment Environment(
        int spacingX = 96,
        int spacingY = 106,
        int dpi = 96,
        int monitors = 1,
        bool flagsKnown = true,
        bool autoArrange = false,
        bool iconsVisible = true,
        string session = "explorer-1-100",
        int screenWidth = 1920,
        int screenHeight = 1080) =>
        new(monitors, screenWidth, screenHeight, screenWidth, screenHeight, dpi, dpi, session, "10.0.26100",
            autoArrange, iconsVisible, flagsKnown, spacingX, spacingY, true);

    internal static ProbeItem Item(string key, int x, int y, ItemKind kind = ItemKind.Shortcut,
        bool positionKnown = true, bool movable = true) =>
        new(key, $"name-{key}", kind, movable, positionKnown, x, y);

    internal static ProbeResult Probe(ProbeEnvironment? environment = null, params ProbeItem[] items) =>
        new(environment ?? Environment(), items.Length == 0 ? DefaultItems : items, []);

    internal static ProbeItem[] DefaultItems { get; } =
    [
        Item(@"C:\Users\tester\Desktop\alpha.lnk", 0, 0),
        Item(@"C:\Users\tester\Desktop\beta.lnk", 96, 106),
        Item(@"C:\Users\tester\Desktop\myweb", 192, 212, ItemKind.Folder),
        Item("::{645FF040-5081-101B-9F08-00AA002F954E}", 288, 0, ItemKind.Special, movable: false)
    ];
}
