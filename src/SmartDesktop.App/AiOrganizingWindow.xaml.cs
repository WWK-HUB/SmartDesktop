using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SmartDesktop.Application;
using SmartDesktop.Contracts;

namespace SmartDesktop.App;

public partial class AiOrganizingWindow : Window
{
    private readonly DesktopSnapshot _source;
    private readonly LayoutTemplate _template;
    private readonly IAiDesktopMetadata? _metadata;
    private readonly AiSettingsFile _file;
    private readonly bool _mock;
    private readonly HttpClient _http = ModelOrganizer.CreateClient();
    private readonly CategoryAssignment[] _baseline;
    private readonly IconRow[] _icons;
    private readonly ObservableCollection<GroupRow> _groups = [];
    private readonly List<SuggestionRow> _suggestions = [];
    private CancellationTokenSource? _operation;
    private SavedAiSettings? _saved;
    private bool _loading = true;
    private bool _closed;
    private bool _stale;
    private bool _clearKey;

    private Dictionary<string, string> _draftPaths = new(StringComparer.Ordinal);
    internal AiDesktopPanelPlan? Accepted { get; private set; }
    internal Func<AiDesktopPanelPlan, bool>? ApplyPlan { get; set; }

    internal AiOrganizingWindow(DesktopSnapshot source, LayoutTemplate template, CategoryAssignment[] baseline,
        IAiDesktopMetadata? metadata, AiSettingsFile file, bool mock)
    {
        _source = source;
        _template = template;
        _baseline = baseline;
        _metadata = metadata;
        _file = file;
        _mock = mock;
        _icons = source.Items.Select((item, index) => new IconRow(item, $"i{index + 1}",
            baseline.FirstOrDefault(a => a.ItemId == item.ItemId))).ToArray();

        InitializeComponent();
        IconsGrid.ItemsSource = _icons;
        GroupsGrid.ItemsSource = _groups;
        foreach (var icon in _icons) icon.PropertyChanged += (_, _) => ResetDraft();
        try
        {
            _saved = _file.Load();
            if (_saved is { } settings)
            {
                Address.Text = settings.Address;
                ModelName.Text = settings.Model;
                Protocol.SelectedIndex = settings.Protocol == ModelProtocol.Anthropic ? 1 : 0;
                OutputMode.SelectedIndex = settings.Output == ModelOutput.JsonSchema ? 1 :
                    settings.Output == ModelOutput.PlainJson && settings.Protocol == ModelProtocol.OpenAi ? 2 : 0;
                RememberKey.IsChecked = settings.ProtectedKey is not null;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Status.Text = "无法读取模型设置。请重新设置并确认数据授权。";
        }
        _loading = false;
        UpdateConnection();
        if (!_mock && ReadProfile(requireSaved: true) is null) Tabs.SelectedItem = SettingsTab;
    }

    private ModelProfile? ReadProfile(bool requireSaved = false)
    {
        var uri = ModelOrganizer.NormalizeAddress(Address.Text);
        var protocol = Protocol.SelectedIndex == 1 ? ModelProtocol.Anthropic : ModelProtocol.OpenAi;
        var output = OutputMode.SelectedIndex switch
        {
            1 => ModelOutput.JsonSchema,
            2 => ModelOutput.PlainJson,
            _ => protocol == ModelProtocol.Anthropic ? ModelOutput.PlainJson : ModelOutput.JsonObject
        };
        var model = ModelName.Text.Trim();
        if (uri is null || model.Length == 0 || model.Any(char.IsControl)) return null;
        if (requireSaved && (_file.BlockRequests || _saved is null || _saved.Address != uri.AbsoluteUri ||
            _saved.Protocol != protocol || _saved.Model != model || _saved.Output != output ||
            Secret.Password.Length != 0 || _clearKey || !ModelOrganizer.IsAuthorized(new(uri, protocol, model, output), _saved.Consent)))
            return null;
        return new ModelProfile(uri, protocol, model, output);
    }

    private void UpdateConnection()
    {
        if (_loading || _closed) return;
        var profile = ReadProfile();
        var endpoint = profile is null ? "填写地址与模型后显示目的地址" :
            new Uri(profile.BaseUri, profile.Protocol == ModelProtocol.Anthropic ? "messages" : "chat/completions").AbsoluteUri;
        ConsentNotice.Text = $"请求目的地：{endpoint}。模型：{profile?.Model ?? "未填写"}。\n\n" +
            "使用智能整理时，将向你配置的模型服务发送所选图标的名称、完整文件或文件夹路径、可读取的快捷方式目标路径、类型、扩展名、应用名称、分类、格点、锁定状态及你的整理要求。路径可能含用户名和项目名称。服务按其规则处理和计费。\n\n" +
            "密钥只用于服务鉴权。不会发送文件正文、截图、启动参数或内部持久身份。授权可撤回，已发送的数据由服务处理。搬移桌面项目需要另外确认方案。";
        var ready = ReadProfile(requireSaved: true);
        Service.Text = _mock ? "演示 · 使用合成桌面与固定测试响应" : ready is null
            ? "智能整理未启用。请在模型连接中保存设置并确认授权。"
            : $"当前模型：{ready.Model} · {ready.BaseUri.Host}";
        KeyHint.Text = _clearKey ? "密钥将被清除。" : _saved?.ProtectedKey is not null
            ? "已保存密钥。留空保留原密钥，输入新密钥可替换。" :
            _file.SessionKey is not null ? "密钥仅为本次应用运行保留。" : "本机免鉴权服务可留空。";
        var busy = _operation is not null;
        AnalyzeButton.IsEnabled = !busy && !_stale && (_mock || ready is not null);
        InspectButton.IsEnabled = AnalyzeButton.IsEnabled;
        TestButton.IsEnabled = !busy && (_mock || ready is not null);
        CancelRequest.IsEnabled = StopSettingsRequest.IsEnabled = busy;
        SaveButton.IsEnabled = GrantButton.IsEnabled = !busy && profile is not null;
        PreviewButton.IsEnabled = !busy && !_stale && _suggestions.Count != 0;
        IconsGrid.IsEnabled = Intent.IsEnabled = !busy;
    }

    private void InputsChanged(object sender, RoutedEventArgs e)
    {
        if (!_loading) ResetDraft();
    }

    private void SettingsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _operation?.Cancel();
        ConsentBox.IsChecked = false;
        ResetDraft();
    }

    private void ResetDraft()
    {
        if (_loading || _closed || DraftTab is null) return;
        _draftPaths.Clear();
        _suggestions.Clear();
        _groups.Clear();
        DraftGrid.ItemsSource = null;
        DraftTab.IsEnabled = false;
        UpdateConnection();
    }

    internal void InvalidateObservation()
    {
        if (_closed) return;
        _stale = true;
        _operation?.Cancel();
        ResetDraft();
        Status.Text = "桌面已变化。关闭智能整理窗口后重新扫描。";
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => Tabs.SelectedItem = SettingsTab;
    private void Stop_Click(object sender, RoutedEventArgs e) => _operation?.Cancel();

    private void ClearKey_Click(object sender, RoutedEventArgs e)
    {
        Secret.Clear();
        _clearKey = true;
        UpdateConnection();
        if (ReadProfile() is not null) SaveSettings(grant: false);
    }

    private void Save_Click(object sender, RoutedEventArgs e) => SaveSettings(grant: false);
    private void Grant_Click(object sender, RoutedEventArgs e) => SaveSettings(grant: true);

    private void SaveSettings(bool grant)
    {
        if (_operation is not null || ReadProfile() is not { } profile) return;
        if (grant && ConsentBox.IsChecked != true)
        {
            Status.Text = "请阅读发送范围并勾选同意。";
            return;
        }
        try
        {
            var newKey = Secret.Password.Trim();
            if (newKey.Any(char.IsControl)) { Status.Text = "密钥不能包含控制字符。"; return; }
            var sameService = _saved?.Address == profile.BaseUri.AbsoluteUri && _saved.Protocol == profile.Protocol;
            var oldKey = sameService && !_clearKey ? _saved!.ProtectedKey : null;
            var ephemeral = sameService && !_clearKey ? _file.SessionKey : null;
            if (newKey.Length > 0) { ephemeral = newKey; oldKey = null; }
            if (RememberKey.IsChecked == true && !_mock && ephemeral is not null)
                oldKey = AiSettingsFile.Protect(ephemeral);
            if (RememberKey.IsChecked != true && oldKey is not null)
            {
                ephemeral = AiSettingsFile.Unprotect(oldKey);
                oldKey = null;
            }
            var consent = grant ? new ModelConsent(profile.BaseUri.AbsoluteUri, profile.Protocol,
                ModelOrganizer.NoticeVersion, DateTimeOffset.UtcNow) :
                ModelOrganizer.IsAuthorized(profile, _saved?.Consent) ? _saved!.Consent : null;
            var settings = new SavedAiSettings(1, profile.BaseUri.AbsoluteUri, profile.Protocol,
                profile.Model, profile.Output, oldKey, consent);
            _file.Save(settings);
            _file.BlockRequests = false;
            _file.SessionKey = oldKey is null ? ephemeral : null;
            _saved = settings;
            _loading = true;
            Secret.Clear();
            ConsentBox.IsChecked = false;
            _clearKey = false;
            _loading = false;
            ResetDraft();
            Status.Text = consent is null ? "连接设置已保存。确认授权后可使用模型。" :
                "模型已启用。可测试连接或返回整理需求。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or FormatException)
        {
            Status.Text = "无法保存或读取密钥。请重新输入密钥并检查本机数据目录。";
        }
    }

    private void Revoke_Click(object sender, RoutedEventArgs e)
    {
        _operation?.Cancel();
        if (_saved is null) return;
        var disabled = _saved with { Consent = null };
        _saved = disabled;
        _file.SessionKey = null;
        _file.BlockRequests = true;
        ResetDraft();
        try
        {
            _file.Save(disabled);
            _file.BlockRequests = false;
            Status.Text = "AI 已关闭，本机授权已撤回。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "本次运行已撤回授权，但无法写入设置。请修复数据目录后再次撤回。";
        }
    }

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        if (_mock) { Status.Text = "演示环境使用合成响应。请在正式模式配置实际服务。"; return; }
        if (ReadProfile(requireSaved: true) is not { } profile) return;
        await RunAsync(async ct =>
        {
            var response = await RequestAsync(profile, new AiRequest("把合成课程资料放左边", 10, 8,
                [new("probe", "合成课程资料.pdf", "File", null, null, ".pdf", null, null, null, false)], []), ct);
            Status.Text = response.Ok ? "连接成功：已验证鉴权、模型推理和整理方案格式。" : response.Message;
        }, "正在测试连接。服务可能对本次合成请求计费…");
    }

    private async void Inspect_Click(object sender, RoutedEventArgs e) =>
        await RunAsync(async ct =>
        {
            var request = await CreateRequestAsync(ct);
            if (request is null) return;
            var text = JsonSerializer.Serialize(request, new JsonSerializerOptions { WriteIndented = true });
            var details = new Window
            {
                Owner = this, Title = "本次请求数据 · 本机预览", Width = 760, Height = 500,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(14) }
            };
            details.ShowDialog();
        }, "正在核对本次发送范围…");

    private async void Analyze_Click(object sender, RoutedEventArgs e)
    {
        ResetDraft();
        await RunAsync(async ct =>
        {
            var profile = ReadProfile(requireSaved: true);
            if (!_mock && (profile is null || _file.BlockRequests)) { Status.Text = "请先启用模型。"; return; }
            var request = await CreateRequestAsync(ct);
            if (request is null) return;
            var byName = new Dictionary<string, AiGroup>(StringComparer.OrdinalIgnoreCase);
            var byKey = new Dictionary<string, AiGroup>(StringComparer.Ordinal);
            var assignments = new List<AiAssignment>();
            var existing = BaselineGroups().ToArray();
            var batches = request.Icons.Chunk(ModelOrganizer.MaxIcons).ToArray();
            for (var index = 0; index < batches.Length; index++)
            {
                ct.ThrowIfCancellationRequested();
                Status.Text = $"正在分析图标 · {index + 1}/{batches.Length} 批";
                var current = request with
                {
                    Icons = batches[index],
                    Groups = byKey.Values.Concat(existing).DistinctBy(g => g.Key).Take(ModelOrganizer.MaxGroups).ToArray()
                };
                var response = _mock ? SyntheticDraft(current) : await RequestAsync(profile!, current, ct);
                ct.ThrowIfCancellationRequested();
                if (!response.Ok) { Status.Text = response.Message + " 可重试或继续使用离线整理。"; return; }
                var draft = response.Data!;
                var localKeys = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var group in draft.Groups)
                {
                    if (!byName.TryGetValue(group.Label.Trim(), out var canonical))
                    {
                        var key = byKey.ContainsKey(group.Key) ? "ai-" + Guid.NewGuid().ToString("N") : group.Key;
                        canonical = new AiGroup(key, group.Label.Trim(), AiAnchor.Any);
                        byName.Add(canonical.Label, canonical);
                        byKey.Add(canonical.Key, canonical);
                    }
                    localKeys.Add(group.Key, canonical.Key);
                }
                assignments.AddRange(draft.Assignments.Select(row => row with { Group = localKeys[row.Group] }));
            }
            if (_stale || _closed) return;
            _draftPaths = request.Icons.Where(icon => !icon.Locked).Select(icon =>
                (icon.Ref, Path: DesktopPanelStore.LocalPath(icon.Path))).Where(icon => icon.Path is not null)
                .ToDictionary(icon => icon.Ref, icon => icon.Path!, StringComparer.Ordinal);
            PublishDraft(byKey.Values, assignments);
        }, "正在分析桌面…");
    }

    private async Task<AiRequest?> CreateRequestAsync(CancellationToken ct)
    {
        IconsGrid.CommitEdit();
        var selected = _icons.Where(i => i.Included).ToArray();
        var intent = Intent.Text.Trim();
        if (_stale || selected.Length == 0 || selected.Length > ModelOrganizer.MaxIcons * 12 || intent.Length == 0)
        {
            Status.Text = "请输入整理需求，并选择 1–576 个图标。";
            return null;
        }
        if (!_mock && (ReadProfile(requireSaved: true) is null || _file.BlockRequests)) return null;
        var paths = new Dictionary<string, AiMetadata>(StringComparer.Ordinal);
        if (_metadata is not null)
        {
            var metadata = await _metadata.ReadAsync(_source, selected.Select(i => i.Item.ItemId).ToArray(), ct);
            if (!metadata.Ok) { Status.Text = metadata.Message; return null; }
            paths = metadata.Data!.ToDictionary(p => p.ItemId, StringComparer.Ordinal);
        }
        ct.ThrowIfCancellationRequested();
        var icons = selected.Select(i =>
        {
            paths.TryGetValue(i.Item.ItemId, out var path);
            var displayName = i.Name == i.Item.PersistentKey
                ? path?.Path is { } file ? Path.GetFileName(file) : "未命名图标"
                : i.Name;
            return new AiIcon(i.Ref, displayName, i.Kind, _mock ? $@"C:\SmartDesktop-Demo\{i.Ref}.txt" : path?.Path, path?.ShortcutTarget,
                i.Item.Metadata?.Extension, i.Item.Metadata?.AppName, i.Baseline?.CategoryId, i.Item.CurrentCell,
                !i.Item.Movable || _template.LockedPersistentKeys.Contains(i.Item.PersistentKey, StringComparer.Ordinal));
        }).ToArray();
        return new AiRequest(intent, _source.Grid.Columns, _source.Grid.Rows, icons, BaselineGroups().ToArray());
    }

    private IEnumerable<AiGroup> BaselineGroups() => _template.CategoryOrder
        .Concat(_baseline.Select(a => a.CategoryId)).Where(id => id != "unclassified").Distinct(StringComparer.Ordinal)
        .Take(ModelOrganizer.MaxGroups).Select(id => new AiGroup(id, DesktopWorkspace.CategoryLabel(id), AiAnchor.Any));

    private Task<Result<AiDraft>> RequestAsync(ModelProfile profile, AiRequest request, CancellationToken ct)
    {
        var secret = _saved?.ProtectedKey is { } protectedKey ? AiSettingsFile.Unprotect(protectedKey) : _file.SessionKey;
        return new ModelOrganizer(_http).AnalyzeAsync(profile, secret, _file.BlockRequests ? null : _saved?.Consent, request, ct);
    }

    private static Result<AiDraft> SyntheticDraft(AiRequest request)
    {
        var classified = request.Icons.Where(i => !i.Locked && i.Kind is "File" or "Folder" or "Shortcut").ToArray();
        var groups = new[] { new AiGroup("sample-study", "合成资料", AiAnchor.Left), new AiGroup("sample-app", "合成工具", AiAnchor.Right) };
        return Result<AiDraft>.Success(new AiDraft(groups, classified.Select(i =>
            new AiAssignment(i.Ref, i.Kind == "Shortcut" ? "sample-app" : "sample-study", "固定演示分组")).ToArray(),
            request.Icons.Select(i => i.Ref).Except(classified.Select(i => i.Ref)).ToArray()));
    }

    private void PublishDraft(IEnumerable<AiGroup> groups, IEnumerable<AiAssignment> assignments)
    {
        foreach (var group in groups) _groups.Add(new GroupRow(group.Key, group.Label));
        var mapped = assignments.ToDictionary(a => a.Ref, StringComparer.Ordinal);
        foreach (var row in _icons.Where(i => i.Included))
        {
            mapped.TryGetValue(row.Ref, out var assignment);
            var eligible = _draftPaths.ContainsKey(row.Ref);
            _suggestions.Add(new SuggestionRow(row, _groups, eligible ? assignment?.Group : null,
                eligible ? assignment?.Reason ?? "可手动选择分区。" : "没有可用的本地路径，或图标已锁定。", assignment?.Confidence)
            { Eligible = eligible });
        }
        DraftGrid.ItemsSource = _suggestions;
        DraftTab.IsEnabled = _suggestions.Count > 0;
        Tabs.SelectedItem = DraftTab;
        Status.Text = $"建议 {_groups.Count} 个分区，{_suggestions.Count(r => r.Group is not null)} 个图标可加入。";
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _suggestions) row.Adopt = row.Group is not null;
    }

    private void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _suggestions) row.Adopt = false;
    }

    private void AddGroup_Click(object sender, RoutedEventArgs e)
    {
        if (_groups.Count >= _suggestions.Count)
        {
            Status.Text = "可以给现有分区分配更多图标。";
            return;
        }
        var row = new GroupRow("ai-" + Guid.NewGuid().ToString("N"), $"新分区 {_groups.Count + 1}");
        _groups.Add(row);
        GroupsGrid.SelectedItem = row;
        GroupsGrid.ScrollIntoView(row);
    }

    private void GroupUp_Click(object sender, RoutedEventArgs e) => MoveGroup(-1);
    private void GroupDown_Click(object sender, RoutedEventArgs e) => MoveGroup(1);

    private void MoveGroup(int offset)
    {
        if (GroupsGrid.SelectedItem is not GroupRow group || _operation is not null) return;
        GroupsGrid.CommitEdit();
        var index = _groups.IndexOf(group);
        var destination = index + offset;
        if (destination >= 0 && destination < _groups.Count)
        {
            _groups.Move(index, destination);
            GroupsGrid.SelectedItem = group;
        }
    }

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (_stale || !_mock && (ReadProfile(requireSaved: true) is null || _file.BlockRequests)) return;
        GroupsGrid.CommitEdit();
        DraftGrid.CommitEdit();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = _suggestions.Where(row => row.Adopt && row.Group is not null && _draftPaths.ContainsKey(row.Icon.Ref))
            .ToLookup(row => row.Group!, StringComparer.Ordinal);
        var desktop = _mock ? null : DesktopArchive.UserDesktop;
        var groups = _groups.Select(group => new AiPanelGroup(group.Label.Trim(), candidates[group.Key]
            .Select(row => new AiPanelItem(row.Icon.Item.ItemId, row.Name, _draftPaths[row.Icon.Ref],
                DesktopArchive.IsDirectChild(_draftPaths[row.Icon.Ref], desktop)))
            .Where(item => seen.Add(item.Path)).ToArray())).Where(group => group.Count > 0).ToArray();
        if (groups.Length == 0) { Status.Text = "请至少采纳一个具有本地路径的图标。"; return; }
        if (groups.Any(g => g.Name.Length is < 1 or > 32 || g.Name.Any(char.IsControl)) ||
            groups.Select(g => g.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != groups.Length)
        {
            Status.Text = "请输入 1–32 字且不重复的分区名称。";
            return;
        }
        var plan = new AiDesktopPanelPlan(groups, _source.Items.Length - seen.Count);
        var approved = new AiPanelPreviewWindow(this, plan).ShowDialog() == true;
        if (!approved || _stale || _closed) return;
        await RunAsync(async ct =>
        {
            if (!_mock)
            {
                var entries = groups.SelectMany(group => group.Items).ToArray();
                if (_metadata is null) return;
                var verified = await _metadata.ReadAsync(_source, entries.Select(item => item.Id).ToArray(), ct);
                ct.ThrowIfCancellationRequested();
                if (!verified.Ok) { Status.Text = verified.Message; return; }
                var paths = verified.Data!.ToDictionary(item => item.ItemId, item => DesktopPanelStore.LocalPath(item.Path), StringComparer.Ordinal);
                if (entries.Any(item => !StringComparer.OrdinalIgnoreCase.Equals(item.Path, paths.GetValueOrDefault(item.Id))))
                {
                    Status.Text = "有图标路径发生变化，请重新扫描并生成方案。";
                    return;
                }
            }
            ct.ThrowIfCancellationRequested();
            if (_stale || _closed) return;
            if (ApplyPlan?.Invoke(plan) == false)
            {
                Status.Text = "方案尚未保存，可以检查后重试。";
                return;
            }
            Accepted = plan;
            DialogResult = true;
        }, "正在复核引用并应用桌面分区…");
    }

    private async Task RunAsync(Func<CancellationToken, Task> action, string message)
    {
        if (_operation is not null || _closed) return;
        using var cancel = new CancellationTokenSource();
        _operation = cancel;
        Status.Text = message;
        UpdateConnection();
        try { await action(cancel.Token); }
        catch (OperationCanceledException) { if (!_stale && !_closed) Status.Text = "已取消本次操作。"; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_closed) Status.Text = "操作未完成，请检查模型设置或返回离线整理。";
        }
        finally
        {
            _operation = null;
            UpdateConnection();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _operation?.Cancel();
        _http.Dispose();
        base.OnClosed(e);
    }

    internal async Task ExerciseDemoAsync()
    {
        Intent.Text = "请把课程资料和应用分成不同的桌面分区";
        await ToggleFirstRowAsync(IconsGrid, _icons[0]);
        if (_icons[0].Included)
            throw new InvalidOperationException("参与复选框没有更新发送范围。");
        AnalyzeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        while (_operation is not null) await Task.Yield();
        if (!DraftTab.IsEnabled || _suggestions.Count == 0)
            throw new InvalidOperationException("智能整理演示未进入方案编辑。");
        if (_suggestions.Any(row => ReferenceEquals(row.Icon, _icons[0])))
            throw new InvalidOperationException("被排除的图标仍进入建议。");
        await ToggleFirstRowAsync(DraftGrid, _suggestions[0]);
        if (_suggestions[0].Adopt)
            throw new InvalidOperationException("采纳复选框没有更新当前建议。");
        var toolsGroup = _groups.Single(group => group.Key == _suggestions[0].Group);
        var groupName = await FirstCellControlAsync<TextBox>(GroupsGrid, toolsGroup);
        var groupPeer = new TextBoxAutomationPeer(groupName);
        ((IValueProvider)groupPeer.GetPattern(PatternInterface.Value)!).SetValue("已改名的工具组");
        if (toolsGroup.Label != "已改名的工具组")
            throw new InvalidOperationException("分组名称编辑没有更新当前方案。");
        async Task Review(bool accept)
        {
            var driver = Dispatcher.InvokeAsync(() =>
            {
                var review = System.Windows.Application.Current.Windows.OfType<AiPanelPreviewWindow>().Single();
                if (accept) review.ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else review.Close();
            }, DispatcherPriority.ApplicationIdle).Task;
            PreviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await driver;
            while (_operation is not null) await Task.Yield();
        }
        await Review(false);
        if (Accepted is not null || toolsGroup.Label != "已改名的工具组")
            throw new InvalidOperationException("返回编辑应保留本次分区草稿并取消确认。");
        await Review(true);
        if (Accepted is null)
            throw new InvalidOperationException("智能整理演示未生成预览：" + Status.Text);
    }

    private static async Task ToggleFirstRowAsync(DataGrid grid, object item)
    {
        var box = await FirstCellControlAsync<CheckBox>(grid, item);
        var peer = new CheckBoxAutomationPeer(box);
        ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)!).Toggle();
    }

    private static async Task<T> FirstCellControlAsync<T>(DataGrid grid, object item) where T : FrameworkElement
    {
        grid.ScrollIntoView(item, grid.Columns[0]);
        await grid.Dispatcher.InvokeAsync(grid.UpdateLayout, DispatcherPriority.ApplicationIdle);
        var cell = grid.Columns[0].GetCellContent(item);
        return FindControl<T>(cell) ?? throw new InvalidOperationException("找不到智能整理单元格编辑控件。");
    }

    private static T? FindControl<T>(DependencyObject? root) where T : FrameworkElement
    {
        if (root is T control) return control;
        if (root is null) return null;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindControl<T>(VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }

    public sealed class IconRow(DesktopItem item, string reference, CategoryAssignment? baseline) : RowModel
    {
        public DesktopItem Item { get; } = item;
        public string Ref { get; } = reference;
        public CategoryAssignment? Baseline { get; } = baseline;
        public string Name => Item.DisplayName;
        public string Kind => Item.Kind.ToString();
        public string Original => DesktopWorkspace.CategoryLabel(Baseline?.CategoryId);
        private bool _included = item.Kind != ItemKind.Unsupported;
        public bool Included { get => _included; set => Set(ref _included, value); }
    }

    public sealed class GroupRow(string key, string label) : RowModel
    {
        private string _label = label;
        public string Key { get; } = key;
        public string Label { get => _label; set => Set(ref _label, value); }
    }

    public sealed class SuggestionRow(IconRow icon, ObservableCollection<GroupRow> options, string? group, string reason,
        double? confidence) : RowModel
    {
        private string? _group = group;
        private bool _adopt = group is not null;
        public IconRow Icon { get; } = icon;
        public string Name => Icon.Name;
        public string Original => Icon.Original;
        public string Reason { get; } = reason;
        internal double? RawConfidence { get; } = confidence;
        public string Confidence { get; } = confidence?.ToString("P0") ?? "—";
        public ObservableCollection<GroupRow> Options { get; } = options;
        public bool Eligible { get; init; }
        public string? Group { get => _group; set { Set(ref _group, value); Adopt = value is not null; } }
        public bool Adopt { get => _adopt; set => Set(ref _adopt, value); }
    }

    public abstract class RowModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }
}
