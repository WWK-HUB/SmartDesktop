using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SmartDesktop.Contracts;
using SmartDesktop.Application;

namespace SmartDesktop.App;

/// <summary>Read-only logical-cell diagram. These drawing coordinates are never sent to Shell.</summary>
public sealed class DesktopPreview : FrameworkElement
{
    public static readonly DependencyProperty SnapshotProperty = DependencyProperty.Register(nameof(Snapshot), typeof(DesktopSnapshot),
        typeof(DesktopPreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PlanProperty = DependencyProperty.Register(nameof(Plan), typeof(LayoutPlan),
        typeof(DesktopPreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public DesktopSnapshot? Snapshot { get => (DesktopSnapshot?)GetValue(SnapshotProperty); set => SetValue(SnapshotProperty, value); }
    public LayoutPlan? Plan { get => (LayoutPlan?)GetValue(PlanProperty); set => SetValue(PlanProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        dc.DrawRoundedRectangle(Brush("#24483F"), null, new Rect(0, 0, ActualWidth, ActualHeight), 6, 6);
        Text(dc, Plan is null ? "当前位置" : "目标位置", 14, 10, Brushes.White, ActualWidth - 28, 12);
        if (Snapshot is not { Grid.Columns: > 0, Grid.Rows: > 0 } snapshot)
        {
            var frame = new Pen(Brush("#628377"), 1);
            var inset = new Rect(12, 33, Math.Max(1, ActualWidth - 24), Math.Max(1, ActualHeight - 45));
            dc.DrawRoundedRectangle(null, frame, inset, 4, 4);
            Text(dc, "扫描后显示图标位置", 24, ActualHeight / 2, Brush("#C1D6CC"), ActualWidth - 28, 14);
            return;
        }
        var width = (ActualWidth - 28) / snapshot.Grid.Columns;
        var height = (ActualHeight - 46) / snapshot.Grid.Rows;
        if (width <= 0 || height <= 0) return;
        var pen = new Pen(Brush("#537167"), 0.5);
        for (var col = 0; col <= snapshot.Grid.Columns; col++)
            dc.DrawLine(pen, new System.Windows.Point(14 + col * width, 36), new System.Windows.Point(14 + col * width, ActualHeight - 10));
        for (var row = 0; row <= snapshot.Grid.Rows; row++)
            dc.DrawLine(pen, new System.Windows.Point(14, 36 + row * height), new System.Windows.Point(ActualWidth - 14, 36 + row * height));
        foreach (var zone in Plan?.Zones ?? [])
        {
            dc.DrawRectangle(Brush("#30574B"), new Pen(Brush("#95BFA9"), 1),
                new Rect(14 + zone.Col * width, 36 + zone.Row * height, zone.Width * width, zone.Height * height));
        }
        foreach (var item in snapshot.Items)
        {
            var cell = Plan?.TargetCells.FirstOrDefault(t => t.ItemId == item.ItemId)?.Cell ?? item.CurrentCell;
            if (cell is null || cell.Col < 0 || cell.Row < 0 || cell.Col >= snapshot.Grid.Columns || cell.Row >= snapshot.Grid.Rows) continue;
            var x = 16 + cell.Col * width;
            var y = 37 + cell.Row * height;
            var locked = Plan?.LockedPersistentKeys.Contains(item.PersistentKey, StringComparer.Ordinal) == true;
            dc.DrawRoundedRectangle(Brush(locked ? "#6A572D" : "#37715F"), new Pen(Brush("#B4CEB6"), 0.5),
                new Rect(x, y, Math.Max(1, width - 4), Math.Max(1, height - 2)), 2, 2);
            Text(dc, item.DisplayName, x + 3, y, Brushes.White, Math.Max(1, width - 10), Math.Min(11, height - 3));
        }
    }

    private static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    private void Text(DrawingContext dc, string text, double x, double y, Brush color, double maxWidth, double size)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Microsoft YaHei UI"), Math.Max(1, size), color, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = Math.Max(1, maxWidth), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        dc.DrawText(formatted, new System.Windows.Point(x, y));
    }
}
