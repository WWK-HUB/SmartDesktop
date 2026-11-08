using System;
using SmartDesktop.Contracts;

namespace SmartDesktop.Planning;

public class OfflineRuleClassifier
{
    /// <summary>
    /// 根据离线规则和人工优先级对桌面项目进行分类
    /// </summary>
    /// <param name="item">待分类的桌面项目</param>
    /// <param name="options">分类选项（包含用户规则、AI开关等）</param>
    /// <param name="manualCategoryId">人工强制指定的分类ID（最高优先级）</param>
    /// <returns>分类结果</returns>
    public CategoryAssignment Classify(
        DesktopItem item,
        ClassificationOptions options,
        string? manualCategoryId = null)
    {
        // 1. 最高优先级：人工指定 (Manual)
        if (!string.IsNullOrWhiteSpace(manualCategoryId))
        {
            return new CategoryAssignment(
                item.ItemId,
                manualCategoryId,
                AssignmentSource.Manual,
                "用户人工指定",
                Confirmed: true
            );
        }

        // 2. 次高优先级：用户规则 (UserRule)
        if (options.UserRules != null)
        {
            foreach (var rule in options.UserRules)
            {
                if (IsMatch(item, rule))
                {
                    return new CategoryAssignment(
                        item.ItemId,
                        rule.CategoryId,
                        AssignmentSource.UserRule,
                        $"匹配用户规则: {rule.Pattern}",
                        Confirmed: false
                    );
                }
            }
        }

        // 3. 再次：内置规则 (BuiltinRule) 
        // （此处为简易内置规则示例，真实业务可替换为读取内置配置库）
        var builtinCategoryId = MatchBuiltinRule(item);
        if (builtinCategoryId != null)
        {
            return new CategoryAssignment(
                item.ItemId,
                builtinCategoryId,
                AssignmentSource.BuiltinRule,
                "匹配系统内置分类规则",
                Confirmed: false
            );
        }

        // 4. AI 推断 (Ai)
        // 团队要求：AI默认关闭，未知/不支持项不强制猜分类
        if (options.AiEnabled)
        {
            // 如果接入了真实的 AI，这里写调用逻辑。
            // 如果是离线模块且没有返回结果，则顺延到 Unclassified。
        }

        // 5. 兜底：未分类 (Unclassified)
        // 团队要求：未知项不强制猜分类
        return new CategoryAssignment(
            item.ItemId,
            "Unclassified", // 或者使用团队约定的空分类常量
            AssignmentSource.Unclassified,
            "未知或不支持项，未强制分类",
            Confirmed: false
        );
    }

    // 辅助方法：判断项目是否匹配某条分类规则
    private bool IsMatch(DesktopItem item, ClassificationRule rule)
    {
        if (rule.MatchExtension)
        {
            // 仅匹配扩展名（例如 ".exe"）
            return string.Equals(item.Metadata?.Extension, rule.Pattern, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            // 匹配显示名称（例如 "微信"）
            return item.DisplayName.Contains(rule.Pattern, StringComparison.OrdinalIgnoreCase);
        }
    }

    // 辅助方法：简单的内置规则库（建议后续改成可配置项）
    private string? MatchBuiltinRule(DesktopItem item)
    {
        if (item.Kind == ItemKind.Folder) return "Folder_Category";
        if (item.Metadata?.Extension?.ToLower() == ".txt") return "Document_Category";
        return null;
    }
}
