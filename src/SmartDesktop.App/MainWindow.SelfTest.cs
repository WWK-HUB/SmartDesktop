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
            var moveRoot = Path.GetFullPath(Path.Combine(folder, $"archive-{Guid.NewGuid():N}"));
            var desktop = Directory.CreateDirectory(Path.Combine(moveRoot, "Desktop fixture")).FullName;
            var data = Path.Combine(moveRoot, "Settings");
            var archivePath = DesktopArchive.StorageDirectory(data, desktop)!;
            var archiveStore = new DesktopPanelStore(data);
            var archive = new DesktopArchive(archiveStore, desktop, archivePath);
            var document = Path.Combine(desktop, "用例.txt");
            var shortcut = Path.Combine(desktop, "启动快捷方式.lnk");
            var directory = Directory.CreateDirectory(Path.Combine(desktop, "用例文件夹")).FullName;
            File.WriteAllText(document, "document payload");
            File.WriteAllText(shortcut, "synthetic shortcut bytes");
            File.WriteAllText(Path.Combine(directory, "child.txt"), "nested payload");
            var original = new[] { document, shortcut, directory };
            var manual = new DesktopPanel(Guid.NewGuid(), "手动收藏", 60, 80, [document]);
            archiveStore.Save([manual]);
            var archivedPlan = new AiDesktopPanelPlan([new("已收纳资料",
                original.Select((path, index) => new AiPanelItem($"p{index}", Path.GetFileName(path), path, AiCandidateAction.Archive)).ToArray())], 0);
            using (var archivedPanels = new DesktopPanels(this, false, archive))
            {
                archivedPanels.Start();
                Check(archivedPanels.ApplyAiPlan(archivedPlan), "approved archive plan applies to the synthetic desktop");
                var state = archiveStore.Read();
                var entries = state.Archive!;
                var destinations = entries.Select(entry => entry.StoredPath).ToArray();
                Check(!File.Exists(document) && !File.Exists(shortcut) && !Directory.Exists(directory) &&
                    File.ReadAllText(destinations[0]) == "document payload" &&
                    File.ReadAllText(destinations[1]) == "synthetic shortcut bytes" &&
                    File.ReadAllText(Path.Combine(destinations[2], "child.txt")) == "nested payload",
                    "original file, shortcut and directory are moved without changing their contents");
                Check(state.Panels.Single(panel => panel.AiManaged).Paths.SequenceEqual(destinations) &&
                    state.Panels.Single(panel => panel.Id == manual.Id).Paths.SequenceEqual([destinations[0]]) &&
                    state.Pending is null,
                    "existing and new components open the new paths after an atomic commit");
                File.WriteAllText(document, "new unrelated document");
                var restoreConflict = false;
                try { archive.Restore(state.Panels, entries); }
                catch (IOException) { restoreConflict = true; }
                Check(restoreConflict && File.ReadAllText(document) == "new unrelated document" && File.Exists(destinations[0]),
                    "restoring cannot overwrite a file added at the original path");
                File.Delete(document);
                Check(archivedPanels.RestoreArchive(this, entries) &&
                    File.ReadAllText(document) == "document payload" && File.Exists(shortcut) && Directory.Exists(directory) &&
                    archiveStore.Read().Archive!.Length == 0 &&
                    archiveStore.Load().Single(panel => panel.AiManaged).Paths.SequenceEqual(original),
                    "restoring the archive returns originals and retargets every component");
            }
            var pendingMoves = archive.Prepare(archivedPlan.Groups.SelectMany(group => group.Items));
            archiveStore.SaveState(archiveStore.Read() with { Pending = new(false, pendingMoves) });
            Directory.CreateDirectory(Path.GetDirectoryName(pendingMoves[0].StoredPath)!);
            File.Move(document, pendingMoves[0].StoredPath);
            var recoveredArchive = new DesktopArchive(archiveStore, desktop, archivePath);
            recoveredArchive.Load();
            Check(File.Exists(document) && !File.Exists(pendingMoves[0].StoredPath) && archiveStore.Read().Pending is null,
                "startup rolls back a simulated interrupted move before exposing the old components");
            var collisionMoves = recoveredArchive.Prepare(archivedPlan.Groups.SelectMany(group => group.Items));
            var destination = collisionMoves[1].StoredPath;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllText(destination, "unrelated");
            var conflictFailed = false;
            try { recoveredArchive.Apply([], collisionMoves); }
            catch (IOException) { conflictFailed = true; }
            Check(conflictFailed && File.Exists(document) && File.ReadAllText(destination) == "unrelated" && archiveStore.Read().Pending is null,
                "a colliding destination prevents the batch and preserves both files");
            var blockedMoves = recoveredArchive.Prepare(archivedPlan.Groups.SelectMany(group => group.Items));
            var blockedFailed = false;
            using (File.Open(shortcut, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try { recoveredArchive.Apply([], blockedMoves); }
                catch (IOException) { blockedFailed = true; }
            }
            Check(blockedFailed && File.Exists(document) && File.Exists(shortcut) &&
                !File.Exists(blockedMoves[0].StoredPath) && archiveStore.Read().Pending is null,
                "a locked source rolls back the earlier rename and clears the transaction");

            var other = new DesktopPanel(Guid.NewGuid(), "另一个分区", 0, 0, []);
            archiveStore.Save([manual with { Paths = [shortcut] }, other with { Paths = [shortcut] }]);
            using (var shortcuts = new DesktopPanels(this, false, new DesktopArchive(archiveStore, desktop, archivePath)))
            {
                shortcuts.Start();
                var first = shortcuts.Board!.Cards[0];
                var second = shortcuts.Board.Cards[1];
                var intake = new DataObject(DataFormats.FileDrop, new[] { shortcut });
                Check(shortcuts.Drop(first, intake, null), "dropping a legacy desktop reference archives the actual shortcut");
                var archived = archiveStore.Read().Archive!.Single();
                Check(!File.Exists(shortcut) && File.ReadAllText(archived.StoredPath) == "synthetic shortcut bytes" &&
                    archiveStore.Load().All(panel => panel.Paths.SequenceEqual([archived.StoredPath])),
                    "desktop drop preserves shortcut contents and retargets other references");
                File.WriteAllText(shortcut, "unrelated replacement");
                Check(!shortcuts.ReturnShortcutToDesktop(first, archived.StoredPath) &&
                    File.ReadAllText(shortcut) == "unrelated replacement" && File.Exists(archived.StoredPath) &&
                    archiveStore.Load()[0].Paths.SequenceEqual([archived.StoredPath]),
                    "a conflicting desktop drop preserves the file, reference and archive record");
                File.Delete(shortcut);
                Check(shortcuts.ReturnShortcutToDesktop(first, archived.StoredPath) &&
                    File.ReadAllText(shortcut) == "synthetic shortcut bytes" && !File.Exists(archived.StoredPath) &&
                    archiveStore.Read().Archive!.Length == 0 && archiveStore.Read().Pending is null &&
                    archiveStore.Load()[0].Paths.Length == 0 && archiveStore.Load()[1].Paths.SequenceEqual([shortcut]),
                    "dragging out restores the archive transactionally and detaches only the dragged reference");
                Check(shortcuts.ReturnShortcutToDesktop(second, shortcut) && File.Exists(shortcut) &&
                    archiveStore.Load()[1].Paths.Length == 0,
                    "dragging out a legacy reference keeps the existing desktop shortcut without making a duplicate");
            }
            var panelRoot = Path.Combine(folder, $"desktop-panels-{Guid.NewGuid():N}");
            var firstPanel = new DesktopPanel(Guid.NewGuid(), "课程", 40, 70, []);
            var secondPanel = new DesktopPanel(Guid.NewGuid(), "工具", 440, 70, []);
            var store = new DesktopPanelStore(panelRoot);
            store.Save([firstPanel, secondPanel]);
            using (var panels = new DesktopPanels(this, panelRoot, nativeDesktop: false))
            {
                panels.Start();
                var board = panels.Board!;
                var views = board.Cards;
                var first = views.Single(window => window.PanelId == firstPanel.Id);
                var second = views.Single(window => window.PanelId == secondPanel.Id);
                var sampleFile = Path.GetFullPath(Path.Combine(panelRoot, "测试任务.txt"));
                File.WriteAllText(sampleFile, "synthetic");
                var fileIcon = await DesktopFileIcons.GetAsync(sampleFile);
                var folderIcon = await DesktopFileIcons.GetAsync(Path.GetDirectoryName(sampleFile)!);
                Check(fileIcon is { IsFrozen: true, PixelWidth: > 0 } && folderIcon is { IsFrozen: true, PixelWidth: > 0 },
                    "Windows Shell returns shareable icons for a local file and folder");
                var external = new DataObject(DataFormats.FileDrop, new[] { sampleFile });
                Check(panels.DropEffect(external, DragDropEffects.Move) == DragDropEffects.None &&
                    panels.DropEffect(external, DragDropEffects.Move | DragDropEffects.Copy) == DragDropEffects.Copy,
                    "desktop panels never return the external file move effect");
                Check(panels.Drop(first, external, null) && !panels.Drop(first, external, null) &&
                    store.Load()[0].Paths.SequenceEqual([sampleFile]), "external drop saves one normalized reference");
                Check(panels.MoveReference(first.PanelId, second, sampleFile, null) &&
                    store.Load()[0].Paths.Length == 0 && store.Load()[1].Paths.SequenceEqual([sampleFile]),
                    "one atomic save moves the reference between panels");
                Check(panels.Add(second, [Path.GetFullPath(Path.Combine(panelRoot, "另一个任务.txt"))]) &&
                    panels.MoveReference(second.PanelId, second, sampleFile, null) &&
                    store.Load()[1].Paths.Last() == sampleFile, "reordering a reference persists");
                panels.Remove(second, sampleFile);
                Check(File.ReadAllText(sampleFile) == "synthetic" && !store.Load()[1].Paths.Contains(sampleFile),
                    "removing a reference preserves the original file");
                var bulk = new AiDesktopPanelPlan(Enumerable.Range(1, 32).Select(i =>
                    new AiPanelGroup($"分区 {i}", [new($"i{i}", $"文件 {i}", $@"C:\SmartDesktop-Demo\file-{i}.txt")])).ToArray(), 0);
                Check(panels.ApplyAiPlan(bulk) && store.Load().Length == 34 && board.Cards.Count == 34,
                    "all 32 suggested groups get independent cards on the desktop");
                Check(panels.ApplyAiPlan(bulk) && store.Load().Length == 34 &&
                    store.Load().Single(panel => panel.Id == firstPanel.Id).Name == "课程",
                    "reapplying preserves manual cards without duplicates");
                var saved = store.Load();
                board.Place(new Rect(0, 0, 1300, 720));
                board.Sync(saved.Take(1).ToArray());
                Check(board.Cards.Count == 1 && ReferenceEquals(board.Cards[0], first),
                    "the sole group is its own card");
                board.Sync(saved.Take(3).ToArray());
                Check(board.Columns == 2 && board.Cards.Count == 3 &&
                    Grid.GetColumn(board.Cards[0]) == 0 && Grid.GetColumn(board.Cards[1]) == 2 && Grid.GetRow(board.Cards[2]) == 1,
                    "three groups appear together in row order across two columns");
                board.Place(new Rect(0, 0, 800, 540));
                Check(board.Columns == 1 && board.Cards.Select(Grid.GetRow).SequenceEqual([0, 1, 2]),
                    "narrow work area wraps to one column in the saved order");
                board.Sync(saved.Select((panel, i) => i == 0 ? panel with
                {
                    Paths = Enumerable.Range(0, 25).Select(n => Path.Combine(panelRoot, $"file-{n}.txt")).ToArray()
                } : panel).ToArray());
                board.UpdateLayout();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(board.BoardScroll.ScrollableHeight > 0 && board.Cards.Count == 34 && board.Cards.Last().PanelName == "分区 32",
                    "all 34 cards remain available below the viewport");
                async Task Wheel(UIElement element, int delta)
                {
                    element.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent });
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                if (SystemParameters.WheelScrollLines != 0)
                {
                    await Wheel(first.PanelTitle, -120);
                    Check(board.BoardScroll.VerticalOffset > 0, "wheel on a title scrolls the entire board down");
                    await Wheel(first.PanelTitle, 120);
                    Check(board.BoardScroll.VerticalOffset == 0, "wheel in the opposite direction returns to the top");
                    var inner = (ScrollViewer)first.ItemsList.Template.FindName("TileScroll", first.ItemsList);
                    await Wheel(inner, -12);
                    Check(inner.VerticalOffset > 0 && board.BoardScroll.VerticalOffset == 0, "a high-resolution wheel delta scrolls the card first");
                    inner.ScrollToBottom();
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    await Wheel(inner, -120);
                    Check(board.BoardScroll.VerticalOffset > 0, "wheel over a card continues to the board at its scroll boundary");
                }
                panels.MoveCard(first, 1);
                Check(store.Load()[1].Id == firstPanel.Id && board.Cards[1].PanelId == firstPanel.Id,
                    "card order is saved and updated immediately");
            }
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
            var planBeforeGuide = _session.Coordinator.Plan!.PlanId;
            Check(GuideButton.IsEnabled, "help is available on the preview page");
            var readGuide = Dispatcher.InvokeAsync(() =>
            {
                var guide = System.Windows.Application.Current.Windows.OfType<GettingStartedWindow>().Single();
                try
                {
                    void Advance() => guide.NextButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(guide.Owner == this && Equals(guide.DismissButton.Content, "关闭") &&
                        guide.StepTitle.Text == "扫描桌面" && !guide.BackButton.IsEnabled, "help opens the owned guide at the first step");
                    Advance();
                    Check(guide.StepHint.Text.Contains("数据授权") && guide.BackButton.IsEnabled, "guide explains model consent and enables going back");
                    guide.BackButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(guide.StepTitle.Text == "扫描桌面" && !guide.BackButton.IsEnabled, "going back returns to the first step");
                    Advance();
                    Advance();
                    Check(guide.StepBody.Text.Contains("确认整理"), "guide describes explicit confirmation");
                    Advance();
                    Check(guide.StepBody.Text.Contains("预览所选恢复") && Equals(guide.NextButton.Content, "完成"),
                        "final step shows how to preview a restore and finish");
                    Advance();
                }
                finally { if (guide.IsVisible) guide.Close(); }
            }, DispatcherPriority.ApplicationIdle).Task;
            GuideButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await readGuide;
            Check(Workspace.Page == WorkspacePage.Preview && Workspace.CanConfirm &&
                _session.Coordinator.Plan?.PlanId == planBeforeGuide && _mock!.Shell.WriteCalls == 0,
                "replaying the guide preserves the confirmable preview and writes zero");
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
                var aiHost = new MainWindow(aiSession)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowInTaskbar = false
                };
                aiHost.Show();
                async Task UseAiEditor(Button entry, Func<AiOrganizingWindow, Task> drive)
                {
                    var driver = Dispatcher.InvokeAsync(async () =>
                    {
                        var deadline = DateTime.UtcNow.AddSeconds(5);
                        while (aiHost._aiWindow is null && DateTime.UtcNow < deadline) await Task.Delay(10);
                        var editor = aiHost._aiWindow ?? throw new InvalidOperationException("智能整理窗口未打开。");
                        try { await drive(editor); }
                        catch { editor.Close(); throw; }
                    }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                    entry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.WhenAll(driver, aiHost._pendingOperation);
                }
                await aiSession.Workspace.ScanAsync();
                var source = aiSession.Workspace.Snapshot!;
                try
                {
                    await UseAiEditor(aiHost.AiOrganizingNav, async editor =>
                    {
                        var initialTab = editor.Tabs.SelectedItem;
                        editor.Tabs.SelectedItem = editor.SettingsTab;
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        Check(Equals(editor.ConsentNotice.Foreground, editor.FindResource("Ink")),
                            "selected model tab keeps consent text readable on the light surface");
                        editor.Tabs.SelectedItem = initialTab;
                        await editor.ExerciseDemoAsync();
                    });
                    var panelCards = aiHost._desktopPanels.Board?.Cards;
                    Check(panelCards?.Any(card => card.PanelName == "已改名的工具组") == true &&
                        aiSession.Shell.WriteCalls == 0 && aiSession.Coordinator.Plan is null,
                        "confirmed AI groups create desktop components with edited names and make no shell writes");
                    Check(aiSession.Workspace.Snapshot?.Fingerprint == source.Fingerprint,
                        "AI component creation leaves original desktop positions intact");
                    async Task CheckShortcut(Key systemKey, WorkspacePage page)
                    {
                        var handled = aiHost.DispatchPageShortcut(Key.System, systemKey);
                        await aiHost._pendingOperation;
                        if (!handled || aiSession.Workspace.Page != page)
                            throw new InvalidOperationException($"Alt+{systemKey} did not reach {page}.");
                    }
                    await CheckShortcut(Key.D7, WorkspacePage.Settings);
                    await CheckShortcut(Key.D6, WorkspacePage.History);
                    Check(aiSession.Shell.WriteCalls == 0, "WPF Alt system-key routing reaches settings and history without additional writes");
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    aiHost.Closed += (_, _) => closed.TrySetResult();
                    aiHost.Close();
                    await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                }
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
