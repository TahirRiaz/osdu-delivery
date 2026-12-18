using Microsoft.Extensions.Logging.Abstractions;
using SqlFlow.Delivery.Engine.Snapshots;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using Xunit;
using static SqlFlow.Delivery.Tests.RepeatedArrayFindByTests;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// What a refresh does to records a findBy line found by values the record holds in one item of a repeated array: a version
/// that keeps every value but no longer in one item reaches them, one that keeps the pair in an item does not, and values
/// no record held together are reached only by a record that comes to hold them in one item.
/// </summary>
[Collection(SqlServerSuite.Name)]
[Trait("Category", "Integration")]
public sealed class RepeatedArrayFindByCacheChangeTests : IAsyncLifetime, IDisposable
{
    private const string Scope = "dev";
    private const string Composite = "Composite_STAT_COMP_Interpreted";
    private const string Lfp = "LFP_STAT_LFP_Interpreted";

    private readonly OsduTestDatabase _db = new();
    private readonly TestClock _clock = new();
    private readonly Guid _flow = FlowId.Of("repeated-array-findby-flow");
    private readonly OsduLedger _ledger;

    public RepeatedArrayFindByCacheChangeTests() => _ledger = _db.Ledger(_clock);

    public Task InitializeAsync() => _ledger.RegisterAsync(_flow);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _db.Dispose();

    /// <summary>The curve type holding the row's mnemonic as an alias in the row's alias set, and nothing when none does.</summary>
    private const string ByAlias = """
        Symbol:
          $cache: LogCurveType.Code
          $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameType = well
          $required: false
        """;

    /// <summary>Renders a curve named <paramref name="mnemonic"/> in <paramref name="set"/> against <paramref name="types"/>, and delivers <paramref name="count"/> records built from what it read.</summary>
    private async Task<RenderResult> DeliveredAsync(string mnemonic, string set, int count, ReferenceType types, string data = ByAlias)
    {
        var cache = new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(types));
        var rendered = new MappingRenderer(TestSchema.Mapping(data), TestSchema.Build(), cache, TestSchema.Context()).Render(CompositeFindByTests.Record(set, mnemonic));
        var submission = Guid.NewGuid();
        await _ledger.RegisterSubmissionAsync(new SubmissionState
        {
            SubmissionId = submission,
            FlowId = _flow,
            FlowName = "repeated-array-findby-flow",
            MappingReference = "Thing@1.0.0",
            RenderContext = "{}",
            RecordCount = count,
            Status = SubmissionStatus.Planned,
            ReceivedUtc = _clock.GetUtcNow().UtcDateTime,
        });

        var setId = await _ledger.EnsureCacheSetAsync(Scope, rendered.CacheUsages);
        var source = $"{mnemonic}-{set}";
        await _ledger.UpsertPendingAsync(_flow, Enumerable.Range(0, count).Select(i => new RecordState
        {
            DeliveryKey = DeliveryKey.Derive("test", [$"{source}-{i}"]),
            FlowId = _flow,
            SourceKey = $"{source}-{i}",
            MappingName = "Thing",
            TargetId = $"dev:work-product-component--Thing:{source}-{i}",
            LastSubmissionId = submission,
            PendingDocumentRef = "0:0:10",
            PendingRenderContext = "{}",
            PendingMetadataHash = "mh",
            PendingMetadata = true,
            CacheSetId = setId,
        }).ToList());
        return rendered;
    }

    private Task<CacheImpactResult> AnalyzeAsync(ReferenceType previous, ReferenceType current)
        => new CacheImpactAnalyzer(_ledger, _clock, NullLogger.Instance).AnalyzeAsync(Scope, previous, current, CacheChangeMode.Auto, "v1", "v2");

    private Task<IReadOnlyList<UpdateTag>> TagsAsync() => _ledger.ListTagsAsync("approved", 50, 0);

    /// <summary>The curve types with Equinor-GR's aliases replaced by <paramref name="aliases"/>.</summary>
    private static ReferenceType WithGr(params (string Name, string Type)[] aliases)
        => new("LogCurveType", "reference-data--LogCurveType", CurveTypes().Items.Select(item => item.Id.EndsWith(":Equinor-GR", StringComparison.Ordinal) ? CurveType("Equinor-GR", aliases) : item));

    [Fact]
    public async Task A_version_keeping_each_value_but_not_in_one_alias_reaches_the_records_found_by_the_pair()
    {
        var rendered = await DeliveredAsync("GR", Composite, 3, CurveTypes());
        Assert.Equal("Equinor-GR", rendered.Document["data"]!["Symbol"]!.GetValue<string>());

        // GR moves to the LFP set and the composite set keeps only GR_EDTC: each value is still Equinor-GR's, the pair is not.
        var impact = await AnalyzeAsync(CurveTypes(), WithGr(("GR", Lfp), ("GR_EDTC", Composite)));

        Assert.Equal(3, impact.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("unmatched", "dev:reference-data--LogCurveType:Equinor-GR", "NameAlias.AliasName and NameAlias.AliasNameType"), (tag.Change, tag.ItemId, tag.Path));
        Assert.Equal(
            $"LogCurveType 'dev:reference-data--LogCurveType:Equinor-GR' no longer holds NameAlias.AliasName = 'GR' and NameAlias.AliasNameType = '{Composite}' together, in one item, which delivered records found it by",
            tag.Describe());
        Assert.Equal(
            "LogCurveType 'dev:reference-data--LogCurveType:Equinor-GR' no longer holds the values of NameAlias.AliasName and NameAlias.AliasNameType together, in one item",
            tag.DescribeWithoutValues());
    }

    [Fact]
    public async Task A_version_keeping_the_pair_in_an_alias_reaches_none_of_them_whatever_else_moved()
    {
        await DeliveredAsync("GR", Composite, 2, CurveTypes());

        var impact = await AnalyzeAsync(CurveTypes(), WithGr(("LFP_GR", Lfp), ("GR", Composite), ("GR_NEW", Lfp)));

        Assert.Equal(0, impact.AffectedRecords);
        Assert.Empty(await TagsAsync());
    }

    [Fact]
    public async Task Values_no_record_held_together_are_reached_only_by_a_record_holding_them_in_one_alias()
    {
        var missed = await DeliveredAsync("GR", Lfp, 2, CurveTypes());
        Assert.Null(missed.Document["data"]?["Symbol"]);

        // Equinor-DT comes to hold GR in another set, beside its LFP alias: both values, never in one alias.
        var apart = new ReferenceType("LogCurveType", "reference-data--LogCurveType", CurveTypes().Items.Select(item =>
            item.Id.EndsWith(":Equinor-DT", StringComparison.Ordinal) ? CurveType("Equinor-DT", ("DT", Composite), ("DT-LFP", Lfp), ("GR", Composite)) : item));
        Assert.Equal(0, (await AnalyzeAsync(CurveTypes(), apart)).AffectedRecords);

        var paired = await AnalyzeAsync(apart, new ReferenceType("LogCurveType", "reference-data--LogCurveType", apart.Items.Append(CurveType("Equinor-LFP_GR", ("GR", Lfp)))));
        Assert.Equal(2, paired.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("listed", "dev:reference-data--LogCurveType:Equinor-LFP_GR"), (tag.Change, tag.ItemId));
    }

    [Fact]
    public async Task A_version_giving_the_record_found_a_redirect_reaches_the_records_built_from_it()
    {
        const string Redirecting = """
            Symbol:
              $cache: LogCurveType.Code
              $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameType = well
              $redirect: NameAlias.AliasName = RedirectAliasName and NameAlias.AliasNameType = RedirectAliasNameType
              $required: false
            """;
        var rendered = await DeliveredAsync("DT", Composite, 2, CurveTypes(), Redirecting);
        Assert.Equal("Equinor-DT", rendered.Document["data"]!["Symbol"]!.GetValue<string>());

        // The business says Equinor-DT is not to be used, and names the curve type to use by its alias and alias set.
        var redirected = new ReferenceType("LogCurveType", "reference-data--LogCurveType", CurveTypes().Items.Select(item =>
            item.Id.EndsWith(":Equinor-DT", StringComparison.Ordinal)
                ? new ReferenceItem(item.Id, new Dictionary<string, ReferenceValue>(item.Fields, StringComparer.OrdinalIgnoreCase)
                {
                    ["RedirectAliasName"] = ReferenceValue.Of("GR"),
                    ["RedirectAliasNameType"] = ReferenceValue.Of(Composite),
                })
                : item));
        var impact = await AnalyzeAsync(CurveTypes(), redirected);

        Assert.Equal(2, impact.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("changed", "dev:reference-data--LogCurveType:Equinor-DT", "RedirectAliasName", "GR"), (tag.Change, tag.ItemId, tag.Path, tag.NewValue));
    }
}
