using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Azure.Core;
using Microsoft.Extensions.Logging.Abstractions;
using SqlFlow.Assistant;
using SqlFlow.Azure;
using SqlFlow.Tests.Dataverse;
using Xunit;

namespace SqlFlow.Tests;

/// <summary>
/// The Responses API gateway's own HTTP conduct, over a provider in memory: a transient failure before the first
/// streamed byte (the rate limit, or the provider's own internal error that asks to be retried) is retried on the
/// provider's wait and then answered, one that never clears surfaces with its status and body, and one a retry cannot
/// cure is reported at once.
/// </summary>
public sealed class ResponsesApiGatewayTests
{
    private const string FoundryInternalError =
        """{"error":{"type":"internal_server_error","code":"InternalServerError","message":"The service hit an internal server error. Please retry your request."}}""";

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task ATransientFailure_IsRetried_AndTheAnswerArrives(HttpStatusCode status)
    {
        var calls = 0;
        var provider = new McpServerStub(_ => ++calls <= 2
            ? Failure(status, FoundryInternalError, retryAfterSeconds: 3)
            : Completed("resp_1", "Forty-two."));
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var answer = await harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default);

        Assert.Equal("Forty-two.", answer.Text);
        Assert.Equal(3, calls);
        // Each retry waited the provider's own Retry-After, without the test waiting it.
        Assert.Equal([TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)], clock.Waits);
    }

    [Fact]
    public async Task AFailureThatNeverClears_SurfacesItsStatusAndBody_AfterTheLastRetry()
    {
        var calls = 0;
        var provider = new McpServerStub(_ =>
        {
            calls++;
            return Failure(HttpStatusCode.InternalServerError, FoundryInternalError, retryAfterSeconds: null);
        });
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default));

        Assert.Equal(5, calls);
        Assert.StartsWith("OpenAI Responses API returned 500 Internal Server Error:", failed.Message, StringComparison.Ordinal);
        Assert.Contains("The service hit an internal server error", failed.Message, StringComparison.Ordinal);
        // Without a Retry-After the backoff doubles from 2s and the four waits stay short.
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(16)], clock.Waits);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotImplemented)]
    public async Task AFailureARetryCannotCure_IsReportedAtOnce(HttpStatusCode status)
    {
        var calls = 0;
        var provider = new McpServerStub(_ =>
        {
            calls++;
            return Failure(status, """{"error":{"message":"no"}}""", retryAfterSeconds: null);
        });
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default));

        Assert.Equal(1, calls);
        Assert.Contains($"returned {(int)status}", failed.Message, StringComparison.Ordinal);
        Assert.Empty(clock.Waits);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStreamThatEndsBeforeAnythingReachedTheConsumer_IsRerun_AndTheAnswerArrives(bool cut)
    {
        // The provider acknowledged the run (a response.created the gateway does not surface) and then dropped it:
        // a connection cut mid-stream, or a clean close with no response.completed. Nothing reached the consumer, so
        // nothing the model did can be repeated by running again.
        var calls = 0;
        var provider = new McpServerStub(_ => ++calls <= 2
            ? Dropped(Created, cut)
            : Completed("resp_1", "Forty-two."));
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var answer = await harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default);

        Assert.Equal("Forty-two.", answer.Text);
        Assert.Equal(3, calls);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], clock.Waits);
    }

    [Fact]
    public async Task AStreamCutAfterAToolCallStarted_IsNotRerun_AndSaysWhy()
    {
        // The model had started a tool call before the cut; a second run could take that action again, so the run
        // fails rather than repeating it, and the person is told the run had already acted.
        var calls = 0;
        var provider = new McpServerStub(_ =>
        {
            calls++;
            return Dropped(Created + ToolCallStarted("trigger_run"), cut: true);
        });
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);
        var events = new List<AssistantEvent>();

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var evt in harness.Gateway.StreamAsync(AssistantModesTests.Request("run it", []), default))
            {
                events.Add(evt);
            }
        });

        Assert.Equal(1, calls);
        Assert.Empty(clock.Waits);
        Assert.Equal([new AssistantEvent.ToolCall("trigger_run", AssistantToolCallStatus.Started)], events);
        Assert.Contains("The response ended prematurely.", failed.Message, StringComparison.Ordinal);
        Assert.Contains("the run had already called tools or answered, so it was not retried", failed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStreamThatKeepsEnding_SurfacesAfterTheLastRerun()
    {
        var calls = 0;
        var provider = new McpServerStub(_ =>
        {
            calls++;
            return Dropped(Created, cut: false);
        });
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default));

        Assert.Equal(5, calls);
        Assert.Equal("OpenAI stream for c-1 closed before its response.completed event; after 4 retries.", failed.Message);
    }

    [Fact]
    public async Task AConnectionThatFailsBeforeItIsAnswered_IsRetried()
    {
        var calls = 0;
        var provider = new McpServerStub(_ => ++calls <= 1
            ? throw new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely.")
            : Completed("resp_1", "Forty-two."));
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var answer = await harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default);

        Assert.Equal("Forty-two.", answer.Text);
        Assert.Equal(2, calls);
        Assert.Equal([TimeSpan.FromSeconds(2)], clock.Waits);
    }

    [Fact]
    public async Task AStreamedServerError_BeforeAnythingReachedTheConsumer_IsRerun()
    {
        // The shape Foundry streamed in dev: an error event whose error is the provider's own, asking to be retried.
        var calls = 0;
        var provider = new McpServerStub(_ => ++calls <= 1
            ? Dropped(Created + ServerErrorEvent, cut: false)
            : Completed("resp_1", "Forty-two."));
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var answer = await harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default);

        Assert.Equal("Forty-two.", answer.Text);
        Assert.Equal(2, calls);
        Assert.Equal([TimeSpan.FromSeconds(2)], clock.Waits);
    }

    [Fact]
    public async Task AStreamedServerError_AfterAnswerTextStreamed_IsNotRerun_AndNamesTheProvidersMessage()
    {
        var calls = 0;
        var provider = new McpServerStub(_ =>
        {
            calls++;
            return Dropped(Created + TextDeltaEvent("Forty-") + ServerErrorEvent, cut: false);
        });
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default));

        Assert.Equal(1, calls);
        Assert.Empty(clock.Waits);
        Assert.Contains("reported the provider's own server_error (The server had an error processing your request.", failed.Message, StringComparison.Ordinal);
        Assert.Contains("so it was not retried", failed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStreamedErrorOfTheRequestsOwn_IsFinal()
    {
        var calls = 0;
        var provider = new McpServerStub(_ =>
        {
            calls++;
            return Dropped(
                "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"invalid_request_error\",\"code\":\"context_length_exceeded\",\"message\":\"Too long.\"}}\n\n",
                cut: false);
        });
        var clock = new InstantClock();
        using var harness = Gateway(provider, clock);

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.AskAsync(AssistantModesTests.Request("how many?", []), default));

        Assert.Equal(1, calls);
        Assert.Equal("OpenAI stream reported an error: Too long.", failed.Message);
    }

    /// <summary>A gateway on the OpenAI provider (no Azure credential to mint) whose Responses endpoint is
    /// <paramref name="provider"/>; the MCP server it reads its rules from is a stub of its own.</summary>
    private static Harness Gateway(McpServerStub provider, TimeProvider clock)
    {
        var settings = AssistantModesTests.Settings(AssistantSurface.Gui);
        settings.Provider = AssistantProvider.OpenAI;
        settings.OpenAI = new OpenAIOptions { ApiKey = "sk-test", BaseUrl = "https://responses.example" };
        var instructions = AssistantModesTests.Instructions(settings, "SERVER RULES.");
        var gateway = new ResponsesApiGateway(
            settings, new NoAzureCredential(), instructions, NullLogger<ResponsesApiGateway>.Instance, clock, provider);
        return new Harness(gateway, instructions);
    }

    private sealed class Harness(ResponsesApiGateway gateway, McpServerInstructions instructions) : IDisposable
    {
        public ResponsesApiGateway Gateway { get; } = gateway;

        public void Dispose()
        {
            Gateway.Dispose();
            instructions.Dispose();
        }
    }

    private static HttpResponseMessage Failure(HttpStatusCode status, string body, int? retryAfterSeconds)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (retryAfterSeconds is { } seconds)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        }
        return response;
    }

    private const string Created = "event: response.created\ndata: {\"type\":\"response.created\",\"response\":{\"id\":\"resp_0\"}}\n\n";

    private const string ServerErrorEvent = "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"server_error\",\"code\":\"server_error\",\"headers\":{\"skip-error-remapping\":\"true\"},\"message\":\"The server had an error processing your request. Sorry about that! You can retry your request.\",\"param\":null},\"sequence_number\":15}\n\n";

    private static string TextDeltaEvent(string text)
        => "event: response.output_text.delta\ndata: "
            + new JsonObject { ["type"] = "response.output_text.delta", ["delta"] = text }.ToJsonString()
            + "\n\n";

    private static string ToolCallStarted(string name)
        => "event: response.output_item.added\ndata: "
            + new JsonObject { ["type"] = "response.output_item.added", ["item"] = new JsonObject { ["type"] = "mcp_call", ["name"] = name } }.ToJsonString()
            + "\n\n";

    /// <summary>A stream that carries <paramref name="head"/> and then ends without response.completed: with the
    /// transport's own failure when <paramref name="cut"/>, otherwise closed cleanly.</summary>
    private static HttpResponseMessage Dropped(string head, bool cut)
        => new(HttpStatusCode.OK)
        {
            Content = cut
                ? new CutContent(Encoding.UTF8.GetBytes(head))
                : new StringContent(head, Encoding.UTF8, "text/event-stream"),
        };

    private static HttpResponseMessage Completed(string id, string text)
    {
        var delta = new JsonObject { ["type"] = "response.output_text.delta", ["delta"] = text };
        var completed = new JsonObject
        {
            ["type"] = "response.completed",
            ["response"] = new JsonObject
            {
                ["id"] = id,
                ["output"] = new JsonArray(new JsonObject
                {
                    ["type"] = "message",
                    ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = text }),
                }),
            },
        };
        var events = $"event: response.output_text.delta\ndata: {delta.ToJsonString()}\n\n"
            + $"event: response.completed\ndata: {completed.ToJsonString()}\n\n";
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(events, Encoding.UTF8, "text/event-stream"),
        };
    }

    /// <summary>The OpenAI provider never mints an Azure token; a gateway that asks for one is wired wrong.</summary>
    private sealed class NoAzureCredential : IAzureCredentialFactory
    {
        public TokenCredential Create() => throw new InvalidOperationException("The OpenAI provider mints no Azure token.");
    }

    /// <summary>A response body whose transport dies once <paramref name="head"/> has been read, the way a connection
    /// the provider drops mid-stream reads to the gateway.</summary>
    private sealed class CutContent(byte[] head) : HttpContent
    {
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new CutStream(head));

        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            await stream.WriteAsync(head);
            throw Cut();
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        private static HttpIOException Cut() => new(HttpRequestError.ResponseEnded, "The response ended prematurely.");

        private sealed class CutStream(byte[] head) : MemoryStream(head, writable: false)
        {
            public override int Read(byte[] buffer, int offset, int count) => Position < Length ? base.Read(buffer, offset, count) : throw Cut();

            public override int Read(Span<byte> buffer) => Position < Length ? base.Read(buffer) : throw Cut();

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
                => Position < Length ? base.ReadAsync(buffer, offset, count, cancellationToken) : throw Cut();

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
                => Position < Length ? base.ReadAsync(buffer, cancellationToken) : throw Cut();
        }
    }
}
