using SmartDesktop.Contracts;

namespace SmartDesktop.Zones;

/// <summary>One verified environment observation; invalidation consumes it and cannot auto-reshow.</summary>
internal sealed class ZoneEnvironmentLease(Action invalidate)
{
    private ZoneEnvironment? _baseline;
    internal bool IsArmed => _baseline is not null;
    internal void Arm(ZoneEnvironment current, DisplayInfo display)
    {
        if (!current.Available || current.Width != display.WidthPixels || current.Height != display.HeightPixels ||
            current.Dpi != display.DpiX || display.DpiX != display.DpiY)
            throw new InvalidOperationException("当前桌面、缩放、锁屏或全屏状态不允许显示分区。");
        if (_baseline is not null && current != _baseline)
        {
            Invalidate();
            throw new InvalidOperationException("桌面环境已变化，需重新扫描核验。");
        }
        _baseline = current;
    }
    internal void Observe(ZoneEnvironment current) { if (_baseline is not null && current != _baseline) Invalidate(); }
    internal void Invalidate()
    {
        if (_baseline is null) return;
        _baseline = null;
        invalidate();
    }
    internal void Clear() => _baseline = null;
}
