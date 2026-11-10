using SmartDesktop.Contracts;
using SmartDesktop.Zones;

namespace SmartDesktop.Windows.IntegrationTests.Zones;

internal sealed class FakeZonesWindow : IZonesWindow
{
    public bool IsVisible { get; private set; }
    public int ShowCalls { get; private set; }
    public int HideCalls { get; private set; }
    public int DisposeCalls { get; private set; }
    public Zone[] LastZones { get; private set; } = [];
    public Exception? ShowFailure { get; set; }
    public Exception? HideFailure { get; set; }
    public Exception? DisposeFailure { get; set; }

    public void Show(IReadOnlyList<Zone> zones, DesktopGrid grid)
    {
        ShowCalls++;
        if (ShowFailure is not null) throw ShowFailure;
        LastZones = [.. zones];
        IsVisible = true;
    }

    public void Hide()
    {
        HideCalls++;
        if (HideFailure is not null) throw HideFailure;
        IsVisible = false;
    }

    public void Dispose()
    {
        DisposeCalls++;
        if (DisposeFailure is not null) throw DisposeFailure;
        IsVisible = false;
    }
}

internal sealed class FakeZonesWindowFactory : IZonesWindowFactory
{
    public FakeZonesWindow Window { get; } = new();
    public int CreateCalls { get; private set; }

    public IZonesWindow Create()
    {
        CreateCalls++;
        return Window;
    }
}
