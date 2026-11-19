using SmartDesktop.Application;
using SmartDesktop.Contracts;

namespace SmartDesktop.App;

/// <summary>Native is the product mode; Mock is an explicit development mode.</summary>
public enum AdapterMode { Mock, Native }

public interface IAppSession : IAsyncDisposable
{
    AdapterMode Mode { get; }
    string AdapterSummary { get; }
    string AvailabilityNote { get; }
    IShellAdapter Shell { get; }
    AppCoordinator Coordinator { get; }
    DesktopWorkspace Workspace { get; }
    IZonesOverlay Zones { get; }
    ZonesAvailability ZonesAvailability { get; }
    /// <summary>Mock-only test hook for a desktop change between preview and confirmation.</summary>
    Action? EnvironmentChange { get; }
}
