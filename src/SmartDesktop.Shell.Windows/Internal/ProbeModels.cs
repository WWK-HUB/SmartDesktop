using SmartDesktop.Contracts;

namespace SmartDesktop.Shell.Windows;

internal enum ProbeStage
{
    View,
    Tab,
    Session,
    Enumeration,
    Spacing,
    Display
}

internal sealed class ProbeUnavailableException(ProbeStage stage, int hresult, string message)
    : Exception($"{stage}: {message} (HRESULT=0x{hresult:X8})")
{
    internal ProbeStage Stage { get; } = stage;
    internal int HResultCode { get; } = hresult;
}

internal sealed record ProbeItem(
    string PersistentKey,
    string DisplayName,
    ItemKind Kind,
    bool Movable,
    bool PositionKnown,
    int PixelX,
    int PixelY,
    string? FileSystemPath = null,
    string? ShortcutTarget = null);

internal sealed record ProbeEnvironment(
    int MonitorCount,
    int ScreenWidth,
    int ScreenHeight,
    int WorkWidth,
    int WorkHeight,
    int DpiX,
    int DpiY,
    string SessionId,
    string? ExplorerVersion,
    bool AutoArrange,
    bool IconsVisible,
    bool FlagsKnown,
    int SpacingX,
    int SpacingY,
    bool SpacingFromView);

internal sealed record ProbeResult(ProbeEnvironment Environment, ProbeItem[] Items, string[] Notes);

/// <summary>原始桌面读取。实现可依赖 COM；上层只依赖该接口，便于用假数据测试。</summary>
internal interface IDesktopProbe : IDisposable
{
    ProbeResult Probe();
}
