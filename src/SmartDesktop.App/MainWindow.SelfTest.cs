using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using SmartDesktop.Application;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.App;

public partial class MainWindow
{
    /// <summary>Offscreen WPF routed-control checks on synthetic data; not user/G1/G2/G3 acceptance.</summary>
    private async Task RunUiSelfTest()
    {
        const string folder = "artifacts/phase-01-a-ui";
        Directory.CreateDirectory(folder);
        var bindingErrors = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var checks = new List<string>();
        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            checks.Add(name);
        }
        async Task Click(Button button)
        {
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Check(button.IsEnabled, $"enabled:{button.Name}");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await _pendingOperation;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }
        async Task Preview(int scenario = 0, LayoutMode mode = LayoutMode.Native)
        {
            ScenarioPicker.SelectedIndex = scenario;
            await _pendingOperation;
            _session.Shell.SetCurrentForTest(DemoFixture.Snapshot());
            await Click(HomeNav);
            await Click(ScanButton);
            await Click(ClassifyButton);
            await Click(TemplateNav);
            TemplatePicker.SelectedIndex = mode == LayoutMode.Native ? 0 : 1;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Click(GenerateButton);
        }
        try
        {
            Check(!ConfirmButton.IsEnabled && !ClassifyButton.IsEnabled, "initial controls disabled without scan");
            await Capture($"{folder}/01-home.png");
            await Click(ScanButton);
            Check(Workspace.Items.Length == 8, "scan renders eight synthetic icons");
            Check(ScanButton.Focus() && ScanButton.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)) &&
                Keyboard.FocusedElement == ClassifyButton, "synthesized WPF focus traversal reaches next primary action");
            await Click(ClassifyButton);
            Check(Workspace.Items.All(i => i.Category != "待分类"), "classification and reasons bound");
            await Capture($"{folder}/02-classification.png");
            await Click(TemplateNav);
            Check(TemplatePicker.Items.Count == 2, "Native and Zones fixture variants available");
            await Capture($"{folder}/03-template.png");
            await Click(GenerateButton);
            Check(Workspace.CanConfirm && Workspace.PlanSummary.Contains("拟移动 7 项"), "valid preview counts seven changed icons");
            Check(ConfirmButton.FocusVisualStyle is not null && ScanButton.Focusable && KeyboardNavigation.GetIsTabStop(ScanButton), "primary controls have keyboard focus affordances");
            await Capture($"{folder}/04-preview.png");
            Width = 1040; Height = 760;
            await Capture($"{folder}/04-preview-minimum.png");
            var confirmPosition = ConfirmButton.TransformToAncestor((System.Windows.Media.Visual)Content).Transform(new System.Windows.Point());
            Check(confirmPosition.Y >= 0 && confirmPosition.Y + ConfirmButton.ActualHeight <= ((FrameworkElement)Content).ActualHeight,
                "confirmation action stays inside the minimum window without scrolling");
            Width = 1220; Height = 900;
            await Click(CancelButton);
            Check(_session.Shell.WriteCalls == 0 && !ConfirmButton.IsEnabled, "cancel clears executable preview and writes zero");
            await Click(GenerateButton);
            _testApproval = false;
            await Click(ConfirmButton);
            Check(_session.Shell.WriteCalls == 0 && _session.Store.SaveCalls == 0, "dialog refusal saves and writes zero");
            _testApproval = true;
            await Click(GenerateButton);
            await Click(ConfirmButton);
            Check(Workspace.Page == WorkspacePage.Result && ExecutionGrid.Items.Count == 8, "normal execution renders all item reports");
            await Capture($"{folder}/05-result.png");
            await Click(HistoryNav);
            Check(HistoryGrid.Items.Count == 1 && !RestoreButton.IsEnabled, "history requires explicit record selection");
            HistoryGrid.SelectedIndex = 0;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Capture($"{folder}/06-history.png");
            await Click(RestoreButton);
            Check(Workspace.State == AppState.Restoring && Workspace.ConfirmLabel.Contains("恢复"), "restore preview distinguished from arrange");
            await Click(ConfirmButton);
            Check(_session.Store.SaveCalls == 2 && _session.Shell.WriteCalls == 2, "restore backs up current layout before second write");
            foreach (var scenario in new[] { 1, 2, 6 })
            {
                var writes = _session.Shell.WriteCalls;
                await Preview(scenario);
                if (scenario != 6) await Click(ConfirmButton);
                Check(Workspace.Page == WorkspacePage.Error && _session.Shell.WriteCalls == writes && !ConfirmButton.IsEnabled,
                    $"scenario:{scenario}:blocked-save-stale writes zero and shows error");
            }
            await Capture($"{folder}/07-error.png");
            foreach (var (scenario, label) in new[] { (3, "partial"), (7, "failed"), (8, "blocked") })
            {
                await Preview(scenario);
                await Click(ConfirmButton);
                Check(Workspace.ExecutionSummary.StartsWith(label, StringComparison.Ordinal), $"execution status preserved:{label}");
            }
            await Preview(5, LayoutMode.Zones);
            await Click(ConfirmButton);
            Check(Workspace.ExecutionSummary.StartsWith("ok", StringComparison.Ordinal) && Workspace.VisualSummary.StartsWith("F", StringComparison.Ordinal), "visual failure does not rewrite icon success");
            await Capture($"{folder}/08-visual-failure.png");
            await Preview(4);
            await Click(ConfirmButton);
            Check(!ScanButton.IsEnabled && !GenerateButton.IsEnabled && !ConfirmButton.IsEnabled && HistoryNav.IsEnabled && HideButton.IsEnabled,
                "unknown locks new operations while history and hide remain available");
            var finalWrites = _session.Shell.WriteCalls;
            await Click(HideButton);
            Check(_session.Shell.WriteCalls == finalWrites, "pure visual hide never writes coordinates");
            await Capture($"{folder}/09-unknown.png");
            Check(bindingErrors.Messages.Count == 0, "no WPF binding errors");
            File.WriteAllText($"{folder}/report.json", JsonSerializer.Serialize(new
            {
                evidence = "Offscreen WPF routed controls and bindings; Mock only; not physical keyboard, real desktop gates or human review",
                passed = checks.Count, checks, bindingErrors = bindingErrors.Messages,
                runtime = Environment.Version.ToString(), capturedAtUtc = DateTimeOffset.UtcNow
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors); }
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
}
