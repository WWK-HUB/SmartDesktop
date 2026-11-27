using System.IO;
using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Planning;
using SmartDesktop.Shell.Windows;
using SmartDesktop.Storage;
using SmartDesktop.Zones;

namespace SmartDesktop.App;

// A's single composition root. Replace individual adapters only in reviewed integration tasks.
public sealed class DemoSession : IAppSession
{
    public AdapterMode Mode => AdapterMode.Mock;
    public MockStore Store { get; } = new();
    // C's merged real planner replaces the fixed fixture; the demo dataset is still synthetic.
    public RuleBasedPlanner Planner { get; } = new();
    public MockPreferences Preferences { get; } = new();
    public MockTrackedZones Zones { get; } = new();
    public MockShellAdapter Shell { get; }
    public AppCoordinator Coordinator { get; }
    public DesktopWorkspace Workspace { get; }
    public ZonesAvailability ZonesAvailability { get; } = ZonesAvailability.MockOverlay();
    public string AdapterSummary => "Mock 适配器：合成桌面、内存快照、Mock 分区";
    public string AvailabilityNote =>
        "当前为 Mock 适配器：不读写真实桌面、不持久化桌面数据；分区 Z 仅为界面状态，不是真实能力证据。";

    IShellAdapter IAppSession.Shell => Shell;
    IZonesOverlay IAppSession.Zones => Zones;
    public Action? EnvironmentChange => () => Shell.SimulateExternalChange();

    public DemoSession()
    {
        Shell = new MockShellAdapter(Store);
        Coordinator = new AppCoordinator(Shell, Planner, Store, Zones, Zones, Planner.ClassifyWithPreferencesAsync);
        Workspace = new DesktopWorkspace(Coordinator, Store, Store,
            [DemoFixture.Template(), DemoFixture.Template(LayoutMode.Zones)],
            new WorkspacePreferences(Preferences, Preferences), ZonesAvailability);
    }

    public async ValueTask DisposeAsync() => await Zones.DisposeAsync();
}

/// <summary>Production composition with per-user on-disk data and real adapters.</summary>
public sealed class NativeSession : IAppSession
{
    private readonly JsonStore _store;
    private readonly WindowsShellAdapter _shell;
    private readonly WindowsZonesOverlay _zones;
    private readonly RuleBasedPlanner _planner = new();

    public AdapterMode Mode => AdapterMode.Native;
    public IShellAdapter Shell => _shell;
    public IZonesOverlay Zones => _zones;
    public AppCoordinator Coordinator { get; }
    public DesktopWorkspace Workspace { get; }
    public ZonesAvailability ZonesAvailability { get; }
    public JsonStore Store => _store;
    internal bool UsesDefaultSettings { get; }
    public WorkspacePreferences Preferences { get; }
    internal long DispatchedWriteBatches => _shell.DispatchedWriteBatches;
    internal event EventHandler ObservationInvalidated
    {
        add => _shell.ObservationInvalidated += value;
        remove => _shell.ObservationInvalidated -= value;
    }
    public Action? EnvironmentChange => null;
    public string AdapterSummary => $"Native 适配器：真实桌面扫描/写入 · 数据目录 {_store.RootPath}";
    public string AvailabilityNote =>
        "启动扫描只读。移动桌面图标须逐次确认；分区支持 100% / 125% 缩放的单显示器。";

    public NativeSession(string? settingsRoot = null)
    {
        UsesDefaultSettings = settingsRoot is null;
        var options = new JsonStoreOptions { RootPath = settingsRoot ?? JsonStoreOptions.ProductionRoot };
        VerifyReadableStorageRoot(options.RootPath);
        _store = new JsonStore(options);
        _zones = new WindowsZonesOverlay(ZonesOverlayOptions.Prototype);
        _shell = new WindowsShellAdapter(_store, new LocalDiagnosticLog(options));
        ZonesAvailability = ZonesAvailability.RealOverlay();
        Preferences = new WorkspacePreferences(_store, _store,
            $"本机用户目录 {_store.RootPath}");
        Coordinator = new AppCoordinator(_shell, _planner, _store, _zones, _zones,
            _planner.ClassifyWithPreferencesAsync, () => Preferences.Settings.ShowZonesWhenValid,
            () => _shell.HasPendingWrite, _shell.TryUnlockAsync);
        Workspace = new DesktopWorkspace(Coordinator, _store, _store,
            [Preset(LayoutMode.Native), Preset(LayoutMode.Zones)],
            Preferences, ZonesAvailability, mock: false, historyMaintenance: _store);
    }

    private static LayoutTemplate Preset(LayoutMode mode) => new($"preset-{mode.ToString().ToLowerInvariant()}",
        mode == LayoutMode.Native ? "自动选择区域" : "自动选择分区", mode,
        ["dev", "design", "office", "project"], [], [], ContractVersion.Schema);

    private static void VerifyReadableStorageRoot(string root)
    {
        var drive = Path.GetPathRoot(root);
        if (string.IsNullOrEmpty(drive) || drive.StartsWith(@"\\", StringComparison.Ordinal) ||
            new DriveInfo(drive).DriveType == DriveType.Network)
            throw new IOException("真实模式的数据目录必须在本机。");
        for (var path = root; path is not null; path = Path.GetDirectoryName(path))
        {
            try
            {
                if (!File.GetAttributes(path).HasFlag(FileAttributes.Directory))
                    throw new IOException("数据目录或父目录指向普通文件。");
                using var entries = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
                entries.MoveNext(); // Check traversal permissions without creating or changing files.
                return;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        throw new IOException("找不到可读取的本机数据目录。");
    }

    public async ValueTask DisposeAsync()
    {
        try { await _zones.DisposeAsync(); }
        finally { await _shell.DisposeAsync(); }
    }
}

internal static class AppSessionFactory
{
    internal static IAppSession Create(StartupOptions options) =>
        options.Mock ? new DemoSession() : new NativeSession(options.SettingsRoot);
}
