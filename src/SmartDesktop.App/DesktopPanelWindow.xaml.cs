using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SmartDesktop.App;

internal partial class DesktopPanelWindow : Window
{
    private sealed class Item(string path) : INotifyPropertyChanged
    {
        public string Path { get; } = path;
        public string Name
        {
            get
            {
                var file = System.IO.Path.GetFileName(Path);
                if (file.Length == 0) return Path;
                var extension = System.IO.Path.GetExtension(file);
                return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                    extension.Equals(".url", StringComparison.OrdinalIgnoreCase) ? file[..^extension.Length] : file;
            }
        }
        public BitmapSource? Icon { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;
        private bool _requested;

        internal async void RequestIcon()
        {
            if (_requested) return;
            _requested = true;
            Icon = await DesktopFileIcons.GetAsync(Path);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }

    private readonly DesktopPanels _owner;
    private Point _press;
    private Item? _pressedItem;
    private bool _allowClose;
    private bool _iconRefreshQueued;
    internal Guid PanelId { get; private set; }
    private bool _updatingPicker;
    internal nint Handle => new WindowInteropHelper(this).Handle;

    internal DesktopPanelWindow(DesktopPanels owner, DesktopPanel panel)
    {
        _owner = owner;
        PanelId = panel.Id;
        InitializeComponent();
        SourceInitialized += (_, _) => DesktopPanelHost.MarkToolWindow(Handle);
        Loaded += (_, _) => QueueVisibleIcons();
        UpdatePanel(panel);
        SetPosition(panel.Left, panel.Top);
    }

    internal void UpdatePanel(DesktopPanel panel)
    {
        PanelId = panel.Id;
        Title = $"SmartDesktop · {panel.Name}";
        PanelTitle.Text = panel.Name;
        if (ItemsList.ItemsSource is not IEnumerable<Item> previous ||
            !previous.Select(item => item.Path).SequenceEqual(panel.Paths))
        {
            var selected = (ItemsList.SelectedItem as Item)?.Path;
            var known = (ItemsList.ItemsSource as IEnumerable<Item>)?.ToDictionary(item => item.Path, StringComparer.OrdinalIgnoreCase);
            var items = panel.Paths.Select(path => known?.GetValueOrDefault(path) ?? new Item(path)).ToArray();
            ItemsList.ItemsSource = items;
            ItemsList.SelectedItem = items.FirstOrDefault(item => item.Path == selected);
            QueueVisibleIcons();
        }
        EmptyHint.Visibility = panel.Paths.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = $"{panel.Paths.Length} 项";
    }

    internal void UpdateStack(DesktopPanel[] choices)
    {
        _updatingPicker = true;
        try
        {
            StackPicker.ItemsSource = choices;
            StackPicker.Visibility = choices.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            StackPicker.SelectedItem = choices.FirstOrDefault(panel => panel.Id == PanelId);
        }
        finally { _updatingPicker = false; }
    }

    private void SwitchPanel(object sender, SelectionChangedEventArgs e)
    {
        if (!_updatingPicker && StackPicker.SelectedItem is DesktopPanel panel)
            _owner.Switch(this, panel);
    }

    private void OnTilesScrolled(object sender, ScrollChangedEventArgs e) => QueueVisibleIcons();

    private void QueueVisibleIcons()
    {
        if (!_owner.UseShellIcons || !IsLoaded || _iconRefreshQueued) return;
        _iconRefreshQueued = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, RefreshVisibleIcons);
    }

    private void RefreshVisibleIcons()
    {
        _iconRefreshQueued = false;
        if (_allowClose || ItemsList.Template?.FindName("TileScroll", ItemsList) is not ScrollViewer scroll) return;
        for (var i = 0; i < ItemsList.Items.Count; i++)
        {
            if (ItemsList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem { DataContext: Item item } tile)
                continue;
            var y = tile.TranslatePoint(new Point(), scroll).Y;
            if (y < scroll.ViewportHeight && y + tile.ActualHeight > 0) item.RequestIcon();
        }
    }

    internal void SetPosition(double left, double top)
    {
        var work = SystemParameters.WorkArea;
        Left = Math.Clamp(left, work.Left, Math.Max(work.Left, work.Right - Width));
        Top = Math.Clamp(top, work.Top, Math.Max(work.Top, work.Bottom - Height));
    }

    internal void SetStatus(string status) => Status.Text = status;

    internal void ClosePanel()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel |= !_allowClose;
    }

    private void MovePanel(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed) return;
        DragMove();
        SetPosition(Left, Top);
        _owner.Place(this);
    }

    private void ShowMenu(object sender, RoutedEventArgs e)
    {
        PanelMenu.ContextMenu.PlacementTarget = PanelMenu;
        PanelMenu.ContextMenu.IsOpen = true;
    }

    private void AddFiles(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Multiselect = true, DereferenceLinks = false };
        if (picker.ShowDialog(this) == true) _owner.Add(this, picker.FileNames);
    }

    private void AddFolder(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFolderDialog();
        if (picker.ShowDialog(this) == true) _owner.Add(this, [picker.FolderName]);
    }

    private void Rename(object sender, RoutedEventArgs e) => _owner.Rename(this);
    private void DeletePanel(object sender, RoutedEventArgs e) => _owner.Delete(this);
    private void OpenManager(object sender, RoutedEventArgs e) => _owner.OpenManager();
    private void OpenSelected(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is Item item) _owner.Open(this, item.Path);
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

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = _owner.DropEffect(e.Data, e.AllowedEffects);
        PanelFrame.BorderBrush = (System.Windows.Media.Brush)FindResource(e.Effects == DragDropEffects.None ? "FrameIdle" : "FrameDrop");
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => ResetDropFrame();

    private void ResetDropFrame() => PanelFrame.BorderBrush = (System.Windows.Media.Brush)FindResource("FrameIdle");

    private void OnDrop(object sender, DragEventArgs e)
    {
        ResetDropFrame();
        var effect = _owner.DropEffect(e.Data, e.AllowedEffects);
        e.Effects = effect != DragDropEffects.None &&
            _owner.Drop(this, e.Data, ItemAt(e.OriginalSource)?.Path) ? effect : DragDropEffects.None;
        e.Handled = true;
    }
}
