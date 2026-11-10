namespace SmartDesktop.Zones;

/// <summary>
/// D: the real overlay stays off until G3 is recorded. Callers must opt in explicitly;
/// a prototype is never silently presented as a verified capability.
/// </summary>
public sealed record ZonesOverlayOptions(bool Enabled)
{
    public static ZonesOverlayOptions Disabled { get; } = new(false);
    public static ZonesOverlayOptions Prototype { get; } = new(true);
}
