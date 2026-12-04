using System.Text.Json.Nodes;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Json;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Planning;
using SqlFlow.Delivery.Protocols;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// The content check of the storage route (osdu/docs/reference/concepts/content-verification.md): the record OSDU holds,
/// read as a client writes it, compared path by path with the paths the ledger keeps of the document delivered, against
/// the platform's stand-in. What Storage adds (the version, the stamps, the legal status), a data key another system
/// writes and an empty optional block are no difference; a value changed or a path dropped is one, named without a value.
/// </summary>
public sealed class StorageContentTests : IDisposable
{
    private const string Id = "dev:master-data--Wellbore:wb-content";

    private readonly FakeOsduPlatform _platform = new();
    private readonly HttpRuntime _runtime;
    private readonly OsduRecordProtocol _protocol;

    public StorageContentTests()
    {
        _runtime = new HttpRuntime(
            new FlowReliability { Retry = new FlowRetry { Attempts = 1, BaseDelayMs = 1, MaxDelayMs = 1 } },
            new SecretResolver([new EnvSecretProvider()]), new TestClock(), _platform, allowLoopback: true);
        var client = new OsduHttpClient(
            _runtime, FakeOsduPlatform.Endpoint, new TargetAuth { Type = TargetAuthType.None },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["data-partition-id"] = "dev" });
        _protocol = new OsduRecordProtocol(client, new ProtocolOptions { PreserveDataKeys = ["Datasets"] });
    }

    public void Dispose() => _runtime.Dispose();

    private static JsonObject Wellbore()
    {
        var document = FakeOsduPlatform.Record(Id, "osdu:wks:master-data--Wellbore:1.5.1", new JsonObject
        {
            ["FacilityName"] = "A-1",
            ["NameAliases"] = new JsonArray(new JsonObject { ["AliasName"] = "A1" }),
        });
        document["meta"] = new JsonArray();
        return document;
    }

    private async Task<(ContentCheckRequest Request, DeliveryOutcome Outcome)> DeliverAsync(JsonObject document)
    {
        var outcome = await _protocol.DeliverAsync(new DeliveryWork
        {
            Key = SqlFlow.Delivery.Identity.DeliveryKey.Derive("storage", [Id]),
            TargetId = Id,
            Document = document.DeepClone().AsObject(),
            DeliverMetadata = true,
            DeliverPayload = false,
        });
        Assert.True(outcome.Succeeded, outcome.Failure?.Message);
        return (new ContentCheckRequest(Id, outcome.TargetVersion, outcome.Returned, RenderPaths.Of(CanonicalJson.ToString(document))), outcome);
    }

    [Fact]
    public async Task A_record_held_as_sent_matches_whatever_storage_and_another_system_added_to_it()
    {
        var (request, _) = await DeliverAsync(Wellbore());

        // Another system writes a key the flow carries forward, and Storage drops the empty meta block the render sent.
        var stored = _platform.Records[Id];
        stored["data"]!["Datasets"] = new JsonArray("dev:dataset--File.Generic:f-1:");
        stored.Remove("meta");
        stored["data"]!["ExtraByTheService"] = "added";

        var check = await _protocol.CheckContentAsync(request);

        Assert.Equal(ContentCheckOutcome.Same, check.Outcome);
        Assert.Equal(["document"], check.Checked);
        Assert.Equal("content as sent (document)", check.Describe());
    }

    [Fact]
    public async Task A_value_changed_and_a_path_dropped_after_the_delivery_are_named_without_their_values()
    {
        var (request, _) = await DeliverAsync(Wellbore());
        var stored = _platform.Records[Id];
        stored["data"]!["FacilityName"] = "B-2 secret";
        stored["data"]!.AsObject().Remove("NameAliases");
        stored["acl"]!["viewers"] = new JsonArray("data.someone.else@dev.example.com");

        var check = await _protocol.CheckContentAsync(request);

        Assert.Equal(ContentCheckOutcome.Differs, check.Outcome);
        Assert.Equal(
            ["document: acl.viewers held with another value than sent", "document: data.FacilityName held with another value than sent", "document: data.NameAliases sent, not held"],
            check.Differences);
        Assert.DoesNotContain("secret", check.Describe(), StringComparison.Ordinal);
        Assert.DoesNotContain("someone", check.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_record_osdu_no_longer_holds_differs_and_one_delivered_before_the_ledger_kept_paths_is_not_compared()
    {
        var (request, _) = await DeliverAsync(Wellbore());

        var pathless = await _protocol.CheckContentAsync(request with { Delivered = null });
        Assert.Equal(ContentCheckOutcome.NotChecked, pathless.Outcome);
        Assert.StartsWith("content not checked: document: the ledger keeps no paths of the document delivered", pathless.Describe(), StringComparison.Ordinal);

        _platform.Records.Remove(Id);
        var gone = await _protocol.CheckContentAsync(request);
        Assert.Equal(["document: OSDU holds no record at its id"], gone.Differences);
    }
}
