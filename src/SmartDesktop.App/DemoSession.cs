using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;
using SmartDesktop.Planning;

namespace SmartDesktop.App;

// A's single composition root. Replace individual adapters only in reviewed integration tasks.
public sealed class DemoSession
{
    public MockStore Store { get; } = new();
    // C's merged real planner replaces the fixed fixture; the demo dataset is still synthetic.
    public RuleBasedPlanner Planner { get; } = new();
    public MockPreferences Preferences { get; } = new();
    public MockTrackedZones Zones { get; } = new();
    public MockShellAdapter Shell { get; }
    public AppCoordinator Coordinator { get; }
    public DesktopWorkspace Workspace { get; }
    public DemoSession()
    {
        Shell = new MockShellAdapter(Store);
        Coordinator = new AppCoordinator(Shell, Planner, Store, Zones, Zones);
        Workspace = new DesktopWorkspace(Coordinator, Store, Store,
            [DemoFixture.Template(), DemoFixture.Template(LayoutMode.Zones)],
            new WorkspacePreferences(Preferences, Preferences), ZonesAvailability.MockOverlay());
    }
}
