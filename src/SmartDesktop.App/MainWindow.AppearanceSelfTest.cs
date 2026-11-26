using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private async Task VerifyPartitionAppearanceAsync(string folder, Action<bool, string> check, Func<Button, Task> click)
    {
        var board = _desktopPanels.Board!;
        var card = board.Cards[0];
        var order = board.CardOrder.ToArray();
        var revision = _desktopPanels.Revision;
        check((_desktopPanels.Appearance == PartitionAppearance.Default) &&
            ((SolidColorBrush)card.PanelFrame.Background).Color == Color.FromArgb(234, 28, 43, 39),
            "legacy partition state uses the original background and opacity");
        await click(PersonalizationNav);
        UpdateLayout();
        check(Page == "个性化" && PersonalizationPage.IsVisible && !WidgetsPage.IsVisible,
            "personalization is a separate page next to widgets");
        var editor = AppearanceEditor;
        editor.HexColorBox.Text = "#EBE0C9";
        editor.ApplyHex();
        check(((SolidColorBrush)card.PanelFrame.Background).Color.G == 224 &&
            ((SolidColorBrush)card.Foreground).Color.R < 50, "light colors update existing cards and switch to dark text");
        editor.HueSlider.Value = 210;
        editor.Pick(new Point(editor.ColorPlane.ActualWidth * .6, editor.ColorPlane.ActualHeight * .4));
        var selected = ((SolidColorBrush)card.PanelFrame.Background).Color;
        check(selected.G > selected.R && selected.B > selected.G && selected.B == 153,
            "saturation and brightness select the displayed hue directly");
        editor.TransparencySlider.Value = 65;
        editor.RadiusSlider.Value = 22;
        check(((SolidColorBrush)card.PanelFrame.Background).Color.A == 89 && card.Opacity == 1 &&
            card.PanelFrame.CornerRadius.TopLeft == 22 && card.PanelTitle.Background is null &&
            card.PanelTitle.Effect is DropShadowEffect, "transparent partitions keep a text halo without rectangular backings");
        await Capture($"{folder}/12-personalization.png");
        editor.TransparencySlider.Value = 100;
        check(((SolidColorBrush)card.PanelFrame.Background).Color.A == 1 && card.AllowDrop &&
            board.CardOrder.SequenceEqual(order) && _desktopPanels.Revision == revision,
            "fully transparent cards keep their input target, order and data revision");
        editor.TransparencySlider.Value = 65;
        await click(PanelsNav);
        check(_desktopPanels.Appearance is { Transparency: 65, Radius: 22 } &&
            _desktopPanels.Appearance.Rgb == PartitionAppearance.Pack(selected), "leaving the page saves the latest live preview");
        await click(PersonalizationNav);
        check(editor.TransparencySlider.Value == 65 && editor.HexColorBox.Text == $"#{_desktopPanels.Appearance.Rgb:X6}",
            "returning to personalization shows the saved appearance");
        await click(editor.ResetAppearanceButton);
        FlushAppearance();
        check(_desktopPanels.Appearance == PartitionAppearance.Default && card.PanelFrame.CornerRadius.TopLeft == 15,
            "one action restores the default background, opacity, and radius");
        await click(PanelsNav);

        var root = Path.GetFullPath(Path.Combine(folder, $"appearance-{Guid.NewGuid():N}"));
        var store = new DesktopPanelStore(root);
        var preset = new PartitionAppearance(0xB6CDE1, 19, 5);
        Directory.CreateDirectory(root);
        var doc = Path.Combine(root, "试用文档.txt");
        File.WriteAllText(doc, "appearance test");
        store.Save([new DesktopPanel(Guid.NewGuid(), "学习资料", [doc])]);
        using (var first = new DesktopPanels(this, root, nativeDesktop: false))
        {
            first.Start();
            check(first.SaveAppearance(preset) is null && store.Read().Appearance == preset && first.Panels.Length == 1,
                "saving appearance uses the existing atomic partition storage without replacing partitions");
            first.PutWidget(new(Guid.NewGuid(), WidgetKind.Clock));
            first.PutWidget(new(Guid.NewGuid(), WidgetKind.Weather) { City = DesktopWeather.SampleCity });
        }
        using (var reopened = new DesktopPanels(this, root, nativeDesktop: false))
        {
            reopened.Start();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var restored = reopened.Board!;
            var fileCard = restored.Cards.Single();
            var frame = fileCard.PanelFrame;
            check(reopened.Appearance == preset && frame.CornerRadius.TopLeft == 5 &&
                ((SolidColorBrush)frame.Background).Color == Color.FromArgb(206, 182, 205, 225),
                "new desktop cards after a restart use the saved appearance");
            var clock = restored.WidgetCards.Single(widget => widget.Kind == WidgetKind.Clock);
            var weather = restored.WidgetCards.Single(widget => widget.Kind == WidgetKind.Weather);
            weather.SetViewportVisibility(true);
            check(weather.Temperature.Text.EndsWith("°C") && ReferenceEquals(weather.Surface.Background, frame.Background) &&
                ReferenceEquals(clock.Surface.Background, frame.Background), "weather and clock use the saved card tint even after a forecast refresh");

            var transparentBlue = new PartitionAppearance(0x3D6B99, 65, 22);
            reopened.PreviewAppearance(transparentBlue);
            restored.UpdateLayout();
            var edge = (Border)restored.EdgeHandle.Template.FindName("HandleSurface", restored.EdgeHandle);
            check(((SolidColorBrush)frame.Background).Color == Color.FromArgb(89, 61, 107, 153) &&
                ReferenceEquals(frame.Background, weather.Surface.Background) &&
                ReferenceEquals(frame.Background, clock.Surface.Background) && ((SolidColorBrush)edge.Background).Color.A == 89 &&
                weather.Surface.CornerRadius.TopLeft == 22, "widgets, partitions and the sidebar handle update together without recreating cards");
            var label = FindItemLabel(fileCard.ItemsList);
            var menuColor = ((SolidColorBrush)fileCard.PanelMenu.Background).Color;
            check(label is { Text: "试用文档.txt", Background: null, Effect: DropShadowEffect } &&
                menuColor.A == 89 && menuColor.B > menuColor.G && menuColor.G > menuColor.R &&
                ReferenceEquals(fileCard.PanelMenu.Background, weather.MoreButton.Background),
                "file names have no dark blocks and file and widget menu buttons share the tinted surface");
            await CaptureAppearanceBoardAsync(restored, Path.Combine(folder, "13-sidebar-personalization.png"));
            reopened.PreviewAppearance(transparentBlue with { Transparency = 100 });
            check(((SolidColorBrush)edge.Background).Color.A == 1 && ((SolidColorBrush)weather.Surface.Background).Color.A == 1 &&
                ((SolidColorBrush)fileCard.PanelMenu.Background).Color.A == 1,
                "the handle, widget backgrounds and card controls remain operable at full transparency");
        }
    }

    private static TextBlock? FindItemLabel(DependencyObject parent)
    {
        if (parent is TextBlock { Name: "ItemLabel" } label) return label;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            if (FindItemLabel(VisualTreeHelper.GetChild(parent, index)) is { } child) return child;
        return null;
    }

    private static async Task CaptureAppearanceBoardAsync(DesktopPanelBoard board, string path)
    {
        await board.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        var surface = (FrameworkElement)board.Content;
        var bounds = new Rect(surface.RenderSize);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(new LinearGradientBrush(Color.FromRgb(19, 32, 60), Color.FromRgb(52, 163, 163), 45), null, bounds);
            context.DrawRectangle(new VisualBrush(surface), null, bounds);
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        encoder.Save(output);
    }
}
