using System;
using SmartDesktop.Contracts;
using Xunit; // 如果你们项目用的是 MSTest，请将 [Fact] 改为 [TestMethod]，[Theory] 改为 [DataTestMethod]

namespace SmartDesktop.Planning.Tests;

public class OfflineRuleClassifierTests
{
    private readonly OfflineRuleClassifier _classifier = new();

    // 测试1：人工优先级最高（冲突场景）
    [Fact]
    public void Classify_ManualConflictsWithUserRule_ReturnsManual()
    {
        var item = new DesktopItem("item_01", "test.exe", ItemKind.File, null, null, null, new ItemMeta(".exe", "TestApp"), true);
        var rule = new ClassificationRule("UserRule_Cat", ".exe", true);
        var options = new ClassificationOptions(false, new[] { rule });

        var result = _classifier.Classify(item, options, manualCategoryId: "Manual_Cat");

        Assert.Equal("Manual_Cat", result.CategoryId);
        Assert.Equal(AssignmentSource.Manual, result.Source);
        Assert.True(result.Confirmed);
    }

    // 测试2：未知项不强制分类
    [Fact]
    public void Classify_UnknownItem_ReturnsUnclassified()
    {
        var item = new DesktopItem("item_02", "unknown.xyz", ItemKind.File, null, null, null, new ItemMeta(".xyz", null), true);
        var options = new ClassificationOptions(AiEnabled: false, Array.Empty<ClassificationRule>());

        var result = _classifier.Classify(item, options);

        Assert.Equal(AssignmentSource.Unclassified, result.Source);
        Assert.Equal("未知或不支持项，未强制分类", result.Reason);
    }

    // 测试3：多组输入匹配用户规则
    [Theory]
    [InlineData(".pdf", true)]
    [InlineData("WeChat", false)]
    public void Classify_MultipleInputs_MatchUserRule(string pattern, bool matchExtension)
    {
        var item = new DesktopItem("item_03", "WeChat.pdf", ItemKind.File, null, null, null, new ItemMeta(".pdf", "WeChat"), true);
        var rule = new ClassificationRule("Doc_Cat", pattern, matchExtension);
        var options = new ClassificationOptions(false, new[] { rule });

        var result = _classifier.Classify(item, options);

        Assert.Equal("Doc_Cat", result.CategoryId);
        Assert.Equal(AssignmentSource.UserRule, result.Source);
    }
}
