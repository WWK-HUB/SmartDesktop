using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace SmartDesktop.App;

internal sealed class DesktopPanels : IDisposable
{
    private sealed record DraggedItem(Guid Source, string Path);
    private const string ItemFormat = "SmartDesktop.DesktopPanel.Item";
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private readonly MainWindow _manager;
    private readonly DesktopArchive _archive;
    private readonly bool _native;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly Dictionary<Guid, DesktopPanelWindow> _windows = [];
    private static readonly Guid AiStack = new("6d404353-3f06-4d28-8529-5176085ea3d1");
    private DesktopPanel[] _panels = [];
    private Forms.NotifyIcon? _tray;
    private bool _invalidStore;
    private bool _naming;
    private Rect _workArea;
    private DraggedItem? _draggedItem;

    internal DesktopPanels(MainWindow manager, string? root, bool nativeDesktop)
        : this(manager, nativeDesktop, CreateArchive(root, nativeDesktop))
    {
    }

    private static DesktopArchive CreateArchive(string? root, bool nativeDesktop)
    {
        var desktop = nativeDesktop ? DesktopArchive.UserDesktop : null;
        return new(new DesktopPanelStore(root), desktop, DesktopArchive.StorageDirectory(root, desktop));
    }

    internal DesktopPanels(MainWindow manager, bool nativeDesktop, DesktopArchive archive)
    {
        _manager = manager;
        _native = nativeDesktop;
        _archive = archive;
        _timer.Tick += (_, _) => Restack();
    }

    internal bool HasResidentPanels => _windows.Count != 0 && _tray?.Visible == true;
    internal bool UseShellIcons => _native;

    internal void Start()
    {
        try { _panels = _archive.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or Win32Exception)
        {
            _invalidStore = true;
            return;
        }
        foreach (var panel in _panels.DistinctBy(panel => panel.StackId ?? panel.Id)) Show(panel);
    }

    internal void Create()
    {
        if (_invalidStore)
        {
            MessageBox.Show(_manager, "分区设置无法读取。请检查用户数据目录中的 desktop-panels.json。", "桌面分区");
            return;
        }
        if (_panels.Length >= DesktopPanelStore.MaxPanels)
        {
            MessageBox.Show(_manager, $"最多可创建 {DesktopPanelStore.MaxPanels} 个分区。", "桌面分区");
            return;
        }
        if (EditName(_manager, "新建桌面分区", "新分区") is not { } name) return;
        var area = SystemParameters.WorkArea;
        var offset = _panels.Length % 7 * 34;
        var panel = new DesktopPanel(Guid.NewGuid(), name, area.Right - 324 - offset, area.Top + 32 + offset, []);
        if (!Commit([.. _panels, panel], null)) return;
        Show(panel);
        // Bring the new panel into view when the manager currently covers that part of the desktop.
        _manager.WindowState = WindowState.Minimized;
    }

    private void Show(DesktopPanel panel)
    {
        var window = new DesktopPanelWindow(this, panel);
        _windows.Add(panel.Id, window);
        window.UpdateStack(StackOf(panel));
        window.Show();
        if (!_native) return;
        EnsureTray();
        Restack();
        _timer.Start();
    }

    private DesktopPanel[] StackOf(DesktopPanel panel) => panel.StackId is { } id
        ? _panels.Where(choice => choice.StackId == id).ToArray()
        : [];

    internal void Switch(DesktopPanelWindow window, DesktopPanel panel)
    {
        if (window.PanelId == panel.Id) return;
        _windows.Remove(window.PanelId);
        window.UpdatePanel(panel);
        _windows.Add(panel.Id, window);
    }

    internal bool ApplyAiPlan(AiDesktopPanelPlan plan)
    {
        if (_invalidStore)
        {
            MessageBox.Show(_manager, "现有分区设置无法读取，请检查数据目录后重试。", "智能整理");
            return false;
        }
        ArchivedDesktopItem[] archived;
        try { archived = _archive.Prepare(plan.Groups.SelectMany(group => group.Items)); }
        catch (IOException error)
        {
            MessageBox.Show(_manager, error.Message, "智能整理", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        var locations = archived.ToDictionary(item => item.OriginalPath, item => item.StoredPath, Paths);
        string Reference(string path) => locations.GetValueOrDefault(path, path);
        var assigned = plan.Groups.SelectMany(group => group.Items).Select(item => Reference(item.Path)).ToHashSet(Paths);
        var prior = Retarget(locations);
        var auto = prior.Where(panel => panel.AiManaged)
            .Select(panel => panel with { Paths = [.. panel.Paths.Where(path => !assigned.Contains(path))] }).ToList();
        foreach (var group in plan.Groups)
        {
            var index = auto.FindIndex(panel => Paths.Equals(panel.Name, group.Name));
            var items = group.Items.Select(item => Reference(item.Path));
            if (index < 0)
                auto.Add(new(Guid.NewGuid(), group.Name, 0, 0, items.ToArray()) { AiManaged = true });
            else
                auto[index] = auto[index] with { Paths = [.. auto[index].Paths.Concat(items)] };
        }
        auto.RemoveAll(panel => panel.Paths.Length == 0);

        var manual = prior.Where(panel => !panel.AiManaged).ToArray();
        var windowsToReplace = _panels.Where(panel => panel.AiManaged).Select(panel => panel.Id).ToHashSet();
        var available = FindPanelSlots(manual);
        var compact = auto.Count > available.Length;
        var fallback = SystemParameters.WorkArea;
        var first = available.FirstOrDefault(new Point(Math.Max(fallback.Left, fallback.Right - 304), fallback.Top));
        var arranged = auto.Select((panel, index) =>
        {
            var point = compact ? first : available[index];
            return panel with { Left = point.X, Top = point.Y, StackId = compact ? AiStack : null };
        }).ToArray();
        if (!Commit([.. manual, .. arranged], null, panels => _archive.Apply(panels, archived))) return false;

        foreach (var id in windowsToReplace)
        {
            if (!_windows.Remove(id, out var view)) continue;
            view.ClosePanel();
        }
        foreach (var panel in arranged.DistinctBy(panel => panel.StackId ?? panel.Id)) Show(panel);
        return true;
    }

    private DesktopPanel[] Retarget(IReadOnlyDictionary<string, string> paths) => paths.Count == 0 ? _panels :
        [.. _panels.Select(panel => panel with
        {
            Paths = [.. panel.Paths.Select(path => paths.GetValueOrDefault(path, path)).Distinct(Paths)]
        })];

    internal void ShowArchive()
    {
        if (_invalidStore)
        {
            MessageBox.Show(_manager, "无法读取收纳设置或完成上次恢复。请检查数据目录后重启应用。", "恢复收纳");
            return;
        }
        var window = new DesktopArchiveWindow(_manager, _archive.Items, RestoreArchive);
        window.ShowDialog();
    }

    internal bool RestoreArchive(Window owner, ArchivedDesktopItem[] entries)
    {
        var retarget = entries.ToDictionary(item => item.StoredPath, item => item.OriginalPath, Paths);
        return Commit(Retarget(retarget), null, panels => _archive.Restore(panels, entries), owner);
    }

    private static Point[] FindPanelSlots(DesktopPanel[] manual)
    {
        const double width = 304;
        const double height = 255;
        var area = SystemParameters.WorkArea;
        var occupied = manual.Select(panel => new Rect(
            Math.Clamp(panel.Left, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(panel.Top, area.Top, Math.Max(area.Top, area.Bottom - height)), width, height)).ToArray();
        var slots = new List<Point>();
        for (var x = area.Right - width - 12; x >= area.Left + 12; x -= width + 12)
        for (var y = area.Top + 12; y + height <= area.Bottom - 12; y += height + 12)
        {
            var rect = new Rect(x, y, width, height);
            if (occupied.Any(rect.IntersectsWith)) continue;
            slots.Add(rect.TopLeft);
            if (slots.Count == 3) return slots.ToArray();
        }
        return slots.ToArray();
    }

    private void Restack()
    {
        if (_draggedItem is not null) return;
        var area = SystemParameters.WorkArea;
        if (_workArea != area)
        {
            foreach (var window in _windows.Values) window.SetPosition(window.Left, window.Top);
            _workArea = area;
        }
        var auto = _panels.Where(panel => panel.AiManaged).Select(panel => panel.Id).ToHashSet();
        DesktopPanelHost.Restack(_windows.Values.Where(window => window.IsVisible && window.WindowState == WindowState.Normal)
            .OrderByDescending(window => auto.Contains(window.PanelId)).Select(window => window.Handle).Where(handle => handle != 0).ToArray());
    }

    private void EnsureTray()
    {
        if (_tray is not null) return;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开 SmartDesktop", null, (_, _) => OpenManager());
        menu.Items.Add("新建桌面分区", null, (_, _) => { OpenManager(); Create(); });
        menu.Items.Add("退出 SmartDesktop", null, (_, _) => _manager.ExitDesktopPanels());
        var icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ??
            (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        _tray = new Forms.NotifyIcon { Icon = icon, Text = "SmartDesktop", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => OpenManager();
    }

    internal void OpenManager()
    {
        if (!_manager.IsVisible) _manager.Show();
        if (_manager.WindowState == WindowState.Minimized) _manager.WindowState = WindowState.Normal;
        _manager.Activate();
    }

    internal void Rename(DesktopPanelWindow window)
    {
        var panel = Get(window);
        if (EditName(window, "重命名分区", panel.Name) is { } name)
            Commit([.. _panels.Select(current => current.Id == panel.Id ? current with { Name = name } : current)], window);
    }

    internal void Delete(DesktopPanelWindow window)
    {
        var previous = Get(window);
        if (MessageBox.Show(window, "删除这个分区及其中的引用？原文件仍保留在原位置。", "删除桌面分区",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (!Commit([.. _panels.Where(panel => panel.Id != window.PanelId)], window)) return;
        if (previous.StackId is { } id && _panels.FirstOrDefault(panel => panel.StackId == id) is { } following)
        {
            Switch(window, following);
            window.UpdateStack(StackOf(following));
            return;
        }
        _windows.Remove(window.PanelId);
        window.ClosePanel();
        if (_windows.Count != 0) return;
        _timer.Stop();
        OpenManager();
        ReleaseTray();
    }

    internal void Place(DesktopPanelWindow window)
    {
        var panel = Get(window);
        if (panel.Left == window.Left && panel.Top == window.Top) return;
        if (!Commit([.. _panels.Select(current => current.Id == panel.Id || (panel.StackId is { } id && current.StackId == id) ?
                current with { Left = window.Left, Top = window.Top } : current)], window))
            window.SetPosition(panel.Left, panel.Top);
    }

    internal void Open(DesktopPanelWindow window, string path)
    {
        if (!_native)
        {
            window.SetStatus("演示模式 · 打开引用");
            return;
        }
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            window.SetStatus("无法打开。请检查原项目是否已移动，或是否有可用的打开方式。");
        }
    }

    internal void Remove(DesktopPanelWindow window, string path)
    {
        var panel = Get(window);
        Commit([.. _panels.Select(current => current.Id == panel.Id ?
            current with { Paths = [.. current.Paths.Where(item => !Paths.Equals(item, path))] } : current)], window);
    }

    internal bool Add(DesktopPanelWindow window, IEnumerable<string> paths)
    {
        var panel = Get(window);
        var added = paths.Select(DesktopPanelStore.LocalPath).OfType<string>()
            .Except(panel.Paths, Paths).Take(DesktopPanelStore.MaxItems - panel.Paths.Length + 1).ToArray();
        if (added.Length == 0)
        {
            window.SetStatus(panel.Paths.Length == DesktopPanelStore.MaxItems ? "这个分区已满。" : "请拖入新的本地文件或文件夹。");
            return false;
        }
        if (added.Length + panel.Paths.Length > DesktopPanelStore.MaxItems)
        {
            window.SetStatus("此次拖入的项目超过分区剩余容量，请减少选择后重试。");
            return false;
        }
        return Commit([.. _panels.Select(current => current.Id == panel.Id ?
            current with { Paths = [.. current.Paths, .. added] } : current)], window);
    }

    internal void Drag(DesktopPanelWindow window, string path)
    {
        _draggedItem = new(window.PanelId, path);
        try
        {
            // A private marker only. Explorer never receives a real file move or copy from this drag.
            DragDrop.DoDragDrop(window, new DataObject(ItemFormat, "reference"), DragDropEffects.Move);
        }
        finally { _draggedItem = null; }
    }

    internal DragDropEffects DropEffect(IDataObject data, DragDropEffects supported)
    {
        if (_draggedItem is not null && data.GetDataPresent(ItemFormat, false))
            return supported & DragDropEffects.Move;
        if (!data.GetDataPresent(DataFormats.FileDrop, false)) return DragDropEffects.None;
        return (supported & DragDropEffects.Link) != 0 ? DragDropEffects.Link : supported & DragDropEffects.Copy;
    }

    internal bool Drop(DesktopPanelWindow target, IDataObject data, string? before)
    {
        if (_draggedItem is { } item && data.GetDataPresent(ItemFormat, false))
            return MoveReference(item.Source, target, item.Path, before);
        return data.GetData(DataFormats.FileDrop, false) is string[] files && Add(target, files);
    }

    internal bool MoveReference(Guid sourceId, DesktopPanelWindow window, string path, string? before)
    {
        var target = Get(window);
        var source = _panels.FirstOrDefault(panel => panel.Id == sourceId);
        if (source is null || !source.Paths.Contains(path, Paths)) return false;
        if (sourceId == target.Id && Paths.Equals(path, before)) return true;
        var items = target.Paths.Where(item => !Paths.Equals(item, path)).ToList();
        if (items.Count == DesktopPanelStore.MaxItems)
        {
            window.SetStatus("这个分区已满。");
            return false;
        }
        var insert = items.FindIndex(item => Paths.Equals(item, before));
        items.Insert(insert < 0 ? items.Count : insert, path);
        var updated = _panels.Select(panel =>
            panel.Id == target.Id ? panel with { Paths = [.. items] } :
            panel.Id == sourceId ? panel with { Paths = [.. panel.Paths.Where(item => !Paths.Equals(item, path))] } :
            panel).ToArray();
        return Commit(updated, window);
    }

    private DesktopPanel Get(DesktopPanelWindow window) => _panels.Single(panel => panel.Id == window.PanelId);

    private bool Commit(DesktopPanel[] panels, DesktopPanelWindow? window, Action<DesktopPanel[]>? write = null, Window? owner = null)
    {
        try
        {
            if (panels.Length > DesktopPanelStore.MaxPanels || panels.Any(panel => panel.Paths.Length > DesktopPanelStore.MaxItems))
                throw new IOException("分区存储已满。");
            (write ?? _archive.Save)(panels);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Desktop panel save failed ({error.HResult:X8}).");
            var notice = write is null ? "分区设置无法保存。请检查本机数据目录后重试。" : error.Message;
            if (window is null) MessageBox.Show(owner ?? _manager, notice, "桌面分区");
            else window.SetStatus(notice);
            return false;
        }
        _panels = panels;
        foreach (var panel in panels)
            if (_windows.TryGetValue(panel.Id, out var view))
            {
                view.UpdatePanel(panel);
                view.UpdateStack(StackOf(panel));
            }
        return true;
    }

    private string? EditName(Window owner, string title, string initial)
    {
        if (_naming) return null;
        _naming = true;
        try { return PromptName(owner, title, initial); }
        finally { _naming = false; }
    }

    private static string? PromptName(Window owner, string title, string initial)
    {
        var input = new TextBox { Text = initial, MaxLength = 48, MinWidth = 260, Margin = new Thickness(0, 7, 0, 16) };
        var panel = new StackPanel { Margin = new Thickness(20) };
        var label = new Label { Content = "分区名称", Target = input, Padding = new Thickness(0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var accept = new Button { Content = "确定", IsDefault = true, Style = (Style)owner.FindResource("Primary") };
        var cancel = new Button { Content = "取消", IsCancel = true };
        row.Children.Add(accept);
        row.Children.Add(cancel);
        panel.Children.Add(label);
        panel.Children.Add(input);
        panel.Children.Add(row);
        var dialog = new Window { Owner = owner, Title = title, Content = panel, SizeToContent = SizeToContent.WidthAndHeight,
            ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        accept.Click += (_, _) => { if (input.Text.Trim().Length > 0) dialog.DialogResult = true; };
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }

    private void ReleaseTray()
    {
        if (_tray is null) return;
        _tray.Visible = false;
        var icon = _tray.Icon;
        _tray.ContextMenuStrip?.Dispose();
        _tray.Dispose();
        icon?.Dispose();
        _tray = null;
    }

    public void Dispose()
    {
        _timer.Stop();
        ReleaseTray();
        foreach (var window in _windows.Values) window.ClosePanel();
        _windows.Clear();
    }
}
