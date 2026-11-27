using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SmartDesktop.App;

internal partial class DesktopPanelBoard : Window
{
    private const double Gap = 10;
    private const double EdgeWidth = 34;
    private const string CardDragFormat = "SmartDesktop.DesktopPanel.Card";
    private const int MouseWheelMessage = 0x020A;
    private readonly DesktopPanels _owner;
    private readonly Dictionary<Guid, IDesktopBoardCard> _cards = [];
    private readonly Dictionary<ScrollViewer, double> _wheelTargets = [];
    private Guid[] _order = [];
    private int _columns;
    private Rect _workArea;
    private bool _pinned;
    private bool _expanded;
    private double _collapsedOffset;
    private int _transition;
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly DispatcherTimer _collapseTimer = new() { Interval = TimeSpan.FromMilliseconds(440) };
    private readonly DispatcherTimer _dragScroll = new() { Interval = TimeSpan.FromMilliseconds(32) };
    private readonly DispatcherTimer _widgetClock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _iconTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private IDesktopBoardCard? _draggedCard;
    private string? _dragToken;
    private bool _visibleRefreshQueued;
    private bool _allowClose;
    private PartitionAppearance? _appearance;

    internal nint Handle => new WindowInteropHelper(this).Handle;
    internal IReadOnlyList<DesktopPanelCard> Cards => _order.Select(id => _cards[id]).OfType<DesktopPanelCard>().ToArray();
    internal IReadOnlyList<DesktopWidgetCard> WidgetCards => _order.Select(id => _cards[id]).OfType<DesktopWidgetCard>().ToArray();
    internal IReadOnlyList<Guid> CardOrder => _order;
    internal int Columns => _columns;
    internal bool IsResizing { get; set; }
    internal bool IsEditingLayout => _draggedCard is not null || IsResizing;
    internal bool IsExpanded => _expanded;

    internal DesktopPanelBoard(DesktopPanels owner, Rect workArea)
    {
        _owner = owner;
        InitializeComponent();
        SetAppearance(owner.Appearance);
        Topmost = owner.KeepBoardOnTop;
        _expanded = _pinned = owner.KeepBoardOpen;
        BoardSurface.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
        RefreshEdge();
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (EdgeHandle.IsMouseOver) SetExpanded(true);
        };
        _collapseTimer.Tick += (_, _) =>
        {
            if (_pinned || !_expanded) { _collapseTimer.Stop(); return; }
            if (!IsMouseOver && !IsEditingLayout && !_owner.IsDraggingItem && !_cards.Values.Any(card => card.HasOpenMenu))
            {
                _collapseTimer.Stop();
                SetExpanded(false);
            }
        };
        _dragScroll.Tick += (_, _) => ScrollCardDrag();
        _iconTimer.Tick += (_, _) => CheckVisibleIcons();
        _widgetClock.Tick += (_, _) =>
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var card in _cards.Values.OfType<DesktopWidgetCard>())
                if (card.IsInViewport) card.Tick(now);
        };
        SourceInitialized += (_, _) =>
        {
            DesktopPanelHost.MarkToolWindow(Handle);
            HwndSource.FromHwnd(Handle)?.AddHook(RouteNativeWheel);
        };
        Loaded += (_, _) => QueueVisibleCards();
        Place(workArea);
    }

    internal void SetAppearance(PartitionAppearance appearance)
    {
        if (_appearance == appearance) return;
        _appearance = appearance;
        appearance.ApplyTo(Resources);
    }

    internal void Place(Rect area)
    {
        _workArea = area;
        var margin = area.Width >= 400 ? 12 : 4;
        var maxWidth = Math.Max(1, area.Width - margin * 2 - EdgeWidth);
        var preferred = Math.Min(maxWidth, Math.Clamp(area.Width * 0.40, 240, 560));
        var columns = preferred >= 440 ? 2 : 1;
        Width = EdgeWidth + (BoardSurface.Visibility != Visibility.Visible ? 0 :
            columns == 2 ? preferred : Math.Min(310, preferred));
        var previousMaxHeight = MaxHeight;
        MaxHeight = Math.Max(1, area.Height - margin * 2);
        EdgeHandle.Height = Math.Max(1, Math.Min(94, MaxHeight - 10));
        Left = area.Right - Width - margin;
        Top = area.Top + margin;
        if (MaxHeight != previousMaxHeight)
            foreach (var card in _cards.Values.OfType<DesktopPanelCard>()) card.UpdateHeightLimit();
        if (_columns == columns) return;
        _columns = columns;
        LayoutCards();
    }

    internal void Sync(DesktopPanel[] panels, DesktopWidget[]? widgets = null, Guid[]? requestedOrder = null)
    {
        widgets ??= [];
        var order = DesktopBoardOrder.Normalize(requestedOrder, panels, widgets);
        var layoutChanged = !_order.SequenceEqual(order) ||
            panels.Any(panel => _cards.TryGetValue(panel.Id, out var card) && card.Wide != panel.Wide) ||
            widgets.Any(widget => _cards.TryGetValue(widget.Id, out var card) && card.Wide != widget.Wide);
        var positions = layoutChanged && SystemParameters.ClientAreaAnimation && _expanded
            ? _cards.Values.Where(card => card.IsInViewport).ToDictionary(card => card.CardId,
                card => card.View.TranslatePoint(new Point(), CardsGrid))
            : null;
        var live = order.ToHashSet();
        foreach (var id in _cards.Keys.Where(id => !live.Contains(id)).ToArray())
        {
            _cards[id].SetViewportVisibility(false);
            CardsGrid.Children.Remove(_cards[id].View);
            _cards.Remove(id);
        }
        foreach (var panel in panels)
        {
            if (_cards.GetValueOrDefault(panel.Id) is DesktopPanelCard card)
                card.UpdatePanel(panel);
            else
            {
                card = new DesktopPanelCard(_owner, this, panel);
                _cards.Add(panel.Id, card);
                CardsGrid.Children.Add(card);
            }
        }
        foreach (var widget in widgets)
        {
            if (_cards.GetValueOrDefault(widget.Id) is DesktopWidgetCard card)
                card.UpdateWidget(widget);
            else
            {
                card = new DesktopWidgetCard(widget, _owner, this);
                _cards.Add(widget.Id, card);
                CardsGrid.Children.Add(card);
            }
        }
        RefreshCardTimers();
        if (layoutChanged)
        {
            _order = order;
            LayoutCards();
            if (positions is { Count: > 0 }) AnimateCardPositions(positions);
        }
        QueueVisibleCards();
    }

    internal void Reveal(Guid id)
    {
        SetExpanded(true);
        ScheduleCollapse();
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_cards.TryGetValue(id, out var card)) card.View.BringIntoView();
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
        var row = 0;
        var column = 0;
        foreach (var id in _order)
        {
            var card = _cards[id];
            var span = _columns == 2 && card.Wide ? 2 : 1;
            if (column + span > _columns) { row++; column = 0; }
            if (column == 0) CardsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(card.View, column * 2);
            Grid.SetColumnSpan(card.View, span * 2 - 1);
            Grid.SetRow(card.View, row);
            card.View.VerticalAlignment = VerticalAlignment.Top;
            card.View.Margin = new Thickness(0, 0, 0, Gap);
            if (card is DesktopWidgetCard widget) widget.ShowWideLayout(span == 2);
            column += span;
            if (column == _columns) { row++; column = 0; }
        }
    }

    private void AnimateCardPositions(Dictionary<Guid, Point> positions)
    {
        foreach (var card in _cards.Values)
        {
            card.PositionMotion.BeginAnimation(TranslateTransform.XProperty, null);
            card.PositionMotion.BeginAnimation(TranslateTransform.YProperty, null);
        }
        CardsGrid.UpdateLayout();
        foreach (var (id, before) in positions)
        {
            if (!_cards.TryGetValue(id, out var card)) continue;
            var delta = before - card.View.TranslatePoint(new Point(), CardsGrid);
            if (delta.Length <= 1 || Math.Abs(delta.Y) > BoardScroll.ViewportHeight) continue;
            card.PositionMotion.BeginAnimation(TranslateTransform.XProperty, Motion(delta.X, 0, 180));
            card.PositionMotion.BeginAnimation(TranslateTransform.YProperty, Motion(delta.Y, 0, 180));
        }
    }

    private static DoubleAnimation Motion(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    private void SetExpanded(bool expanded)
    {
        if (expanded == _expanded) return;
        if (!expanded) _collapsedOffset = BoardScroll.VerticalOffset;
        _expanded = expanded;
        RefreshCardTimers();
        RefreshEdge();
        var transition = ++_transition;
        var wasVisible = BoardSurface.Visibility == Visibility.Visible;
        var offset = wasVisible ? BoardSlide.X : 26;
        var opacity = wasVisible ? BoardSurface.Opacity : 0;
        if (expanded && !wasVisible)
        {
            BoardSurface.Visibility = Visibility.Visible;
            Place(_workArea);
            BoardScroll.ScrollToVerticalOffset(_collapsedOffset);
        }
        BoardSurface.IsHitTestVisible = expanded;
        BoardSurface.Opacity = expanded ? 1 : 0;
        BoardSlide.X = expanded ? 0 : 26;
        var slide = Motion(offset, BoardSlide.X, 185);
        void Finish()
        {
            if (transition != _transition || expanded) return;
            BoardSurface.Visibility = Visibility.Collapsed;
            Place(_workArea);
        }
        if (SystemParameters.ClientAreaAnimation && IsLoaded)
        {
            slide.Completed += (_, _) => Finish();
            BoardSlide.BeginAnimation(TranslateTransform.XProperty, slide);
            BoardSurface.BeginAnimation(OpacityProperty, Motion(opacity, expanded ? 1 : 0, 145));
        }
        else
        {
            BoardSlide.BeginAnimation(TranslateTransform.XProperty, null);
            BoardSurface.BeginAnimation(OpacityProperty, null);
            Finish();
        }
        QueueVisibleCards();
    }

    private void RefreshEdge()
    {
        EdgeHandle.Content = _expanded ? "›" : "‹";
        EdgeHandle.ToolTip = _pinned ? "收起桌面分区" : "悬停展开，点击固定桌面分区";
        System.Windows.Automation.AutomationProperties.SetName(EdgeHandle, _pinned ? "收起桌面分区" : "展开并固定桌面分区");
    }

    private void Edge_Click(object sender, RoutedEventArgs e)
    {
        _hoverTimer.Stop();
        _collapseTimer.Stop();
        if (!_owner.SetKeepBoardOpen(!_pinned)) return;
        _pinned = !_pinned;
        SetExpanded(_pinned);
        RefreshEdge();
    }

    private void Edge_MouseEnter(object sender, MouseEventArgs e)
    {
        if (!_expanded) _hoverTimer.Start();
    }

    private void Edge_MouseLeave(object sender, MouseEventArgs e) => _hoverTimer.Stop();
    private void Board_MouseEnter(object sender, MouseEventArgs e) => _collapseTimer.Stop();
    private void Board_MouseLeave(object sender, MouseEventArgs e) => ScheduleCollapse();

    private void ScheduleCollapse()
    {
        if (!_pinned && _expanded) _collapseTimer.Start();
    }

    private void Edge_DragEnter(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop, false) && !_owner.IsDraggingItem) return;
        SetExpanded(true);
        ScheduleCollapse();
        e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void RefreshCardTimers()
    {
        if (_expanded && _cards.Values.Any(card => card is DesktopWidgetCard)) _widgetClock.Start();
        else _widgetClock.Stop();
        if (_expanded && _owner.UseShellIcons && _cards.Values.Any(card => card is DesktopPanelCard)) _iconTimer.Start();
        else _iconTimer.Stop();
    }

    internal void CheckVisibleIcons(bool force = false)
    {
        foreach (var card in _cards.Values.OfType<DesktopPanelCard>())
            if (card.IsInViewport) card.RefreshVisibleIcons(force);
    }

    internal void AttachTitleDrag(UIElement title, IDesktopBoardCard card)
    {
        Point? start = null;
        void End()
        {
            start = null;
            if (ReferenceEquals(Mouse.Captured, title)) Mouse.Capture(null);
        }
        title.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (Mouse.Capture(title)) start = e.GetPosition(card.View);
        };
        title.PreviewMouseLeftButtonUp += (_, _) => End();
        title.LostMouseCapture += (_, _) => start = null;
        title.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) { End(); return; }
            if (start is not { } point) return;
            var delta = e.GetPosition(card.View) - point;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            End();
            DragCard(card);
        };
    }

    private void DragCard(IDesktopBoardCard card)
    {
        if (_order.Length < 2 || IsEditingLayout) return;
        _draggedCard = card;
        _dragToken = Guid.NewGuid().ToString("N");
        card.View.Opacity = 0.56;
        _dragScroll.Start();
        try { DragDrop.DoDragDrop(card.View, new DataObject(CardDragFormat, _dragToken), DragDropEffects.Move); }
        finally
        {
            _dragScroll.Stop();
            InsertionLine.Visibility = Visibility.Collapsed;
            card.View.Opacity = 1;
            _draggedCard = null;
            _dragToken = null;
            ScheduleCollapse();
        }
    }

    private bool IsCardDrag(DragEventArgs e) => _draggedCard is not null &&
        e.Data.GetDataPresent(CardDragFormat, false) && e.Data.GetData(CardDragFormat, false) is string token && token == _dragToken;

    protected override void OnPreviewDragOver(DragEventArgs e)
    {
        base.OnPreviewDragOver(e);
        if (!IsCardDrag(e)) return;
        e.Effects = ShowInsertion(e.GetPosition(BoardScroll)) is not null ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    protected override void OnPreviewDrop(DragEventArgs e)
    {
        base.OnPreviewDrop(e);
        if (!IsCardDrag(e)) return;
        e.Effects = ShowInsertion(e.GetPosition(BoardScroll)) is { } hit && _owner.InsertCard(_draggedCard!, hit.Id, hit.After)
            ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void ScrollCardDrag()
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        var point = BoardScroll.PointFromScreen(new Point(cursor.X, cursor.Y));
        if (IsInScrollArea(point))
        {
            var edge = Math.Min(56, BoardScroll.ActualHeight / 3);
            if (point.Y < edge) BoardScroll.ScrollToVerticalOffset(BoardScroll.VerticalOffset - 18);
            else if (point.Y > BoardScroll.ActualHeight - edge) BoardScroll.ScrollToVerticalOffset(BoardScroll.VerticalOffset + 18);
        }
        ShowInsertion(point);
    }

    private bool IsInScrollArea(Point point) => new Rect(BoardScroll.RenderSize).Contains(point);

    private (Guid Id, bool After)? ShowInsertion(Point point)
    {
        InsertionLine.Visibility = Visibility.Collapsed;
        if (!IsInScrollArea(point)) return null;
        IDesktopBoardCard? best = null;
        Rect bestBounds = default;
        var bestDistance = double.MaxValue;
        foreach (var card in _cards.Values)
        {
            if (!card.IsInViewport) continue;
            var bounds = new Rect(card.View.TranslatePoint(new Point(), BoardScroll), card.View.RenderSize);
            if (bounds.Bottom < 0 || bounds.Top > BoardScroll.ActualHeight) continue;
            var dx = Math.Max(0, Math.Max(bounds.Left - point.X, point.X - bounds.Right));
            var dy = Math.Max(0, Math.Max(bounds.Top - point.Y, point.Y - bounds.Bottom));
            var distance = dx * dx + dy * dy;
            if (distance >= bestDistance) continue;
            best = card;
            bestDistance = distance;
            bestBounds = bounds;
        }
        if (best is null || best == _draggedCard) return null;
        var after = point.Y > bestBounds.Top + bestBounds.Height / 2;
        InsertionLine.Width = Math.Max(1, bestBounds.Width - 12);
        Canvas.SetLeft(InsertionLine, bestBounds.Left + 6);
        Canvas.SetTop(InsertionLine, Math.Clamp(after ? bestBounds.Bottom - 3 : bestBounds.Top, 0, Math.Max(0, BoardScroll.ActualHeight - 3)));
        InsertionLine.Visibility = Visibility.Visible;
        return (best.CardId, after);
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
        if (!_expanded || IsResizing) return false;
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
                if (!_expanded) { card.SetViewportVisibility(false); continue; }
                var y = card.View.TranslatePoint(new Point(), BoardScroll).Y;
                card.SetViewportVisibility(y < BoardScroll.ViewportHeight && y + card.View.ActualHeight > 0);
            }
        });
    }

    internal void CloseBoard()
    {
        _hoverTimer.Stop();
        _collapseTimer.Stop();
        _dragScroll.Stop();
        _widgetClock.Stop();
        _iconTimer.Stop();
        foreach (var card in _cards.Values) card.SetViewportVisibility(false);
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel |= !_allowClose;
    }
}
