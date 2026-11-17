using SmartDesktop.Contracts;

namespace SmartDesktop.Planning;

public sealed class OfflineRuleClassifier
{
    public CategoryAssignment Classify(DesktopItem item, ClassificationOptions options, string? manualCategoryId = null)
    {
        if (!string.IsNullOrWhiteSpace(manualCategoryId))
            return new(item.ItemId, manualCategoryId, AssignmentSource.Manual, "用户人工指定", true);
        if (item.Kind == ItemKind.Unsupported) return Unknown(item);
        foreach (var rule in options.UserRules)
            if (!string.IsNullOrWhiteSpace(rule.Pattern) && !string.IsNullOrWhiteSpace(rule.CategoryId) &&
                (rule.MatchExtension ? string.Equals(item.Metadata?.Extension, rule.Pattern, StringComparison.OrdinalIgnoreCase)
                : item.DisplayName.Contains(rule.Pattern, StringComparison.OrdinalIgnoreCase)))
                return new(item.ItemId, rule.CategoryId, AssignmentSource.UserRule, $"匹配用户规则: {rule.Pattern}", false);
        var groups = new (string Category, string[] Keywords)[]
        {
            ("dev", ["VS Code", "Visual Studio", "Codex", "Docker", "PyCharm", "IntelliJ"]),
            ("design", ["Blender", "Aseprite", "Photoshop", "Illustrator", "Figma"]),
            ("office", ["Chrome", "WPS", "Word", "Excel", "PowerPoint"]),
            ("project", ["project", "项目", "myweb"])
        };
        foreach (var (category, keywords) in groups)
            foreach (var keyword in keywords)
                if (item.DisplayName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    return new(item.ItemId, category, AssignmentSource.BuiltinRule, $"内置关键词: {keyword}", false);
        if (new[] { ".txt", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx" }
            .Contains(item.Metadata?.Extension, StringComparer.OrdinalIgnoreCase))
            return new(item.ItemId, "office", AssignmentSource.BuiltinRule, "内置办公文档扩展名规则", false);
        // This module never calls a model. Optional supplied suggestions are handled by RuleBasedPlanner.
        return Unknown(item);
    }
    private static CategoryAssignment Unknown(DesktopItem item) => new(item.ItemId, "unclassified",
        AssignmentSource.Unclassified, "未知或不支持项，未强制分类", false);
}
