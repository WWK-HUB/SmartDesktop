using System.Windows;
using System.Windows.Media;

namespace SmartDesktop.App;

internal interface IDesktopBoardCard
{
    Guid CardId { get; }
    FrameworkElement View { get; }
    bool Wide { get; }
    bool IsInViewport { get; }
    bool HasOpenMenu { get; }
    TranslateTransform PositionMotion { get; }
    void SetViewportVisibility(bool visible);
}
