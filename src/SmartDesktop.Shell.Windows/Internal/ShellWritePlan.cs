using SmartDesktop.Contracts;

namespace SmartDesktop.Shell.Windows;

/// <summary>一个真正需要写入的目标。</summary>
internal readonly record struct PlannedMove(string ItemId, Cell Target, IntPtr Pidl);

/// <summary>
/// 批量写入的纯逻辑：把「计划 + 源快照 + 当前 PIDL 映射」拆成
/// 「无需移动（Ok）」「缺失（Failed，不写）」「需要移动（分批）」三部分。
/// 抽出来是为了在没有 COM 的环境里测边界与分批行为。
/// </summary>
internal sealed class ShellWritePlan
{
    internal const int MaxBatchSize = 32;

    private ShellWritePlan(List<ShellWriteItemResult> prefilled, List<PlannedMove> moving)
    {
        Prefilled = prefilled;
        Moving = moving;
    }

    /// <summary>无需写入就能给出的结果（未变化 / 缺失）。</summary>
    internal IReadOnlyList<ShellWriteItemResult> Prefilled { get; }

    internal IReadOnlyList<PlannedMove> Moving { get; }

    internal bool HasMissing => Prefilled.Any(item => item.Status != ExecutionStatus.Ok);

    internal static ShellWritePlan Create(LayoutPlan plan, DesktopSnapshot source,
        IReadOnlyDictionary<string, IntPtr> pidls)
    {
        var prefilled = new List<ShellWriteItemResult>();
        var moving = new List<PlannedMove>();

        foreach (var target in plan.TargetCells)
        {
            var item = source.Items.FirstOrDefault(candidate => candidate.ItemId == target.ItemId);
            if (item is null)
            {
                prefilled.Add(new ShellWriteItemResult(target.ItemId, target.Cell, null, ExecutionStatus.Failed,
                    ErrorCodes.ShellWriteFailed));
                continue;
            }

            if (item.CurrentCell == target.Cell)
            {
                // 已经在对的格点：不产生写入，但仍要逐项报告。
                prefilled.Add(new ShellWriteItemResult(target.ItemId, target.Cell, item.CurrentCell,
                    ExecutionStatus.Ok, null));
                continue;
            }

            var key = item.PersistentKey;
            if (string.IsNullOrEmpty(key) || !pidls.TryGetValue(key, out var pidl) || pidl == IntPtr.Zero)
            {
                prefilled.Add(new ShellWriteItemResult(target.ItemId, target.Cell, null, ExecutionStatus.Failed,
                    ErrorCodes.ShellWriteFailed));
                continue;
            }

            moving.Add(new PlannedMove(target.ItemId, target.Cell, pidl));
        }

        return new ShellWritePlan(prefilled, moving);
    }

    /// <summary>按 32 项一批切开；批内一次 API 调用，批间失败隔离。</summary>
    internal static IReadOnlyList<PlannedMove[]> Chunk(IReadOnlyList<PlannedMove> moves)
    {
        if (moves.Count == 0)
        {
            return [];
        }

        var batches = new List<PlannedMove[]>((moves.Count + MaxBatchSize - 1) / MaxBatchSize);
        for (var start = 0; start < moves.Count; start += MaxBatchSize)
        {
            var count = Math.Min(MaxBatchSize, moves.Count - start);
            var batch = new PlannedMove[count];
            for (var index = 0; index < count; index++)
            {
                batch[index] = moves[start + index];
            }

            batches.Add(batch);
        }

        return batches;
    }

    /// <summary>按计划里 TargetCells 的顺序整理最终逐项结果，便于界面稳定展示。</summary>
    internal static ShellWriteItemResult[] Order(LayoutPlan plan, IEnumerable<ShellWriteItemResult> results)
    {
        var byId = results.ToDictionary(item => item.ItemId, StringComparer.Ordinal);
        return plan.TargetCells
            .Select(target => byId.TryGetValue(target.ItemId, out var result)
                ? result
                : new ShellWriteItemResult(target.ItemId, target.Cell, null, ExecutionStatus.Failed,
                    ErrorCodes.ShellWriteFailed))
            .ToArray();
    }
}
