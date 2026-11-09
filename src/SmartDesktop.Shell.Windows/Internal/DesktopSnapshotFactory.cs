using SmartDesktop.Contracts;

namespace SmartDesktop.Shell.Windows;

internal sealed record SnapshotBuildResult(DesktopSnapshot Snapshot, bool Recalibrated);

/// <summary>把探针原始数据组装成冻结契约 DesktopSnapshot：标定、CanWrite 判定、告警、指纹。</summary>
internal static class DesktopSnapshotFactory
{
    internal static Result<SnapshotBuildResult> Build(ProbeResult probe, CalibrationCache cache)
    {
        var environment = probe.Environment;
        if (!environment.IconsVisible)
        {
            return Result<SnapshotBuildResult>.Failure(ErrorCodes.ScanUnavailable,
                "桌面图标未显示（FWF_NOICONS），拒绝扫描；请先开启「显示桌面图标」。");
        }

        var key = EnvironmentKey(environment);
        var hadCache = cache.Key is not null;
        Point? hint = cache.TryUse(key, out var cached) ? cached : null;
        var calibration = GridCalibration.Compute(environment, probe.Items, hint);
        var recalibrated = hadCache && !calibration.OriginReused;
        cache.Store(key, new Point(calibration.OriginX, calibration.OriginY));

        var warnings = new List<string>(probe.Notes);
        warnings.AddRange(calibration.Issues);

        var items = new List<DesktopItem>(probe.Items.Length);
        var unresolvedPositions = 0;
        var unresolvedIdentity = 0;
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < probe.Items.Length; index++)
        {
            var raw = probe.Items[index];
            var itemId = string.IsNullOrEmpty(raw.PersistentKey) ? $"degraded-{index}" : raw.PersistentKey;
            if (string.IsNullOrEmpty(raw.PersistentKey))
            {
                unresolvedIdentity++;
            }

            if (usedIds.Add(itemId) is false)
            {
                itemId = $"{itemId}#{index}";
                usedIds.Add(itemId);
                warnings.Add($"SCAN_INCOMPLETE: 第 {index} 项身份重复，已加序号区分。");
            }

            if (!raw.PositionKnown)
            {
                unresolvedPositions++;
            }

            var cell = index < calibration.Cells.Length ? calibration.Cells[index] : null;
            var kind = string.IsNullOrEmpty(raw.PersistentKey) ? ItemKind.Unsupported : raw.Kind;
            var movable = raw.Movable && kind != ItemKind.Unsupported && kind != ItemKind.Special;
            items.Add(new DesktopItem(
                itemId,
                raw.DisplayName,
                kind,
                cell,
                raw.PositionKnown ? new Point(raw.PixelX, raw.PixelY) : null,
                string.IsNullOrEmpty(raw.PersistentKey) ? null : raw.PersistentKey,
                BuildMetadata(kind, raw.PersistentKey),
                movable));
        }

        var cells = items.Where(item => item.CurrentCell is not null).Select(item => item.CurrentCell!).ToArray();
        var duplicateCells = cells.Length != cells.Distinct().Count();
        if (duplicateCells)
        {
            warnings.Add("SCAN_INCOMPLETE: 多个图标落在同一格点，禁止写入。");
        }

        if (unresolvedPositions > 0)
        {
            warnings.Add($"SCAN_INCOMPLETE: {unresolvedPositions} 项无法读取位置。");
        }

        if (unresolvedIdentity > 0)
        {
            warnings.Add($"SCAN_INCOMPLETE: {unresolvedIdentity} 项身份无法解析。");
        }

        if (calibration.Issues.Any(issue => issue.StartsWith("OUT_OF_GRID", StringComparison.Ordinal)))
        {
            warnings.Add("SCAN_INCOMPLETE: 有图标被夹取到网格边界，坐标不可信。");
        }

        if (!environment.FlagsKnown)
        {
            warnings.Add("FLAGS_UNKNOWN: 视图标志不可用，无法确认自动排列与图标可见性。");
        }

        if (environment.AutoArrange)
        {
            warnings.Add("AUTO_ARRANGE_ENABLED: 自动排列已开启，扫描可读但禁止写入。");
        }

        if (environment.MonitorCount != 1)
        {
            warnings.Add($"MULTI_MONITOR: 检测到 {environment.MonitorCount} 台显示器，基线仅支持单显示器。");
        }

        var canWrite = calibration.Calibrated
            && !warnings.Any(warning => warning.StartsWith("SCAN_INCOMPLETE", StringComparison.Ordinal))
            && environment.FlagsKnown
            && !environment.AutoArrange
            && environment.IconsVisible
            && environment.MonitorCount == 1
            && unresolvedPositions == 0
            && unresolvedIdentity == 0
            && !duplicateCells
            && calibration.SpacingX > 0
            && calibration.SpacingY > 0
            && items.All(item => item.CurrentCell is not null);

        var grid = new DesktopGrid(
            calibration.Columns,
            calibration.Rows,
            calibration.SpacingX,
            calibration.SpacingY,
            new Point(calibration.OriginX, calibration.OriginY),
            new DisplayInfo(
                environment.MonitorCount,
                environment.ScreenWidth,
                environment.ScreenHeight,
                environment.DpiX,
                environment.DpiY,
                environment.SessionId,
                environment.AutoArrange,
                environment.IconsVisible),
            calibration.Calibrated);

        var draft = new DesktopSnapshot(
            ContractVersion.Schema,
            Guid.Empty,
            DateTimeOffset.UtcNow,
            items.ToArray(),
            grid,
            string.Empty,
            canWrite,
            warnings.Distinct(StringComparer.Ordinal).ToArray());

        var fingerprint = ContractJson.ComputeFingerprint(draft);
        return Result<SnapshotBuildResult>.Success(new SnapshotBuildResult(draft with { Fingerprint = fingerprint },
            recalibrated));
    }

    internal static string EnvironmentKey(ProbeEnvironment environment) => string.Join('|',
        environment.SessionId,
        environment.MonitorCount,
        environment.ScreenWidth,
        environment.ScreenHeight,
        environment.DpiX,
        environment.DpiY,
        environment.SpacingX,
        environment.SpacingY,
        environment.AutoArrange,
        environment.IconsVisible,
        environment.FlagsKnown);

    private static ItemMeta? BuildMetadata(ItemKind kind, string persistentKey)
    {
        if (kind is not (ItemKind.File or ItemKind.Shortcut) || string.IsNullOrEmpty(persistentKey))
        {
            return null;
        }

        var extension = Path.GetExtension(persistentKey);
        return string.IsNullOrEmpty(extension) ? null : new ItemMeta(extension, null);
    }
}
