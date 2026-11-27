using SmartDesktop.Application;

namespace SmartDesktop.App.Tests;

public sealed class AiCandidateTests
{
    private static string Desktop(string name) => $@"C:\Users\Synthetic\Desktop\{name}";
    private static string Stored(string id, string name) => $@"C:\Users\Synthetic\SmartDesktop 收纳\{id}\{name}";

    private static readonly string[] Panels = ["工作", "工具"];

    private static AiCandidatePanel[] SamplePanels(string storedPath) =>
    [
        new("工作", [Desktop("合同.docx")], false),
        new("工具", [storedPath], true)
    ];

    private static readonly AiCandidateArchive[] Archive =
    [
        new(Desktop("工具.lnk"), Stored("a1", "工具.lnk"))
    ];

    [Fact]
    public void MergesDesktopPanelsAndArchiveWithoutDuplicatingPaths()
    {
        var stored = Stored("a1", "工具.lnk");
        var set = AiCandidates.Collect(
            [Desktop("合同.docx"), Desktop("游戏.lnk")], SamplePanels(stored), Archive);

        // 桌面上的合同.docx 同时被「工作」引用，仍是同一个文件，只能出现一次。
        Assert.Equal(3, set.Items.Length);
        Assert.Equal(2, set.Items.Count(item => item.Source == AiCandidateSource.Desktop));
        Assert.Single(set.Items, item => item.Archived);
        Assert.Contains(set.Items, item => item.Name == "游戏" && item.Source == AiCandidateSource.Desktop);
        Assert.Equal(["工作", "工具"], set.PanelNames);
    }

    [Fact]
    public void ArchivedItemKeepsItsPanelNameAndReportsArchived()
    {
        var stored = Stored("a1", "工具.lnk");
        var set = AiCandidates.Collect([], SamplePanels(stored), Archive);
        var item = Assert.Single(set.Items, candidate => candidate.Archived);

        Assert.Equal("工具", item.PanelName);
        Assert.Equal(AiCandidateSource.Archive, item.Source);
        Assert.Equal("工具", item.Name);
        Assert.Equal(Desktop("工具.lnk"), item.OriginalPath);
        Assert.Equal(stored, item.Path);
        Assert.True(item.Selectable);
    }

    [Fact]
    public void DesktopFileThatIsAlsoReferencedStaysDesktopButKeepsPanelName()
    {
        var set = AiCandidates.Collect([Desktop("合同.docx")], SamplePanels(Stored("a1", "工具.lnk")), Archive);
        var item = Assert.Single(set.Items, candidate => candidate.Name == "合同.docx");

        Assert.Equal(AiCandidateSource.Desktop, item.Source);
        Assert.Equal("工作", item.PanelName);
        Assert.False(item.Archived);
    }

    [Fact]
    public void FiltersSplitDesktopRemainingFromPanelMembers()
    {
        var stored = Stored("a1", "工具.lnk");
        var set = AiCandidates.Collect(
            [Desktop("合同.docx"), Desktop("游戏.lnk")], SamplePanels(stored), Archive);

        Assert.Equal(3, set.Filter(AiCandidateFilter.All).Length);
        var remaining = set.Filter(AiCandidateFilter.DesktopRemaining);
        Assert.Single(remaining);
        Assert.Equal("游戏", remaining[0].Name);
        Assert.Equal(2, set.Filter(AiCandidateFilter.InPanels).Length);
    }

    [Fact]
    public void MissingFilesBecomeUnselectableWithAReadableReason()
    {
        var stored = Stored("a1", "工具.lnk");
        var set = AiCandidates.Collect(
            [Desktop("合同.docx")], SamplePanels(stored), Archive,
            exists: path => !path.EndsWith("合同.docx", StringComparison.OrdinalIgnoreCase));

        var missing = Assert.Single(set.Items, candidate => !candidate.Selectable);
        Assert.Equal("合同.docx", missing.Name);
        Assert.Contains("重新扫描", missing.Unavailable);
        Assert.Equal(AiCandidateAction.Keep, AiCandidates.Decide(missing, selected: true));
    }

    [Theory]
    [InlineData(true, false, AiCandidateSource.Desktop, AiCandidateAction.Reference)]
    [InlineData(true, true, AiCandidateSource.Desktop, AiCandidateAction.Regroup)]
    [InlineData(true, false, AiCandidateSource.Panel, AiCandidateAction.Reference)]
    [InlineData(false, false, AiCandidateSource.Desktop, AiCandidateAction.Keep)]
    public void ActionsSeparateArchiveRegroupReferenceAndKeep(
        bool selected, bool archived, AiCandidateSource source, AiCandidateAction expected)
    {
        var candidate = new AiCandidate("id", "名称", Desktop("名称.lnk"), source, archived,
            PanelName: null, ShortcutTarget: null, Selectable: true, Unavailable: null);
        Assert.Equal(expected, AiCandidates.Decide(candidate, selected));
    }

    [Fact]
    public void VerifiedPersonalPathCanBeArchivedEvenIfFoundThroughAnExistingPanel()
    {
        var set = AiCandidates.Collect([], SamplePanels(Stored("a1", "工具.lnk")), Archive);
        var reference = Assert.Single(set.Items, item => item.Source == AiCandidateSource.Panel);
        Assert.Equal(AiCandidateAction.Archive, AiCandidates.Decide(reference, selected: true, canArchive: true));
    }

    [Fact]
    public void ResetSummaryCountsRestoredAndReferenceOnlyItems()
    {
        var stored = Stored("a1", "工具.lnk");
        var panels = new AiCandidatePanel[]
        {
            new("工作", [Desktop("合同.docx"), Desktop("游戏.lnk")], false),
            new("工具", [stored, Desktop("合同.docx")], true)
        };

        var summary = AiReset.Summarize(panels, Archive);

        Assert.Equal(2, summary.Panels);
        Assert.Equal(1, summary.Restored);
        Assert.Equal(2, summary.ReferencesOnly);
        Assert.Contains("2 个分区", summary.Describe());
        Assert.Contains("1 个已收纳项目", summary.Describe());
    }

    [Fact]
    public void EmptyResetDescribesItselfWithoutAskingForConfirmation()
    {
        var summary = AiReset.Summarize([], []);
        Assert.Equal(AiResetSummary.Empty, summary);
        Assert.Contains("没有分区", summary.Describe());
        Assert.Equal(0, summary.Total);
    }

    [Fact]
    public void ResetSummaryIncludesArchivedFilesWithoutAnyRemainingPanelReference()
    {
        var summary = AiReset.Summarize([], Archive);

        Assert.Equal(new AiResetSummary(0, 1, 0), summary);
        Assert.Contains("1 个已收纳项目", summary.Describe());
    }

    [Fact]
    public void SecondPassOnAMixedSampleOnlyArchivesVerifiedShortcuts()
    {
        // 第一次已把「工具」收纳；第二次同时选桌面剩余与已收纳项目换分组。
        var stored = Stored("a1", "工具.lnk");
        var set = AiCandidates.Collect(
            [Desktop("合同.docx"), Desktop("游戏.lnk")], SamplePanels(stored), Archive);

        var selected = set.Items.ToArray();
        var actions = selected.Select(item => AiCandidates.Decide(item, selected: true,
            canArchive: item.Path == Desktop("游戏.lnk"))).ToArray();

        // 已收纳的项目只换引用，不再搬第二次。
        Assert.Equal(AiCandidateAction.Regroup, actions[Array.FindIndex(selected, i => i.Archived)]);
        Assert.Single(actions, action => action == AiCandidateAction.Archive);
        Assert.Equal(AiCandidateAction.Reference, actions[Array.FindIndex(selected, item => item.Path == Desktop("合同.docx"))]);

        // 取消所有分区时，已收纳的仍然会被恢复到桌面：搬过的文件不会留在收纳目录。
        var summary = AiReset.Summarize(SamplePanels(stored), Archive);
        Assert.Equal(1, summary.Restored);
        Assert.Equal(1, summary.ReferencesOnly);
    }

    [Fact]
    public void UnselectedCandidatesStayUntouched()
    {
        var stored = Stored("a1", "工具.lnk");
        var set = AiCandidates.Collect(
            [Desktop("合同.docx"), Desktop("游戏.lnk")], SamplePanels(stored), Archive);

        var kept = set.Items.Where(item => AiCandidates.Decide(item, selected: false) == AiCandidateAction.Keep);

        Assert.Equal(set.Items.Length, kept.Count());
    }
}
