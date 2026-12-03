using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SmartDesktop.App;

internal sealed record PartitionAppearance(int Rgb = 0x1C2B27, int Transparency = 8, int Radius = 15)
{
    internal static PartitionAppearance Default { get; } = new();
    private static readonly Effect TextHalo = CreateTextHalo();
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

        var needsHalo = Transparency >= 36;
        var light = !needsHalo && 0.2126 * color.ScR + 0.7152 * color.ScG + 0.0722 * color.ScB >= 0.32;
        resources["PartitionInk"] = Brush(light ? 0xFF152820 : 0xFFECF4EB);
        resources["PartitionMuted"] = Brush(light ? 0xFF2D463D : 0xFFD1E1D6);
        resources["PartitionTextEffect"] = needsHalo ? TextHalo : null;
        resources["PartitionEmphasis"] = Brush(light ? 0xFF21614A : 0xFFD1EBAC);
        resources["PartitionAccentInk"] = Brush(light ? 0xFFF2F7F3 : 0xFF162D23);
        resources["PartitionWarm"] = Brush(light ? 0xFF7C4619 : 0xFFFFDB9D);
        resources["PartitionCool"] = Brush(light ? 0xFF23536F : 0xFFC8E2FB);
        resources["PartitionControl"] = Brush(SurfaceTint(color, alpha, light, 0.14));
        resources["PartitionControlHover"] = Brush(SurfaceTint(color, alpha, light, 0.26));
        resources["PartitionOutline"] = Brush(light ? 0x70204939u : 0x708EAB98u);
        resources["PartitionDivider"] = Brush(light ? 0x24152820u : 0x2AFFFFFFu);
        resources["PartitionSheen"] = Brush(light ? 0x48FFFFFFu : 0x24FFFFFFu);
        resources["PartitionHover"] = Brush(light ? 0x22166450u : 0x337EA48Cu);
        resources["PartitionSelected"] = Brush(light ? 0x33166450u : 0x407EA48Cu);
    }

    private static Color SurfaceTint(Color color, int alpha, bool light, double amount)
    {
        var end = light ? 0 : 255;
        byte Mix(byte channel) => (byte)Math.Round(channel + (end - channel) * amount);
        return System.Windows.Media.Color.FromArgb((byte)alpha, Mix(color.R), Mix(color.G), Mix(color.B));
    }

    private static Effect CreateTextHalo()
    {
        var effect = new DropShadowEffect { Color = Colors.Black, ShadowDepth = 0, BlurRadius = 5 };
        effect.Freeze();
        return effect;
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
