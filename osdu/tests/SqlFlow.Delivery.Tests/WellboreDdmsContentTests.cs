using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Json;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Planning;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Storage;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// The content check of the ddms route on the Wellbore DDMS (osdu/docs/reference/concepts/content-verification.md), against
/// the platform's stand-in: a delivery records the digest of the bulk data it sent, and a check reads the log back with its
/// bulk data and compares both with what was sent, the bulk link and bulk URNs the DDMS writes left out, naming any path or
/// column that differs and never a value.
/// </summary>
public sealed class WellboreDdmsContentTests : IDisposable
{
    private const string LogId = "dev:work-product-component--WellLog:log-1";

    private readonly FakeOsduPlatform _platform = new();
    private readonly HttpRuntime _runtime;
    private readonly OsduDdmsProtocol _protocol;

    public WellboreDdmsContentTests()
    {
        _runtime = new HttpRuntime(
            new FlowReliability { Retry = new FlowRetry { Attempts = 1, BaseDelayMs = 1, MaxDelayMs = 1 } },
            new SecretResolver([new EnvSecretProvider()]), new TestClock(), _platform, allowLoopback: true);
        var client = new OsduHttpClient(
            _runtime, FakeOsduPlatform.Endpoint, new TargetAuth { Type = TargetAuthType.None },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["data-partition-id"] = "dev" });
        _protocol = new OsduDdmsProtocol(client, new ProtocolOptions { DdmsRoot = FakeOsduPlatform.DdmsRoot }, NullLogger.Instance);
    }

    public void Dispose() => _runtime.Dispose();

    private static JsonObject Log() => FakeOsduPlatform.Record(LogId, "osdu:wks:work-product-component--WellLog:1.5.0", new JsonObject
    {
        ["Name"] = "GR run",
        ["ReferenceCurveID"] = "MD",
        ["Curves"] = new JsonArray(new JsonObject { ["CurveID"] = "MD" }, new JsonObject { ["CurveID"] = "GR" }),
    });

    private static DeliveryWork Work(JsonObject document, IPayloadSource bulk) => new()
    {
        Key = SqlFlow.Delivery.Identity.DeliveryKey.Derive("wdms", [LogId]),
        TargetId = LogId,
        Document = document,
        DeliverMetadata = true,
        DeliverPayload = true,
        Payload = bulk,
    };

    private static byte[] Curves(double[] md, double[] gr)
    {
        using var buffer = new MemoryStream();
        ParquetFiles.WriteAsync(
            buffer, [("MD", typeof(double)), ("GR", typeof(double))],
            md.Zip(gr, (m, g) => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["MD"] = m, ["GR"] = g }).ToList()).GetAwaiter().GetResult();
        return buffer.ToArray();
    }

    [Fact]
    public async Task A_log_and_its_bulk_data_read_back_as_sent_and_a_curve_changed_in_the_ddms_is_named()
    {
        var document = Log();
        var delivered = await _protocol.DeliverAsync(Work(document.DeepClone().AsObject(), new DdmsRouteTests.ColumnChunks(1, "MD", "GR")));
        Assert.True(delivered.Succeeded, delivered.Failure?.Message);
        Assert.StartsWith("[\"t1\"", delivered.Returned["bulk.digest"], StringComparison.Ordinal);
        var request = new ContentCheckRequest(LogId, delivered.TargetVersion, delivered.Returned, RenderPaths.Of(CanonicalJson.ToString(document)));

        // The DDMS linked its bulk to the record (data.ExtensionProperties.wdms), which is its own and not a difference.
        Assert.NotNull(_platform.Records[LogId]["data"]!["ExtensionProperties"]);
        var same = await _protocol.CheckContentAsync(request);
        Assert.Equal(ContentCheckOutcome.Same, same.Outcome);
        Assert.Equal(["document", "bulk"], same.Checked);
        Assert.Equal("content as sent (document, bulk)", same.Describe());

        // Bulk data the DDMS holds with other values, and a curve removed from the record, are each named without a value.
        _platform.Bulk[LogId] = Curves([0], [99.5]);
        _platform.Records[LogId]["data"]!["Curves"]!.AsArray().RemoveAt(1);
        var differs = await _protocol.CheckContentAsync(request);
        Assert.Equal(ContentCheckOutcome.Differs, differs.Outcome);
        Assert.Contains("document: data.Curves held with another value than sent", differs.Differences);
        Assert.Contains("bulk: column GR: its 1 value(s) differ from those sent", differs.Differences);
        Assert.DoesNotContain("99.5", differs.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_log_the_ddms_serves_no_bulk_for_differs_and_one_delivered_before_digests_says_its_bulk_was_not_compared()
    {
        var document = Log();
        var delivered = await _protocol.DeliverAsync(Work(document.DeepClone().AsObject(), new DdmsRouteTests.ColumnChunks(1, "MD", "GR")));
        Assert.True(delivered.Succeeded, delivered.Failure?.Message);
        var request = new ContentCheckRequest(LogId, delivered.TargetVersion, delivered.Returned, RenderPaths.Of(CanonicalJson.ToString(document)));

        var older = delivered.Returned.Where(v => v.Key != "bulk.digest").ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);
        var undigested = await _protocol.CheckContentAsync(request with { TargetState = older });
        Assert.Equal(ContentCheckOutcome.Same, undigested.Outcome);
        Assert.Equal(["document"], undigested.Checked);
        Assert.StartsWith("bulk: the record's delivery recorded no digest of the bulk data it sent", undigested.Reason, StringComparison.Ordinal);

        _platform.Bulk.Remove(LogId);
        var gone = await _protocol.CheckContentAsync(request);
        Assert.Equal(["bulk: the DDMS serves no bulk data for the record"], gone.Differences);

        // A record delivered before the ledger kept its document's paths compares its bulk alone.
        var pathless = await _protocol.CheckContentAsync(request with { Delivered = null });
        Assert.Contains("document: the ledger keeps no paths of the document delivered", pathless.Reason, StringComparison.Ordinal);
    }

    private static JsonObject Log(params string[] curves) => FakeOsduPlatform.Record(LogId, "osdu:wks:work-product-component--WellLog:1.5.0", new JsonObject
    {
        ["Name"] = "CBL run",
        ["ReferenceCurveID"] = "MD",
        ["Curves"] = new JsonArray(curves.Select(c => (JsonNode)new JsonObject { ["CurveID"] = c }).ToArray()),
    });

    private static IPayloadSource Renamed(IPayloadSource files, string names)
        => new RenamedPayloadSource(files, BulkNames.Decode(names)!, new ProtocolOptions().PayloadContentType);

    private static async Task<IReadOnlyList<string>> ColumnsAsync(byte[] bulk)
    {
        using var stream = new MemoryStream(bulk, writable: false);
        return (await ParquetFiles.ReadShapeAsync(stream)).ColumnNames;
    }

    [Fact]
    public async Task A_log_whose_curve_a_redirect_renames_reaches_the_ddms_with_the_name_in_both_and_a_check_finds_it_as_sent()
    {
        var document = Log("MD", "CBL");
        var files = new DdmsRouteTests.ColumnChunks(1, "MD", "AMP");
        var delivered = await _protocol.DeliverAsync(Work(document.DeepClone().AsObject(), Renamed(files, """{"AMP":"CBL"}""")));

        Assert.True(delivered.Succeeded, delivered.Failure?.Message);
        Assert.Equal(["MD", "CBL"], await ColumnsAsync(_platform.Bulk[LogId]));
        Assert.Equal(["MD", "CBL"], _platform.Records[LogId]["data"]!["Curves"]!.AsArray().Select(c => c!["CurveID"]!.GetValue<string>()));

        // The digest is of what was sent, so the check compares the new names with the ones the DDMS serves.
        var request = new ContentCheckRequest(LogId, delivered.TargetVersion, delivered.Returned, RenderPaths.Of(CanonicalJson.ToString(document)));
        Assert.Equal(ContentCheckOutcome.Same, (await _protocol.CheckContentAsync(request)).Outcome);

        // The bulk data under the file's own name is what the check calls a difference.
        await using var original = await files.OpenAsync(new PayloadFile(0, "mem://chunk_0.parquet", 0));
        using var held = new MemoryStream();
        await original.CopyToAsync(held);
        _platform.Bulk[LogId] = held.ToArray();
        var differs = await _protocol.CheckContentAsync(request);
        Assert.Equal(ContentCheckOutcome.Differs, differs.Outcome);
        Assert.Contains(differs.Differences, d => d.Contains("CBL", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("TT", "no column of the bulk data has the name(s) TT")]
    [InlineData("AMP", "the bulk data already has a column of the name(s) CBL")]
    public async Task Names_the_columns_cannot_take_hold_the_log_before_anything_is_sent(string from, string reason)
    {
        var files = from == "TT" ? new DdmsRouteTests.ColumnChunks(1, "MD", "AMP") : new DdmsRouteTests.ColumnChunks(1, "MD", "AMP", "CBL");
        var mark = _platform.Calls.Count;
        var held = await Assert.ThrowsAsync<RecordHeldException>(() => _protocol.DeliverAsync(Work(Log("MD", "CBL"), Renamed(files, $$"""{"{{from}}":"CBL"}"""))));

        Assert.Contains(reason, held.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_platform.Calls.Skip(mark), c => c.Method != HttpMethod.Get);
        Assert.Empty(_platform.Records);
        Assert.Empty(_platform.Bulk);
    }
}
