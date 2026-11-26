using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using SmartDesktop.Application;
using Forms = System.Windows.Forms;

namespace SmartDesktop.App;

internal sealed partial class DesktopPanels : IDisposable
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
    private bool _keepTrayResident;
    private bool _invalidStore;
    private bool _sharedRecovery;
    private Rect _workArea;
    private DraggedItem? _draggedItem;

    internal DesktopPanels(MainWindow manager, string? root, bool nativeDesktop)
        : this(manager, nativeDesktop, CreateArchive(manager, root, nativeDesktop))
    {
    }

    private static DesktopArchive CreateArchive(MainWindow manager, string? root, bool nativeDesktop)
    {
        var desktop = nativeDesktop ? DesktopArchive.UserDesktop : null;
        return new(new DesktopPanelStore(root), desktop, DesktopArchive.StorageDirectory(root, desktop),
            nativeDesktop ? DesktopArchive.SharedDesktop : null,
            nativeDesktop ? (source, destination) => SharedShortcutMove.Move(new WindowInteropHelper(manager).Handle, source, destination) : null);
    }

    internal DesktopPanels(MainWindow manager, bool nativeDesktop, DesktopArchive archive)
    {
        _manager = manager;
        _native = nativeDesktop;
        _archive = archive;
        Weather = new DesktopWeather(archive.DataRoot, mock: !nativeDesktop);
        _timer.Tick += (_, _) => Restack();
    }

    internal DesktopPanelBoard? Board => _board;
    internal bool IsTrayResident => _tray?.Visible == true;
    internal bool IsDraggingItem => _draggedItem is not null;
    internal bool KeepBoardOpen => _archive.KeepBoardOpen;
    internal bool KeepBoardOnTop => _archive.KeepBoardOnTop;
    internal PartitionAppearance Appearance => _archive.Appearance;
    internal bool UseShellIcons => _native;
    internal bool StoreInvalid => _invalidStore;
    internal long Revision { get; private set; }
    internal event Action? Changed;
    internal DesktopPanel[] Panels => _panels;
    internal ArchivedDesktopItem[] ArchiveItems => _invalidStore ? [] : [.. _archive.Items];
    internal const string SharedDesktopNotice = "项目位于 Windows 公用桌面。可在设置中启用公用桌面快捷方式整理。";
    internal bool IsOnSharedDesktop(string path) => _archive.IsOnSharedDesktop(path);
    internal bool CanArchiveShared(string path) => _archive.CanArchiveShared(path);
    internal bool IncludeSharedDesktop => _archive.IncludeSharedDesktop;
    internal bool SupportsSharedDesktop => !_invalidStore && _archive.SupportsSharedDesktop;
    internal bool SharedRecovery => _sharedRecovery;

    internal string SharedExclusion(string path) => !DesktopArchive.IsShortcutFile(path) ?
        "公用桌面仅支持收纳 .lnk 和 .url 快捷方式。" : !SupportsSharedDesktop ?
        "公用桌面与应用数据目录须位于同一磁盘。" : SharedDesktopNotice;

    internal string? SetIncludeSharedDesktop(bool enabled)
    {
        if (_invalidStore) return "无法读取分区设置。";
        if (enabled == IncludeSharedDesktop) return null;
        try { _archive.SetIncludeSharedDesktop(enabled); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { return "无法保存公用桌面设置，请检查本机数据目录及磁盘位置。"; }
        Revision++;
        return null;
    }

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
        var panel = new DesktopPanel(Guid.NewGuid(), name.Trim(), []);
        if (SavePanels([.. _panels, panel]) is { } error) return error;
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
        return SavePanels([.. _panels.Select(current => current.Id == id ? current with { Name = trimmed } : current)]);
    }

    internal string? Delete(Guid id)
    {
        if (_invalidStore) return "分区设置无法读取。请检查用户数据目录中的 desktop-panels.json。";
        if (_panels.All(panel => panel.Id != id)) return "分区已不存在，请刷新后重试。";
        return SavePanels([.. _panels.Where(panel => panel.Id != id)]);
    }

    internal string? Move(Guid id, int offset)
    {
        var from = Array.FindIndex(_panels, panel => panel.Id == id);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= _panels.Length) return null;
        var updated = (DesktopPanel[])_panels.Clone();
        (updated[from], updated[to]) = (updated[to], updated[from]);
        if (SavePanels(updated) is { } error) return error;
        _board?.Reveal(id);
        return null;
    }

    internal void Reveal(Guid id) => _board?.Reveal(id);

    internal void PreviewAppearance(PartitionAppearance appearance) => _board?.SetAppearance(appearance);

    internal string? SaveAppearance(PartitionAppearance appearance)
    {
        if (_invalidStore) return "分区数据暂不可用，无法保存外观。";
        if (Appearance == appearance) return null;
        try { _archive.SetAppearance(appearance); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return "无法保存分区外观，请检查本机数据目录。";
        }
        _board?.SetAppearance(appearance);
        return null;
    }

    internal bool SetKeepBoardOpen(bool open)
    {
        try { _archive.SetKeepBoardOpen(open); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _manager.Status("无法保存侧栏展开状态。");
            return false;
        }
        return true;
    }

    internal string? SetKeepBoardOnTop(bool enabled)
    {
        if (_invalidStore) return "无法读取分区设置。";
        if (enabled == KeepBoardOnTop) return null;
        try { _archive.SetKeepBoardOnTop(enabled); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return "无法保存桌面分区置顶设置，请检查数据目录。";
        }
        if (_board is { } board)
        {
            board.Topmost = enabled;
            if (!enabled && _native) Restack();
        }
        return null;
    }

    internal void OpenAddItem(Guid panelId)
    {
        OpenManager();
        _manager.BeginAddItem(panelId);
    }

    internal string? AddReference(Guid panelId, string input)
    {
        if (_panels.FirstOrDefault(panel => panel.Id == panelId) is not { } panel) return "分区已不存在，请刷新后重试。";
        if (DesktopPanelStore.LocalPath(input.Trim('"')) is not { } path || !Path.Exists(path))
            return "请输入可访问的本地文件或文件夹路径。";
        if (IsOnSharedDesktop(path))
        {
            if (!CanArchiveShared(path)) return SharedExclusion(path);
            _manager.AskSharedIntake(panelId, [path], archiveDesktopShortcuts: false);
            return null;
        }
        if (panel.Paths.Contains(path, Paths)) return "这个项目已在分区中。";
        return SavePanels([.. _panels.Select(item => item.Id == panelId ? item with { Paths = [.. item.Paths, path] } : item)]);
    }

    internal void Start() => Start(allowElevation: false);

    internal string? RetrySharedRecovery()
    {
        if (!_sharedRecovery) return "没有等待恢复的公用桌面操作。";
        Start(allowElevation: true);
        return _invalidStore ? "未能完成收纳恢复。请检查同名文件或访问权限，再重试。" : null;
    }

    private void Start(bool allowElevation)
    {
        try { _panels = _archive.Load(allowElevation); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or Win32Exception)
        {
            _invalidStore = true;
            _sharedRecovery = _archive.HasSharedRecovery;
            return;
        }
        _invalidStore = false;
        _sharedRecovery = false;
        var cleaned = _panels.Select(panel =>
        {
            var paths = panel.Paths.Where(path => !IsOnSharedDesktop(path) && !(panel.AiManaged && _archive.IsOnDesktop(path))).ToArray();
            return paths.Length == panel.Paths.Length ? panel : panel with { Paths = paths };
        }).ToArray();
        var remaining = RemoveEmptySmartPanels(cleaned);
        if (!_panels.SequenceEqual(remaining))
        {
            if (SavePanels(remaining) is not { } error) return;
            _manager.Status(error);
        }
        RefreshBoard();
    }

    internal void Create()
    {
        if (_invalidStore)
        {
            _manager.Status("分区设置无法读取。请检查用户数据目录中的 desktop-panels.json。");
            return;
        }
        if (_panels.Length >= DesktopPanelStore.MaxPanels)
        {
            _manager.Status($"最多可创建 {DesktopPanelStore.MaxPanels} 个分区。");
            return;
        }
        // 托盘和卡片入口都回到同一个管理窗口输入名称，不再单独弹窗。
        OpenManager();
        _manager.BeginName(null);
    }

    private void RefreshBoard()
    {
        if (_panels.Length == 0 && Widgets.Length == 0)
        {
            _timer.Stop();
            _board?.CloseBoard();
            _board = null;
            if (!_keepTrayResident) ReleaseTray();
            return;
        }
        if (_board is { } board)
        {
            board.Sync(_panels, Widgets, _archive.BoardOrder);
            return;
        }
        _workArea = SystemParameters.WorkArea;
        _board = new DesktopPanelBoard(this, _workArea);
        _board.Sync(_panels, Widgets, _archive.BoardOrder);
        _board.Show();
        if (!_native) return;
        EnsureTray();
        Restack();
        _timer.Start();
    }

    /// <summary>应用智能整理方案；成功返回 null，失败返回可直接展示在页面里的原因。</summary>
    internal string? Apply(AiDesktopPanelPlan plan)
    {
        if (_invalidStore) return "现有分区设置无法读取，请检查数据目录后重试。";
        var itemsToApply = plan.Groups.SelectMany(group => group.Items).ToArray();
        if (itemsToApply.FirstOrDefault(item => IsOnSharedDesktop(item.Path) && (!item.Archive || !CanArchiveShared(item.Path))) is { } excluded)
            return SharedExclusion(excluded.Path);
        if (itemsToApply.Any(item => !item.Archive && _archive.IsOnDesktop(item.Path)))
            return "有项目仍位于个人桌面，请刷新候选并核对搬移预览。";
        ArchivedDesktopItem[] archived;
        try { archived = _archive.Prepare(itemsToApply); }
        catch (IOException error) { return error.Message; }
        var locations = archived.ToDictionary(item => item.OriginalPath, item => item.StoredPath, Paths);
        string Reference(string path) => locations.GetValueOrDefault(path, path);
        var assigned = itemsToApply.Select(item => Reference(item.Path)).ToHashSet(Paths);
        var prior = Retarget(_panels, locations);
        // 所有分区都要清掉已重新分配的引用，否则手动分区的旧引用会指向已被智能整理接管的项目。
        var cleaned = prior.Select(panel => panel with
        {
            Paths = [.. panel.Paths.Where(path => !assigned.Contains(path))]
        }).ToList();
        foreach (var group in plan.Groups)
        {
            var matches = cleaned.Where(panel => Paths.Equals(panel.Name, group.Name)).ToArray();
            var existing = matches.FirstOrDefault(panel => panel.AiManaged);
            if (existing is null && matches.Length > 1)
                return $"已有多个名为「{group.Name}」的分区，请为方案使用另一个名称。";
            existing ??= matches.SingleOrDefault();
            var items = group.Items.Select(item => Reference(item.Path));
            if (existing is null)
                cleaned.Add(new(Guid.NewGuid(), group.Name, items.ToArray()) { AiManaged = true });
            else
                cleaned[cleaned.IndexOf(existing)] = existing with { Paths = [.. existing.Paths.Concat(items)] };
        }
        return SavePanels([.. cleaned], panels => _archive.Apply(panels, archived));
    }

    private static DesktopPanel[] Retarget(DesktopPanel[] panels, IReadOnlyDictionary<string, string> paths) => paths.Count == 0 ? panels :
        [.. panels.Select(panel => panel with
        {
            Paths = [.. panel.Paths.Select(path => paths.GetValueOrDefault(path, path)).Distinct(Paths)]
        })];

    /// <summary>智能整理的候选来源之一：已保存的分区成员，含分区名。</summary>
    internal AiCandidatePanel[] CandidatePanels() =>
        [.. _panels.Select(panel => new AiCandidatePanel(panel.Name, panel.Paths, panel.AiManaged))];

    /// <summary>智能整理的候选来源之一：收纳记录，已收纳项目按收纳路径参与而不是桌面路径。</summary>
    internal AiCandidateArchive[] CandidateArchive() => _invalidStore ? [] : _archive.Candidates();

    /// <summary>「取消所有分区并恢复桌面」在同页确认前显示的数量摘要。</summary>
    internal AiResetSummary ResetSummary() => _invalidStore
        ? AiResetSummary.Empty
        : AiReset.Summarize(CandidatePanels(), CandidateArchive());

    /// <summary>同页确认后调用：清空全部分区并把收纳中的项目放回桌面；失败原因由页面显示。</summary>
    internal string? ResetAll()
    {
        if (_invalidStore) return "无法读取分区或收纳设置。请检查数据目录后重启应用。";
        return SavePanels([], panels => _archive.RestoreAll(panels));
    }

    internal string? RestoreArchive(ArchivedDesktopItem[] entries)
        => SavePanels(WithoutRestoredReferences(entries), panels => _archive.Restore(panels, entries));

    private DesktopPanel[] WithoutRestoredReferences(ArchivedDesktopItem[] entries) =>
        WithoutReferences(entries.SelectMany(item => new[] { item.OriginalPath, item.StoredPath }).ToHashSet(Paths));

    private DesktopPanel[] WithoutReferences(HashSet<string> paths) =>
        [.. _panels.Select(panel => panel with { Paths = [.. panel.Paths.Where(path => !paths.Contains(path))] })];

    private static DesktopPanel[] RemoveEmptySmartPanels(DesktopPanel[] panels) =>
        [.. panels.Where(panel => !panel.AiManaged || panel.Paths.Length != 0)];

    private void Restack()
    {
        if (IsDraggingItem || _board is not { IsEditingLayout: false } board) return;
        var area = SystemParameters.WorkArea;
        if (_workArea != area)
        {
            board.Place(area);
            _workArea = area;
        }
        if (!board.Topmost && board.IsVisible && board.WindowState == WindowState.Normal && board.Handle != 0)
            DesktopPanelHost.Restack([board.Handle]);
    }

    private void EnsureTray()
    {
        if (_tray is not null) return;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开 SmartDesktop", null, (_, _) => OpenManager());
        menu.Items.Add("新建桌面分区", null, (_, _) => { OpenManager(); Create(); });
        var topmostItem = new Forms.ToolStripMenuItem("桌面分区置顶");
        topmostItem.Click += (_, _) =>
        {
            var error = _manager.ChangeBoardOnTop(!KeepBoardOnTop);
            if (error is not null) OpenManager();
        };
        menu.Opening += (_, _) =>
        {
            topmostItem.Checked = KeepBoardOnTop;
            topmostItem.Enabled = !_invalidStore;
        };
        menu.Items.Add(topmostItem);
        menu.Items.Add("退出 SmartDesktop", null, (_, _) => _manager.ExitDesktopPanels());
        var icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ??
            (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        _tray = new Forms.NotifyIcon { Icon = icon, Text = "SmartDesktop", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => OpenManager();
        _tray.BalloonTipClicked += (_, _) =>
        {
            OpenManager();
            _manager.ShowPanels();
        };
    }

    internal bool NotifyStartupReminder()
    {
        if (_tray is null) return false;
        _tray.ShowBalloonTip(6500, "让桌面分区随 Windows 启动",
            "已收纳图标会在 SmartDesktop 启动后显示。点击这里打开分区页设置登录自启动。", Forms.ToolTipIcon.Info);
        return true;
    }

    internal void KeepTrayResident()
    {
        if (!_native) return;
        _keepTrayResident = true;
        EnsureTray();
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
        OpenManager();
        _manager.BeginRename(panel.Id);
    }

    internal void Delete(DesktopPanelCard window)
    {
        OpenManager();
        _manager.DeletePanel(window.PanelId);
    }

    internal void ResizeCard(DesktopPanelCard card, bool wide, double? height)
    {
        var panel = _panels.FirstOrDefault(panel => panel.Id == card.PanelId);
        if (panel is null) return;
        var updated = panel with { Wide = wide, ContentHeight = height };
        if (panel != updated && !Commit([.. _panels.Select(item => item.Id == updated.Id ? updated : item)], card))
            card.SetContentHeight(panel.ContentHeight);
    }

    internal void Open(DesktopPanelCard window, string path)
    {
        if (!_native)
        {
            window.SetStatus("演示模式 · 打开引用");
            return;
        }
        if (DesktopItemAvailability.Read(path) is { Available: false } unavailable)
        {
            window.RefreshVisibleIcons(force: true);
            window.SetStatus(FindArchivedItem(path) is not null
                ? "收纳项目不可用。请在管理窗口查看原位置和收纳路径。"
                : $"{unavailable.Message}。请检查原路径。");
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
        var incoming = paths.Select(DesktopPanelStore.LocalPath).OfType<string>().Distinct(Paths).ToArray();
        if (incoming.Any(CanArchiveShared))
        {
            var panelId = window.PanelId;
            var eligible = incoming.Where(path => !IsOnSharedDesktop(path) || CanArchiveShared(path)).ToArray();
            _ = _manager.Dispatcher.BeginInvoke(() => _manager.AskSharedIntake(panelId, eligible, archiveDesktopShortcuts));
            return true;
        }
        if (AddPaths(window.PanelId, incoming, archiveDesktopShortcuts, sharedConfirmed: false) is not { } error) return true;
        window.SetStatus(error);
        return false;
    }

    internal string? AddPaths(Guid panelId, string[] incoming, bool archiveDesktopShortcuts, bool sharedConfirmed)
    {
        if (_panels.FirstOrDefault(panel => panel.Id == panelId) is not { } panel) return "分区已不存在。";
        var excluded = incoming.FirstOrDefault(path => IsOnSharedDesktop(path) && (!sharedConfirmed || !CanArchiveShared(path)));
        if (excluded is not null && sharedConfirmed) return SharedExclusion(excluded);
        if (excluded is not null) incoming = [.. incoming.Where(path => !IsOnSharedDesktop(path))];
        var added = incoming.Except(panel.Paths, Paths).ToArray();
        var shortcuts = incoming.Where(path => CanArchiveShared(path) ||
            (archiveDesktopShortcuts && _archive.IsOnDesktop(path) && DesktopArchive.IsShortcutFile(path))).ToArray();
        if (added.Length == 0 && shortcuts.Length == 0)
            return excluded is not null ? SharedExclusion(excluded) : "请拖入新的本地文件或文件夹。";
        if (added.Length + panel.Paths.Length > DesktopPanelStore.MaxItems)
            return "此次拖入的项目超过分区剩余容量，请减少选择后重试。";
        var updated = _panels.Select(current => current.Id == panel.Id ?
            current with { Paths = [.. current.Paths, .. added] } : current).ToArray();
        if (shortcuts.Length == 0) return SavePanels(updated);
        try
        {
            var archived = _archive.Prepare(shortcuts);
            var locations = archived.ToDictionary(item => item.OriginalPath, item => item.StoredPath, Paths);
            return SavePanels(Retarget(updated, locations), panels => _archive.Apply(panels, archived));
        }
        catch (IOException error) { return error.Message; }
    }

    private ArchivedDesktopItem? FindArchivedItem(string path) => _archive.Items.FirstOrDefault(item => Paths.Equals(item.StoredPath, path));

    internal bool ReturnShortcutToDesktop(DesktopPanelCard card, string path)
    {
        if (!DesktopArchive.IsShortcutFile(path) || !Get(card).Paths.Contains(path, Paths)) return false;
        if (FindArchivedItem(path) is { } item)
        {
            if (IsOnSharedDesktop(item.OriginalPath))
            {
                _manager.AskSharedRestore(item);
                return true;
            }
            return Commit(WithoutRestoredReferences([item]), card, panels => _archive.Restore(panels, [item]));
        }
        return _archive.IsOnDesktop(path) && Commit(WithoutReferences(new HashSet<string>(Paths) { path }), card);
    }

    internal void Drag(DesktopPanelCard window, string path)
    {
        var item = new DraggedItem(window.PanelId, path, Guid.NewGuid().ToString("N"));
        var data = new DataObject(ItemFormat, item.Token);
        var exportShortcut = _native && DesktopArchive.IsShortcutFile(path);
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

    private bool Commit(DesktopPanel[] panels, DesktopPanelCard card, Action<DesktopPanel[]>? write = null)
    {
        if (SavePanels(panels, write) is not { } error) return true;
        card.SetStatus(error);
        return false;
    }

    private string? SavePanels(DesktopPanel[] panels, Action<DesktopPanel[]>? write = null)
    {
        panels = RemoveEmptySmartPanels(panels);
        try
        {
            if (panels.Length > DesktopPanelStore.MaxPanels || panels.Any(panel => panel.Paths.Length > DesktopPanelStore.MaxItems))
                return "分区存储已满。";
            (write ?? _archive.Save)(panels);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _sharedRecovery = _archive.HasSharedRecovery;
            Console.Error.WriteLine($"Desktop panel save failed ({error.HResult:X8}).");
            return write is not null && error is IOException { InnerException: not UnauthorizedAccessException }
                ? error.Message : "无法保存本机分区数据，请检查数据目录后重试。";
        }
        _panels = panels;
        Revision++;
        RefreshBoard();
        Changed?.Invoke();
        return null;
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
        Weather.Dispose();
    }
}
