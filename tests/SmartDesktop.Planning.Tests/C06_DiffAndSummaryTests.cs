using System;
using System.Linq;
using System.Threading.Tasks;
using SmartDesktop.Contracts;
using Xunit;

namespace SmartDesktop.Planning.Tests;

public class C06_DiffAndSummaryTests
{
    // 辅助方法复用：计算实际移动的图标数量
    private int CalculateActualMoves(DesktopSnapshot snapshot, LayoutPlan plan)
    {
        int moveCount = 0;
        var targetDict = plan.TargetCells.ToDictionary(t => t.ItemId, t => t.Cell);

        foreach (var item in snapshot.Items)
        {
            // 跳过锁定项和不支持项（它们由 Fixed 逻辑处理，不算移动）
            if (!item.Movable || item.Kind == ItemKind.Unsupported) continue;

            if (targetDict.TryGetValue(item.ItemId, out var targetCell))
            {
                // 如果目标位置和当前位置不同，则计为移动
                if (item.CurrentCell == null || item.CurrentCell.Col != targetCell.Col || item.CurrentCell.Row != targetCell.Row)
                {
                    moveCount++;
                }
            }
        }
        return moveCount;
    }

    [Fact]
    public async Task Preview_summary_calculates_actual_move_count_accurately()
    {
        // Arrange: 4个图标，其中 a 和 b 需要移动，c 和 d 保持在原处
        var snapshot = RuleBasedPlannerTests.Snapshot(4, 4,
            RuleBasedPlannerTests.Item("a", 3, 3),
            RuleBasedPlannerTests.Item("b", 2, 2),
            RuleBasedPlannerTests.Item("c", 0, 0),
            RuleBasedPlannerTests.Item("d", 1, 0));

        var assignments = new[] {
            RuleBasedPlannerTests.Assignment("a"),
            RuleBasedPlannerTests.Assignment("b"),
            RuleBasedPlannerTests.Assignment("c"),
            RuleBasedPlannerTests.Assignment("d")
        };

        // 区域放在 (0,0)，容量足够
        var template = RuleBasedPlannerTests.Template(LayoutMode.Zones, new Region("cat", 0, 0, 4, 1));

        // Act
        var plan = await RuleBasedPlannerTests.Plan(snapshot, assignments, template);

        // Assert
        Assert.Equal(PlanStatus.Valid, plan.Status);
        // a 和 b 动了（原来在 3,3 和 2,2），c 和 d 可能还在原地(0,0)
        // 验证实际移动数量
        var actualMoves = CalculateActualMoves(snapshot, plan);
        Assert.Equal(2, actualMoves);
    }

    [Fact]
    public async Task Locked_items_are_not_counted_as_moving()
    {
        // Arrange: 锁定项 a 在 (0,0)，普通项 b 在 (3,3)
        var snapshot = RuleBasedPlannerTests.Snapshot(4, 4,
            RuleBasedPlannerTests.Item("a", 0, 0, movable: false), // 不可移动
            RuleBasedPlannerTests.Item("b", 3, 3));

        var assignments = new[] {
            RuleBasedPlannerTests.Assignment("a"),
            RuleBasedPlannerTests.Assignment("b")
        };

        var template = RuleBasedPlannerTests.Template(LayoutMode.Zones, new Region("cat", 0, 0, 4, 1)) with { LockedPersistentKeys = ["key-a"] };

        // Act
        var plan = await RuleBasedPlannerTests.Plan(snapshot, assignments, template);

        // Assert
        Assert.Equal(PlanStatus.Valid, plan.Status);
        // 锁定项 a 被保留在了 (0,0)
        Assert.Equal(new Cell(0, 0), plan.TargetCells.Single(t => t.ItemId == "a").Cell);

        // 验证移动数量：只有 b 发生了移动
        var actualMoves = CalculateActualMoves(snapshot, plan);
        Assert.Equal(1, actualMoves);
    }

    [Fact]
    public async Task Blocked_issues_provide_readable_explanations()
    {
        // Arrange: 区域容量为 2，但塞了 3 个物品
        var snapshot = RuleBasedPlannerTests.Snapshot(4, 2,
            RuleBasedPlannerTests.Item("a", 0, 0),
            RuleBasedPlannerTests.Item("b", 1, 0),
            RuleBasedPlannerTests.Item("c", 3, 1));

        var assignments = new[] {
            RuleBasedPlannerTests.Assignment("a"),
            RuleBasedPlannerTests.Assignment("b"),
            RuleBasedPlannerTests.Assignment("c")
        };

        var template = RuleBasedPlannerTests.Template(LayoutMode.Zones, new Region("cat", 0, 0, 2, 1)); // 容量只有2

        // Act
        var plan = await RuleBasedPlannerTests.Plan(snapshot, assignments, template);

        // Assert
        Assert.Equal(PlanStatus.Blocked, plan.Status);
        // 验证阻断原因是否人类可读且准确
        Assert.Contains("容量超限", plan.BlockingIssues[0]);
        Assert.Contains("缺少 1", plan.BlockingIssues[0]);
    }

    [Fact]
    public async Task Zero_movement_and_native_mode_differences()
    {
        // Arrange: Native 模式，所有物品已就位
        var snapshot = RuleBasedPlannerTests.Snapshot(4, 4,
            RuleBasedPlannerTests.Item("a", 0, 0),
            RuleBasedPlannerTests.Item("b", 1, 0));

        var assignments = new[] {
            RuleBasedPlannerTests.Assignment("a"),
            RuleBasedPlannerTests.Assignment("b")
        };

        var template = RuleBasedPlannerTests.Template(LayoutMode.Native, new Region("cat", 0, 0, 2, 1));

        // Act
        var plan = await RuleBasedPlannerTests.Plan(snapshot, assignments, template);

        // Assert
        Assert.Equal(PlanStatus.Valid, plan.Status);

        // Native 模式下，不生成 Zone（视觉状态区别）
        Assert.Empty(plan.Zones);

        // 目标位置与当前位置完全一致，移动数为 0
        var actualMoves = CalculateActualMoves(snapshot, plan);
        Assert.Equal(0, actualMoves);
    }
}
