using System.Windows;
using System.Windows.Media;

namespace SmartDesktop.App;

internal sealed record PartitionAppearance(int Rgb = 0x1C2B27, int Transparency = 8, int Radius = 15)
{
    internal static PartitionAppearance Default { get; } = new();
    internal Color Color => System.Windows.Media.Color.FromRgb((byte)(Rgb >> 16), (byte)(Rgb >> 8), (byte)Rgb);

    internal PartitionAppearance Normalize() => new(Math.Clamp(Rgb, 0, 0xFFFFFF),
        Math.Clamp(Transparency, 0, 100), Math.Clamp(Radius, 0, 28));

    internal static int Pack(Color color) => (color.R << 16) | (color.G << 8) | color.B;

    internal void ApplyTo(ResourceDictionary resources)
    {
        var color = Color;
        // A single alpha level keeps empty desktop cards hit-testable when the tint is fully clear.
        var alpha = Math.Max(1, 255 * (100 - Transparency) / 100);
        resources["PartitionBackground"] = Brush(System.Windows.Media.Color.FromArgb((byte)alpha, color.R, color.G, color.B));
        resources["PartitionRadius"] = new CornerRadius(Radius);

        var backing = Transparency >= 36;
        var light = !backing && 0.2126 * color.ScR + 0.7152 * color.ScG + 0.0722 * color.ScB >= 0.32;
        resources["PartitionInk"] = Brush(light ? 0xFF152820 : 0xFFECF4EB);
        resources["PartitionMuted"] = Brush(light ? 0xFF2D463D : 0xFFD1E1D6);
        resources["PartitionLabelBacking"] = backing ? Brush(0xDA111D19) : Brushes.Transparent;
        resources["PartitionEmphasis"] = Brush(light ? 0xFF21614A : 0xFFD1EBAC);
        resources["PartitionControl"] = Brush(light ? 0x2614372C : backing ? 0xDA111D19 : 0x287F9F8C);
        resources["PartitionOutline"] = Brush(light ? 0x70204939u : 0x708EAB98u);
        resources["PartitionHover"] = Brush(light ? 0x22166450u : 0x337EA48Cu);
        resources["PartitionSelected"] = Brush(light ? 0x33166450u : 0x407EA48Cu);
    }

    private static SolidColorBrush Brush(uint argb) => Brush(System.Windows.Media.Color.FromArgb(
        (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

    internal static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
