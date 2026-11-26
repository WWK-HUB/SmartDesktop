using System.ComponentModel;
using System.IO;

namespace SmartDesktop.App;

internal sealed partial class DesktopPanels
{
    internal DesktopWeather Weather { get; }
    internal DesktopWidget[] Widgets => _archive.Widgets;
    internal Guid[] BoardOrder => _archive.BoardOrder;

    internal string? PutWidget(DesktopWidget widget)
    {
        if (!widget.IsValid || _panels.Any(panel => panel.Id == widget.Id) ||
            Widgets.Any(item => item.Id == widget.Id && item.Kind != widget.Kind)) return "请检查小组件设置。";
        var existing = Widgets.FirstOrDefault(item => item.Kind == widget.Kind);
        if (existing is not null && existing.Id != widget.Id) return "该小组件已添加。";
        if (existing == widget) return null;
        var updated = existing is null ? [.. Widgets, widget] : Widgets.Select(item => item.Id == widget.Id ? widget : item).ToArray();
        var error = SaveBoard(updated, BoardOrder);
        if (error is null && existing is null) _board?.Reveal(widget.Id);
        return error;
    }

    internal string? RemoveWidget(Guid id) => SaveBoard([.. Widgets.Where(widget => widget.Id != id)], BoardOrder);

    internal void OpenWidgetSettings(Guid id)
    {
        if (Widgets.FirstOrDefault(widget => widget.Id == id) is not { } widget) return;
        OpenManager();
        _manager.EditWidget(widget.Kind);
    }

    internal void MoveCard(IDesktopBoardCard card, int offset)
    {
        var order = BoardOrder;
        var from = Array.IndexOf(order, card.CardId);
        var to = from + offset;
        if (from >= 0 && to >= 0 && to < order.Length && InsertCard(card, order[to], offset > 0))
            _board?.Reveal(card.CardId);
    }

    internal bool InsertCard(IDesktopBoardCard source, Guid target, bool after)
    {
        var order = BoardOrder;
        if (!order.Contains(source.CardId) || target == source.CardId) return false;
        var reordered = order.Where(id => id != source.CardId).ToList();
        var index = reordered.IndexOf(target);
        if (index < 0) return false;
        reordered.Insert(after ? index + 1 : index, source.CardId);
        if (order.SequenceEqual(reordered) || SaveBoard(Widgets, [.. reordered]) is not { } error) return true;
        if (source is DesktopPanelCard panel) panel.SetStatus(error);
        else if (source is DesktopWidgetCard widget) widget.SetError(error);
        return false;
    }

    private string? SaveBoard(DesktopWidget[] widgets, Guid[] order)
    {
        if (_invalidStore) return "分区存储暂不可用，请先恢复未完成的收纳操作。";
        DesktopPanel[] panels;
        try { panels = _archive.SaveBoard(widgets, order); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return "无法保存桌面布局，请检查本机数据目录后重试。";
        }
        if (!_panels.SequenceEqual(panels)) Revision++;
        _panels = panels;
        RefreshBoard();
        Changed?.Invoke();
        return null;
    }
}
