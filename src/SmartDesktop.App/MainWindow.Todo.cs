using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace SmartDesktop.App;

public partial class MainWindow
{
    private sealed record TodoFields(DesktopTodo Original, Expander Row, TextBox Title, DatePicker Due, TextBox Attachment);

    private Func<DesktopWidget, DesktopWidget?> EditTodo(DesktopWidget widget)
    {
        var add = new Button
        {
            Content = "新增待办", HorizontalAlignment = HorizontalAlignment.Left,
            Style = (Style)FindResource("Primary"), Margin = new Thickness(0, 0, 0, 8)
        };
        var tasks = new StackPanel { Name = "TodoEditorRows" };
        var entries = new List<TodoFields>();
        WidgetFields.Children.Add(add);
        WidgetFields.Children.Add(tasks);
        foreach (var task in widget.Tasks ?? []) Insert(task, false);
        add.Click += (_, _) => Insert(new(Guid.NewGuid(), "", null, null), true);

        void Insert(DesktopTodo task, bool focus)
        {
            var title = new TextBox { Name = "TodoTitleInput", Text = task.Title, MaxLength = 80 };
            var due = new DatePicker
            {
                Name = "TodoDueInput", SelectedDate = task.Due?.ToDateTime(TimeOnly.MinValue),
                HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 155
            };
            var attachment = new TextBox { Name = "TodoAttachmentInput", Text = task.Attachment ?? "" };
            AutomationProperties.SetName(title, "待办名称");
            AutomationProperties.SetName(due, "截止日期");
            AutomationProperties.SetName(attachment, "附件的本机路径");
            var content = new StackPanel { Margin = new Thickness(2, 7, 2, 4) };
            foreach (var (label, control) in new (string, Control)[] { ("待办名称", title), ("截止日期", due), ("附件路径", attachment) })
            {
                content.Children.Add(new Label
                {
                    Content = label, Target = control, Foreground = (Brush)FindResource("Ink"),
                    Padding = new Thickness(0, 3, 0, 2)
                });
                content.Children.Add(control);
            }
            var actions = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            var file = new Button { Content = "选择文件" };
            file.Click += (_, _) =>
            {
                var picker = new OpenFileDialog { Title = "选择待办附件", CheckFileExists = true };
                if (picker.ShowDialog(this) == true) attachment.Text = picker.FileName;
            };
            var folder = new Button { Content = "选择文件夹" };
            folder.Click += (_, _) =>
            {
                var picker = new OpenFolderDialog { Title = "选择待办文件夹" };
                if (picker.ShowDialog(this) == true) attachment.Text = picker.FolderName;
            };
            var remove = new Button { Content = "删除待办" };
            actions.Children.Add(file);
            actions.Children.Add(folder);
            actions.Children.Add(remove);
            content.Children.Add(actions);
            var row = new Expander
            {
                Header = task.Title.Length == 0 ? "新待办" : task.Title, Content = content,
                IsExpanded = focus, Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(7), BorderThickness = new Thickness(1),
                BorderBrush = (Brush)FindResource("Line"), Foreground = (Brush)FindResource("Ink")
            };
            title.TextChanged += (_, _) => row.Header = title.Text.Trim() is { Length: > 0 } text ? text : "新待办";
            var entry = new TodoFields(task, row, title, due, attachment);
            entries.Add(entry);
            tasks.Children.Add(row);
            add.IsEnabled = entries.Count < DesktopTodo.Limit;
            remove.Click += (_, _) =>
            {
                entries.Remove(entry);
                tasks.Children.Remove(row);
                add.IsEnabled = true;
                add.Focus();
            };
            if (focus)
            {
                row.BringIntoView();
                title.Focus();
            }
        }

        return current =>
        {
            var done = (current.Tasks ?? []).ToDictionary(item => item.Id, item => item.Completed);
            var updated = new List<DesktopTodo>(entries.Count);
            foreach (var entry in entries)
            {
                var pathText = entry.Attachment.Text.Trim().Trim('"');
                var path = DesktopPanelStore.LocalPath(pathText);
                var item = entry.Original with
                {
                    Title = entry.Title.Text.Trim(),
                    Due = entry.Due.SelectedDate is { } date ? DateOnly.FromDateTime(date) : null,
                    Attachment = path,
                    Completed = done.GetValueOrDefault(entry.Original.Id)
                };
                if (!item.IsValid) return Invalid(entry, entry.Title, "请输入 1–80 个字符的待办名称。");
                if (pathText.Length != 0 && (path is null || !StringComparer.OrdinalIgnoreCase.Equals(path, entry.Original.Attachment) && !Path.Exists(path)))
                    return Invalid(entry, entry.Attachment, $"找不到「{item.Title}」的附件。请选择文件或文件夹。");
                updated.Add(item);
            }
            return current with { Tasks = [.. updated] };
        };

        DesktopWidget? Invalid(TodoFields entry, Control field, string message)
        {
            WidgetEditorStatus.Text = message;
            entry.Row.IsExpanded = true;
            field.BringIntoView();
            field.Focus();
            return null;
        }
    }
}
