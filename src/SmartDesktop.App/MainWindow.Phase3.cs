using System.Windows;
using System.Windows.Input;
using SmartDesktop.Application;

namespace SmartDesktop.App;

/// <summary>A-07/A-08: settings, rules, navigation consistency, keyboard access and focus behaviour.</summary>
public partial class MainWindow
{
    private void Settings_Click(object sender, RoutedEventArgs e) => Start(Workspace.ShowSettingsAsync);
    private void SaveSettings_Click(object sender, RoutedEventArgs e) => Start(Workspace.SaveSettingsAsync);
    private void AddRule_Click(object sender, RoutedEventArgs e) => Start(Workspace.AddRuleAsync);
    private void UpdateRule_Click(object sender, RoutedEventArgs e) => Start(Workspace.UpdateRuleAsync);
    private void RemoveRule_Click(object sender, RoutedEventArgs e) => Start(Workspace.RemoveRuleAsync);
    private void RemoveOverride_Click(object sender, RoutedEventArgs e) => Start(Workspace.RemoveOverrideAsync);
    private void ReloadPreferences_Click(object sender, RoutedEventArgs e) => Start(Workspace.ReloadPreferencesAsync);

    private void InitializeAdapterChrome()
    {
        AdapterBadge.Text = _mock is null ? "Native · 真实适配器" : "Mock · 合成数据";
        ScanButton.Content = _session.Mode == AdapterMode.Native ? "扫描 Windows 桌面(_S)" : "扫描演示桌面(_S)";
        FooterNote.Text = _mock is null
            ? "真实适配器：写入必须逐次确认 · 快照保存在本机数据目录"
            : "未读取或修改真实桌面 · 快照仅在内存";
        Title = _mock is null ? "SmartDesktop · 桌面图标整理（Native）" : "SmartDesktop · 桌面图标整理（Mock）";
    }

    /// <summary>Keeps every page starting at the top so a failure is never scrolled out of view.</summary>
    private void SyncScroll()
    {
        if (PageScroll is null) return;
        if (PageScroll.VerticalOffset > 0 && Workspace.Page != _lastPage) PageScroll.ScrollToTop();
        _lastPage = Workspace.Page;
    }

    private WorkspacePage _lastPage;

    /// <summary>Alt+1..7 jumps between pages; F5 rescans. Disabled targets are skipped, never silently retried.</summary>
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1 && e.KeyboardDevice.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            if (!e.IsRepeat) ShowGettingStarted();
            return;
        }
        if (e.KeyboardDevice.Modifiers == ModifierKeys.Alt)
        {
            e.Handled = DispatchPageShortcut(e.Key, e.SystemKey);
            return;
        }
        if (e.Key == Key.F5 && Workspace.CanScan)
        {
            e.Handled = true;
            Start(Workspace.ScanAsync);
        }
    }

    private bool DispatchPageShortcut(Key key, Key systemKey)
    {
        var action = (key == Key.System ? systemKey : key) switch
        {
            Key.D1 or Key.NumPad1 => (Func<Task>?)Workspace.ShowHomeAsync,
            Key.D2 or Key.NumPad2 => Workspace.CanClassify ? Workspace.ShowClassificationAsync : null,
            Key.D3 or Key.NumPad3 => CanReturnToAiDraft ? ReturnToAiDraftAsync : Workspace.CanClassify ? Workspace.ShowTemplatesAsync : null,
            Key.D4 or Key.NumPad4 => Workspace.CanPreview ? PreviewWithScenarioAsync : null,
            Key.D5 or Key.NumPad5 => Workspace.CanViewResult ? Workspace.ShowResultAsync : null,
            Key.D6 or Key.NumPad6 => Workspace.ShowHistoryAsync,
            Key.D7 or Key.NumPad7 => Workspace.ShowSettingsAsync,
            _ => null
        };
        if (action is null) return false;
        Start(action);
        return true;
    }
}
