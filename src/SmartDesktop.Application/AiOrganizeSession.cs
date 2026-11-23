using System.Text.RegularExpressions;
using SmartDesktop.Contracts;

namespace SmartDesktop.Application;

/// <summary>一次整理中单个批次的失败信息，用于只重试失败批次。</summary>
public sealed record AiBatchFailure(int Index, string Code, string Message);

/// <summary>用户需求中可确定的硬约束，以及模型方案与之的偏差。</summary>
public sealed record AiConstraintReport(int? ExpectedGroups, string[] Deviations)
{
    public bool Clean => Deviations.Length == 0;
}

/// <summary>整理结果：已成功的分组与归属，加上失败范围与约束偏差。</summary>
public sealed record AiOrganizeResult(AiGroup[] Groups, AiAssignment[] Assignments, string[] Unresolved,
    AiBatchFailure[] Failures, int CompletedBatches, int TotalBatches, AiConstraintReport Constraints)
{
    public bool AnySuccess => CompletedBatches > 0;
    public bool Complete => Failures.Length == 0 && CompletedBatches == TotalBatches;
    public int[] FailedBatches => Failures.Select(f => f.Index).ToArray();
}

/// <summary>
/// 分批调用模型并把结果合并成一份可编辑草稿。跨批沿用同一套分区名称与组 ID；
/// 后续批次失败时保留已成功的建议，并只暴露失败批次供单独重试。
/// 本类型不依赖 WPF，可独立测试。
/// </summary>
public sealed class AiOrganizeSession(IAiOrganizer organizer, AiRequest request)
{
    public const int BatchSize = ModelOrganizer.MaxIcons;

    private readonly List<AiGroup> _groups = [];
    private readonly Dictionary<string, string> _byLabel = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _byKey = new(StringComparer.Ordinal);
    private readonly List<AiAssignment> _assignments = [];
    private readonly List<string> _unresolved = [];
    private readonly Dictionary<int, AiBatchFailure> _failures = [];
    private readonly HashSet<int> _completed = [];

    public AiRequest Request { get; } = request;
    public int Batches => Math.Max(1, (Request.Icons.Length + BatchSize - 1) / BatchSize);

    public AiGroup[] Groups => _groups.ToArray();
    public AiAssignment[] Assignments => _assignments.ToArray();
    public string[] Unresolved => _unresolved.ToArray();

    /// <summary>按成功批次重建结果；<paramref name="indices"/> 为空表示跑全部批次。</summary>
    public async Task<AiOrganizeResult> RunAsync(ModelProfile profile, string? key, ModelConsent? consent,
        int[]? indices, CancellationToken ct, Action<int, int>? onBatch = null)
    {
        var targets = indices ?? Enumerable.Range(0, Batches).ToArray();
        foreach (var index in targets.Order())
        {
            ct.ThrowIfCancellationRequested();
            if (index < 0 || index >= Batches) continue;
            onBatch?.Invoke(index, Batches);
            var slice = Request.Icons.Skip(index * BatchSize).Take(BatchSize).ToArray();
            var current = Request with
            {
                Icons = slice,
                Groups = _groups.Concat(Request.Groups).DistinctBy(g => g.Key).Take(ModelOrganizer.MaxGroups).ToArray()
            };
            var response = await organizer.AnalyzeAsync(profile, key, consent, current, ct);
            ct.ThrowIfCancellationRequested();
            if (!response.Ok)
            {
                _failures[index] = new AiBatchFailure(index, response.Code, response.Message);
                _completed.Remove(index);
                continue;
            }
            _failures.Remove(index);
            Absorb(response.Data!, slice);
            _completed.Add(index);
        }
        return Build();
    }

    /// <summary>合并一批已校验的模型输出，把批内组名映射到全局组 ID。</summary>
    private void Absorb(AiDraft draft, AiIcon[] slice)
    {
        var local = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in draft.Groups)
        {
            var label = group.Label.Trim();
            if (!_byLabel.TryGetValue(label, out var canonicalKey))
            {
                canonicalKey = _byKey.ContainsKey(group.Key) || _byLabel.ContainsKey(label)
                    ? "ai-" + Guid.NewGuid().ToString("N") : group.Key;
                var canonical = new AiGroup(canonicalKey, label, AiAnchor.Any);
                _groups.Add(canonical);
                _byLabel[label] = canonicalKey;
                _byKey[canonicalKey] = label;
            }
            local[group.Key] = canonicalKey;
        }
        var refs = slice.Select(i => i.Ref).ToHashSet(StringComparer.Ordinal);
        _assignments.RemoveAll(a => refs.Contains(a.Ref));
        _unresolved.RemoveAll(refs.Contains);
        foreach (var assignment in draft.Assignments)
            if (local.TryGetValue(assignment.Group, out var canonical))
                _assignments.Add(assignment with { Group = canonical });
        _unresolved.AddRange(draft.Unresolved);
    }

    private AiOrganizeResult Build() => new(_groups.ToArray(), _assignments.ToArray(), _unresolved.ToArray(),
        _failures.Values.OrderBy(f => f.Index).ToArray(), _completed.Count, Batches,
        AiConstraints.Inspect(Request, _groups.ToArray(), _assignments.ToArray()));
}

/// <summary>从用户需求提取可确定的分区数量与保留要求，并核对方案偏差。</summary>
public static partial class AiConstraints
{
    // 「3 个分区」「四个分区卡片」「2 组」都算明确数量；单独的「3 个文件」不算。
    [GeneratedRegex(@"(\d+|[一二两三四五六七八九十]+)\s*(?:个\s*(?:分区|分区卡片|卡片|组)|组)")]
    private static partial Regex GroupCount();

    [GeneratedRegex(@"(?:保留|保持|不要动|留在原位|不动)[^。；;，,]{0,10}?[「“\""']([^」”\""']{1,40})[」”\""']")]
    private static partial Regex Pinned();

    private static readonly Dictionary<char, int> Digits = new()
    {
        ['一'] = 1, ['两'] = 2, ['二'] = 2, ['三'] = 3, ['四'] = 4, ['五'] = 5,
        ['六'] = 6, ['七'] = 7, ['八'] = 8, ['九'] = 9
    };

    /// <summary>解析出「恰好 N 个分区」这类明确数量；无法确定时返回 null，不猜测。</summary>
    public static int? ExpectedGroupCount(string intent)
    {
        foreach (Match match in GroupCount().Matches(intent))
        {
            var text = match.Groups[1].Value;
            if (int.TryParse(text, out var number) && number is > 0 and <= ModelOrganizer.MaxGroups)
                return number;
            if (ChineseNumber(text) is { } chinese && chinese is > 0 and <= ModelOrganizer.MaxGroups)
                return chinese;
        }
        return null;
    }

    /// <summary>把「十二」「二十」「二十三」这类中文数词转成数值；不认识的写法返回 null。</summary>
    private static int? ChineseNumber(string text)
    {
        if (text.Length == 0) return null;
        if (text == "十") return 10;
        var ten = text.IndexOf('十');
        if (ten < 0) return text.Length == 1 && Digits.TryGetValue(text[0], out var single) ? single : null;
        // 「十X」十位缺省为 1；「X十Y」十位是 X、个位是 Y；「X十」个位为 0。
        var high = ten == 0 ? 1 : Digits.GetValueOrDefault(text[0], 0);
        if (high == 0) return null;
        if (ten == text.Length - 1) return high * 10;
        var low = Digits.GetValueOrDefault(text[^1], -1);
        return low < 0 ? null : high * 10 + low;
    }

    /// <summary>需求中明确要求保留的项目名称。</summary>
    public static string[] PinnedNames(string intent) =>
        Pinned().Matches(intent).Select(m => m.Groups[1].Value.Trim())
            .Where(name => name.Length != 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>核对方案与硬约束的偏差。偏差只提示，不阻断用户确认。</summary>
    public static AiConstraintReport Inspect(AiRequest request, AiGroup[]? groups = null,
        AiAssignment[]? assignments = null)
    {
        var expected = ExpectedGroupCount(request.Intent);
        var deviations = new List<string>();
        var actual = groups?.Length ?? 0;
        if (expected is { } declared && actual != declared)
            deviations.Add($"你要求 {declared} 个分区，模型给出 {actual} 个。可手动增删分区后再确认。");
        var pinned = PinnedNames(request.Intent);
        if (pinned.Length != 0)
        {
            // 「保留 X 不动」= X 那一块图标不应被并入任何分区；未被采纳（仍留在桌面）才算守住。
            var byRef = request.Icons.ToDictionary(i => i.Ref, i => i.Name, StringComparer.Ordinal);
            var moved = (assignments ?? [])
                .Where(a => byRef.TryGetValue(a.Ref, out var name) &&
                    pinned.Any(p => name.Contains(p, StringComparison.OrdinalIgnoreCase)))
                .Select(a => byRef[a.Ref]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (moved.Length != 0)
                deviations.Add($"你要求保留 {string.Join("、", pinned)}，但方案把 {string.Join("、", moved)} 加入了分区。可手动把它们移出分区后再确认。");
        }
        return new AiConstraintReport(expected, deviations.ToArray());
    }
}
