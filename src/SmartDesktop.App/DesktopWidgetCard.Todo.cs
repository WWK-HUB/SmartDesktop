using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SmartDesktop.App;

internal partial class DesktopWidgetCard
{
    private sealed record TodoRow(DesktopTodo Task, DateOnly Today)
    {
        public bool Overdue => !Task.Completed && Task.Due < Today;
        public string? DateText => Task.Due is not { } date ? null :
            (Overdue ? "逾期 " : date == Today ? "今天 " : "截止 ") + date.ToString("M月d日", Chinese);
        public string OpenLabel => "打开附件 · " + Task.Title;
    }

    private (DesktopTodo[]? Tasks, DateOnly Today)? _lastTodo;

    private void RenderTodo(DateOnly today)
    {
        if (_lastTodo == (_widget.Tasks, today)) return;
        _lastTodo = (_widget.Tasks, today);
        var tasks = _widget.Tasks ?? [];
        TodoSummary.Text = tasks.Length == 0 ? "暂无待办" : $"{tasks.Count(item => !item.Completed)} 项待完成";
        TodoTasks.ItemsSource = tasks.Select(task => new TodoRow(task, today)).ToArray();
    }

    private void TodoCompleted_Click(object sender, RoutedEventArgs e)
    {
        if (_owner is null || sender is not CheckBox { DataContext: TodoRow row } box) return;
        var focus = box.IsKeyboardFocused;
        var tasks = (_widget.Tasks ?? []).Select(item => item.Id == row.Task.Id
            ? item with { Completed = box.IsChecked == true } : item).ToArray();
        var error = _owner.PutWidget(_widget with { Tasks = tasks });
        SetError(error);
        if (error is not null) box.SetCurrentValue(CheckBox.IsCheckedProperty, row.Task.Completed);
        else if (focus)
        {
            var index = Array.FindIndex(tasks, task => task.Id == row.Task.Id);
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (IsInViewport && TodoTasks.ItemContainerGenerator.ContainerFromIndex(index) is ContentPresenter presenter &&
                    TodoTasks.ItemTemplate.FindName("CompleteTask", presenter) is CheckBox replacement) replacement.Focus();
            });
        }
    }

    private void TodoAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (_owner is null || sender is not Button { DataContext: TodoRow { Task.Attachment: { } path } }) return;
        if (!Path.Exists(path)) { SetError("找不到附件。可在待办设置里更新路径。"); return; }
        if (!_owner.UseShellIcons) { SetError("演示模式 · 打开待办附件"); return; }
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            SetError(null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        { SetError("无法打开附件。请检查文件权限和默认打开方式。"); }
    }
}
