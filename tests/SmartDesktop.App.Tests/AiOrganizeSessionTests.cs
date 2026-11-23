using SmartDesktop.Application;
using SmartDesktop.Contracts;
using Xunit;

namespace SmartDesktop.App.Tests;

/// <summary>跨批一致性：局部失败只丢该批，后续批次沿用已确定的分区名称。</summary>
public sealed class AiOrganizeSessionTests
{
    private static readonly ModelProfile Profile =
        new(ModelOrganizer.NormalizeAddress("https://example.invalid/v1")!, ModelProtocol.OpenAi, "demo-model", ModelOutput.JsonObject);

    private static readonly ModelConsent Consent =
        new("https://example.invalid/v1/", ModelProtocol.OpenAi, ModelOrganizer.NoticeVersion, DateTimeOffset.UtcNow);

    [Fact]
    public async Task OneFailingBatchNoLongerDiscardsTheBatchesThatSucceeded()
    {
        var fake = new BatchFake((icons, call) =>
            call == 2 ? Result<AiDraft>.Failure(ErrorCodes.AiRateLimit, "限流") : Draft(icons, "tools", "工具"));
        var session = new AiOrganizeSession(fake, Request(100));
        var result = await session.RunAsync(Profile, "k", Consent, null, default);

        Assert.Equal(3, result.TotalBatches);
        Assert.Equal(2, result.CompletedBatches);
        Assert.False(result.Complete);
        Assert.True(result.AnySuccess);
        Assert.Equal([2], result.FailedBatches);
        Assert.Equal("AI_RATE_LIMIT", Assert.Single(result.Failures).Code);
        // 成功的两批共 96 个图标，失败的 4 个不进入建议。
        Assert.Equal(96, result.Assignments.Length);
        Assert.Equal(4, Request(100).Icons.Length - result.Assignments.Length);
    }

    [Fact]
    public async Task RetryingOnlyTheFailedBatchCompletesTheDraftWithoutDuplicates()
    {
        var attempts = 0;
        var fake = new BatchFake((icons, call) =>
        {
            if (call != 2) return Draft(icons, "tools", "工具");
            attempts++;
            return attempts == 1
                ? Result<AiDraft>.Failure(ErrorCodes.AiTruncated, "截断")
                : Draft(icons, "tools", "工具");
        });
        var session = new AiOrganizeSession(fake, Request(100));
        var first = await session.RunAsync(Profile, "k", Consent, null, default);
        Assert.Single(first.Failures);

        var second = await session.RunAsync(Profile, "k", Consent, first.FailedBatches, default);
        Assert.True(second.Complete);
        Assert.Empty(second.Failures);
        Assert.Equal(100, second.Assignments.Length);
        Assert.Single(second.Groups);
        // 重试只请求失败的那一批（100 个图标 = 48 + 48 + 4），已成功的批次不会被再次提交。
        Assert.Equal([48, 48, 4, 4], fake.SeenIconCounts);
    }

    [Fact]
    public async Task LaterBatchesReuseTheNamesEstablishedByEarlierBatches()
    {
        var fake = new BatchFake((icons, call) => Draft(icons,
            call == 1 ? "docs" : "docs-" + call,
            call == 1 ? "文档" : "文档"));
        var session = new AiOrganizeSession(fake, Request(100));
        var result = await session.RunAsync(Profile, "k", Consent, null, default);

        // 三批都自称「文档」，应折叠为同一分区，而不是三个同名卡片。
        Assert.Equal("文档", Assert.Single(result.Groups).Label);
        Assert.Equal(100, result.Assignments.Length);
        Assert.All(result.Assignments, a => Assert.Equal(result.Groups[0].Key, a.Group));
    }

    [Fact]
    public async Task DifferentLabelsProduceDifferentGroupsAndKeysStayUnique()
    {
        var fake = new BatchFake((icons, call) => Draft(icons, "same-key", "名称" + call));
        var session = new AiOrganizeSession(fake, Request(60));
        var result = await session.RunAsync(Profile, "k", Consent, null, default);

        Assert.Equal(2, result.Groups.Length);
        Assert.Equal(2, result.Groups.Select(g => g.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(result.Groups, g => Assert.Equal(AiAnchor.Any, g.Anchor));
    }

    [Fact]
    public async Task BaselineGroupsFromTheTemplateAreStillAvailableToTheModel()
    {
        var baseline = new AiGroup("study", "课程", AiAnchor.Any);
        var fake = new BatchFake((icons, _) => Draft(icons, "tools", "工具"));
        var session = new AiOrganizeSession(fake, Request(10) with { Groups = [baseline] });
        var result = await session.RunAsync(Profile, "k", Consent, null, default);

        Assert.Contains("study", fake.SeenGroups[0].Select(g => g.Key));
        Assert.Single(result.Groups);
    }

    [Fact]
    public async Task EveryRequestKeepsTheIconCountWithinThePerRequestLimit()
    {
        var fake = new BatchFake((icons, _) => Draft(icons, "tools", "工具"));
        await new AiOrganizeSession(fake, Request(500)).RunAsync(Profile, "k", Consent, null, default);
        Assert.All(fake.SeenIconCounts, count => Assert.InRange(count, 1, ModelOrganizer.MaxIcons));
        Assert.Equal(11, fake.SeenIconCounts.Count);
    }

    [Fact]
    public async Task CancellationDuringALaterBatchKeepsTheCompletedBatches()
    {
        using var cts = new CancellationTokenSource();
        var fake = new BatchFake((icons, call) =>
        {
            if (call == 1)
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            }
            return Draft(icons, "tools", "工具");
        });
        var session = new AiOrganizeSession(fake, Request(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.RunAsync(Profile, "k", Consent, null, cts.Token));
        Assert.Equal(48, session.Assignments.Length);
    }

    [Fact]
    public async Task ProgressIsReportedPerBatchSoTheUiCanShowAMovingCounter()
    {
        var fake = new BatchFake((icons, _) => Draft(icons, "tools", "工具"));
        var seen = new List<(int Index, int Total)>();
        await new AiOrganizeSession(fake, Request(100)).RunAsync(Profile, "k", Consent, null, default,
            (index, total) => seen.Add((index, total)));
        Assert.Equal([(0, 3), (1, 3), (2, 3)], seen);
    }

    [Fact]
    public async Task FailedBatchLeavesNoDanglingAssignmentForItsIcons()
    {
        var fake = new BatchFake((icons, call) =>
            call == 0 ? Draft(icons, "tools", "工具") : Result<AiDraft>.Failure(ErrorCodes.AiService, "服务不可用"));
        var result = await new AiOrganizeSession(fake, Request(100)).RunAsync(Profile, "k", Consent, null, default);

        Assert.Equal(48, result.Assignments.Length);
        Assert.Equal(2, result.Failures.Length);
        var refs = result.Assignments.Select(a => a.Ref).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(48, refs.Count);
    }

    private static AiRequest Request(int count) => new("按用途分区", 8, 6,
        Enumerable.Range(0, count)
            .Select(i => new AiIcon($"i{i + 1}", $"合成图标 {i + 1}.txt", "File", $@"C:\Synthetic\合成图标 {i + 1}.txt",
                null, ".txt", null, "other", null, false))
            .ToArray(), []);

    private static Result<AiDraft> Draft(AiIcon[] icons, string key, string label) => Result<AiDraft>.Success(
        new AiDraft([new AiGroup(key, label, AiAnchor.Any)],
            icons.Select(i => new AiAssignment(i.Ref, key, "同类用途", 0.7)).ToArray(), []));

    private sealed class BatchFake(Func<AiIcon[], int, Result<AiDraft>> respond) : IAiOrganizer
    {
        public List<AiGroup[]> SeenGroups { get; } = [];
        public List<int> SeenIconCounts { get; } = [];

        public Task<Result<AiDraft>> AnalyzeAsync(ModelProfile profile, string? key, ModelConsent? consent,
            AiRequest request, CancellationToken ct)
        {
            SeenGroups.Add(request.Groups);
            SeenIconCounts.Add(request.Icons.Length);
            return Task.FromResult(respond(request.Icons, SeenIconCounts.Count - 1));
        }
    }
}
