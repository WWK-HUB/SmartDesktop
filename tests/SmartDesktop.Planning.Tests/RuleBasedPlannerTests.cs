using System;
using System.Linq;
using System.Threading.Tasks;
using SmartDesktop.Contracts;
using Xunit;

namespace SmartDesktop.Planning.Tests;

public class RuleBasedPlannerTests
{
    private readonly RuleBasedPlanner _planner = new();

    // 辅助方法：创建测试用的快照和模板
    private DesktopSnapshot CreateSnapshot(int cols = 12, int rows = 8, params DesktopItem[] items)
    {
        var grid = new DesktopGrid(cols, rows, 96, 96, null,
            new DisplayInfo(1, 1920, 1080, 96, 96, "test", false, true), true);
        return new DesktopSnapshot(2, Guid.NewGuid(), DateTimeOffset.UtcNow,
            items, grid, "fingerprint", true, Array.Empty<string>());
    }

    private DesktopItem CreateItem(string id, bool movable = true, int? col = null, int? row = null)
    {
        var cell = col.HasValue && row.HasValue ? new Cell(col.Value, row.Value) : null;
        return new DesktopItem(id, $"Item-{id}", ItemKind.Shortcut, cell, null, $"key-{id}", null, movable);
    }

    [Fact]
    public async Task CreatePlanAsync_RegionOutOfBounds_ReturnsBlocked()
    {
        // Arrange: 12x8 网格，但模板要求放在第 10 列（宽度 4，会越界）
        var snapshot = CreateSnapshot();
        var template = new LayoutTemplate("t1", "Test", LayoutMode.Zones,
            new[] { "Cat1" },
            new[] { new Region("Cat1", 10, 0, 4, 2) }, // 10+4 > 12，越界
            Array.Empty<string>(), 2);
        var assignments = new[] { new CategoryAssignment("I1", "Cat1", AssignmentSource.Manual, "", true) };
        var items = new[] { CreateItem("I1") };
        snapshot = snapshot with { Items = items };

        // Act
        var result = await _planner.CreatePlanAsync(snapshot, assignments, template);

        // Assert
        Assert.Equal(PlanStatus.Blocked, result.Data!.Status);
        Assert.Contains("区域越界", result.Data.BlockingIssues.First());
    }

    [Fact]
    public async Task CreatePlanAsync_RegionOverlap_ReturnsBlocked()
    {
        // Arrange: 两个区域重叠
        var snapshot = CreateSnapshot();
        var template = new LayoutTemplate("t1", "Test", LayoutMode.Zones,
            new[] { "Cat1", "Cat2" },
            new[] {
                new Region("Cat1", 0, 0, 4, 4),
                new Region("Cat2", 2, 2, 4, 4) // 重叠
            },
            Array.Empty<string>(), 2);
        var assignments = Array.Empty<CategoryAssignment>();

        // Act
        var result = await _planner.CreatePlanAsync(snapshot, assignments, template);

        // Assert
        Assert.Equal(PlanStatus.Blocked, result.Data!.Status);
        Assert.Contains("区域重叠", result.Data.BlockingIssues.First());
    }

    [Fact]
    public async Task CreatePlanAsync_CapacityExceeded_ReturnsBlocked()
    {
        // Arrange: 区域容量 2x1 = 2，但塞了 3 个物品
        var snapshot = CreateSnapshot();
        var items = new[] { CreateItem("I1"), CreateItem("I2"), CreateItem("I3") };
        snapshot = snapshot with { Items = items };

        var template = new LayoutTemplate("t1", "Test", LayoutMode.Zones,
            new[] { "Cat1" },
            new[] { new Region("Cat1", 0, 0, 2, 1) }, // 只有 2 个位置
            Array.Empty<string>(), 2);

        var assignments = new[] {
            new CategoryAssignment("I1", "Cat1", AssignmentSource.Manual, "", true),
            new CategoryAssignment("I2", "Cat1", AssignmentSource.Manual, "", true),
            new CategoryAssignment("I3", "Cat1", AssignmentSource.Manual, "", true)
        };

        // Act
        var result = await _planner.CreatePlanAsync(snapshot, assignments, template);

        // Assert
        Assert.Equal(PlanStatus.Blocked, result.Data!.Status);
        Assert.Contains("容量超限", result.Data.BlockingIssues.First());
    }

    [Fact]
    public async Task CreatePlanAsync_LockedItemAvoidsConflict()
    {
        // Arrange: 锁定项在 (0,0)，分配逻辑应该跳过它，把普通的项放到 (1,0)
        var snapshot = CreateSnapshot();
        var lockedItem = CreateItem("Locked1", movable: false, col: 0, row: 0);
        var normalItem = CreateItem("I2");
        snapshot = snapshot with { Items = new[] { lockedItem, normalItem } };

        var template = new LayoutTemplate("t1", "Test", LayoutMode.Zones,
            new[] { "Cat1" },
            new[] { new Region("Cat1", 0, 0, 2, 1) }, // 位置1: (0,0), 位置2: (1,0)
            new[] { "key-Locked1" }, 2); // 锁定 key-Locked1

        var assignments = new[] { new CategoryAssignment("I2", "Cat1", AssignmentSource.Manual, "", true) };

        // Act
        var result = await _planner.CreatePlanAsync(snapshot, assignments, template);

        // Assert
        Assert.Equal(PlanStatus.Valid, result.Data!.Status);
        var target = result.Data.TargetCells.First(t => t.ItemId == "I2");
        Assert.Equal(1, target.Cell.Col); // 成功避开了 (0,0)
        Assert.Equal(0, target.Cell.Row);
    }

    [Fact]
    public async Task CreatePlanAsync_NativeMode_ReturnsEmptyValidPlan()
    {
        // Arrange: Native 模式不应计算区域
        var snapshot = CreateSnapshot();
        var template = new LayoutTemplate("t1", "Test", LayoutMode.Native,
            Array.Empty<string>(), Array.Empty<Region>(), Array.Empty<string>(), 2);

        // Act
        var result = await _planner.CreatePlanAsync(snapshot, Array.Empty<CategoryAssignment>(), template);

        // Assert
        Assert.Equal(PlanStatus.Valid, result.Data!.Status);
        Assert.Empty(result.Data.TargetCells);
    }
}
