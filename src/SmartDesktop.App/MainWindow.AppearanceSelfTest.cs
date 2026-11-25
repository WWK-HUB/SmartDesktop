using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
            card.PanelFrame.CornerRadius.TopLeft == 22 && ((SolidColorBrush)card.PanelTitle.Background).Color.A > 0,
            "transparency affects only the background and labels stay legible");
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
        store.Save([new DesktopPanel(Guid.NewGuid(), "外观试用", [])]);
        using (var first = new DesktopPanels(this, root, nativeDesktop: false))
        {
            first.Start();
            check(first.SaveAppearance(preset) is null && store.Read().Appearance == preset && first.Panels.Length == 1,
                "saving appearance uses the existing atomic partition storage without replacing partitions");
        }
        using (var reopened = new DesktopPanels(this, root, nativeDesktop: false))
        {
            reopened.Start();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var frame = reopened.Board!.Cards.Single().PanelFrame;
            check(reopened.Appearance == preset && frame.CornerRadius.TopLeft == 5 &&
                ((SolidColorBrush)frame.Background).Color == Color.FromArgb(206, 182, 205, 225),
                "new desktop cards after a restart use the saved appearance");
        }
    }
}
