using System.Windows;
using System.Windows.Automation.Peers;

namespace SmartDesktop.App;

public partial class GettingStartedWindow : Window
{
    private sealed record Step(string Title, string Body, string Hint);

    private static readonly Step[] Steps =
    [
        new("扫描桌面", "在「首页 · 扫描」查看图标和当前位置。桌面有变化时，点「扫描 Windows 桌面」刷新列表。",
            "扫描只读取图标位置和信息。"),
        new("选择整理方式", "普通整理：在「查看分类」检查分组，再到「模式与模板」选择模板并生成预览。",
            "智能整理：在「智能整理」配置地址、兼容协议、模型名称和密钥。阅读并同意数据授权后，输入要求并生成方案，检查分组后点「采纳并生成预览」。"),
        new("核对方案后再整理", "在「方案预览」比较图标的当前位置和目标位置。满意后点「确认整理」，并确认弹窗。",
            "想调整时，可以返回模板或智能方案。应用前会在本机保存整理前的布局。"),
        new("从历史恢复布局", "打开「历史与恢复」，选中一条整理前记录，点「预览所选恢复」。核对位置后，再点「确认恢复」。",
            "随时点主窗口右上角「新手教程」或按 F1 重看。")
    ];

    private readonly bool _firstLaunch;
    private int _stepIndex;

    public GettingStartedWindow(bool firstLaunch)
    {
        _firstLaunch = firstLaunch;
        InitializeComponent();
        DismissButton.Content = firstLaunch ? "跳过" : "关闭";
        ShowStep();
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_stepIndex == Steps.Length - 1)
        {
            DialogResult = true;
            return;
        }
        _stepIndex++;
        ShowStep();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        _stepIndex--;
        ShowStep();
        if (!BackButton.IsEnabled) NextButton.Focus();
    }

    private void ShowStep()
    {
        var step = Steps[_stepIndex];
        StepCounter.Text = $"第 {_stepIndex + 1} 步，共 {Steps.Length} 步";
        StepTitle.Text = step.Title;
        StepBody.Text = step.Body;
        StepHint.Text = step.Hint;
        BackButton.IsEnabled = _stepIndex > 0;
        NextButton.Content = _stepIndex < Steps.Length - 1 ? "下一步" : _firstLaunch ? "开始使用" : "完成";
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(StepTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
