using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Zones;

namespace SmartDesktop.App;

/// <summary>A-09: the switchable adapter boundary. Mock stays the default; Native is opt-in per launch.</summary>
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
    /// <summary>Test hook: makes the desktop change between preview and confirmation (rename one seeded file).</summary>
    Action? EnvironmentChange { get; }
}

internal static class ZonesOverlayFactory
{
    /// <summary>Real overlay stays disabled until G3 is independently accepted; the entry explains why.</summary>
    public static (IZonesOverlay Overlay, ZonesAvailability Availability) CreateReal()
    {
        var overlay = new WindowsZonesOverlay();
        var detail = "真实 Zones 覆盖层已接入但默认禁用：" +
            "需先用 100% / 125% DPI、单/多显示器与 Explorer 重启场景完成 G3 独立验收，再显式开启。" +
            "当前保持 Native；Mock 的 Z 状态不能作为真实视觉能力证据。";
        return (overlay, ZonesAvailability.RealUnavailable(detail));
    }
}

public sealed record NativeAdapterOptions(string SettingsRoot, bool AllowRealWrite);
