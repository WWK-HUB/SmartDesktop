using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SmartDesktop.Application;
using SmartDesktop.Contracts;
using Xunit;

namespace SmartDesktop.App.Tests;

public sealed class ModelOrganizerTests
{
    private static readonly AiRequest Request = new("课程资料放左侧", 8, 6,
        [new("i1", "合成数据.pdf", "File", @"C:\Synthetic\课程\合成数据.pdf", null, ".pdf", null, "office", new(2, 1), false)], []);
    private const string Response = """{"groups":[{"key":"study","label":"课程","anchor":"left"}],"assignments":[{"ref":"i1","group":"study","reason":"课程目录","confidence":0.8}],"unresolved":[]}""";

    [Theory]
    [InlineData(ModelProtocol.OpenAi, "chat/completions")]
    [InlineData(ModelProtocol.Anthropic, "messages")]
    public async Task SendsProtocolSpecificEnvelopeWithSyntheticDataAndValidatesTheReply(ModelProtocol protocol, string route)
    {
        using var client = new HttpClient(new Stub(async (message, ct) =>
        {
            Assert.Equal("https://example.invalid/gateway/v1/" + route, message.RequestUri!.AbsoluteUri);
            using var json = JsonDocument.Parse(await message.Content!.ReadAsStringAsync(ct));
            Assert.Equal("demo-model", json.RootElement.GetProperty("model").GetString());
            Assert.False(json.RootElement.GetProperty("stream").GetBoolean());
            var messages = json.RootElement.GetProperty("messages");
            if (protocol == ModelProtocol.OpenAi)
            {
                Assert.Equal("fake-key", message.Headers.Authorization?.Parameter);
                Assert.Equal("json_object", json.RootElement.GetProperty("response_format").GetProperty("type").GetString());
                Assert.Equal("system", messages[0].GetProperty("role").GetString());
            }
            else
            {
                Assert.Null(message.Headers.Authorization);
                Assert.Equal("fake-key", message.Headers.GetValues("x-api-key").Single());
                Assert.Equal("2023-06-01", message.Headers.GetValues("anthropic-version").Single());
                Assert.Contains("图标", json.RootElement.GetProperty("system").GetString());
            }
            using var payload = JsonDocument.Parse(messages.EnumerateArray().Last().GetProperty("content").GetString()!);
            var icon = payload.RootElement.GetProperty("icons")[0];
            Assert.Equal(Request.Icons[0].Path, icon.GetProperty("path").GetString());
            Assert.False(icon.TryGetProperty("itemId", out _));
            Assert.False(icon.TryGetProperty("persistentKey", out _));
            Assert.DoesNotContain("fake-key", payload.RootElement.GetRawText());
            return Reply(protocol, Response);
        }));
        var profile = Profile(protocol);
        var result = await new ModelOrganizer(client).AnalyzeAsync(profile, "fake-key", Consent(profile), Request, default);
        Assert.True(result.Ok, result.Message);
        Assert.Equal(AiAnchor.Left, Assert.Single(result.Data!.Groups).Anchor);
    }

    [Fact]
    public async Task ValidatesOnePartitionPerIconForAFullBatch()
    {
        var icons = Enumerable.Range(1, ModelOrganizer.MaxIcons)
            .Select(index => Request.Icons[0] with { Ref = $"i{index}" }).ToArray();
        var groups = icons.Select(icon => new { key = "section-" + icon.Ref, label = "分区 " + icon.Ref, anchor = "any" });
        var assignments = icons.Select(icon => new { @ref = icon.Ref, group = "section-" + icon.Ref, reason = "按用户要求单独整理" });
        var response = JsonSerializer.Serialize(new { groups, assignments, unresolved = Array.Empty<string>() });
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(Reply(ModelProtocol.OpenAi, response))));
        var profile = Profile(ModelProtocol.OpenAi);
        var result = await new ModelOrganizer(client).AnalyzeAsync(profile, "fake-key", Consent(profile), Request with { Icons = icons }, default);
        Assert.True(result.Ok, result.Message);
        Assert.Equal(icons.Length, result.Data!.Groups.Length);
    }

    [Fact]
    public async Task RevokedOrDifferentServiceConsentNeverReachesTransport()
    {
        using var client = new HttpClient(new Stub((_, _) => throw new InvalidOperationException("Unexpected HTTP")));
        var runtime = new ModelOrganizer(client);
        var profile = Profile(ModelProtocol.OpenAi);
        foreach (var consent in new[] { null, Consent(profile) with { Endpoint = "https://other.invalid/v1/" },
            Consent(profile) with { Protocol = ModelProtocol.Anthropic },
            Consent(profile) with { NoticeVersion = 0 },
            Consent(profile) with { NoticeVersion = ModelOrganizer.NoticeVersion - 1 } })
        {
            var result = await runtime.AnalyzeAsync(profile, "fake-key", consent, Request, default);
            Assert.Equal("AI_CONSENT_REQUIRED", result.Code);
        }
    }

    [Theory]
    [InlineData(" ", "stop", "AI_BAD_OUTPUT")]
    [InlineData("{", "stop", "AI_BAD_OUTPUT")]
    [InlineData("""{"groups":[],"assignments":[],"unresolved":["forged"]}""", "stop", "AI_BAD_OUTPUT")]
    [InlineData("""{"groups":[],"assignments":[],"unresolved":["i1"],"command":"bad"}""", "stop", "AI_BAD_OUTPUT")]
    [InlineData("""{"groups":[],"groups":[],"assignments":[],"unresolved":["i1"]}""", "stop", "AI_BAD_OUTPUT")]
    [InlineData("""{"groups":[{"key":"study","label":"课程","anchor":"left"}],"assignments":[{"ref":"i1","group":"study","reason":"课程目录","confidence":2}],"unresolved":[]}""", "stop", "AI_BAD_OUTPUT")]
    // 截断此前与格式错误合并为同一错误码，现已单独识别（见 ModelProtocolSignalTests）。
    [InlineData(Response, "length", "AI_TRUNCATED")]
    public async Task InvalidUntrustedResultsNeverProduceADraft(string content, string finish, string code)
    {
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(Reply(ModelProtocol.OpenAi, content, finish))));
        var profile = Profile(ModelProtocol.OpenAi);
        var result = await new ModelOrganizer(client).AnalyzeAsync(profile, "fake-key", Consent(profile), Request, default);
        Assert.Equal(code, result.Code);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task ClassifiesReportedFailuresWithoutReflectingResponseBodies()
    {
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            { Content = new StringContent("sensitive server text") })));
        var profile = Profile(ModelProtocol.Anthropic);
        var result = await new ModelOrganizer(client).AnalyzeAsync(profile, "fake-key", Consent(profile), Request, default);
        Assert.Equal("AI_RATE_LIMIT", result.Code);
        Assert.DoesNotContain("sensitive", result.Message);
    }

    [Fact]
    public async Task CancellationStopsTheHttpOperation()
    {
        using var cancellation = new CancellationTokenSource();
        using var client = new HttpClient(new Stub(async (_, ct) =>
        {
            cancellation.Cancel();
            await Task.Delay(Timeout.Infinite, ct);
            return Reply(ModelProtocol.OpenAi, Response);
        }));
        var profile = Profile(ModelProtocol.OpenAi);
        var result = await new ModelOrganizer(client).AnalyzeAsync(profile, "fake-key", Consent(profile), Request, cancellation.Token);
        Assert.Equal(ErrorCodes.Cancelled, result.Code);
    }

    [Theory]
    [InlineData(ModelProtocol.OpenAi, "chat/completions")]
    [InlineData(ModelProtocol.Anthropic, "messages")]
    public async Task ProductionClientCanUseLocalHttpAndNeverFollowsRedirects(ModelProtocol protocol, string path)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var address = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/v1/";
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        async Task Receive(bool redirect)
        {
            using var connection = await listener.AcceptTcpClientAsync(limit.Token);
            await using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            Assert.Equal($"POST /v1/{path} HTTP/1.1", await reader.ReadLineAsync(limit.Token));
            var length = 0;
            while (await reader.ReadLineAsync(limit.Token) is { Length: > 0 } line)
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    length = int.Parse(line[(line.IndexOf(':') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(length, 1, 4096);
            var bodyText = new char[length];
            Assert.Equal(length, await reader.ReadBlockAsync(bodyText.AsMemory(), limit.Token));
            using var body = JsonDocument.Parse(new string(bodyText));
            if (protocol == ModelProtocol.OpenAi)
                Assert.Equal("json_schema", body.RootElement.GetProperty("response_format").GetProperty("type").GetString());
            else
                Assert.Equal("json_schema", body.RootElement.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
            using var response = Reply(protocol, Response);
            var payload = await response.Content.ReadAsByteArrayAsync(limit.Token);
            var headers = redirect
                ? $"HTTP/1.1 307 Temporary Redirect\r\nLocation: {address}must-not-follow\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
                : $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(headers), limit.Token);
            if (!redirect) await stream.WriteAsync(payload, limit.Token);
        }

        using var http = ModelOrganizer.CreateClient();
        var model = new ModelOrganizer(http);
        var profile = Profile(protocol) with { BaseUri = new Uri(address), Output = ModelOutput.JsonSchema };
        var accept = Receive(redirect: false);
        var result = await model.AnalyzeAsync(profile, "fake-key", Consent(profile), Request, limit.Token);
        await accept;
        Assert.True(result.Ok, result.Message);

        accept = Receive(redirect: true);
        result = await model.AnalyzeAsync(profile, "fake-key", Consent(profile), Request, limit.Token);
        await accept;
        Assert.Equal("AI_REDIRECT", result.Code);
        Assert.False(listener.Pending());
    }

    private static HttpResponseMessage Reply(ModelProtocol protocol, string content, string finish = "stop")
    {
        object payload = protocol == ModelProtocol.OpenAi
            ? new { choices = new[] { new { finish_reason = finish, message = new { content } } } }
            : new { stop_reason = "end_turn", content = new[] { new { type = "text", text = content } } };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(payload)) };
    }

    private static ModelProfile Profile(ModelProtocol protocol) =>
        new(ModelOrganizer.NormalizeAddress("https://example.invalid/gateway/v1")!, protocol, "demo-model", ModelOutput.JsonObject);

    private static ModelConsent Consent(ModelProfile profile) =>
        new(profile.BaseUri.AbsoluteUri, profile.Protocol, ModelOrganizer.NoticeVersion, DateTimeOffset.UtcNow);

    private sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handle(request, cancellationToken);
    }
}
