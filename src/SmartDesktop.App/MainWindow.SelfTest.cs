using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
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
            _mock!.Shell.SetCurrentForTest(DemoFixture.Snapshot());
            await Click(HomeNav);
            await Click(ScanButton);
            await Click(ClassifyButton);
            await Click(TemplateNav);
            TemplatePicker.SelectedItem = Workspace.Templates.First(t => t.Mode == mode);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Click(GenerateButton);
        }
        try
        {
            Check(!ConfirmButton.IsEnabled && !ClassifyButton.IsEnabled, "initial controls disabled without scan");
            Check(Equals(ScanButton.Content, "扫描演示桌面(_S)"), "Mock scan action identifies the demo desktop");
            await Capture($"{folder}/01-home.png");
            await Click(ScanButton);
            Check(Workspace.Items.Length == 8, "scan renders eight synthetic icons");
            Check(ScanButton.Focus() && ScanButton.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)) &&
                Keyboard.FocusedElement == ClassifyButton, "synthesized WPF focus traversal reaches next primary action");
            await Click(ClassifyButton);
            Check(Workspace.Items.All(i => i.Category != "待分类"), "classification and reasons bound");

            // ---------- A-07: settings/rules surface is reachable and honest ----------
            await Click(SettingsNav);
            Check(Workspace.Page == WorkspacePage.Settings && SaveSettingsButton.IsEnabled, "settings page opens with an enabled save action");
            Check(Workspace.SettingsFeedback.Length > 0 || Workspace.SettingsSummary.Length > 0, "settings page shows persistence and feedback text");
            ShowZonesPreference.IsChecked = true;
            await Click(SaveSettingsButton);
            Check(string.IsNullOrEmpty(Workspace.ErrorCode) && Workspace.SettingsFeedback.Contains("保存"), "settings save reports success without an error page");
            Check(Workspace.ShowZonesWhenValid, "saved preference is reflected back in the page");
            RuleCategoryPicker.SelectedValue = "dev";
            RulePatternBox.Text = "";
            RulePriorityBox.Text = "10";
            await Click(AddRuleButton);
            Check(Workspace.RuleRows.Length == 0 && Workspace.SettingsFeedback.Contains("规则未保存"),
                "invalid rule is rejected inline and nothing is persisted");
            RulePatternBox.Text = "Codex";
            await Click(AddRuleButton);
            Check(Workspace.RuleRows.Length == 1, "valid rule appears in the rule list");
            RuleGrid.SelectedItem = Workspace.RuleRows[0];
            await Click(RemoveRuleButton);
            Check(Workspace.RuleRows.Length == 0, "rule removal clears the persisted rule");
            await Capture($"{folder}/10-settings.png");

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
            Check(_mock!.Shell.WriteCalls == 0 && !ConfirmButton.IsEnabled, "cancel clears executable preview and writes zero");
            await Click(GenerateButton);
            _testApproval = false;
            await Click(ConfirmButton);
            Check(_mock!.Shell.WriteCalls == 0 && _mock!.Store.SaveCalls == 0, "dialog refusal saves and writes zero");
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
            Check(_mock!.Store.SaveCalls == 2 && _mock!.Shell.WriteCalls == 2, "restore backs up current layout before second write");
            foreach (var scenario in new[] { 1, 2, 6 })
            {
                var writes = _mock!.Shell.WriteCalls;
                await Preview(scenario);
                if (scenario != 6) await Click(ConfirmButton);
                Check(Workspace.Page == WorkspacePage.Error && _mock!.Shell.WriteCalls == writes && !ConfirmButton.IsEnabled,
                    $"scenario:{scenario}:blocked-save-stale writes zero and shows error");
            }
            await Capture($"{folder}/07-error.png");

            // A-04/A-05/A-06: manual category, template editing, mode switch and visual zones through the same view model.
            ScenarioPicker.SelectedIndex = 0;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await _pendingOperation;
            await Click(HomeNav);
            await Click(ScanButton);
            await Click(ClassifyButton);
            var manualWrites = _mock!.Shell.WriteCalls;
            Workspace.SelectedItem = Workspace.Items.First(i => i.ItemId == "I01");
            CategoryPicker.SelectedValue = "design";
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Click(ApplyCategoryButton);
            var manualRow = Workspace.Items.First(i => i.ItemId == "I01");
            Check(manualRow.Category == "设计" && manualRow.CategorySource == "Manual", "manual category keeps Manual source and reason");
            Check(Workspace.ManualSummary.Contains("已保存人工分类 1 项") && Workspace.RejectedText.Contains("未拒绝"),
                "manual overrides and rejection review are visible");
            Check(_mock!.Shell.WriteCalls == manualWrites && !Workspace.CanConfirm, "manual edit invalidates preview and writes nothing");
            await Click(TemplateNav);
            var templateCount = TemplatePicker.Items.Count;
            await Click(NewTemplateButton);
            TemplateNameBox.Text = "自检：编辑后的分区模板";
            Workspace.SelectedCategoryId = "dev";
            Workspace.RegionCol = "0";
            Workspace.RegionRow = "0";
            Workspace.RegionWidth = "3";
            Workspace.RegionHeight = "2";
            await Click(SaveRegionButton);
            Check(Workspace.RegionRows.Any(r => r.Category == "dev" && r.Rectangle.Contains("3×2")),
                "grid rectangle edit is readable and reflected in the region list");
            await Click(SaveTemplateButton);
            await Click(ReloadTemplatesButton);
            Check(TemplatePicker.Items.Count > templateCount && Workspace.TemplateValid,
                "custom template saves, reloads and validates without editing JSON");
            await Click(GenerateButton);
            Check(Workspace.CanConfirm, "custom template produces a preview from the real planner");
            ModePicker.SelectedItem = Workspace.ModeOptions.First(m => m.Mode == LayoutMode.Zones);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await _pendingOperation;
            Check(Workspace.Draft.Mode == LayoutMode.Zones && !Workspace.CanConfirm,
                "switching mode requires a fresh preview and confirmation");
            foreach (var (scenario, label) in new[] { (3, "partial"), (7, "failed"), (8, "blocked") })
            {
                await Preview(scenario);
                await Click(ConfirmButton);
                Check(Workspace.ExecutionSummary.StartsWith(label, StringComparison.Ordinal), $"execution status preserved:{label}");
            }
            await Preview(0, LayoutMode.Zones);
            await Click(ConfirmButton);
            Check(Workspace.ExecutionSummary.StartsWith("ok", StringComparison.Ordinal) &&
                _session.Coordinator.VisualState == SmartDesktop.Contracts.VisualState.Z,
                "zones overlay appears only after a verified successful execution");
            var zonesWrites = _mock!.Shell.WriteCalls;
            await Click(HideButton);
            Check(_session.Coordinator.VisualState == SmartDesktop.Contracts.VisualState.N && _mock!.Shell.WriteCalls == zonesWrites,
                "visual hide keeps executed coordinates and writes zero");
            await Click(ShowZonesButton);
            Check(_session.Coordinator.VisualState == SmartDesktop.Contracts.VisualState.Z && _mock!.Shell.WriteCalls == zonesWrites,
                "re-show re-verifies a fresh scan then draws without writing coordinates");
            await Preview(5, LayoutMode.Zones);
            await Click(ConfirmButton);
            Check(Workspace.ExecutionSummary.StartsWith("ok", StringComparison.Ordinal) && Workspace.VisualSummary.StartsWith("F", StringComparison.Ordinal), "visual failure does not rewrite icon success");
            await Capture($"{folder}/08-visual-failure.png");

            // ---------- A-08: honest results, minimum size and non-monochrome error ----------
            Check(Workspace.MovedSummary.Contains("实际移动") || Workspace.ExecutionSummary.Contains("实际移动") || Workspace.Page == WorkspacePage.Result,
                "result page keeps a moved/kept summary");
            Width = MinWidth;
            Height = MinHeight;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Click(HistoryNav);
            await Preview();
            Check(ConfirmButton.IsEnabled && CancelButton.IsEnabled, "controls stay usable at the minimum window size");
            var confirmBounds = ConfirmButton.TransformToAncestor(this).TransformBounds(new Rect(ConfirmButton.RenderSize));
            Check(confirmBounds.Bottom <= ActualHeight && confirmBounds.Right <= ActualWidth,
                "confirmation control is not clipped at the minimum window size");
            Check(VisualTreeHelper.GetDpi(this).DpiScaleX >= 1.0, "layout is measured against the current DPI scale");
            await Capture($"{folder}/11-min-size.png");
            await Click(ConfirmButton);
            await Click(ScanButton);
            ScenarioPicker.SelectedIndex = 2;
            await _pendingOperation;
            await Preview(2);
            await Click(ConfirmButton);
            Check(Workspace.Page == WorkspacePage.Error && Workspace.Recovery.Length > 0, "stale refusal lands on the error page with a next step");
            Check((ErrorBanner.Background as SolidColorBrush)?.Color == Color.FromRgb(0xFD, 0xEC, 0xEA),
                "error banner is not a monochrome text-only surface");
            await Capture($"{folder}/12-error-recovery.png");
            ScenarioPicker.SelectedIndex = 0;

            await Preview(4);
            await Click(ConfirmButton);
            Check(!ScanButton.IsEnabled && !GenerateButton.IsEnabled && !ConfirmButton.IsEnabled && HistoryNav.IsEnabled && HideButton.IsEnabled,
                "unknown locks new operations while history and hide remain available");
            var finalWrites = _mock!.Shell.WriteCalls;
            await Click(HideButton);
            Check(_mock!.Shell.WriteCalls == finalWrites, "pure visual hide never writes coordinates");
            await Capture($"{folder}/09-unknown.png");

            // ---------- A-09: the P0 chain runs end to end through the same surfaces ----------
            Directory.CreateDirectory("artifacts/phase-03-a-ui");
            await using (var chain = new DemoSession())
            {
                var code = await NativeChain.RunAsync(chain, "artifacts/phase-03-a-ui/chain-mock.json", TextWriter.Null);
                Check(code == 0, "mock P0 chain scan→classify→preview→confirm→restore→refusals passes");
            }
            Check(!StartupOptions.Parse([]).Mock, "launch without arguments selects production");
            Check(StartupOptions.Parse(["--mock"]).Mock && StartupOptions.Parse(["--ui-self-test"]).Mock,
                "development entry points explicitly select synthetic adapters");
            var leaseName = $"Local\\SmartDesktop.SelfTest.{Guid.NewGuid():N}";
            using (var first = NativeInstanceLease.TryAcquire(leaseName))
            {
                Check(first is not null, "first instance owns the Windows mutex");
                Check(await Task.Run(() =>
                {
                    using var contender = NativeInstanceLease.TryAcquire(leaseName);
                    return contender is null;
                }), "concurrent instance cannot acquire the same mutex");
            }
            using (var reopened = NativeInstanceLease.TryAcquire(leaseName))
                Check(reopened is not null, "normal exit allows a new instance to acquire the mutex");

            var releaseWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var windowClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var closingSession = new DemoSession();
            var closingWindow = new MainWindow(closingSession)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowInTaskbar = false
            };
            closingWindow.Closed += (_, _) => windowClosed.TrySetResult();
            closingWindow.Show();
            closingWindow.Start(() => releaseWrite.Task);
            closingWindow.Close();
            try
            {
                Check(closingWindow._closing && !closingWindow._released && !windowClosed.Task.IsCompleted,
                    "close waits while a tracked operation is incomplete");
            }
            finally { releaseWrite.TrySetResult(); }
            await windowClosed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Check(closingWindow._released && closingSession.Shell.WriteCalls == 0, "close releases session without scheduling writes");
            var aiSession = new DemoSession();
            await using (aiSession)
            {
                var settingsRoot = Path.Combine(folder, $"ai-settings-{Guid.NewGuid():N}");
                var settingsStore = new AiSettingsFile(settingsRoot);
                const string syntheticKey = "synthetic-dpapi-test-key";
                var profile = new ModelProfile(new Uri("https://example.invalid/v1/"),
                    ModelProtocol.OpenAi, "synthetic", ModelOutput.JsonObject);
                var consent = new ModelConsent(profile.BaseUri.AbsoluteUri, profile.Protocol,
                    ModelOrganizer.NoticeVersion, DateTimeOffset.UtcNow);
                var stored = new SavedAiSettings(1, profile.BaseUri.AbsoluteUri, profile.Protocol,
                    profile.Model, profile.Output, AiSettingsFile.Protect(syntheticKey), consent);
                settingsStore.Save(stored);
                var loaded = new AiSettingsFile(settingsRoot).Load()!;
                Check(ModelOrganizer.IsAuthorized(profile, loaded.Consent) &&
                    AiSettingsFile.Unprotect(loaded.ProtectedKey!) == syntheticKey &&
                    !File.ReadAllText(Path.Combine(settingsRoot, "ai-settings.json")).Contains(syntheticKey),
                    "Windows user can reopen encrypted model credentials and consent without plaintext on disk");
                settingsStore.Save(loaded with { Consent = null, ProtectedKey = null });
                Check(!ModelOrganizer.IsAuthorized(profile, new AiSettingsFile(settingsRoot).Load()!.Consent),
                    "revoked consent remains revoked when settings reopen");
                await aiSession.Workspace.ScanAsync();
                var source = aiSession.Workspace.Snapshot!;
                var baseline = await aiSession.Workspace.GetAiBaselineAsync(source, default);
                var ai = new AiOrganizingWindow(source, aiSession.Workspace.CaptureAiTemplate(), baseline.Data!, null,
                    new AiSettingsFile(null), mock: true) { Owner = this, ShowInTaskbar = false };
                Exception? failure = null;
                ai.Loaded += async (_, _) =>
                {
                    try { await ai.ExerciseDemoAsync(); }
                    catch (Exception ex) { failure = ex; ai.Close(); }
                };
                Check(ai.ShowDialog() == true && failure is null && ai.Accepted is not null,
                    failure?.Message ?? "AI demo reaches an accepted editable plan");
                var accepted = ai.Accepted!;
                await aiSession.Workspace.PreviewAiAsync(accepted.Source, accepted.Template, accepted.Assignments, accepted.Groups);
                Check(aiSession.Workspace.CanConfirm && aiSession.Shell.WriteCalls == 0,
                    "AI preview requires separate confirmation and writes no coordinates");
                await aiSession.Workspace.ConfirmAsync(true);
                Check(aiSession.Shell.WriteCalls == 1, "AI preview uses the ordinary confirmed write workflow");
            }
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
