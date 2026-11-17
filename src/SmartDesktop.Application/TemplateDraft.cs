using SmartDesktop.Contracts;

namespace SmartDesktop.Application;

/// <summary>Editable template draft. Validity is still decided by the planner and shared guards.</summary>
public sealed record TemplateIssue(string Severity, string Message)
{
    public bool IsError => Severity == "错误";
}

/// <summary>UI-independent template editing model: explicit rectangles, order and locks, no coordinates.</summary>
public sealed class TemplateDraft
{
    public string TemplateId { get; set; } = "";
    public string Name { get; set; } = "";
    public LayoutMode Mode { get; set; } = LayoutMode.Native;
    public List<string> CategoryOrder { get; } = [];
    public List<Region> Regions { get; } = [];
    public List<string> LockedPersistentKeys { get; } = [];

    public static TemplateDraft CreateDefault(LayoutMode mode) => new()
    {
        TemplateId = $"custom-{mode.ToString().ToLowerInvariant()}-blocks",
        Name = mode == LayoutMode.Zones ? "自定义：分区排列" : "自定义：原生排列",
        Mode = mode,
        CategoryOrder = { "dev", "design", "office", "project" },
        Regions =
        {
            new Region("dev", 0, 0, 3, 2),
            new Region("design", 4, 0, 3, 2),
            new Region("office", 8, 0, 3, 2),
            new Region("project", 9, 4, 3, 2)
        }
    };

    public static TemplateDraft FromTemplate(LayoutTemplate template)
    {
        var draft = new TemplateDraft
        {
            TemplateId = template.TemplateId,
            Name = template.Name,
            Mode = template.Mode
        };
        draft.CategoryOrder.AddRange(template.CategoryOrder);
        draft.Regions.AddRange(template.Regions);
        draft.LockedPersistentKeys.AddRange(template.LockedPersistentKeys);
        return draft;
    }

    public LayoutTemplate ToTemplate() => new(TemplateId, Name, Mode, [.. CategoryOrder], [.. Regions],
        [.. LockedPersistentKeys], ContractVersion.Schema);

    public Region? RegionFor(string category) =>
        Regions.FirstOrDefault(r => string.Equals(r.CategoryId, category, StringComparison.Ordinal));

    public bool IsLocked(string persistentKey) =>
        LockedPersistentKeys.Contains(persistentKey, StringComparer.Ordinal);

    /// <summary>One rectangle per category; this is replacement, never a second hidden rectangle.</summary>
    public void SetRegion(string category, int col, int row, int width, int height)
    {
        Regions.RemoveAll(r => string.Equals(r.CategoryId, category, StringComparison.Ordinal));
        Regions.Add(new Region(category, col, row, width, height));
    }

    public void RemoveRegion(string category) =>
        Regions.RemoveAll(r => string.Equals(r.CategoryId, category, StringComparison.Ordinal));

    public bool MoveCategory(string category, int delta)
    {
        var index = CategoryOrder.FindIndex(c => string.Equals(c, category, StringComparison.Ordinal));
        var target = index + delta;
        if (index < 0 || target < 0 || target >= CategoryOrder.Count) return false;
        (CategoryOrder[index], CategoryOrder[target]) = (CategoryOrder[target], CategoryOrder[index]);
        return true;
    }

    public void SetLock(string persistentKey, bool locked)
    {
        LockedPersistentKeys.RemoveAll(k => string.Equals(k, persistentKey, StringComparison.Ordinal));
        if (locked) LockedPersistentKeys.Add(persistentKey);
    }

    /// <summary>Local, readable pre-flight. Overlap/bounds/locks mirror the merged planner's admission rules.</summary>
    public TemplateIssue[] Validate(int columns, int rows, DesktopSnapshot? snapshot = null)
    {
        var issues = new List<TemplateIssue>();
        void Error(string message) => issues.Add(new TemplateIssue("错误", message));
        void Warning(string message) => issues.Add(new TemplateIssue("警告", message));

        if (!PreferenceGuard.Identifier(TemplateId)) Error("模板标识需为字母或数字开头，最长80字符，且不能是点号。");
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 80) Error("模板名称需为1–80字符。");
        if (!Enum.IsDefined(Mode)) Error("模板模式无效。");
        if (columns <= 0 || rows <= 0) Error("网格尺寸无效，无法校验区域。");
        if (CategoryOrder.Count == 0) Error("类别顺序不能为空。");
        if (CategoryOrder.Count != CategoryOrder.Distinct(StringComparer.Ordinal).Count())
            Error("类别顺序中有重复类别。");
        foreach (var category in CategoryOrder)
            if (!PreferenceGuard.Identifier(category)) Error($"类别标识无效：{category}。");

        if (Regions.Count > 64) Error("最多64个区域。");
        foreach (var region in Regions)
        {
            if (!CategoryOrder.Contains(region.CategoryId, StringComparer.Ordinal))
                Error($"区域类别 {region.CategoryId} 不在类别顺序中。");
            if (region.Width <= 0 || region.Height <= 0) Error($"类别 {region.CategoryId} 的区域宽高必须大于0。");
            if (region.Col < 0 || region.Row < 0 || (long)region.Col + region.Width > columns || (long)region.Row + region.Height > rows)
                Error($"类别 {region.CategoryId} 的区域越界：({region.Col}, {region.Row}) {region.Width}×{region.Height} 超出 {columns}×{rows} 格点。");
        }
        foreach (var duplicate in Regions.GroupBy(r => r.CategoryId, StringComparer.Ordinal).Where(g => g.Count() > 1))
            Error($"类别 {duplicate.Key} 有多个区域；每个类别只能有一个矩形。");
        for (var a = 0; a < Regions.Count; a++)
            for (var b = a + 1; b < Regions.Count; b++)
                if (Overlaps(Regions[a], Regions[b]))
                    Error($"类别 {Regions[a].CategoryId} 与 {Regions[b].CategoryId} 的区域重叠。");

        if (LockedPersistentKeys.Count != LockedPersistentKeys.Distinct(StringComparer.Ordinal).Count())
            Error("锁定项有重复。");
        foreach (var key in LockedPersistentKeys)
        {
            if (string.IsNullOrWhiteSpace(key)) { Error("锁定项标识不能为空。"); continue; }
            if (snapshot is null) continue;
            var matches = snapshot.Items.Where(i => string.Equals(i.PersistentKey, key, StringComparison.Ordinal)).ToArray();
            if (matches.Length != 1) Error($"锁定项不在当前桌面中或身份不唯一。");
            else if (!matches[0].Movable) Warning($"锁定项 {matches[0].DisplayName} 本身已不可移动。");
        }
        foreach (var category in CategoryOrder.Where(c => RegionFor(c) is null))
            Warning($"类别 {category} 未设置区域；规划器会为其自动选择矩形。");
        return [.. issues];
    }

    private static bool Overlaps(Region first, Region second) =>
        first.Col < (long)second.Col + second.Width && second.Col < (long)first.Col + first.Width &&
        first.Row < (long)second.Row + second.Height && second.Row < (long)first.Row + first.Height;
}
