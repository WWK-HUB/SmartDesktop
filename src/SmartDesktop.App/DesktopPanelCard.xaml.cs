using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SmartDesktop.App;

internal partial class DesktopPanelCard : UserControl, IDesktopBoardCard
{
    private sealed class Item(string path) : INotifyPropertyChanged
    {
        public string Path { get; } = path;
        public string Name => PanelPresentation.Name(Path);
        public bool Pinned { get; private set; }
        private DesktopFileIcons.Result? _result;
        public BitmapSource? Icon => _result?.Image;
        public bool Unavailable => _result is { Availability.Available: false };
        public string FallbackGlyph => (_result?.Availability.Kind ?? DesktopItemAvailability.KindFromPath(Path)) switch
        {
            DesktopItemKind.Folder => "\uE8B7",
            DesktopItemKind.Shortcut => "\uE71B",
            _ => "\uE7C3"
        };
        public string Tooltip => Unavailable ? $"{_result!.Value.Availability.Message}\n{Path}" : Path;
        public string AccessibleName => Name + (Pinned ? "，已固定" : "") +
            (Unavailable ? $"，{_result!.Value.Availability.Message}" : "");
        public event PropertyChangedEventHandler? PropertyChanged;
        private bool _loading;
        private long _nextCheck;

        internal void SetPinned(bool pinned)
        {
            if (Pinned == pinned) return;
            Pinned = pinned;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }

        internal async void RequestIcon(bool force = false)
        {
            if (_loading || !force && Environment.TickCount64 < _nextCheck) return;
            _loading = true;
            try
            {
                var result = await DesktopFileIcons.GetAsync(Path);
                _nextCheck = Environment.TickCount64 + 10_000;
                if (_result == result) return;
                _result = result;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            }
            finally { _loading = false; }
        }
    }

    private readonly DesktopPanels _owner;
    private readonly DesktopPanelBoard _board;
    private Point _press;
    private Point _resizeStart;
    private double _resizeHeight;
    private double? _height;
    private int _count;
    private Item? _pressedItem;
    private bool _inViewport;
    private bool _iconRefreshQueued;
    private PanelView _view;
    private PanelSort _sort;
    internal Guid PanelId { get; }
    internal string PanelName => PanelTitle.Text;
    internal bool Wide { get; private set; }
    internal bool IsInViewport => _inViewport;
    internal bool HasOpenMenu => PanelMenu.ContextMenu.IsOpen || ItemsList.ContextMenu.IsOpen;
    internal TranslateTransform PositionMotion { get; } = new();
    Guid IDesktopBoardCard.CardId => PanelId;
    FrameworkElement IDesktopBoardCard.View => this;
    bool IDesktopBoardCard.Wide => Wide;
    bool IDesktopBoardCard.IsInViewport => IsInViewport;
    bool IDesktopBoardCard.HasOpenMenu => HasOpenMenu;
    TranslateTransform IDesktopBoardCard.PositionMotion => PositionMotion;
    void IDesktopBoardCard.SetViewportVisibility(bool visible) => SetViewportVisibility(visible);

    internal DesktopPanelCard(DesktopPanels owner, DesktopPanelBoard board, DesktopPanel panel)
    {
        _owner = owner;
        _board = board;
        PanelId = panel.Id;
        InitializeComponent();
        RenderTransform = PositionMotion;
        board.AttachTitleDrag(TitleGrip, this);
        Loaded += (_, _) => QueueVisibleIcons();
        UpdatePanel(panel);
    }

    internal void UpdatePanel(DesktopPanel panel)
    {
        System.Windows.Automation.AutomationProperties.SetName(this, panel.Name);
        PanelTitle.Text = panel.Name;
        Wide = panel.Wide;
        _height = panel.ContentHeight;
        _count = panel.Paths.Length;
        _sort = panel.Sort;
        if (_view != panel.View)
        {
            _view = panel.View;
            ItemsList.ItemsPanel = (ItemsPanelTemplate)Resources[_view == PanelView.List ? "CompactRows" : "IconGrid"];
            ItemsList.ItemTemplate = (DataTemplate)Resources[_view == PanelView.List ? "ListItem" : "GridItem"];
            QueueVisibleIcons();
        }
        SetContentHeight(_height);
        var ordered = PanelPresentation.Ordered(panel);
        if (ItemsList.ItemsSource is not IEnumerable<Item> previous ||
            !previous.Select(item => item.Path).SequenceEqual(ordered))
        {
            var selected = (ItemsList.SelectedItem as Item)?.Path;
            var known = (ItemsList.ItemsSource as IEnumerable<Item>)?.ToDictionary(item => item.Path, StringComparer.OrdinalIgnoreCase);
            var items = ordered.Select(path => known?.GetValueOrDefault(path) ?? new Item(path)).ToArray();
            ItemsList.ItemsSource = items;
            ItemsList.SelectedItem = items.FirstOrDefault(item => item.Path == selected);
            QueueVisibleIcons();
        }
        var pins = (panel.Pinned ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in ItemsList.Items.Cast<Item>()) item.SetPinned(pins.Contains(item.Path));
        EmptyHint.Visibility = panel.Paths.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = $"{panel.Paths.Length} 项";
    }

    internal void SetContentHeight(double? height)
    {
        var available = Math.Max(78, Math.Min(390, _board.MaxHeight - 78));
        var clamped = height is { } value && double.IsFinite(value) ? Math.Clamp(value, 78, available) : (double?)null;
        ItemsList.MinHeight = 78;
        ItemsList.MaxHeight = clamped ?? Math.Min(166, available);
        ItemsList.MinHeight = clamped ?? 78;
    }

    internal void UpdateHeightLimit() => SetContentHeight(_height);

    internal void SetViewportVisibility(bool visible)
    {
        if (_inViewport == visible) return;
        _inViewport = visible;
        if (visible) QueueVisibleIcons();
    }

    private void OnTilesScrolled(object sender, ScrollChangedEventArgs e) => QueueVisibleIcons();

    private void QueueVisibleIcons()
    {
        if (!_owner.UseShellIcons || !_inViewport || !IsLoaded || _iconRefreshQueued) return;
        _iconRefreshQueued = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => RefreshVisibleIcons());
    }

    internal void RefreshVisibleIcons(bool force = false)
    {
        _iconRefreshQueued = false;
        if (!_owner.UseShellIcons || !_inViewport || !IsLoaded ||
            ItemsList.Template?.FindName("TileScroll", ItemsList) is not ScrollViewer scroll) return;
        for (var i = 0; i < ItemsList.Items.Count; i++)
        {
            if (ItemsList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem { DataContext: Item item } tile)
                continue;
            var y = tile.TranslatePoint(new Point(), scroll).Y;
            if (y < scroll.ViewportHeight && y + tile.ActualHeight > 0) item.RequestIcon(force);
        }
    }

    internal void SetStatus(string status) => Status.Text = status;

    private void ShowMenu(object sender, RoutedEventArgs e)
    {
        ToggleWidthMenu.IsEnabled = _board.Columns > 1;
        ToggleWidthMenu.Header = Wide ? "恢复单列宽度" : "横跨两列";
        GridViewMenu.IsChecked = _view == PanelView.Grid;
        ListViewMenu.IsChecked = _view == PanelView.List;
        ManualSortMenu.IsChecked = _sort == PanelSort.Manual;
        NameSortMenu.IsChecked = _sort == PanelSort.Name;
        RecentSortMenu.IsChecked = _sort == PanelSort.Recent;
        TypeSortMenu.IsChecked = _sort == PanelSort.Type;
        PanelMenu.ContextMenu.PlacementTarget = PanelMenu;
        PanelMenu.ContextMenu.IsOpen = true;
    }

    private void AddItem(object sender, RoutedEventArgs e) => _owner.OpenAddItem(PanelId);

    private void Rename(object sender, RoutedEventArgs e) => _owner.Rename(this);
    private void MoveUp(object sender, RoutedEventArgs e) => _owner.MoveCard(this, -1);
    private void MoveDown(object sender, RoutedEventArgs e) => _owner.MoveCard(this, 1);
    private void ToggleWidth(object sender, RoutedEventArgs e) => _owner.ResizeCard(this, !Wide, _height);
    private void ResetSize(object sender, RoutedEventArgs e) => _owner.ResizeCard(this, false, null);
    private void DeletePanel(object sender, RoutedEventArgs e) => _owner.Delete(this);
    private void OpenManager(object sender, RoutedEventArgs e) => _owner.OpenManager();

    private void ChooseView(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && Enum.TryParse<PanelView>(tag, out var view) &&
            _owner.SetPresentation(PanelId, view: view) is { } error) SetStatus(error);
    }

    private void ChooseSort(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && Enum.TryParse<PanelSort>(tag, out var sort) &&
            _owner.SetPresentation(PanelId, sort: sort) is { } error) SetStatus(error);
    }

    private void ItemMenuOpened(object sender, RoutedEventArgs e)
    {
        PinItemMenu.IsEnabled = ItemsList.SelectedItem is Item;
        PinItemMenu.Header = ItemsList.SelectedItem is Item { Pinned: true } ? "取消固定" : "固定到分区顶部";
    }

    private void TogglePin(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is Item item &&
            _owner.SetPinned(PanelId, item.Path, !item.Pinned) is { } error) SetStatus(error);
    }
    private void OpenSelected(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is Item item) _owner.Open(this, item.Path);
    }
    private void RelinkSelected(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is Item item) _owner.OpenRelink(item.Path);
    }
    private void RemoveSelected(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is Item item) _owner.Remove(this, item.Path);
    }
    private void ItemKeyDown(object sender, KeyEventArgs e)
    {
        if (ItemsList.SelectedItem is not Item item) return;
        if (e.Key == Key.Enter) { _owner.Open(this, item.Path); e.Handled = true; }
        if (e.Key == Key.Delete) { _owner.Remove(this, item.Path); e.Handled = true; }
    }

    private Item? ItemAt(object source) => source is DependencyObject element &&
        ItemsControl.ContainerFromElement(ItemsList, element) is ListBoxItem { DataContext: Item item } ? item : null;

    private void StartItemGesture(object sender, MouseButtonEventArgs e)
    {
        _press = e.GetPosition(ItemsList);
        _pressedItem = e.ClickCount == 1 ? ItemAt(e.OriginalSource) : null;
    }

    private void ClickItem(object sender, MouseButtonEventArgs e)
    {
        var item = _pressedItem;
        _pressedItem = null;
        if (item is not null && ReferenceEquals(item, ItemAt(ItemsList.InputHitTest(e.GetPosition(ItemsList)))))
            _owner.Open(this, item.Path);
    }

    private void SelectContextItem(object sender, MouseButtonEventArgs e) =>
        ItemsList.SelectedItem = ItemAt(e.OriginalSource);

    private void DragItem(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { _pressedItem = null; return; }
        if (_pressedItem is not { } item) return;
        var delta = e.GetPosition(ItemsList) - _press;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressedItem = null;
        _owner.Drag(this, item.Path);
    }

    private void ResizeStarted(object sender, DragStartedEventArgs e)
    {
        _resizeStart = PointerOnScreen();
        _resizeHeight = ItemsList.ActualHeight;
        _board.IsResizing = true;
    }

    private void ResizeDelta(object sender, DragDeltaEventArgs e)
    {
        var (wide, height) = ResizeTarget();
        SetContentHeight(height);
        SetStatus(wide == Wide ? $"{_count} 项" : wide ? "松开后横跨两列" : "松开后恢复单列");
    }

    private void ResizeCompleted(object sender, DragCompletedEventArgs e)
    {
        _board.IsResizing = false;
        SetStatus($"{_count} 项");
        if (e.Canceled) { SetContentHeight(_height); return; }
        var (wide, height) = ResizeTarget();
        var savedHeight = Math.Abs(height - _resizeHeight) < 2 ? _height : height;
        SetContentHeight(savedHeight);
        _owner.ResizeCard(this, wide, savedHeight);
    }

    private Point PointerOnScreen() => PointToScreen(Mouse.GetPosition(this));

    private (bool Wide, double Height) ResizeTarget()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var motion = PointerOnScreen() - _resizeStart;
        var dx = motion.X / dpi.DpiScaleX;
        var dy = motion.Y / dpi.DpiScaleY;
        var wide = _board.Columns == 1 ? Wide : Wide ? dx < 42 : dx <= -42;
        return (wide, Math.Clamp(_resizeHeight + dy, 78, Math.Max(78, Math.Min(390, _board.MaxHeight - 78))));
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = _owner.DropEffect(e.Data, e.AllowedEffects);
        PanelFrame.SetResourceReference(Border.BorderBrushProperty,
            e.Effects == DragDropEffects.None ? "PartitionOutline" : "PartitionEmphasis");
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => ResetDropFrame();

    private void ResetDropFrame() => PanelFrame.SetResourceReference(Border.BorderBrushProperty, "PartitionOutline");

    private void OnDrop(object sender, DragEventArgs e)
    {
        ResetDropFrame();
        var effect = _owner.DropEffect(e.Data, e.AllowedEffects);
        e.Effects = effect != DragDropEffects.None &&
            _owner.Drop(this, e.Data, ItemAt(e.OriginalSource)?.Path) ? effect : DragDropEffects.None;
        e.Handled = true;
    }
}
