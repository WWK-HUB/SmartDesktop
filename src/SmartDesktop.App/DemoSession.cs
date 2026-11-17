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
        Coordinator = new AppCoordinator(Shell, Planner, Store, Zones, Zones);
        Workspace = new DesktopWorkspace(Coordinator, Store, Store,
            [DemoFixture.Template(), DemoFixture.Template(LayoutMode.Zones)],
            new WorkspacePreferences(Preferences, Preferences), ZonesAvailability);
    }

    public async ValueTask DisposeAsync() => await Zones.DisposeAsync();
}

/// <summary>Opt-in real adapters. Settings/rules live on disk; snapshots follow the same store.</summary>
public sealed class NativeSession : IAppSession
{
    private readonly JsonStore _store;
    private readonly WindowsShellAdapter _shell;
    private readonly IZonesOverlay _zones;
    private readonly RuleBasedPlanner _planner = new();

    public AdapterMode Mode => AdapterMode.Native;
    public IShellAdapter Shell => _shell;
    public IZonesOverlay Zones => _zones;
    public AppCoordinator Coordinator { get; }
    public DesktopWorkspace Workspace { get; }
    public ZonesAvailability ZonesAvailability { get; }
    public JsonStore Store => _store;
    public WorkspacePreferences Preferences { get; }
    /// <summary>Renames one seeded A09-* file so the next confirmation sees a changed desktop.</summary>
    public Action? EnvironmentChange => () =>
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var file = Directory.Exists(desktop)
            ? Directory.GetFiles(desktop, "A09-*").FirstOrDefault()
            : null;
        if (file is not null) File.Move(file, file + ".stale", overwrite: true);
    };
    public string AdapterSummary => $"Native 适配器：真实桌面扫描/写入 · 数据目录 {_store.RootPath}";
    public string AvailabilityNote =>
        "真实适配器已接入：扫描只读，写入必须逐次确认；Zones 视觉仍禁用（G3 未验收）。";

    public NativeSession(string? settingsRoot = null)
    {
        var root = string.IsNullOrWhiteSpace(settingsRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartDesktop")
            : settingsRoot;
        _store = new JsonStore(new JsonStoreOptions { RootPath = root });
        _shell = new WindowsShellAdapter(_store);
        var (overlay, availability) = ZonesOverlayFactory.CreateReal();
        _zones = overlay;
        ZonesAvailability = availability;
        Coordinator = new AppCoordinator(_shell, _planner, _store, _zones, null);
        Preferences = new WorkspacePreferences(_store, _store,
            $"本机用户目录 {root}（仅设置、规则与人工分类；不保存桌面文件名以外的内容）");
        Workspace = new DesktopWorkspace(Coordinator, _store, _store,
            [DemoFixture.Template(), DemoFixture.Template(LayoutMode.Zones)],
            Preferences, ZonesAvailability);
    }

    public async ValueTask DisposeAsync()
    {
        await _zones.DisposeAsync();
        await _shell.DisposeAsync();
    }
}

public static class AppSessionFactory
{
    /// <summary>Parses "settings=" / "root=" style values out of the raw command line.</summary>
    public static string? Option(string[] args, string name)
    {
        var prefix = name + "=";
        var match = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return match is null ? null : match[prefix.Length..];
    }

    public static IAppSession Create(string[] args)
    {
        var native = args.Contains("--native", StringComparer.OrdinalIgnoreCase);
        return native ? new NativeSession(AppOption.SettingsRoot(args)) : new DemoSession();
    }
}

internal static class AppOption
{
    public static string? SettingsRoot(string[] args) =>
        AppSessionFactory.Option(args, "--settings");
}
