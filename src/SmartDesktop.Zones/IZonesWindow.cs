using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

/// <summary>D: the visual surface the overlay drives. Production is a WPF window; tests use a recording fake.</summary>
public interface IZonesWindow : IDisposable
{
    bool IsVisible { get; }
    void Show(IReadOnlyList<Zone> zones, DesktopGrid grid);
    void Hide();
}

/// <summary>D: creates the window lazily so a failure to display leaves nothing behind.</summary>
public interface IZonesWindowFactory
{
    IZonesWindow Create();
}

/// <summary>Optional D-owned surface capability; callbacks run on the window's dispatcher.</summary>
public interface IZonesEnvironmentWindow : IZonesWindow
{
    event Action? EnvironmentInvalidated;
}
