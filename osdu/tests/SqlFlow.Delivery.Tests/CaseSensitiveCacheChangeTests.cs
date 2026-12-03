using Microsoft.Extensions.Logging.Abstractions;
using SqlFlow.Delivery.Engine.Snapshots;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using Xunit;
using static SqlFlow.Delivery.Tests.CompositeFindByTests;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// What a refresh does to records built by a node that keeps case (<c>$caseSensitive: true</c>): a record found by a value
/// whose case alone changes is reached as a match that no longer holds, which a node ignoring case is not; and a value no row
/// held as written is reached by a row that comes to hold it as written, never by one holding it in another case.
/// </summary>
[Collection(SqlServerSuite.Name)]
[Trait("Category", "Integration")]
public sealed class CaseSensitiveCacheChangeTests : IAsyncLifetime, IDisposable
{
    private const string Scope = "dev";

    private readonly OsduTestDatabase _db = new();
    private readonly TestClock _clock = new();
    private readonly Guid _flow = FlowId.Of("case-sensitive-flow");
    private readonly OsduLedger _ledger;

    public CaseSensitiveCacheChangeTests() => _ledger = _db.Ledger(_clock);

    public Task InitializeAsync() => _ledger.RegisterAsync(_flow);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _db.Dispose();

    /// <summary>The curve type of the row whose mnemonic is the row's, as written.</summary>
    private const string Kept = """
        Symbol:
          $cache: CurveMap.curve_type
          $findBy: mnemonic = mnemonic
          $caseSensitive: true
          $required: false
        """;

    /// <summary>The same node, matching as written and then ignoring case.</summary>
    private const string Loose = """
        Symbol:
          $cache: CurveMap.curve_type
          $findBy: mnemonic = mnemonic
          $required: false
        """;

    /// <summary>Renders a log of <paramref name="mnemonic"/> by <paramref name="data"/>, and delivers <paramref name="count"/> records built from what it read.</summary>
    private async Task DeliveredAsync(string data, string mnemonic, int count)
    {
        var usages = new MappingRenderer(TestSchema.Mapping(data), TestSchema.Build(), References(), TestSchema.Context()).Render(Record("A-12", mnemonic)).CacheUsages;
        var submission = Guid.NewGuid();
        await _ledger.RegisterSubmissionAsync(new SubmissionState
        {
            SubmissionId = submission,
            FlowId = _flow,
            FlowName = "case-sensitive-flow",
            MappingReference = "Thing@1.0.0",
            RenderContext = "{}",
            RecordCount = count,
            Status = SubmissionStatus.Planned,
            ReceivedUtc = _clock.GetUtcNow().UtcDateTime,
        });

        var setId = await _ledger.EnsureCacheSetAsync(Scope, usages);
        var records = Enumerable.Range(0, count).Select(i => new RecordState
        {
            DeliveryKey = DeliveryKey.Derive("test", [$"{data.Length}-{mnemonic}-{i}"]),
            FlowId = _flow,
            SourceKey = $"{data.Length}-{mnemonic}-{i}",
            MappingName = "Thing",
            TargetId = $"dev:work-product-component--Thing:{data.Length}-{mnemonic}-{i}",
            LastSubmissionId = submission,
            PendingDocumentRef = "0:0:10",
            PendingRenderContext = "{}",
            PendingMetadataHash = "mh",
            PendingMetadata = true,
            CacheSetId = setId,
        }).ToList();
        await _ledger.UpsertPendingAsync(_flow, records);
    }

    private Task<CacheImpactResult> AnalyzeAsync(ReferenceType previous, ReferenceType current)
        => new CacheImpactAnalyzer(_ledger, _clock, NullLogger.Instance).AnalyzeAsync(Scope, previous, current, CacheChangeMode.Auto, "v1", "v2");

    private Task<IReadOnlyList<UpdateTag>> TagsAsync() => _ledger.ListTagsAsync("approved", 50, 0);

    /// <summary>The curve map with row 2's mnemonic written <paramref name="mnemonic"/> instead of DT.</summary>
    private static ReferenceType WithRow2(string mnemonic)
    {
        var map = CurveMap();
        var moved = map.Items.Select(item => item.Id == "2"
            ? new ReferenceItem("2", new Dictionary<string, ReferenceValue>(item.Fields, StringComparer.OrdinalIgnoreCase) { ["mnemonic"] = ReferenceValue.Of(mnemonic) })
            : item);
        return new ReferenceType("CurveMap", map.EntityType, moved, "row_id");
    }

    [Fact]
    public async Task A_row_whose_value_changes_only_its_case_reaches_the_records_a_node_keeping_case_found_by_it()
    {
        await DeliveredAsync(Kept, "DT", 2);

        var impact = await AnalyzeAsync(CurveMap(), WithRow2("Dt"));

        Assert.Equal(2, impact.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("unmatched", "2", "mnemonic", "DT", "Dt"), (tag.Change, tag.ItemId, tag.Path, tag.OldValue, tag.NewValue));
    }

    [Fact]
    public async Task The_same_change_reaches_nothing_a_node_ignoring_case_found_since_it_still_finds_the_row()
    {
        await DeliveredAsync(Loose, "DT", 2);

        var impact = await AnalyzeAsync(CurveMap(), WithRow2("Dt"));

        Assert.Equal(0, impact.AffectedRecords);
        Assert.Empty(await TagsAsync());
    }

    [Fact]
    public async Task A_value_no_row_held_as_written_is_reached_by_a_row_holding_it_as_written_and_not_by_another_case()
    {
        await DeliveredAsync(Kept, "NPHI", 3);

        var otherCase = await AnalyzeAsync(CurveMap(), CurveMap(("7", "Z-9", "nphi", "Neutron")));
        Assert.Equal(0, otherCase.AffectedRecords);
        Assert.Empty(await TagsAsync());

        var asWritten = await AnalyzeAsync(CurveMap(("7", "Z-9", "nphi", "Neutron")), CurveMap(("7", "Z-9", "nphi", "Neutron"), ("8", "Z-9", "NPHI", "Neutron 2")));
        Assert.Equal(3, asWritten.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("listed", "8", "mnemonic"), (tag.Change, tag.ItemId, tag.Path));
    }
}
