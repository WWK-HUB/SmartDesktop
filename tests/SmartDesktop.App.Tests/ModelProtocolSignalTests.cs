using System.Net;
using System.Text;
using System.Text.Json;
using SmartDesktop.Application;
using SmartDesktop.Contracts;
using Xunit;

namespace SmartDesktop.App.Tests;

/// <summary>协议层面的失败分类：区分截断、拒绝、工具调用和格式不支持，与格式错误分开。</summary>
public sealed class ModelProtocolSignalTests
{
    private static readonly AiRequest Request = new("课程资料放左侧", 8, 6,
        [new("i1", "合成数据.pdf", "File", @"C:\Synthetic\课程\合成数据.pdf", null, ".pdf", null, "office", new(2, 1), false)], []);

    private const string Draft = """{"groups":[{"key":"study","label":"课程","anchor":"left"}],"assignments":[{"ref":"i1","group":"study","reason":"课程目录","confidence":0.8}],"unresolved":[]}""";

    [Theory]
    [InlineData("length", ErrorCodes.AiTruncated)]
    [InlineData("content_filter", ErrorCodes.AiRefused)]
    [InlineData("tool_calls", ErrorCodes.AiToolCalls)]
    [InlineData("function_call", ErrorCodes.AiToolCalls)]
    [InlineData("max_tokens", ErrorCodes.AiBadOutput)]
    [InlineData("", ErrorCodes.AiBadOutput)]
    [InlineData("weird", ErrorCodes.AiBadOutput)]
    public async Task OpenAiFinishReasonsMapToDistinctErrorsWithoutLosingActionability(string finish, string expected)
    {
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(OpenAi(Draft, finish))));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi), "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.Equal(expected, result.Code);
        Assert.Null(result.Data);
        Assert.DoesNotContain("{", result.Message);
        // 可恢复的原因必须给出下一步，不可恢复的必须指出替代做法。
        Assert.True(result.Message.Contains("重试", StringComparison.Ordinal) ||
                    result.Message.Contains("手动分区", StringComparison.Ordinal), result.Message);
    }

    [Theory]
    [InlineData("max_tokens", ErrorCodes.AiTruncated)]
    [InlineData("refusal", ErrorCodes.AiRefused)]
    [InlineData("tool_use", ErrorCodes.AiToolCalls)]
    [InlineData("pause_turn", ErrorCodes.AiTruncated)]
    [InlineData("end_turn", null)]
    public async Task AnthropicStopReasonsAreParsedIndividually(string stop, string? expected)
    {
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(Anthropic(Draft, stop))));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.Anthropic), "k", Consent(ModelProtocol.Anthropic), Request, default);
        if (expected is null) Assert.True(result.Ok, result.Message);
        else Assert.Equal(expected, result.Code);
    }

    [Fact]
    public async Task AnthropicThinkingBlocksAreSkippedButToolBlocksAreReported()
    {
        var withThinking = $$"""
            {"stop_reason":"end_turn","content":[{"type":"thinking","thinking":"internal"},{"type":"text","text":{{JsonSerializer.Serialize(Draft)}}}]}
            """;
        using var thinking = new HttpClient(new Stub((_, _) => Task.FromResult(Ok(withThinking))));
        var result = await Organizer(thinking).AnalyzeAsync(Profile(ModelProtocol.Anthropic), "k", Consent(ModelProtocol.Anthropic), Request, default);
        Assert.True(result.Ok, result.Message);

        var withTool = """
            {"stop_reason":"end_turn","content":[{"type":"tool_use","id":"t","name":"x","input":{}}]}
            """;
        using var tools = new HttpClient(new Stub((_, _) => Task.FromResult(Ok(withTool))));
        result = await Organizer(tools).AnalyzeAsync(Profile(ModelProtocol.Anthropic), "k", Consent(ModelProtocol.Anthropic), Request, default);
        Assert.Equal(ErrorCodes.AiToolCalls, result.Code);
    }

    [Theory]
    [InlineData("```json\n{\"groups\":[],\"assignments\":[],\"unresolved\":[\"i1\"]}\n```")]
    [InlineData("```\n{\"groups\":[],\"assignments\":[],\"unresolved\":[\"i1\"]}\n```")]
    public void SingleCompleteOuterFenceIsStripped(string content) =>
        Assert.StartsWith("{\"groups\"", ModelOrganizer.UnwrapFence(content), StringComparison.Ordinal);

    [Theory]
    [InlineData("```json\n{\"a\":1}\n```\ntrailing")]
    [InlineData("text before\n```json\n{}\n```")]
    [InlineData("```json\n{}\n```\n```json\n{}\n```")]
    [InlineData("```python\n{}\n```")]
    public void FencesThatAreNotOneCompleteWrapperStayUntouched(string content) =>
        Assert.Equal(content.Trim(), ModelOrganizer.UnwrapFence(content));

    [Fact]
    public async Task FencedCompatibleReplyStillReachesAnEditableDraft()
    {
        var fenced = "```json\n" + Draft + "\n```";
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(OpenAi(fenced, "stop"))));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi) with { Output = ModelOutput.PlainJson },
            "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.True(result.Ok, result.Message);
        Assert.Equal("study", Assert.Single(result.Data!.Groups).Key);
    }

    [Fact]
    public async Task TruncatedJsonIsReportedAsTruncationNotAsGenericFormatError()
    {
        // finish_reason=length 即使正文恰好还能解析，也必须按截断处理，不能当成可用方案。
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(OpenAi(Draft, "length"))));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi), "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.Equal(ErrorCodes.AiTruncated, result.Code);
        Assert.Contains("截断", result.Message);
    }

    [Fact]
    public async Task UnsupportedStructuredModeIsClassifiedSeparatelyFromOtherRejections()
    {
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("{\"error\":{\"message\":\"response_format json_schema is not supported\"}}")
        })));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi) with { Output = ModelOutput.JsonSchema },
            "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.Equal(ErrorCodes.AiOutputModeUnsupported, result.Code);
        Assert.Contains("普通 JSON", result.Message);
    }

    [Fact]
    public async Task RejectionWithoutTheMarkerStaysAGenericRequestRejection()
    {
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("{\"error\":{\"message\":\"max_tokens is too large\"}}")
        })));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi), "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.Equal(ErrorCodes.AiRequestRejected, result.Code);
    }

    [Fact]
    public async Task RateLimitHonoursRetryAfterAndStopsAfterTheBoundedAttempts()
    {
        var calls = 0;
        using var client = new HttpClient(new Stub((_, _) =>
        {
            calls++;
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{}") };
            response.Headers.RetryAfter = new(TimeSpan.FromMilliseconds(1));
            return Task.FromResult(response);
        }));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi), "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.Equal(ErrorCodes.AiRateLimit, result.Code);
        Assert.InRange(calls, 2, 3);
    }

    [Fact]
    public async Task RetryAfterBeyondTheBudgetFailsImmediatelyWithoutSpinning()
    {
        var calls = 0;
        using var client = new HttpClient(new Stub((_, _) =>
        {
            calls++;
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{}") };
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(600));
            return Task.FromResult(response);
        }));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi), "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.Equal(ErrorCodes.AiRateLimit, result.Code);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task TransientGatewayErrorIsRetriedThenSucceeds()
    {
        var calls = 0;
        using var client = new HttpClient(new Stub((_, _) =>
        {
            calls++;
            if (calls == 1)
            {
                var busy = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") };
                busy.Headers.RetryAfter = new(TimeSpan.FromMilliseconds(1));
                return Task.FromResult(busy);
            }
            return Task.FromResult(OpenAi(Draft, "stop"));
        }));
        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi), "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.True(result.Ok, result.Message);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task RepeatedGatewayFailureIsReportedAsServiceFailureRatherThanRateLimit()
    {
        var calls = 0;
        using var client = new HttpClient(new Stub((_, _) =>
        {
            calls++;
            var unavailable = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") };
            unavailable.Headers.RetryAfter = new(TimeSpan.Zero);
            return Task.FromResult(unavailable);
        }));

        var result = await Organizer(client).AnalyzeAsync(Profile(ModelProtocol.OpenAi), "k", Consent(ModelProtocol.OpenAi), Request, default);
        Assert.Equal(ErrorCodes.AiService, result.Code);
        Assert.InRange(calls, 2, 3);
    }

    [Fact]
    public void UnsupportedOutputModesAreDetectedPerProtocol()
    {
        Assert.False(ModelOrganizer.SupportsOutput(ModelProtocol.Anthropic, ModelOutput.JsonObject));
        Assert.True(ModelOrganizer.SupportsOutput(ModelProtocol.Anthropic, ModelOutput.JsonSchema));
        Assert.True(ModelOrganizer.SupportsOutput(ModelProtocol.OpenAi, ModelOutput.JsonObject));
        Assert.True(ModelOrganizer.SupportsOutput(ModelProtocol.OpenAi, ModelOutput.JsonSchema));
    }

    private static ModelOrganizer Organizer(HttpClient client) => new(client);

    private static ModelProfile Profile(ModelProtocol protocol) =>
        new(ModelOrganizer.NormalizeAddress("https://example.invalid/v1")!, protocol, "demo-model", ModelOutput.JsonObject);

    private static ModelConsent Consent(ModelProtocol protocol) =>
        new("https://example.invalid/v1/", protocol, ModelOrganizer.NoticeVersion, DateTimeOffset.UtcNow);

    private static HttpResponseMessage OpenAi(string content, string finish) => Ok(JsonSerializer.Serialize(
        new { choices = new[] { new { finish_reason = finish, message = new { content } } } }));

    private static HttpResponseMessage Anthropic(string content, string stop) => Ok(JsonSerializer.Serialize(
        new { stop_reason = stop, content = new[] { new { type = "text", text = content } } }));

    private static HttpResponseMessage Ok(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            handle(request, ct);
    }
}
