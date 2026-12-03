using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SmartDesktop.App;

internal partial class PersonalizationView : UserControl
{
    private static readonly (string Name, int Rgb)[] Presets =
    [
        ("松绿", 0x1C2B27), ("雾蓝", 0x253E58), ("暮紫", 0x483453),
        ("暖陶", 0x944A3A), ("浅沙", 0xEBE0C9)
    ];
    private PartitionAppearance _appearance = PartitionAppearance.Default;
    private bool _settingControls = true;
    private double _saturation;
    private double _brightness;
    internal event Action<PartitionAppearance>? AppearanceChanged;

    public PersonalizationView()
    {
        InitializeComponent();
        foreach (var preset in Presets)
        {
            var color = new PartitionAppearance(preset.Rgb).Color;
            var swatch = new Button
            {
                Padding = new Thickness(3), Margin = new Thickness(0, 0, 7, 0), Background = Brushes.White,
                Content = new Border { Width = 22, Height = 22, CornerRadius = new(11), Background = PartitionAppearance.Brush(color) },
                ToolTip = preset.Name
            };
            AutomationProperties.SetName(swatch, preset.Name);
            swatch.Click += (_, _) => SelectColor(preset.Rgb);
            ColorPresets.Children.Add(swatch);
        }
        LoadAppearance(_appearance);
    }

    internal void LoadAppearance(PartitionAppearance appearance)
    {
        _settingControls = true;
        _appearance = appearance.Normalize();
        var color = _appearance.Color;
        var maximum = Math.Max(color.R, Math.Max(color.G, color.B));
        var minimum = Math.Min(color.R, Math.Min(color.G, color.B));
        var delta = maximum - minimum;
        _brightness = maximum / 255d;
        _saturation = maximum == 0 ? 0 : delta / (double)maximum;
        if (delta > 0)
        {
            var hue = maximum == color.R ? (color.G - color.B) / (double)delta :
                maximum == color.G ? 2 + (color.B - color.R) / (double)delta : 4 + (color.R - color.G) / (double)delta;
            HueSlider.Value = (60 * hue + 360) % 360;
        }
        TransparencySlider.Value = _appearance.Transparency;
        RadiusSlider.Value = _appearance.Radius;
        _settingControls = false;
        PaintPlane();
        RefreshPreview();
    }

    private void SelectColor(int rgb)
    {
        var updated = _appearance with { Rgb = rgb };
        var changed = updated != _appearance;
        LoadAppearance(updated);
        if (changed) AppearanceChanged?.Invoke(_appearance);
    }

    private void Hue_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settingControls) return;
        PaintPlane();
        ApplyControls();
    }

    private void AppearanceSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_settingControls) ApplyControls(updateColor: false);
    }

    private void ApplyControls(bool updateColor = true)
    {
        var updated = new PartitionAppearance(
            updateColor ? PartitionAppearance.Pack(FromHsv(HueSlider.Value, _saturation, _brightness)) : _appearance.Rgb,
            (int)TransparencySlider.Value, (int)RadiusSlider.Value);
        PaintCursor();
        if (updated == _appearance) return;
        _appearance = updated;
        RefreshPreview();
        AppearanceChanged?.Invoke(updated);
    }

    private void PaintPlane() => ColorPlane.Background = new LinearGradientBrush(
        Colors.White, FromHsv(HueSlider.Value, 1, 1), new Point(0, 0), new Point(1, 0));

    private void RefreshPreview()
    {
        _appearance.ApplyTo(PreviewRegion.Resources);
        ColorChip.Background = PartitionAppearance.Brush(_appearance.Color);
        HexColorBox.Text = $"#{_appearance.Rgb:X6}";
        TransparencyValue.Text = $"{_appearance.Transparency}%";
        RadiusValue.Text = $"{_appearance.Radius} px";
        ColorInputHint.Text = "";
        PaintCursor();
    }

    private void PaintCursor()
    {
        Canvas.SetLeft(ColorCursor, Math.Clamp(ColorPlane.ActualWidth * _saturation - 8, -4, Math.Max(0, ColorPlane.ActualWidth - 12)));
        Canvas.SetTop(ColorCursor, Math.Clamp(ColorPlane.ActualHeight * (1 - _brightness) - 8, -4, Math.Max(0, ColorPlane.ActualHeight - 12)));
    }

    private void ColorPlane_SizeChanged(object sender, SizeChangedEventArgs e) => PaintCursor();

    private void ColorPlane_MouseDown(object sender, MouseButtonEventArgs e)
    {
        ColorPlane.Focus();
        ColorPlane.CaptureMouse();
        Pick(e.GetPosition(ColorPlane));
        e.Handled = true;
    }

    private void ColorPlane_MouseMove(object sender, MouseEventArgs e)
    {
        if (ColorPlane.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Pick(e.GetPosition(ColorPlane));
    }

    private void ColorPlane_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!ColorPlane.IsMouseCaptured) return;
        Pick(e.GetPosition(ColorPlane));
        ColorPlane.ReleaseMouseCapture();
        e.Handled = true;
    }

    internal void Pick(Point point)
    {
        if (ColorPlane.ActualWidth <= 0 || ColorPlane.ActualHeight <= 0) return;
        _saturation = Math.Clamp(point.X / ColorPlane.ActualWidth, 0, 1);
        _brightness = 1 - Math.Clamp(point.Y / ColorPlane.ActualHeight, 0, 1);
        ApplyControls();
    }

    private void ColorPlane_KeyDown(object sender, KeyEventArgs e)
    {
        const double step = .025;
        switch (e.Key)
        {
            case Key.Left: _saturation = Math.Max(0, _saturation - step); break;
            case Key.Right: _saturation = Math.Min(1, _saturation + step); break;
            case Key.Down: _brightness = Math.Max(0, _brightness - step); break;
            case Key.Up: _brightness = Math.Min(1, _brightness + step); break;
            default: return;
        }
        ApplyControls();
        e.Handled = true;
    }

    private void Hex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ApplyHex();
        e.Handled = true;
    }

    private void Hex_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => ApplyHex();

    internal void ApplyHex()
    {
        var input = HexColorBox.Text.Trim();
        if (input.StartsWith('#')) input = input[1..];
        if (input.Length == 6 && int.TryParse(input, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            SelectColor(rgb);
        else
        {
            HexColorBox.Text = $"#{_appearance.Rgb:X6}";
            ColorInputHint.Text = "请输入六位颜色值，例如 #253E58。";
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var changed = _appearance != PartitionAppearance.Default;
        LoadAppearance(PartitionAppearance.Default);
        if (changed) AppearanceChanged?.Invoke(_appearance);
    }

    private static Color FromHsv(double hue, double saturation, double brightness)
    {
        var chroma = brightness * saturation;
        var sector = hue % 360 / 60;
        var x = chroma * (1 - Math.Abs(sector % 2 - 1));
        var (r, g, b) = (int)sector switch
        {
            0 => (chroma, x, 0d),
            1 => (x, chroma, 0d),
            2 => (0d, chroma, x),
            3 => (0d, x, chroma),
            4 => (x, 0d, chroma),
            _ => (chroma, 0d, x)
        };
        var minimum = brightness - chroma;
        return Color.FromRgb((byte)Math.Round(255 * (r + minimum)), (byte)Math.Round(255 * (g + minimum)),
            (byte)Math.Round(255 * (b + minimum)));
    }
}
