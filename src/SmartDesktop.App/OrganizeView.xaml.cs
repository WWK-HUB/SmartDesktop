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

public partial class OrganizeView : UserControl
{
    /// <summary>同页三步：选图标与需求 → 编辑方案 → 确认应用（原独立预览窗口）。</summary>
    private enum Step { Choose, Draft, Review, Settings }

    private readonly DesktopSnapshot _source;
    private readonly IAiDesktopMetadata? _metadata;
    private readonly AiSettingsFile _file;
    private readonly bool _mock;
    private readonly HttpClient _http = ModelOrganizer.CreateClient();
    private readonly AiCandidateSet _candidates;
    private readonly IconRow[] _icons;
    private readonly ObservableCollection<GroupRow> _groups = [];
    private readonly List<SuggestionRow> _suggestions = [];
    private CancellationTokenSource? _operation;
    private AiOrganizeSession? _session;
    private AiRequest? _request;
    private int[]? _retry;
    private SavedAiSettings? _saved;
    private bool _loading = true;
    private bool _closed;
    private bool _stale;
    private bool _clearKey;
    private bool _changingSelection;
    private Step _step = Step.Choose;
    private AiDesktopPanelPlan? _pending;

    private Dictionary<string, string> _draftPaths = new(StringComparer.Ordinal);
    internal AiDesktopPanelPlan? Accepted { get; private set; }
    internal Func<AiDesktopPanelPlan, string?>? ApplyPlan { get; set; }
    /// <summary>应用成功后的回调：管理窗口用它退回分区页并刷新。</summary>
    internal Action<AiDesktopPanelPlan>? Applied { get; set; }
    internal Action? RefreshCandidates { get; set; }
    internal Func<string, bool>? CanArchiveShared { get; init; }

    internal OrganizeView(DesktopSnapshot source, IEnumerable<string> lockedPersistentKeys,
        IAiDesktopMetadata? metadata, AiSettingsFile file, bool mock, AiCandidateSet? candidates = null,
        IReadOnlyDictionary<string, string>? pathByItemId = null)
    {
        _source = source;
        _metadata = metadata;
        _file = file;
        _mock = mock;
        _candidates = candidates ?? AiCandidateSet.Empty;
        var paths = pathByItemId ?? new Dictionary<string, string>(StringComparer.Ordinal);
        // 三个来源合成一份候选清单：桌面图标带 DesktopItem，分区与收纳来源只有路径。
        var lockedKeys = lockedPersistentKeys.ToHashSet(StringComparer.Ordinal);
        var byPath = new Dictionary<string, AiCandidate>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in _candidates.Items) byPath[candidate.Path] = candidate;
        var rows = new List<IconRow>(source.Items.Length + _candidates.Items.Length);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in source.Items)
        {
            paths.TryGetValue(item.ItemId, out var raw);
            var path = DesktopPanelStore.LocalPath(raw);
            byPath.TryGetValue(path ?? string.Empty, out var candidate);
            if (path is not null && !seen.Add(path)) continue;
            rows.Add(Row(item, $"i{rows.Count + 1}", candidate, path ?? candidate?.Path));
        }
        foreach (var candidate in _candidates.Items.OrderBy(item => item.Source).ThenBy(item => item.Name, StringComparer.CurrentCulture))
        {
            if (!seen.Add(candidate.Path)) continue;
            rows.Add(Row(null, $"i{rows.Count + 1}", candidate, candidate.Path));
        }
        _icons = [.. rows];

        IconRow Row(DesktopItem? item, string reference, AiCandidate? candidate, string? path) =>
            new(item, reference, candidate, path,
                item is not null && (!item.Movable || item.PersistentKey is { } key && lockedKeys.Contains(key)),
                _mock || path is not null);

        InitializeComponent();
        ApplyFilter();
        GroupsGrid.ItemsSource = _groups;
        foreach (var icon in _icons) icon.PropertyChanged += (_, _) =>
        {
            if (_changingSelection) return;
            ResetDraft();
            UpdateSelectionCount();
        };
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
        // 真实模式下未完成授权就直接把人带到连接设置，免得在需求页反复点不动。
        if (!_mock && ReadProfile(requireSaved: true) is null) ShowStep(Step.Settings);
    }

    /// <summary>当前位置：宿主用它决定返回键行为。</summary>
    internal bool CanGoBack => _step is Step.Draft or Step.Review or Step.Settings;

    internal void Back()
    {
        if (_operation is not null) return;
        ShowStep(_step == Step.Settings ? Step.Choose : _step == Step.Review ? Step.Draft : Step.Choose);
    }

    private void ShowStep(Step step)
    {
        _step = step;
        Step1Panel.Visibility = step == Step.Choose ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = step == Step.Draft ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = step == Step.Review ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = step == Step.Settings ? Visibility.Visible : Visibility.Collapsed;
        Step1Button.FontWeight = step == Step.Choose ? FontWeights.SemiBold : FontWeights.Normal;
        Step2Button.FontWeight = step == Step.Draft ? FontWeights.SemiBold : FontWeights.Normal;
        Step3Button.FontWeight = step == Step.Review ? FontWeights.SemiBold : FontWeights.Normal;
        Step2Button.IsEnabled = _groups.Count > 0 || _suggestions.Count > 0;
        Step3Button.IsEnabled = _pending is not null;
        if (step == Step.Choose) Intent.Focus();
        else if (step == Step.Review) ConfirmButton.Focus();
    }

    internal void ShowSettings() => ShowStep(Step.Settings);

    internal void ShowChoose() => ShowStep(Step.Choose);

    private void Step1_Click(object sender, RoutedEventArgs e) => ShowStep(Step.Choose);
    private void Step2_Click(object sender, RoutedEventArgs e) { if (Step2Button.IsEnabled) ShowStep(Step.Draft); }
    private void Step3_Click(object sender, RoutedEventArgs e) { if (Step3Button.IsEnabled) Preview_Click(sender, e); }
    private void RefreshCandidates_Click(object sender, RoutedEventArgs e) => RefreshCandidates?.Invoke();

    private void SettingsLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged) return;
        var narrow = e.NewSize.Width < 660;
        Grid.SetColumn(ConsentCard, narrow ? 0 : 2);
        Grid.SetRow(ConsentCard, narrow ? 1 : 0);
        SettingsGap.Width = new GridLength(narrow ? 0 : 16);
        ConsentColumn.Width = narrow ? new GridLength(0) : new GridLength(10, GridUnitType.Star);
        ConsentCard.Margin = new Thickness(0, narrow ? 14 : 0, 0, 0);
    }

    /// <summary>按来源筛选候选清单：全部 / 桌面剩余 / 已在分区。</summary>
    private AiCandidateFilter CurrentFilter => SourceFilter?.SelectedIndex switch
    {
        1 => AiCandidateFilter.DesktopRemaining,
        2 => AiCandidateFilter.InPanels,
        _ => AiCandidateFilter.All
    };

    private static bool InFilter(IconRow row, AiCandidateFilter filter) => filter switch
    {
        // 没有候选记录的行只可能来自桌面扫描，按「桌面剩余」处理。
        AiCandidateFilter.DesktopRemaining => row.Candidate is null ||
            row.Candidate is { Source: AiCandidateSource.Desktop, Archived: false, PanelName: null },
        AiCandidateFilter.InPanels => row.Candidate?.PanelName is not null,
        _ => true
    };

    private void ApplyFilter()
    {
        if (IconsGrid is null) return;
        var filter = CurrentFilter;
        var rows = _icons.Where(row => InFilter(row, filter)).ToArray();
        IconsGrid.ItemsSource = rows;
        var archived = _candidates.Items.Count(item => item.Archived);
        var inPanels = _candidates.Items.Count(item => item.PanelName is not null);
        SourceSummary.Text = filter == AiCandidateFilter.All
            ? $"共 {rows.Length} 个候选，其中 {archived} 个已收纳、{inPanels} 个已在分区。"
            : $"当前显示 {rows.Length} 个；全部候选 {_icons.Length} 个，其中 {archived} 个已收纳、{inPanels} 个已在分区。";
        UpdateSelectionCount();
    }

    private void UpdateSelectionCount() => SelectionCount.Text = $"已选 {_icons.Count(row => row.Included)} 项";

    internal HashSet<string> IncludedKeys() => _icons.Where(row => row.Included)
        .Select(row => row.SelectionKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal void RestoreSelection(HashSet<string> keys) => UpdateSelection(_icons, row => keys.Contains(row.SelectionKey));

    private void UpdateSelection(IEnumerable<IconRow> rows, Func<IconRow, bool> include)
    {
        if (_operation is not null) return;
        _changingSelection = true;
        try { foreach (var row in rows) row.Included = include(row); }
        finally { _changingSelection = false; }
        ResetDraft();
        UpdateSelectionCount();
    }

    private void SourceFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ApplyFilter();
    }

    private void SelectAllIcons_Click(object sender, RoutedEventArgs e)
    {
        var filter = CurrentFilter;
        UpdateSelection(_icons.Where(row => InFilter(row, filter)), _ => true);
    }

    private void SelectNoneIcons_Click(object sender, RoutedEventArgs e)
    {
        var filter = CurrentFilter;
        UpdateSelection(_icons.Where(row => InFilter(row, filter)), _ => false);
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
            "将向当前模型服务发送所选桌面、分区或收纳项目的名称、文件路径、可读取的快捷方式目标路径、类型、扩展名、应用名称、所在分区、格点、锁定状态、现有分区名称及你的整理要求。收纳项目使用原桌面路径。数据可能含用户名和项目名称。服务按其规则处理和计费。\n\n" +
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
        // 只有存在失败批次且会话仍然可用时才允许「重试未完成批次」。
        RetryButton.IsEnabled = !busy && !_stale && _retry is { Length: > 0 } && _session is not null;
        RetryDraftButton.IsEnabled = RetryButton.IsEnabled;
        RetryDraftButton.Visibility = _retry is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        InspectButton.IsEnabled = AnalyzeButton.IsEnabled;
        TestButton.IsEnabled = !busy && (_mock || ready is not null);
        CancelRequest.IsEnabled = StopSettingsRequest.IsEnabled = busy;
        SaveButton.IsEnabled = GrantButton.IsEnabled = !busy && profile is not null;
        PreviewButton.IsEnabled = !busy && !_stale && _suggestions.Count != 0;
        ConfirmButton.IsEnabled = !busy && !_stale;
        RefreshCandidatesButton.IsEnabled = !busy;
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
        if (_loading || _closed || DraftGrid is null) return;
        _draftPaths.Clear();
        _suggestions.Clear();
        _groups.Clear();
        DraftGrid.ItemsSource = null;
        _pending = null;
        // 输入或设置一变，上一次的批次划分就失效了，重试按钮必须跟着失效。
        _session = null;
        _request = null;
        _retry = null;
        InspectPanel.Visibility = Visibility.Collapsed;
        if (RetryButton is not null) RetryButton.IsEnabled = false;
        if (ConstraintNotice is not null)
        {
            ConstraintNotice.Text = string.Empty;
            ConstraintNotice.Visibility = Visibility.Collapsed;
        }
        // 方案一失效，后两步就没有内容可看了，必须退回第一步。
        if (_step != Step.Settings) ShowStep(Step.Choose);
        UpdateConnection();
    }

    internal void InvalidateObservation()
    {
        if (_closed) return;
        _stale = true;
        _operation?.Cancel();
        ResetDraft();
        Status.Text = "桌面已变化。点击「刷新候选」后继续整理。";
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => ShowStep(Step.Settings);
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
            InspectText.Text = JsonSerializer.Serialize(request, new JsonSerializerOptions { WriteIndented = true });
            InspectPanel.Visibility = Visibility.Visible;
            Status.Text = "已列出本次将发送的内容。确认无隐私后再生成方案。";
        }, "正在核对本次发送范围…");

    private void InspectClose_Click(object sender, RoutedEventArgs e) => InspectPanel.Visibility = Visibility.Collapsed;

    private async void Analyze_Click(object sender, RoutedEventArgs e) => await AnalyzeAsync(null);

    private async void Retry_Click(object sender, RoutedEventArgs e) => await AnalyzeAsync(_retry);

    private async Task AnalyzeAsync(int[]? only)
    {
        if (_operation is not null || _stale || _closed) return;
        if (only is null) ResetDraft();
        await RunAsync(async ct =>
        {
            var profile = ReadProfile(requireSaved: true);
            if (!_mock && (profile is null || _file.BlockRequests)) { Status.Text = "请先启用模型。"; return; }
            var request = _request ?? await CreateRequestAsync(ct);
            if (request is null) return;
            var session = _session ?? new AiOrganizeSession(_mock ? MockOrganizer() : NetworkOrganizer(), request);
            _session = session;
            _request = request;
            var result = await session.RunAsync(profile ?? DemoProfile, CurrentSecret(), _file.BlockRequests ? null : _saved?.Consent,
                only, ct, (index, total) => Status.Text = $"{(only is null ? "正在分析图标" : "正在重试未完成批次")} · {index + 1}/{total} 批");
            ct.ThrowIfCancellationRequested();
            if (_stale || _closed) return;
            if (!result.AnySuccess)
            {
                // 全部批次都失败时保留错误可操作信息，并允许只重试失败批次。
                Status.Text = DescribeFailures(result);
                RetryButton.IsEnabled = result.FailedBatches.Length > 0;
                _retry = result.FailedBatches;
                return;
            }
            _retry = result.FailedBatches;
            var selected = request.Icons.Where(icon => !icon.Locked).Select(icon => icon.Ref).ToHashSet(StringComparer.Ordinal);
            _draftPaths = _icons.Where(row => selected.Contains(row.Ref)).ToDictionary(row => row.Ref,
                row => row.Path ?? $@"C:\SmartDesktop-Demo\{row.Ref}.txt", StringComparer.Ordinal);
            PublishDraft(result);
        }, "正在分析桌面…");
    }

    private string DescribeFailures(AiOrganizeResult result)
    {
        var first = result.Failures[0];
        var extra = result.Failures.Length > 1 ? $"另有 {result.Failures.Length - 1} 批失败。" : string.Empty;
        return $"{first.Message}{extra}可重试未完成批次，也可回到分区页手动整理。";
    }

    private string? CurrentSecret() =>
        _saved?.ProtectedKey is { } protectedKey ? AiSettingsFile.Unprotect(protectedKey) : _file.SessionKey;

    private static ModelProfile DemoProfile =>
        new(ModelOrganizer.NormalizeAddress("https://example.invalid/v1")!, ModelProtocol.OpenAi, "synthetic-demo", ModelOutput.JsonObject);

    private IAiOrganizer NetworkOrganizer() => new ModelOrganizer(_http);

    /// <summary>离线演示用的确定性整理器，只读合成图标，不发起网络请求。</summary>
    private static IAiOrganizer MockOrganizer() => new DemoOrganizer();

    private sealed class DemoOrganizer : IAiOrganizer
    {
        public Task<Result<AiDraft>> AnalyzeAsync(ModelProfile profile, string? key, ModelConsent? consent,
            AiRequest request, CancellationToken ct) => Task.FromResult(SyntheticDraft(request));
    }

    private async Task<AiRequest?> CreateRequestAsync(CancellationToken ct)
    {
        IconsGrid.CommitEdit();
        var selected = _icons.Where(i => i.Included && i.Selectable).ToArray();
        var intent = Intent.Text.Trim();
        if (_stale || selected.Length == 0 || selected.Length > ModelOrganizer.MaxIcons * 12 || intent.Length == 0)
        {
            Status.Text = "请输入整理需求，并选择 1–576 个图标。";
            return null;
        }
        if (!_mock && (ReadProfile(requireSaved: true) is null || _file.BlockRequests)) return null;
        // 只有带 DesktopItem 的行需要向 Shell 复核路径与快捷方式目标；分区与收纳行用已保存的路径。
        var paths = new Dictionary<string, AiMetadata>(StringComparer.Ordinal);
        var ids = selected.Where(i => i.Item is not null).Select(i => i.Item!.ItemId).Distinct(StringComparer.Ordinal).ToArray();
        if (_metadata is not null && ids.Length != 0)
        {
            var metadata = await _metadata.ReadAsync(_source, ids, ct);
            if (!metadata.Ok) { Status.Text = metadata.Message; return null; }
            paths = metadata.Data!.ToDictionary(p => p.ItemId, StringComparer.Ordinal);
            if (selected.Any(row => row.Item is { } item && !StringComparer.OrdinalIgnoreCase.Equals(row.Path,
                    DesktopPanelStore.LocalPath(paths.GetValueOrDefault(item.ItemId)?.Path))))
            {
                Status.Text = "桌面项目路径已变化，请刷新候选。";
                return null;
            }
        }
        ct.ThrowIfCancellationRequested();
        var icons = selected.Select(i =>
        {
            var path = i.Candidate?.OriginalPath ?? i.Path;
            paths.TryGetValue(i.Item?.ItemId ?? string.Empty, out var probe);
            var shortcut = probe?.ShortcutTarget;
            var displayName = i.Name == i.Item?.PersistentKey
                ? path is { } file ? Path.GetFileName(file) : "未命名图标"
                : i.Name;
            return new AiIcon(i.Ref, displayName, i.Kind, _mock ? $@"C:\SmartDesktop-Demo\{i.Ref}.txt" : path, shortcut,
                i.Item?.Metadata?.Extension ?? Path.GetExtension(path), i.Item?.Metadata?.AppName, i.Candidate?.PanelName,
                i.Item?.CurrentCell, i.Locked);
        }).ToArray();
        return new AiRequest(intent, _source.Grid.Columns, _source.Grid.Rows, icons, BaselineGroups().ToArray());
    }

    private IEnumerable<AiGroup> BaselineGroups() => _candidates.PanelNames.Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(ModelOrganizer.MaxGroups).Select((name, index) => new AiGroup($"panel-{index + 1}", name, AiAnchor.Any));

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

    private void PublishDraft(AiOrganizeResult result)
    {
        var edited = _suggestions.Where(row => row.Eligible).ToDictionary(row => row.Icon.Ref, StringComparer.Ordinal);
        _suggestions.Clear();
        _pending = null;
        var knownGroups = _groups.Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var group in result.Groups.Where(group => !knownGroups.Contains(group.Key)))
            _groups.Add(new GroupRow(group.Key, group.Label));
        var mapped = result.Assignments.ToDictionary(a => a.Ref, StringComparer.Ordinal);
        var unresolved = result.Unresolved.ToHashSet(StringComparer.Ordinal);
        foreach (var row in _icons.Where(i => i.Included))
        {
            mapped.TryGetValue(row.Ref, out var assignment);
            var completed = assignment is not null || unresolved.Contains(row.Ref);
            var eligible = _draftPaths.ContainsKey(row.Ref) && completed;
            if (edited.TryGetValue(row.Ref, out var previous)) { _suggestions.Add(previous); continue; }
            _suggestions.Add(new SuggestionRow(row, _groups, eligible ? assignment?.Group : null,
                eligible ? assignment?.Reason ?? "可手动选择分区。" : "所在批次尚未完成，保留原状。",
                assignment?.Confidence)
            { Eligible = eligible });
        }
        // 模型一个分区都没给出时仍然可用：放入一个空的「我的分区」，由用户把图标拖进下拉框选定。
        var manual = _groups.Count == 0;
        if (manual && _suggestions.Any(s => s.Eligible))
            _groups.Add(new GroupRow("ai-" + Guid.NewGuid().ToString("N"), "我的分区"));
        DraftGrid.ItemsSource = _suggestions.ToArray();
        ShowStep(Step.Draft);
        var adopted = _suggestions.Count(r => r.Group is not null);
        if (manual)
        {
            Status.Text = result.Failures.Length > 0
                ? $"没有拿到可用的分区，{result.Failures.Length} 批未完成。可重试未完成批次，或自行新建分区。"
                : "模型没有给出分区。已放入一个空分区，可自行选择图标归属后预览。";
            RetryButton.IsEnabled = result.Failures.Length > 0;
            ShowConstraints(result.Constraints, _groups.Select(g => g.Label).ToArray());
            return;
        }
        // 一批失败时仍给出已完成部分的建议，并明确还能只重试失败批次。
        var partial = result.Failures.Length == 0 ? string.Empty :
            $" {result.CompletedBatches}/{result.TotalBatches} 批已完成。{DescribeFailures(result)}";
        Status.Text = $"建议 {_groups.Count} 个分区，{adopted} 个图标可加入。{partial}".TrimEnd();
        RetryButton.IsEnabled = result.Failures.Length > 0;
        ShowConstraints(result.Constraints, _groups.Select(g => g.Label).ToArray());
    }

    /// <summary>把「你要求 N 个分区」「保留 X」这类硬约束的核对结果直接摆在生成按钮下方。</summary>
    private void ShowConstraints(AiConstraintReport report, string[] produced)
    {
        var notes = report.Deviations.ToList();
        if (notes.Count == 0)
        {
            ConstraintNotice.Text = report.ExpectedGroups is { } expected
                ? $"已按你的要求得到 {produced.Length} 个分区（要求 {expected} 个）。"
                : string.Empty;
            ConstraintNotice.Visibility = string.IsNullOrEmpty(ConstraintNotice.Text) ? Visibility.Collapsed : Visibility.Visible;
            return;
        }
        ConstraintNotice.Text = string.Join("\n", notes);
        ConstraintNotice.Visibility = Visibility.Visible;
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

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (_operation is not null || _stale || !_mock && (ReadProfile(requireSaved: true) is null || _file.BlockRequests)) return;
        GroupsGrid.CommitEdit();
        DraftGrid.CommitEdit();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = _suggestions.Where(row => row.Eligible && row.Adopt && row.Group is not null && _draftPaths.ContainsKey(row.Icon.Ref))
            .ToLookup(row => row.Group!, StringComparer.Ordinal);
        var desktop = _mock ? null : DesktopArchive.UserDesktop;
        // 每条按来源决定动作：桌面文件搬入收纳、已收纳项只重新分组、分区外的引用只改引用、未选中保持原状。
        var groups = _groups.Select(group => new AiPanelGroup(group.Label.Trim(), candidates[group.Key]
            .Select(row =>
            {
                var path = _draftPaths[row.Icon.Ref];
                var archiveDesktopItem = DesktopArchive.IsDirectChild(path, desktop) || CanArchiveShared?.Invoke(path) == true;
                var action = row.Icon.Candidate is { } candidate ? AiCandidates.Decide(candidate, selected: true, canArchive: archiveDesktopItem) :
                    archiveDesktopItem ? AiCandidateAction.Archive : AiCandidateAction.Reference;
                return new AiPanelItem(row.Icon.Item?.ItemId ?? row.Icon.Ref, row.Name, path, action, row.Icon.Candidate?.PanelName);
            })
            .Where(item => seen.Add(item.Path)).ToArray())).Where(group => group.Count > 0).ToArray();
        if (groups.Length == 0) { Status.Text = "请至少采纳一个具有本地路径的图标。"; return; }
        if (groups.Any(g => g.Name.Length is < 1 or > 32 || g.Name.Any(char.IsControl)) ||
            groups.Select(g => g.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != groups.Length)
        {
            Status.Text = "请输入 1–32 字且不重复的分区名称。";
            return;
        }
        var plan = new AiDesktopPanelPlan(groups, _icons.Length - seen.Count);
        ShowPreview(plan);
    }

    /// <summary>第 3 步：把方案摆在同一页，确认与返回都不再开新窗口。</summary>
    private void ShowPreview(AiDesktopPanelPlan plan)
    {
        _pending = plan;
        PreviewHeader.Text = $"{plan.Groups.Length} 个分区 · {plan.Count} 个图标";
        var counts = plan.Groups.SelectMany(group => group.Items)
            .GroupBy(item => item.Action).ToDictionary(group => group.Key, group => group.Count());
        int Count(AiCandidateAction action) => counts.GetValueOrDefault(action);
        var archive = Count(AiCandidateAction.Archive);
        PreviewCounts.Text =
            $"桌面搬入收纳 {archive} 项 · 已收纳项目重新分组 {Count(AiCandidateAction.Regroup)} 项 · " +
            $"仅移动分区引用 {Count(AiCandidateAction.Reference)} 项 · 保持原状 {plan.Omitted} 项。";
        var notices = new List<string>();
        if (_retry is { Length: > 0 }) notices.Add($"本次仅应用已完成的建议。{_retry.Length} 个未完成批次中的项目保持原状。");
        if (archive > 0) notices.Add("已收纳项目可从「分区」页恢复到桌面。同步桌面的变更可能同步到其他设备。");
        var sharedMoves = plan.Moves.Count(item => CanArchiveShared?.Invoke(item.Path) == true);
        if (sharedMoves > 0) notices.Add($"将收纳 {sharedMoves} 个公用桌面快捷方式。所有账户的桌面都会少掉这些图标，Windows 可能要求管理员确认。");
        PreviewWarning.Text = string.Join("\n", notices);
        PreviewWarning.Visibility = notices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PreviewGroups.Children.Clear();
        foreach (var group in plan.Groups)
        {
            var items = new StackPanel();
            foreach (var item in group.Items)
                items.Children.Add(new TextBlock
                {
                    Text = item.Archive && CanArchiveShared?.Invoke(item.Path) == true ? $"{item.Name} · 收纳公用桌面快捷方式" :
                        item.PreviousPanel is { } from ? $"{item.Name} · 从「{from}」{item.Verb}" : $"{item.Name} · {item.Verb}", ToolTip = item.Path,
                    Style = (Style)FindResource("Body"), Margin = new Thickness(12, 2, 0, 2)
                });
            PreviewGroups.Children.Add(new Expander
            {
                Header = $"{group.Name} · {group.Count} 项", Content = items,
                IsExpanded = plan.Groups.Length <= 4, Margin = new Thickness(0, 0, 0, 8)
            });
        }
        ShowStep(Step.Review);
    }

    private void PreviewBack_Click(object sender, RoutedEventArgs e) => ShowStep(Step.Draft);

    private async void ConfirmPreview_Click(object sender, RoutedEventArgs e)
    {
        if (_pending is not { } plan || _stale || _closed) return;
        if (!_mock && (ReadProfile(requireSaved: true) is null || _file.BlockRequests)) return;
        await RunAsync(async ct =>
        {
            if (!_mock)
            {
                // 只用桌面扫描来的图标做路径复核；分区与收纳来源的路径来自本机存储，由应用阶段再校验。
                var onDesktop = _source.Items.Select(item => item.ItemId).ToHashSet(StringComparer.Ordinal);
                var entries = plan.Groups.SelectMany(group => group.Items)
                    .Where(item => onDesktop.Contains(item.Id)).ToArray();
                if (_metadata is not null && entries.Length != 0)
                {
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
            }
            ct.ThrowIfCancellationRequested();
            if (_stale || _closed) return;
            if (ApplyPlan?.Invoke(plan) is { } failure)
            {
                Status.Text = failure;
                return;
            }
            Accepted = plan;
            _pending = null;
            Status.Text = $"已应用 {plan.Groups.Length} 个分区，共 {plan.Count} 个图标。";
            Applied?.Invoke(plan);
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
            if (!_closed) Status.Text = $"{message.Replace("正在", string.Empty).TrimEnd('…', '。')}未完成（{ex.GetType().Name}）。请检查设置或重试。";
        }
        finally
        {
            _operation = null;
            UpdateConnection();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => Dispose();

    /// <summary>页面被替换或窗口关闭时释放网络连接并取消在途请求。</summary>
    internal void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _operation?.Cancel();
        _http.Dispose();
    }

    internal async Task ExerciseDemoAsync()
    {
        Intent.Text = "请把课程资料和应用分成不同的桌面分区";
        await ToggleFirstRowAsync(IconsGrid, _icons[0]);
        if (_icons[0].Included)
            throw new InvalidOperationException("参与复选框没有更新发送范围。");
        AnalyzeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        while (_operation is not null) await Task.Yield();
        if (Step2Panel.Visibility != Visibility.Visible || _suggestions.Count == 0)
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
        // 返回编辑：同一页退回第 2 步，草稿与改名都要保留。
        PreviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (Step3Panel.Visibility != Visibility.Visible || _pending is null)
            throw new InvalidOperationException("预览应停留在同一页的第 3 步。");
        PreviewBackButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (Accepted is not null || Step2Panel.Visibility != Visibility.Visible || toolsGroup.Label != "已改名的工具组")
            throw new InvalidOperationException("返回编辑应保留本次分区草稿并取消确认。");
        PreviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        ConfirmButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        while (_operation is not null) await Task.Yield();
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

    /// <summary>一行候选：桌面图标带 DesktopItem，分区／收纳来源只有候选记录与路径。</summary>
    public sealed class IconRow(DesktopItem? item, string reference, AiCandidate? candidate, string? path,
        bool locked, bool pathAvailable) : RowModel
    {
        private bool _included = item is null or { Kind: not ItemKind.Unsupported } && !locked;
        public DesktopItem? Item { get; } = item;
        public string Ref { get; } = reference;
        internal string SelectionKey => Path ?? Item?.PersistentKey ?? Ref;
        public AiCandidate? Candidate { get; } = candidate;
        public string? Path { get; } = path;
        public bool Locked { get; } = locked;
        public string Name => Item?.DisplayName ?? Candidate?.Name ?? AiCandidate.NameOf(Path ?? string.Empty);
        public string Kind => Item?.Kind.ToString() ?? (Path is { } local && Directory.Exists(local) ? "Folder" :
            System.IO.Path.GetExtension(Path)?.ToLowerInvariant() is ".lnk" or ".url" ? "Shortcut" : "File");
        public string Original => Candidate?.PanelName ?? "未分区";
        public string Origin => Candidate?.Source switch
        {
            AiCandidateSource.Desktop => "桌面",
            AiCandidateSource.Panel => "分区",
            AiCandidateSource.Archive => "已收纳",
            _ => Item is null ? "分区" : "桌面"
        };
        public string ArchivedText => Candidate?.Archived == true ? "是" : "否";
        public string PanelName => Candidate?.PanelName ?? string.Empty;
        /// <summary>文件找不到时不允许参与，避免把已丢失的项目当作可搬移对象。</summary>
        public bool Selectable => pathAvailable && !Locked && Item?.Kind != ItemKind.Unsupported && (Candidate?.Selectable ?? true);
        public string Availability => Selectable ? string.Empty : Candidate?.Unavailable ?? "图标已锁定或路径不可用。";
        public bool Included { get => _included && Selectable; set => Set(ref _included, value && Selectable); }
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
