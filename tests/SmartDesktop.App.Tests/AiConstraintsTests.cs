using SmartDesktop.Application;
using SmartDesktop.Contracts;
using Xunit;

namespace SmartDesktop.App.Tests;

/// <summary>用户需求里的硬约束必须被读出来，并在方案偏离时给出可读提示。</summary>
public sealed class AiConstraintsTests
{
    [Theory]
    [InlineData("按用途整理成 5 个分区", 5)]
    [InlineData("帮我分成3组", 3)]
    [InlineData("做成四个分区卡片", 4)]
    [InlineData("整理成十二个分区", 12)]
    [InlineData("要 2 组", 2)]
    public void ExplicitPartitionCountsAreRecognised(string intent, int expected) =>
        Assert.Equal(expected, AiConstraints.ExpectedGroupCount(intent));

    [Theory]
    [InlineData("按用途整理桌面", null)]
    [InlineData("把游戏图标放一起", null)]
    [InlineData("分成几组都行", null)]
    public void VagueIntentsDoNotInventACount(string intent, int? expected) =>
        Assert.Equal(expected, AiConstraints.ExpectedGroupCount(intent));

    [Theory]
    [InlineData("按用途分区，保留「工作」不动", "工作")]
    [InlineData("整理桌面，保持\"游戏\"原位", "游戏")]
    [InlineData("不要动“临时文件”这些图标", "临时文件")]
    public void PinnedPartitionNamesAreRecognised(string intent, string pinned) =>
        Assert.Contains(pinned, AiConstraints.PinnedNames(intent));

    [Fact]
    public void IntentWithoutPinningYieldsNoPinnedNames() =>
        Assert.Empty(AiConstraints.PinnedNames("按用途整理桌面，尽量少建分区"));

    [Fact]
    public void MatchingCountAndRespectedPinsReportNoDeviation()
    {
        var request = Request("整理成 2 个分区，保留「合同」不动");
        var groups = new[] { new AiGroup("work", "工作", AiAnchor.Any), new AiGroup("tools", "工具", AiAnchor.Any) };
        var assignments = new[]
        {
            new AiAssignment("i2", "tools", "工具", 0.8)
        };
        var report = AiConstraints.Inspect(request, groups, assignments);
        Assert.True(report.Clean, string.Join(" / ", report.Deviations));
        Assert.Equal(2, report.ExpectedGroups);
    }

    [Fact]
    public void CountMismatchIsReportedWithBothNumbers()
    {
        var request = Request("整理成 5 个分区");
        var report = AiConstraints.Inspect(request,
            [new AiGroup("work", "工作", AiAnchor.Any)], [new AiAssignment("i1", "work", "文档", 0.8)]);
        var text = Assert.Single(report.Deviations);
        Assert.Contains("5", text);
        Assert.Contains("1", text);
    }

    [Fact]
    public void MovedPinnedPartitionIsReportedByName()
    {
        var request = Request("保留「合同」不动");
        var report = AiConstraints.Inspect(request,
        [
            new AiGroup("work", "工作", AiAnchor.Any)
        ], [new AiAssignment("i1", "work", "文档", 0.8)]);
        var text = Assert.Single(report.Deviations);
        Assert.Contains("合同", text);
    }

    [Fact]
    public void PinnedPartitionThatStaysOutOfEveryGroupIsAccepted()
    {
        var request = Request("保留「合同」不动，其他整理成 1 个分区");
        var report = AiConstraints.Inspect(request,
            [new AiGroup("work", "工作", AiAnchor.Any)], [new AiAssignment("i2", "work", "工具", 0.8)]);
        Assert.True(report.Clean, string.Join(" / ", report.Deviations));
    }

    [Fact]
    public void DeviationsAreAdvisoryAndNeverBlockTheDraft()
    {
        // 约束核对只提示、不改写方案：即使全部偏离，方案本身仍然可用。
        var request = Request("整理成 9 个分区，保留「合同」不动");
        var report = AiConstraints.Inspect(request,
            [new AiGroup("work", "工作", AiAnchor.Any)], [new AiAssignment("i1", "work", "文档", 0.8)]);
        Assert.False(report.Clean);
        Assert.Equal(2, report.Deviations.Length);
        Assert.All(report.Deviations, text => Assert.Contains("手动", text));
    }

    private static AiRequest Request(string intent) => new(intent, 8, 6,
    [
        new AiIcon("i1", "合同.docx", "File", @"C:\Synthetic\合同.docx", null, ".docx", null, "other", null, false),
        new AiIcon("i2", "工具.lnk", "Shortcut", @"C:\Synthetic\工具.lnk", @"C:\Tools\app.exe", ".lnk", "app", "other", null, false)
    ], []);
}
