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
    private Rect _workArea;
    private DraggedItem? _draggedItem;

    internal DesktopPanels(MainWindow manager, string? root, bool nativeDesktop, string? recoveryParent = null)
        : this(manager, nativeDesktop, CreateArchive(manager, root, nativeDesktop, recoveryParent))
    {
    }

    private static DesktopArchive CreateArchive(MainWindow manager, string? root, bool nativeDesktop, string? recoveryParent)
    {
        var desktop = nativeDesktop ? DesktopArchive.UserDesktop : null;
        return new(new DesktopPanelStore(root), desktop, DesktopArchive.StorageDirectory(root, desktop),
            nativeDesktop ? DesktopArchive.SharedDesktop : null,
            nativeDesktop ? (source, destination) => SharedShortcutMove.Move(new WindowInteropHelper(manager).Handle, source, destination) : null,
            recoveryParent);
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
    internal bool StoreInvalid => _invalidStore || _archive.RecoveryUnavailable;
    internal long Revision { get; private set; }
    internal event Action? Changed;
    internal DesktopPanel[] Panels => _panels;
    internal ArchivedDesktopItem[] ArchiveItems => [.. _archive.Items];
    internal DesktopHistoryEntry[] History => _archive.History;
    internal bool IsOnSharedDesktop(string path) => _archive.IsOnSharedDesktop(path);
    internal bool CanArchiveShortcut(string path) => !_invalidStore && _archive.CanArchiveShortcut(path);
    internal bool IncludeSharedDesktop => _archive.IncludeSharedDesktop;
    internal bool SupportsSharedDesktop => !_invalidStore && _archive.SupportsSharedDesktop;
    internal bool SharedRecovery => _archive.HasSharedRecovery;
    internal bool PendingRecovery => _archive.HasPending;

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
        if (panel.Paths.Contains(path, Paths)) return "这个项目已在分区中。";
        return SavePanels([.. _panels.Select(item => item.Id == panelId ? item with { Paths = [.. item.Paths, path] } : item)]);
    }

    internal void Start() => Start(allowElevation: false);

    internal string? RetryRecovery(bool allowElevation)
    {
        if (_archive.IsMigrating) return "请等待旧版收纳迁移结束。";
        Start(allowElevation);
        Revision++;
        Changed?.Invoke();
        return _invalidStore ? "未能重新读取恢复记录。请检查原路径、同名冲突和访问权限，再重试。" : null;
    }

    private void Start(bool allowElevation)
    {
        try { _panels = _archive.Load(allowElevation); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or Win32Exception)
        {
            _invalidStore = true;
            _panels = _archive.Panels;
            RefreshBoard();
            return;
        }
        _invalidStore = false;
        var remaining = RemoveEmptySmartPanels(_panels);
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
        if (plan.Groups.Any(group => NameError(group.Name) is not null) ||
            plan.Groups.Select(group => group.Name).Distinct(Paths).Count() != plan.Groups.Length ||
            itemsToApply.Select(item => item.Path).Distinct(Paths).Count() != itemsToApply.Length ||
            itemsToApply.Any(item => !Paths.Equals(item.Path, DesktopPanelStore.LocalPath(item.Path))))
            return "方案含重复项目或无效路径，请刷新后重新预览。";
        if (_native && itemsToApply.FirstOrDefault(item => !DesktopItemAvailability.Read(item.Path).Available) is { } unavailable)
            return $"「{unavailable.Name}」的路径已变化，请刷新后重新预览。";
        ArchivedDesktopItem[] archived;
        try { archived = _archive.Prepare(itemsToApply); }
        catch (IOException error) { return error.Message; }
        catch (UnauthorizedAccessException) { return "无法读取待收纳快捷方式，请检查路径权限。"; }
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
        return SavePanels([.. cleaned], panels => _archive.Apply(panels, archived, "智能整理"));
    }

    private static DesktopPanel[] Retarget(DesktopPanel[] panels, IReadOnlyDictionary<string, string> paths) => paths.Count == 0 ? panels :
        [.. panels.Select(panel => PanelPresentation.Retarget(panel, paths))];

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
    internal ArchiveBatchResult RestoreAllAvailable(bool cancelPanels)
    {
        if (_invalidStore || _archive.IsMigrating)
            return new(0, ["当前分区或收纳设置不可写，请重新连接恢复目录或等待迁移结束。"]);
        var restored = 0;
        var issues = new List<string>();
        foreach (var item in ArchiveItems)
        {
            try
            {
                var panels = RemoveEmptySmartPanels(WithoutRestoredReferences([item]));
                _archive.Restore(panels, [item]);
                _panels = _archive.Panels;
                restored++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
            {
                issues.Add($"{Path.GetFileName(item.OriginalPath)} · {error.Message}");
            }
        }
        if (cancelPanels && issues.Count == 0)
        {
            try { _archive.Save([]); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
            { issues.Add("已保留剩余分区，请检查恢复目录后再试。"); }
        }
        PublishArchiveChanges();
        return new(restored, [.. issues]);
    }

    internal string? RestoreArchive(ArchivedDesktopItem[] entries)
        => SavePanels(WithoutRestoredReferences(entries), panels => _archive.Restore(panels, entries));

    internal (int Restored, int Created) RestoreForUninstall(IReadOnlySet<string> packageFiles)
    {
        if (StoreInvalid) throw new IOException("请先重新连接分区的恢复目录。");
        try { return _archive.RestoreForUninstall(packageFiles); }
        finally { PublishArchiveChanges(); }
    }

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
        if (Get(window) is not { } panel) return;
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
        var archived = FindArchivedItem(path);
        if (archived?.BackupHash is not null && !Path.Exists(path)) _archive.TryRepairShortcut(archived);
        if (DesktopItemAvailability.Read(path) is { Available: false } unavailable)
        {
            window.RefreshVisibleIcons(force: true);
            window.SetStatus(archived is not null
                ? "收纳项目不可用。请在管理窗口查看原位置和收纳路径。"
                : $"{unavailable.Message}。请检查原路径。");
            if (unavailable.Access == DesktopItemAccess.Missing) OpenRelink(path);
            return;
        }
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            window.SetStatus("无法打开。请检查原项目是否已移动，或是否有可用的打开方式。");
            return;
        }
        if (RecordOpened(window.PanelId, path, DateTimeOffset.UtcNow) is { } reason) window.SetStatus(reason);
    }

    internal void Remove(DesktopPanelCard window, string path) => Commit(WithoutReference(window.PanelId, path), window);

    private DesktopPanel[] WithoutReference(Guid panelId, string path) =>
        [.. _panels.Select(panel => panel.Id == panelId ?
            panel with { Paths = [.. panel.Paths.Where(item => !Paths.Equals(item, path))] } : panel)];

    internal bool Add(DesktopPanelCard window, IEnumerable<string> paths, bool archiveDesktopShortcuts = false)
    {
        var incoming = paths.Select(DesktopPanelStore.LocalPath).OfType<string>().Distinct(Paths).ToArray();
        var shortcuts = incoming.Where(path => (archiveDesktopShortcuts || IsOnSharedDesktop(path)) && CanArchiveShortcut(path)).ToArray();
        if (shortcuts.Length != 0)
        {
            var panelId = window.PanelId;
            _ = _manager.Dispatcher.BeginInvoke(() => _manager.AskShortcutIntake(panelId, incoming, shortcuts));
            return true;
        }
        if (AddPaths(window.PanelId, incoming, []) is not { } error) return true;
        window.SetStatus(error);
        return false;
    }

    internal string? AddPaths(Guid panelId, string[] incoming, string[] confirmedShortcuts)
    {
        if (_panels.FirstOrDefault(panel => panel.Id == panelId) is not { } panel) return "分区已不存在。";
        if (incoming.Any(path => !Paths.Equals(path, DesktopPanelStore.LocalPath(path))) ||
            confirmedShortcuts.Any(path => !incoming.Contains(path, Paths)) ||
            confirmedShortcuts.Distinct(Paths).Count() != confirmedShortcuts.Length)
            return "待添加的路径已变化，请重新操作。";
        if (_native && incoming.Any(path => !DesktopItemAvailability.Read(path).Available))
            return "部分项目已不存在或无法访问，请重新拖入。";
        var added = incoming.Except(panel.Paths, Paths).ToArray();
        if (added.Length == 0 && confirmedShortcuts.Length == 0)
            return "请拖入新的本地文件或文件夹。";
        if (added.Length + panel.Paths.Length > DesktopPanelStore.MaxItems)
            return "此次拖入的项目超过分区剩余容量，请减少选择后重试。";
        var updated = _panels.Select(current => current.Id == panel.Id ?
            current with { Paths = [.. current.Paths, .. added] } : current).ToArray();
        if (confirmedShortcuts.Length == 0)
            return SavePanels(updated, panels => _archive.Apply(panels, [], "添加分区项目"));
        try
        {
            var archived = _archive.Prepare(confirmedShortcuts);
            var locations = archived.ToDictionary(item => item.OriginalPath, item => item.StoredPath, Paths);
            return SavePanels(Retarget(updated, locations), panels => _archive.Apply(panels, archived, "收纳桌面快捷方式"));
        }
        catch (IOException error) { return error.Message; }
        catch (UnauthorizedAccessException) { return "无法读取待收纳快捷方式，请检查路径权限。"; }
    }

    private ArchivedDesktopItem? FindArchivedItem(string path) => _archive.Items.FirstOrDefault(item => Paths.Equals(item.StoredPath, path));

    internal bool ReturnShortcutToDesktop(DesktopPanelCard card, string path)
    {
        if (!DesktopArchive.IsShortcutName(path) || Get(card)?.Paths.Contains(path, Paths) != true || _invalidStore) return false;
        if (FindArchivedItem(path) is { } item)
        {
            if (IsOnSharedDesktop(item.OriginalPath))
            {
                _manager.AskSharedRestore(item);
                return true;
            }
            return Commit(WithoutRestoredReferences([item]), card, panels => _archive.Restore(panels, [item]));
        }
        return (_archive.IsOnDesktop(path) || IsOnSharedDesktop(path)) &&
            Commit(WithoutReferences(new HashSet<string>(Paths) { path }), card);
    }

    internal void Drag(DesktopPanelCard window, string path)
    {
        var item = new DraggedItem(window.PanelId, path, Guid.NewGuid().ToString("N"));
        var data = new DataObject(ItemFormat, item.Token);
        var exportShortcut = _native && DesktopArchive.IsShortcutFile(path);
        if (exportShortcut) data.SetData(DataFormats.FileDrop, new[] { path });
        var canReturn = exportShortcut && (FindArchivedItem(path) is not null || _archive.IsOnDesktop(path) || IsOnSharedDesktop(path));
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
        if (target is null || source is null || !source.Paths.Contains(path, Paths)) return false;
        if (sourceId == target.Id && Paths.Equals(path, before)) return true;
        if (sourceId == target.Id && target.Sort != PanelSort.Manual)
        {
            window.SetStatus("切换为手动排序后，即可拖动调整顺序。");
            return false;
        }
        var items = target.Paths.Where(item => !Paths.Equals(item, path)).ToList();
        if (items.Count == DesktopPanelStore.MaxItems)
        {
            window.SetStatus("这个分区已满。");
            return false;
        }
        var insert = items.FindIndex(item => Paths.Equals(item, before));
        items.Insert(insert < 0 ? items.Count : insert, path);
        var destination = target with { Paths = [.. items] };
        if (sourceId != target.Id)
        {
            if (source.Pinned?.Contains(path, Paths) == true)
                destination = destination with { Pinned = [.. target.Pinned ?? [], path] };
            if (source.Recent?.FirstOrDefault(item => Paths.Equals(item.Path, path)) is { } recent)
                destination = destination with { Recent = [.. target.Recent ?? [], recent] };
        }
        var updated = _panels.Select(panel =>
            panel.Id == target.Id ? destination :
            panel.Id == sourceId ? panel with { Paths = [.. panel.Paths.Where(item => !Paths.Equals(item, path))] } :
            panel).ToArray();
        return Commit(updated, window, panels => _archive.Apply(panels, [], sourceId == target.Id ? "拖动图标排序" : "跨分区拖动"));
    }

    internal string? UndoGrouping(Guid id)
    {
        if (StoreInvalid) return "分区记录暂不可用，请重新连接恢复目录。";
        try { _archive.UndoGrouping(id); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            if (_archive.HasPending) Changed?.Invoke();
            return error.Message;
        }
        PublishArchiveChanges();
        return null;
    }

    private DesktopPanel? Get(DesktopPanelCard window) => _panels.FirstOrDefault(panel => panel.Id == window.PanelId);

    private bool Commit(DesktopPanel[] panels, DesktopPanelCard card, Action<DesktopPanel[]>? write = null)
    {
        if (SavePanels(panels, write) is not { } error) return true;
        card.SetStatus(error);
        return false;
    }

    private string? SavePanels(DesktopPanel[] panels, Action<DesktopPanel[]>? write = null, bool groupingChanged = true)
    {
        if (_invalidStore) return "分区存储暂不可用，请在分区页重新连接恢复目录。";
        panels = [.. RemoveEmptySmartPanels(panels).Select(PanelPresentation.Normalize)];
        try
        {
            if (panels.Length > DesktopPanelStore.MaxPanels || panels.Any(panel => panel.Paths.Length > DesktopPanelStore.MaxItems))
                return "分区存储已满。";
            (write ?? _archive.Save)(panels);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            Console.Error.WriteLine($"Desktop panel save failed ({error.HResult:X8}).");
            if (_archive.HasPending) Changed?.Invoke();
            return write is not null && error is IOException { InnerException: not UnauthorizedAccessException }
                ? error.Message : "无法保存本机分区数据，请检查数据目录后重试。";
        }
        _panels = panels;
        if (groupingChanged) Revision++;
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
