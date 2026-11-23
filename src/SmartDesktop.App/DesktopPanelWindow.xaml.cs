using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace SmartDesktop.App;

internal partial class DesktopPanelWindow : Window
{
    private sealed record Item(string Path)
    {
        public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } leaf ? leaf : Path;
    }

    private readonly DesktopPanels _owner;
    private Point _press;
    private Item? _pressedItem;
    private bool _allowClose;
    internal Guid PanelId { get; }
    internal nint Handle => new WindowInteropHelper(this).Handle;

    internal DesktopPanelWindow(DesktopPanels owner, DesktopPanel panel)
    {
        _owner = owner;
        PanelId = panel.Id;
        InitializeComponent();
        SourceInitialized += (_, _) => DesktopPanelHost.MarkToolWindow(Handle);
        UpdatePanel(panel);
        SetPosition(panel.Left, panel.Top);
    }

    internal void UpdatePanel(DesktopPanel panel)
    {
        Title = $"SmartDesktop · {panel.Name}";
        PanelTitle.Text = panel.Name;
        if (ItemsList.ItemsSource is not IEnumerable<Item> previous ||
            !previous.Select(item => item.Path).SequenceEqual(panel.Paths))
        {
            var selected = (ItemsList.SelectedItem as Item)?.Path;
            var items = panel.Paths.Select(path => new Item(path)).ToArray();
            ItemsList.ItemsSource = items;
            ItemsList.SelectedItem = items.FirstOrDefault(item => item.Path == selected);
        }
        EmptyHint.Visibility = panel.Paths.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = $"{panel.Paths.Length} 个引用";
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
    private void OpenItem(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && ((ListBoxItem)sender).DataContext is Item item)
            _owner.Open(this, item.Path);
    }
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
        _pressedItem = ItemAt(e.OriginalSource);
    }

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
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        var effect = _owner.DropEffect(e.Data, e.AllowedEffects);
        e.Effects = effect != DragDropEffects.None &&
            _owner.Drop(this, e.Data, ItemAt(e.OriginalSource)?.Path) ? effect : DragDropEffects.None;
        e.Handled = true;
    }
}
