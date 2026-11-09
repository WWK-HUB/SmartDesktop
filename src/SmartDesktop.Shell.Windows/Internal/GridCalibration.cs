using SmartDesktop.Contracts;

namespace SmartDesktop.Shell.Windows;

internal sealed record CalibrationResult(
    int Columns,
    int Rows,
    int SpacingX,
    int SpacingY,
    int OriginX,
    int OriginY,
    Cell?[] Cells,
    bool Calibrated,
    bool OriginReused,
    string[] Issues)
{
    internal static CalibrationResult Empty { get; } = new(1, 1, 0, 0, 0, 0, [], false, false,
        ["GRID_UNCALIBRATED: 没有可用的网格度量。"]);
}

/// <summary>
/// 像素 → 格点标定。纯计算，不接触 COM，便于单元测试。
/// 约定：px = origin + col * spacing；origin 取图标像素的众数相位，因此对
/// 「位置在格点左上」和「位置在格点中心」两种 Shell 取值都成立。
/// </summary>
internal static class GridCalibration
{
    internal static CalibrationResult Compute(ProbeEnvironment environment, ProbeItem[] items, Point? originHint)
    {
        var viewSpacingX = environment.SpacingX;
        var viewSpacingY = environment.SpacingY;
        if (viewSpacingX <= 0 || viewSpacingY <= 0)
        {
            return new CalibrationResult(1, 1, viewSpacingX, viewSpacingY, 0, 0, new Cell?[items.Length], false, false,
                ["GRID_UNCALIBRATED: 网格间距不可用。"]);
        }

        var issues = new List<string>();
        var pitchNotes = new List<string>();
        var cells = new Cell?[items.Length];

        var positioned = items
            .Select((item, index) => (Item: item, Index: index))
            .Where(entry => entry.Item.PositionKnown)
            .ToArray();

        // IFolderView::GetSpacing 不一定等于图标真正的格距（实测 150% 缩放下给 112×150，实际 93×125），
        // 因此优先从图标坐标反推格距；推导值明显偏离视图间距时退回视图间距。
        var spacingX = positioned.Length >= 2
            ? DerivePitch(positioned.Select(entry => entry.Item.PixelX).ToArray(), viewSpacingX, "X", pitchNotes)
            : viewSpacingX;
        var spacingY = positioned.Length >= 2
            ? DerivePitch(positioned.Select(entry => entry.Item.PixelY).ToArray(), viewSpacingY, "Y", pitchNotes)
            : viewSpacingY;

        var columns = Math.Max(1, environment.ScreenWidth / spacingX);
        var rows = Math.Max(1, environment.ScreenHeight / spacingY);

        if (positioned.Length == 0)
        {
            return new CalibrationResult(columns, rows, spacingX, spacingY, 0, 0, cells, true, false, []);
        }

        var calibrated = true;
        var originReused = false;
        var originX = originHint?.X ?? 0;
        var originY = originHint?.Y ?? 0;
        if (originHint is null || !PhaseMatches(positioned.Select(entry => entry.Item.PixelX).ToArray(), spacingX, originX)
            || !PhaseMatches(positioned.Select(entry => entry.Item.PixelY).ToArray(), spacingY, originY))
        {
            originX = EstimatePhase(positioned.Select(entry => entry.Item.PixelX).ToArray(), spacingX, "X", issues);
            originY = EstimatePhase(positioned.Select(entry => entry.Item.PixelY).ToArray(), spacingY, "Y", issues);
            calibrated = issues.Count == 0;
        }
        else
        {
            originReused = true;
        }

        issues.AddRange(pitchNotes);

        foreach (var (item, index) in positioned)
        {
            var column = (int)Math.Round((item.PixelX - originX) / (double)spacingX);
            var row = (int)Math.Round((item.PixelY - originY) / (double)spacingY);

            if (column < 0)
            {
                issues.Add($"OUT_OF_GRID: 第 {index} 项列 {column} < 0，已夹取。");
                column = 0;
            }

            if (row < 0)
            {
                issues.Add($"OUT_OF_GRID: 第 {index} 项行 {row} < 0，已夹取。");
                row = 0;
            }

            if (column >= columns)
            {
                issues.Add($"OUT_OF_GRID: 第 {index} 项列 {column} 超出 {columns}，已夹取。");
                column = columns - 1;
            }

            if (row >= rows)
            {
                issues.Add($"OUT_OF_GRID: 第 {index} 项行 {row} 超出 {rows}，已夹取。");
                row = rows - 1;
            }

            cells[index] = new Cell(column, row);
        }

        return new CalibrationResult(columns, rows, spacingX, spacingY, originX, originY, cells, calibrated,
            originReused, issues.ToArray());
    }

    private static bool PhaseMatches(int[] pixels, int spacing, int origin)
    {
        var tolerance = Math.Max(2, spacing / 8);
        foreach (var pixel in pixels)
        {
            var residue = ((pixel - origin) % spacing + spacing) % spacing;
            var difference = Math.Min(residue, spacing - residue);
            if (difference > tolerance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 从图标坐标反推真实格距：取所有坐标差值的最大公约数，并要求它与视图间距相差不超过 25%。
    /// 视图间距明显偏离时退回视图间距（后续相位校验会把不一致判成未标定）。
    /// </summary>
    private static int DerivePitch(int[] values, int viewSpacing, string axis, List<string> notes)
    {
        var distinct = values.Distinct().OrderBy(value => value).ToArray();
        if (distinct.Length < 2)
        {
            return viewSpacing;
        }

        var pitch = 0;
        for (var index = 1; index < distinct.Length; index++)
        {
            pitch = Gcd(pitch, distinct[index] - distinct[0]);
        }

        if (pitch <= 0 || pitch < viewSpacing * 0.75 || pitch > viewSpacing * 1.25)
        {
            return viewSpacing;
        }

        if (pitch != viewSpacing)
        {
            notes.Add($"GRID_PITCH_CORRECTED: {axis} 轴实际格距 {pitch} 与 GetSpacing {viewSpacing} 不一致，已按图标位置校正。");
        }

        return pitch;
    }

    private static int Gcd(int left, int right)
    {
        while (right != 0)
        {
            (left, right) = (right, left % right);
        }

        return Math.Abs(left);
    }

    private static int EstimatePhase(int[] pixels, int spacing, string axis, List<string> issues)
    {
        var residues = pixels.Select(pixel => ((pixel % spacing) + spacing) % spacing).Order().ToArray();
        var median = residues[residues.Length / 2];
        var tolerance = Math.Max(2, spacing / 8);
        foreach (var residue in residues)
        {
            var difference = Math.Abs(residue - median);
            difference = Math.Min(difference, spacing - difference);
            if (difference > tolerance)
            {
                issues.Add($"GRID_UNCALIBRATED: {axis} 轴图标坐标不在同一网格相位。");
                break;
            }
        }

        return median;
    }
}

/// <summary>标定缓存：环境未变时复用上次 origin；显示环境变化必须失效后重新标定。</summary>
internal sealed class CalibrationCache
{
    private readonly object _gate = new();
    private string? _key;
    private Point? _origin;

    internal string? Key
    {
        get { lock (_gate) { return _key; } }
    }

    internal bool TryUse(string key, out Point origin)
    {
        lock (_gate)
        {
            if (_key == key && _origin is not null)
            {
                origin = _origin;
                return true;
            }
        }

        origin = new Point(0, 0);
        return false;
    }

    internal void Store(string key, Point origin)
    {
        lock (_gate)
        {
            _key = key;
            _origin = origin;
        }
    }

    internal void Invalidate()
    {
        lock (_gate)
        {
            _key = null;
            _origin = null;
        }
    }
}
