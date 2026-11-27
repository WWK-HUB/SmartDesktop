using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private async Task VerifyTodoAsync(string evidence, Action<bool, string> check, Func<Button, Task> click, DesktopPanelBoard board)
    {
        await click(_widgetButtons[WidgetKind.Todo].Primary);
        var card = board.WidgetCards.Single(item => item.Kind == WidgetKind.Todo);
        check(card.TodoSummary.Text == "暂无待办", "adding the todo widget renders an empty checklist");
        await click(_widgetButtons[WidgetKind.Todo].Primary);
        await click(WidgetFields.Children.OfType<Button>().Single());
        var taskPanel = (StackPanel)((Expander)WidgetFields.Children.OfType<StackPanel>().Single().Children[0]).Content;
        var titleField = taskPanel.Children.OfType<TextBox>().First();
        var attachmentField = taskPanel.Children.OfType<TextBox>().Last();
        var root = Directory.CreateDirectory(Path.Combine(evidence, $"todo-{Guid.NewGuid():N}")).FullName;
        titleField.Text = "提交文档";
        taskPanel.Children.OfType<DatePicker>().Single().SelectedDate = DateTime.Today.AddDays(-1);
        attachmentField.Text = Path.Combine(root, "missing.txt");
        await click(SaveWidgetButton);
        check(WidgetEditorHost.IsVisible && WidgetEditorStatus.Text.Contains("找不到"), "todo settings validate a new attachment");
        attachmentField.Text = Write(root, "作业.txt", "synthetic attachment");
        await click(SaveWidgetButton);
        var widget = _desktopPanels.Widgets.Single(item => item.Kind == WidgetKind.Todo);
        check(card.TodoTasks.Items.Count == 1 && widget.Tasks!.Single().Due == DateOnly.FromDateTime(DateTime.Today.AddDays(-1)),
            "the todo editor saves a task with an overdue date and attachment");
        var row = card.TodoTasks.Items[0];
        var toggle = new CheckBox { DataContext = row, IsChecked = true };
        var toggleMethod = typeof(DesktopWidgetCard).GetMethod("TodoCompleted_Click",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        toggleMethod!.Invoke(card, [toggle, new RoutedEventArgs()]);
        var saved = _desktopPanels.Widgets.Single(item => item.Id == widget.Id);
        check(card.TodoSummary.Text == "0 项待完成" && saved.Tasks!.Single().Completed,
            "checking off a task updates the widget and saves completion");
        var store = new DesktopPanelStore(root);
        store.SaveState(new(1, [], Widgets: [saved]));
        using var reopened = new DesktopPanels(this, root, nativeDesktop: false);
        reopened.Start();
        var restored = reopened.Widgets.Single().Tasks!.Single();
        check(restored is { Completed: true } && restored.Attachment == attachmentField.Text &&
            reopened.Board!.WidgetCards.Single().TodoSummary.Text == "0 项待完成",
            "restart restores completed todos and attachment paths");
    }
}
