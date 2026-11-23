using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SmartDesktop.Application;
using Forms = System.Windows.Forms;

namespace SmartDesktop.App;

internal sealed class DesktopPanels : IDisposable
{
    private sealed record DraggedItem(Guid Source, string Path, string Token);
    private const string ItemFormat = "SmartDesktop.DesktopPanel.Item";
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private readonly MainWindow _manager;
    private readonly DesktopArchive _archive;
    private readonly bool _native;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private DesktopPanelBoard? _board;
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

    internal DesktopPanelBoard? Board => _board;
    internal bool HasResidentPanels => _board is not null && _tray?.Visible == true;
    internal bool UseShellIcons => _native;
    internal bool StoreInvalid => _invalidStore;
    internal DesktopPanel[] Panels => _panels;
    internal ArchivedDesktopItem[] ArchiveItems => _invalidStore ? [] : [.. _archive.Items];
    /// <summary>页面接管新建命名：设置后托盘与卡片入口都回到页面输入，不再弹窗。</summary>
    internal Action? CreateRequested { get; set; }
    /// <summary>页面接管「恢复收纳」：设置后入口唤醒同一窗口内的恢复页。</summary>
    internal Action? ArchiveRequested { get; set; }
    /// <summary>页面接管卡片菜单：设置后重命名/删除回到同一窗口，不再弹独立对话框。</summary>
    internal Action<Guid>? RenameRequested { get; set; }
    internal Action<Guid>? DeleteRequested { get; set; }
    internal Action<Guid>? RevealRequested { get; set; }

    internal string? NameError(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length is < 1 or > 48) return "分区名称需要 1–48 个字符。";
        if (trimmed.Any(char.IsControl)) return "分区名称不能包含控制字符。";
        return null;
    }

    /// <summary>页面内新建：命名在页面里完成，失败原因直接回给页面。</summary>
    internal string? Create(string name)
    {
        if (_invalidStore) return "分区设置无法读取。请检查用户数据目录中的 desktop-panels.json。";
        if (_panels.Length >= DesktopPanelStore.MaxPanels) return $"最多可创建 {DesktopPanelStore.MaxPanels} 个分区。";
        if (NameError(name) is { } invalid) return invalid;
        var panel = new DesktopPanel(Guid.NewGuid(), name.Trim(), 0, 0, []);
        if (!Commit([.. _panels, panel], null, owner: _manager)) return "分区设置无法保存。请检查本机数据目录后重试。";
        _board?.Reveal(panel.Id);
        return null;
    }

    internal string? Rename(Guid id, string name)
    {
        if (_invalidStore) return "分区设置无法读取。请检查用户数据目录中的 desktop-panels.json。";
        if (NameError(name) is { } invalid) return invalid;
        var trimmed = name.Trim();
        if (_panels.FirstOrDefault(panel => panel.Id == id) is not { } panel) return "分区已不存在，请刷新后重试。";
        if (Paths.Equals(panel.Name, trimmed)) return null;
        return Commit([.. _panels.Select(current => current.Id == id ? current with { Name = trimmed } : current)], null, owner: _manager)
            ? null : "分区设置无法保存。请检查本机数据目录后重试。";
    }

    internal string? Delete(Guid id)
    {
        if (_invalidStore) return "分区设置无法读取。请检查用户数据目录中的 desktop-panels.json。";
        if (_panels.All(panel => panel.Id != id)) return "分区已不存在，请刷新后重试。";
        return Commit([.. _panels.Where(panel => panel.Id != id)], null, owner: _manager)
            ? null : "分区设置无法保存。请检查本机数据目录后重试。";
    }

    internal string? Move(Guid id, int offset)
    {
        var from = Array.FindIndex(_panels, panel => panel.Id == id);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= _panels.Length) return null;
        var updated = (DesktopPanel[])_panels.Clone();
        (updated[from], updated[to]) = (updated[to], updated[from]);
        if (!Commit(updated, null, owner: _manager)) return "分区设置无法保存。请检查本机数据目录后重试。";
        _board?.Reveal(id);
        return null;
    }

    internal string? RemoveItem(Guid id, string path)
    {
        if (_panels.All(panel => panel.Id != id)) return "分区已不存在，请刷新后重试。";
        return Commit(WithoutReference(id, path), null, owner: _manager)
            ? null : "分区设置无法保存。请检查本机数据目录后重试。";
    }

    internal void Reveal(Guid id) => _board?.Reveal(id);

    internal void Start()
    {
        try { _panels = _archive.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or Win32Exception)
        {
            _invalidStore = true;
            return;
        }
        RefreshBoard();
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
        // 托盘和卡片入口都回到同一个管理窗口输入名称，不再单独弹窗。
        if (CreateRequested is { } request)
        {
            OpenManager();
            request();
            return;
        }
        if (EditName(_manager, "新建桌面分区", "新分区") is not { } name) return;
        var panel = new DesktopPanel(Guid.NewGuid(), name, 0, 0, []);
        if (!Commit([.. _panels, panel], null)) return;
        _board?.Reveal(panel.Id);
        _manager.WindowState = WindowState.Minimized;
    }

    private void RefreshBoard()
    {
        if (_panels.Length == 0)
        {
            _timer.Stop();
            _board?.CloseBoard();
            _board = null;
            ReleaseTray();
            return;
        }
        if (_board is { } board)
        {
            board.Sync(_panels);
            return;
        }
        _workArea = SystemParameters.WorkArea;
        _board = new DesktopPanelBoard(this, _workArea);
        _board.Sync(_panels);
        _board.Show();
        if (!_native) return;
        EnsureTray();
        Restack();
        _timer.Start();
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
        var prior = Retarget(_panels, locations);
        // 所有分区都要清掉已重新分配的引用，否则手动分区的旧引用会指向已被智能整理接管的项目。
        var cleaned = prior.Select(panel => panel with
        {
            Paths = [.. panel.Paths.Where(path => !assigned.Contains(path))]
        }).ToList();
        var auto = cleaned.Where(panel => panel.AiManaged).ToList();
        foreach (var group in plan.Groups)
        {
            var index = auto.FindIndex(panel => Paths.Equals(panel.Name, group.Name));
            var items = group.Items.Select(item => Reference(item.Path));
            if (index < 0)
                auto.Add(new(Guid.NewGuid(), group.Name, 0, 0, items.ToArray()) { AiManaged = true });
            else
                auto[index] = auto[index] with { Paths = [.. auto[index].Paths.Concat(items)] };
        }
        var existingIds = prior.Select(panel => panel.Id).ToHashSet();
        var byId = auto.ToDictionary(panel => panel.Id);
        return Commit([.. cleaned.Select(panel => byId.GetValueOrDefault(panel.Id, panel)),
            .. auto.Where(panel => !existingIds.Contains(panel.Id))], null, panels => _archive.Apply(panels, archived));
    }

    private static DesktopPanel[] Retarget(DesktopPanel[] panels, IReadOnlyDictionary<string, string> paths) => paths.Count == 0 ? panels :
        [.. panels.Select(panel => panel with
        {
            Paths = [.. panel.Paths.Select(path => paths.GetValueOrDefault(path, path)).Distinct(Paths)]
        })];

    internal void ShowArchive()
    {
        // 收纳恢复已经并入管理窗口的「分区」页，卡片与托盘只负责把人带过去。
        OpenManager();
        ArchiveRequested?.Invoke();
    }

    /// <summary>智能整理的候选来源之一：已保存的分区成员，含分区名。</summary>
    internal AiCandidatePanel[] CandidatePanels() =>
        [.. _panels.Select(panel => new AiCandidatePanel(panel.Name, panel.Paths, panel.AiManaged))];

    /// <summary>智能整理的候选来源之一：收纳记录，已收纳项目按收纳路径参与而不是桌面路径。</summary>
    internal AiCandidateArchive[] CandidateArchive() => _invalidStore ? [] : _archive.Candidates();

    /// <summary>「取消所有分区并恢复桌面」在同页确认前显示的数量摘要。</summary>
    internal AiResetSummary ResetSummary() => _invalidStore
        ? AiResetSummary.Empty
        : AiReset.Summarize(CandidatePanels(), CandidateArchive());

    /// <summary>同页确认后调用：清空全部分区，并把收纳中的项目全部放回个人桌面。</summary>
    internal bool ResetAll(Window owner)
    {
        if (_invalidStore)
        {
            MessageBox.Show(owner, "无法读取分区或收纳设置。请检查数据目录后重启应用。", "取消全部分区");
            return false;
        }
        if (!Commit([], null, panels => _archive.RestoreAll(panels), owner)) return false;
        OpenManager();
        return true;
    }

    internal bool RestoreArchive(Window owner, ArchivedDesktopItem[] entries)
    {
        var retarget = entries.ToDictionary(item => item.StoredPath, item => item.OriginalPath, Paths);
        return Commit(Retarget(_panels, retarget), null, panels => _archive.Restore(panels, entries), owner);
    }

    private void Restack()
    {
        if (_draggedItem is not null || _board is not { } board) return;
        var area = SystemParameters.WorkArea;
        if (_workArea != area)
        {
            board.Place(area);
            _workArea = area;
        }
        if (board.IsVisible && board.WindowState == WindowState.Normal && board.Handle != 0)
            DesktopPanelHost.Restack([board.Handle]);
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

    internal void Rename(DesktopPanelCard window)
    {
        var panel = Get(window);
        if (RenameRequested is { } request)
        {
            OpenManager();
            request(panel.Id);
            return;
        }
        if (EditName(Window.GetWindow(window) ?? _manager, "重命名分区", panel.Name) is { } name)
            Commit([.. _panels.Select(current => current.Id == panel.Id ? current with { Name = name } : current)], window);
    }

    internal void Delete(DesktopPanelCard window)
    {
        if (DeleteRequested is { } request)
        {
            OpenManager();
            request(window.PanelId);
            return;
        }
        if (MessageBox.Show(Window.GetWindow(window) ?? _manager,
                "删除这个分区及其中的引用？项目可以继续从原路径或收纳目录打开。", "删除桌面分区",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (Commit([.. _panels.Where(panel => panel.Id != window.PanelId)], window) && _panels.Length == 0)
            OpenManager();
    }

    internal void MoveCard(DesktopPanelCard card, int offset)
    {
        var from = Array.FindIndex(_panels, panel => panel.Id == card.PanelId);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= _panels.Length) return;
        var updated = (DesktopPanel[])_panels.Clone();
        (updated[from], updated[to]) = (updated[to], updated[from]);
        if (Commit(updated, card)) _board?.Reveal(card.PanelId);
    }

    internal void Open(DesktopPanelCard window, string path)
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

    internal void Remove(DesktopPanelCard window, string path) => Commit(WithoutReference(window.PanelId, path), window);

    private DesktopPanel[] WithoutReference(Guid panelId, string path) =>
        [.. _panels.Select(panel => panel.Id == panelId ?
            panel with { Paths = [.. panel.Paths.Where(item => !Paths.Equals(item, path))] } : panel)];

    internal bool Add(DesktopPanelCard window, IEnumerable<string> paths, bool archiveDesktopShortcuts = false)
    {
        var panel = Get(window);
        var incoming = paths.Select(DesktopPanelStore.LocalPath).OfType<string>().Distinct(Paths).ToArray();
        var added = incoming.Except(panel.Paths, Paths).ToArray();
        var shortcuts = archiveDesktopShortcuts
            ? incoming.Where(path => _archive.IsOnDesktop(path) && IsShortcutFile(path)).ToArray() : [];
        if (added.Length == 0 && shortcuts.Length == 0)
        {
            window.SetStatus(panel.Paths.Length == DesktopPanelStore.MaxItems ? "这个分区已满。" : "请拖入新的本地文件或文件夹。");
            return false;
        }
        if (added.Length + panel.Paths.Length > DesktopPanelStore.MaxItems)
        {
            window.SetStatus("此次拖入的项目超过分区剩余容量，请减少选择后重试。");
            return false;
        }
        var updated = _panels.Select(current => current.Id == panel.Id ?
            current with { Paths = [.. current.Paths, .. added] } : current).ToArray();
        if (shortcuts.Length == 0) return Commit(updated, window);

        try
        {
            var archived = _archive.Prepare(shortcuts);
            var locations = archived.ToDictionary(item => item.OriginalPath, item => item.StoredPath, Paths);
            return Commit(Retarget(updated, locations), window, panels => _archive.Apply(panels, archived));
        }
        catch (IOException error)
        {
            window.SetStatus(error.Message);
            return false;
        }
    }

    private static bool IsShortcutFile(string path) =>
        (Paths.Equals(Path.GetExtension(path), ".lnk") || Paths.Equals(Path.GetExtension(path), ".url")) && File.Exists(path);

    private ArchivedDesktopItem? FindArchivedItem(string path) => _archive.Items.FirstOrDefault(item => Paths.Equals(item.StoredPath, path));

    internal bool ReturnShortcutToDesktop(DesktopPanelCard card, string path)
    {
        if (!IsShortcutFile(path) || !Get(card).Paths.Contains(path, Paths)) return false;
        var updated = WithoutReference(card.PanelId, path);
        if (FindArchivedItem(path) is { } item)
        {
            var location = new Dictionary<string, string>(Paths) { [path] = item.OriginalPath };
            return Commit(Retarget(updated, location), card, panels => _archive.Restore(panels, [item]));
        }
        return _archive.IsOnDesktop(path) && Commit(updated, card);
    }

    internal void Drag(DesktopPanelCard window, string path)
    {
        var item = new DraggedItem(window.PanelId, path, Guid.NewGuid().ToString("N"));
        var data = new DataObject(ItemFormat, item.Token);
        var exportShortcut = _native && IsShortcutFile(path);
        if (exportShortcut) data.SetData(DataFormats.FileDrop, new[] { path });
        var canReturn = exportShortcut && (FindArchivedItem(path) is not null || _archive.IsOnDesktop(path));
        var returnRequested = false;
        void CheckRelease(object sender, QueryContinueDragEventArgs e)
        {
            if (e.EscapePressed || e.KeyStates.HasFlag(DragDropKeyStates.LeftMouseButton) ||
                e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) || !DesktopPanelHost.IsPointerOverDesktop()) return;
            returnRequested = true;
            e.Action = DragAction.Cancel;
            e.Handled = true;
        }
        _draggedItem = item;
        if (canReturn) DragDrop.AddPreviewQueryContinueDragHandler(window, CheckRelease);
        try
        {
            // OLE copies exports. Internal drops and a desktop return commit through the archive owner.
            DragDrop.DoDragDrop(window, data, exportShortcut ? DragDropEffects.Copy : DragDropEffects.Move);
        }
        finally
        {
            if (canReturn) DragDrop.RemovePreviewQueryContinueDragHandler(window, CheckRelease);
            _draggedItem = null;
        }
        if (returnRequested) ReturnShortcutToDesktop(window, path);
    }

    private DraggedItem? ReadInternalDrag(IDataObject data) => _draggedItem is { } item &&
        data.GetDataPresent(ItemFormat, false) && data.GetData(ItemFormat, false) is string token && token == item.Token ? item : null;

    internal DragDropEffects DropEffect(IDataObject data, DragDropEffects supported)
    {
        if (ReadInternalDrag(data) is not null)
            return supported & (DragDropEffects.Move | DragDropEffects.Copy);
        if (!data.GetDataPresent(DataFormats.FileDrop, false)) return DragDropEffects.None;
        return (supported & DragDropEffects.Link) != 0 ? DragDropEffects.Link : supported & DragDropEffects.Copy;
    }

    internal bool Drop(DesktopPanelCard target, IDataObject data, string? before)
    {
        if (ReadInternalDrag(data) is { } item)
            return MoveReference(item.Source, target, item.Path, before);
        return data.GetData(DataFormats.FileDrop, false) is string[] files && Add(target, files, archiveDesktopShortcuts: true);
    }

    internal bool MoveReference(Guid sourceId, DesktopPanelCard window, string path, string? before)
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

    private DesktopPanel Get(DesktopPanelCard window) => _panels.Single(panel => panel.Id == window.PanelId);

    private bool Commit(DesktopPanel[] panels, DesktopPanelCard? window, Action<DesktopPanel[]>? write = null, Window? owner = null)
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
        RefreshBoard();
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
        _board?.CloseBoard();
        _board = null;
    }
}
