using System;
using System.Threading.Tasks;
using SmartDesktop.Contracts;
using Xunit;

namespace SmartDesktop.Planning.Tests;

public class C05_PersistenceAndRulesTests
{
    private readonly OfflineRuleClassifier _classifier = new();

    [Fact]
    public void ClassifyWithA03_PersistentOverride_OverridesUserRule()
    {
        var item = new DesktopItem("I1", "test.exe", ItemKind.File, null, null, "key-unique-1", new ItemMeta(".exe", "test"), true);
        var userRules = new UserRuleSet(1, new[] {
            new UserClassificationRule(Guid.NewGuid(), "Software", RuleMatchKind.Extension, ".exe", 1, true)
        });
        var overrides = new ManualOverrideSet(1, new[] {
            new ManualCategoryOverride(Guid.NewGuid(), "key-unique-1", ItemKind.File, "Game", true)
        });

        var result = _classifier.ClassifyWithA03(item, overrides, userRules, false);

        Assert.Equal("Game", result.CategoryId);
        Assert.Equal(AssignmentSource.Manual, result.Source);
        Assert.True(result.Confirmed);
    }

    [Fact]
    public void ClassifyWithA03_SameNameDifferentKey_DoesNotMisapplyOverride()
    {
        var item = new DesktopItem("I2", "test.exe", ItemKind.File, null, null, "key-unique-2", new ItemMeta(".exe", "test"), true);
        var userRules = new UserRuleSet(1, new[] {
            new UserClassificationRule(Guid.NewGuid(), "Software", RuleMatchKind.Extension, ".exe", 1, true)
        });
        var overrides = new ManualOverrideSet(1, new[] {
            new ManualCategoryOverride(Guid.NewGuid(), "key-unique-1", ItemKind.File, "Game", true)
        });

        var result = _classifier.ClassifyWithA03(item, overrides, userRules, false);

        Assert.Equal("Software", result.CategoryId);
        Assert.Equal(AssignmentSource.UserRule, result.Source);
    }

    [Fact]
    public void ClassifyWithA03_DuplicatePersistentKeys_DoesNotApplyOverride()
    {
        var item = new DesktopItem("I3", "test.exe", ItemKind.File, null, null, "key-dup", new ItemMeta(".exe", "test"), true);
        var userRules = new UserRuleSet(1, new[] {
            new UserClassificationRule(Guid.NewGuid(), "Software", RuleMatchKind.Extension, ".exe", 1, true)
        });
        var overrides = new ManualOverrideSet(1, new[] {
            new ManualCategoryOverride(Guid.NewGuid(), "key-dup", ItemKind.File, "Game", true),
            new ManualCategoryOverride(Guid.NewGuid(), "key-dup", ItemKind.File, "Work", true)
        });

        var result = _classifier.ClassifyWithA03(item, overrides, userRules, false);

        Assert.Equal("Software", result.CategoryId);
        Assert.Equal(AssignmentSource.UserRule, result.Source);
    }

    [Fact]
    public void ClassifyWithA03_RulePriority_ReturnsHighestPriority()
    {
        var item = new DesktopItem("I4", "photo.jpg", ItemKind.File, null, null, "key-4", new ItemMeta(".jpg", null), true);
        var userRules = new UserRuleSet(1, new[] {
            new UserClassificationRule(Guid.NewGuid(), "Picture", RuleMatchKind.Extension, ".jpg", 1, true),
            new UserClassificationRule(Guid.NewGuid(), "Personal", RuleMatchKind.Keyword, "photo", 10, true)
        });

        var result = _classifier.ClassifyWithA03(item, null, userRules, false);

        Assert.Equal("Personal", result.CategoryId);
    }
}
