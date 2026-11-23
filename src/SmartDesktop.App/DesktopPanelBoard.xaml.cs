using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmartDesktop.App;

internal partial class DesktopPanelBoard : Window
{
    private const double Gap = 10;
    private const int MouseWheelMessage = 0x020A;
    private readonly DesktopPanels _owner;
    private readonly Dictionary<Guid, DesktopPanelCard> _cards = [];
    private readonly Dictionary<ScrollViewer, double> _wheelTargets = [];
    private Guid[] _order = [];
    private int _columns;
    private bool _visibleRefreshQueued;
    private bool _allowClose;

    internal nint Handle => new WindowInteropHelper(this).Handle;
    internal IReadOnlyList<DesktopPanelCard> Cards => _order.Select(id => _cards[id]).ToArray();
    internal int Columns => _columns;

    internal DesktopPanelBoard(DesktopPanels owner, Rect workArea)
    {
        _owner = owner;
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            DesktopPanelHost.MarkToolWindow(Handle);
            HwndSource.FromHwnd(Handle)?.AddHook(RouteNativeWheel);
        };
        Loaded += (_, _) => QueueVisibleCards();
        Place(workArea);
    }

    internal void Place(Rect area)
    {
        var margin = area.Width >= 400 ? 12 : 4;
        var maxWidth = Math.Max(1, area.Width - margin * 2);
        var preferred = Math.Min(maxWidth, Math.Clamp(area.Width * 0.40, 240, 560));
        var columns = preferred >= 440 ? 2 : 1;
        Width = columns == 2 ? preferred : Math.Min(310, preferred);
        MaxHeight = Math.Max(1, area.Height - margin * 2);
        Left = area.Right - Width - margin;
        Top = area.Top + margin;
        if (_columns == columns) return;
        _columns = columns;
        LayoutCards();
    }

    internal void Sync(DesktopPanel[] panels)
    {
        var order = panels.Select(panel => panel.Id).ToArray();
        var live = order.ToHashSet();
        foreach (var id in _cards.Keys.Where(id => !live.Contains(id)).ToArray())
        {
            CardsGrid.Children.Remove(_cards[id]);
            _cards.Remove(id);
        }
        foreach (var panel in panels)
        {
            if (_cards.TryGetValue(panel.Id, out var card))
                card.UpdatePanel(panel);
            else
            {
                card = new DesktopPanelCard(_owner, panel);
                _cards.Add(panel.Id, card);
                CardsGrid.Children.Add(card);
            }
        }
        if (!_order.SequenceEqual(order))
        {
            _order = order;
            LayoutCards();
        }
        QueueVisibleCards();
    }

    internal void Reveal(Guid id)
    {
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_cards.TryGetValue(id, out var card)) card.BringIntoView();
        });
    }

    private void LayoutCards()
    {
        CardsGrid.ColumnDefinitions.Clear();
        CardsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        if (_columns == 2)
        {
            CardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
            CardsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        }
        CardsGrid.RowDefinitions.Clear();
        for (var i = 0; i < _order.Length; i++)
        {
            var card = _cards[_order[i]];
            if (i % _columns == 0) CardsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(card, i % _columns * 2);
            Grid.SetRow(card, i / _columns);
            card.Margin = new Thickness(0, 0, 0, i / _columns == (_order.Length - 1) / _columns ? 0 : Gap);
        }
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (!e.Handled) e.Handled = RouteWheel(e.OriginalSource as DependencyObject, e.Delta);
    }

    private nint RouteNativeWheel(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != MouseWheelMessage || !IsEnabled) return 0;
        // The desktop tool window can receive a hover-wheel message while keyboard focus is elsewhere.
        var position = new Point(unchecked((short)lParam.ToInt64()), unchecked((short)(lParam.ToInt64() >> 16)));
        var origin = InputHitTest(PointFromScreen(position)) as DependencyObject;
        handled = RouteWheel(origin, unchecked((short)(wParam.ToInt64() >> 16)));
        return 0;
    }

    private bool RouteWheel(DependencyObject? origin, int delta)
    {
        var lineAmount = SystemParameters.WheelScrollLines;
        if (lineAmount == 0 || delta == 0) return false;
        var inner = FindInnerScroll(origin);
        var step = lineAmount < 0 ? BoardScroll.ViewportHeight : lineAmount * 24d;
        var distance = -delta * step / 120d;
        if (_wheelTargets.Count == 0)
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, _wheelTargets.Clear);
        if (inner is not null) distance = ScrollBy(inner, distance);
        ScrollBy(BoardScroll, distance);
        return true;
    }

    private ScrollViewer? FindInnerScroll(DependencyObject? element)
    {
        while (element is not null && !ReferenceEquals(element, BoardScroll))
        {
            if (element is ScrollViewer scroll) return scroll;
            element = element switch
            {
                Visual => VisualTreeHelper.GetParent(element),
                FrameworkContentElement content => content.Parent,
                _ => LogicalTreeHelper.GetParent(element)
            };
        }
        return null;
    }

    private double ScrollBy(ScrollViewer scroll, double delta)
    {
        if (delta == 0 || scroll.ScrollableHeight <= 0) return delta;
        var current = _wheelTargets.GetValueOrDefault(scroll, scroll.VerticalOffset);
        var target = Math.Clamp(current + delta, 0, scroll.ScrollableHeight);
        if (target != current)
        {
            _wheelTargets[scroll] = target;
            scroll.ScrollToVerticalOffset(target);
        }
        return delta - (target - current);
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, BoardScroll)) QueueVisibleCards();
    }

    private void QueueVisibleCards()
    {
        if (_visibleRefreshQueued || !IsLoaded) return;
        _visibleRefreshQueued = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _visibleRefreshQueued = false;
            foreach (var card in _cards.Values)
            {
                var y = card.TranslatePoint(new Point(), BoardScroll).Y;
                card.SetViewportVisibility(y < BoardScroll.ViewportHeight && y + card.ActualHeight > 0);
            }
        });
    }

    internal void CloseBoard()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel |= !_allowClose;
    }
}
