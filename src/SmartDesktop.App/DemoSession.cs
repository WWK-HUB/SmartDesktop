using SmartDesktop.Application;
using SmartDesktop.Mocks;

namespace SmartDesktop.App;

// A's single composition root. Replace individual adapters only in reviewed integration tasks.
public sealed class DemoSession
{
    public MockStore Store { get; } = new();
    public MockPlanner Planner { get; } = new();
    public MockZones Zones { get; } = new();
    public MockShellAdapter Shell { get; }
    public AppCoordinator Coordinator { get; }
    public DesktopWorkspace Workspace { get; }
    public DemoSession()
    {
        Shell = new MockShellAdapter(Store);
        Coordinator = new AppCoordinator(Shell, Planner, Store, Zones);
        Workspace = new DesktopWorkspace(Coordinator, Store, Store,
            [DemoFixture.Template(), DemoFixture.Template(SmartDesktop.Contracts.LayoutMode.Zones)]);
    }
}
