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
/// no record held together are reached only by a record that comes to hold them in one item. The alias set is compared by
/// its code with the reference the alias holds, and so is a field holding references on a line of its own: a version moving
/// the reference to another code reaches the records found by it, one keeping the code does not, and a version bringing in
/// a record whose reference ends in a code no record answered to reaches the records built without one.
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
          $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = well
          $required: false
        """;

    /// <summary>Renders a curve named <paramref name="mnemonic"/> in <paramref name="set"/> against <paramref name="types"/>, and delivers <paramref name="count"/> records built from what it read.</summary>
    private async Task<RenderResult> DeliveredAsync(string mnemonic, string set, int count, ReferenceType types, string data = ByAlias, string? unit = null)
    {
        var cache = new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(types));
        var rendered = new MappingRenderer(TestSchema.Mapping(data), TestSchema.Build(), cache, TestSchema.Context()).Render(CompositeFindByTests.Record(set, mnemonic, unit));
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
        var source = $"{mnemonic}-{unit}-{set}";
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
        Assert.Equal(("unmatched", "dev:reference-data--LogCurveType:Equinor-GR", "NameAlias.AliasName and NameAlias.AliasNameTypeID"), (tag.Change, tag.ItemId, tag.Path));
        Assert.Equal(
            $"LogCurveType 'dev:reference-data--LogCurveType:Equinor-GR' no longer holds NameAlias.AliasName = 'GR' and NameAlias.AliasNameTypeID = '{Composite}' together, in one item, which delivered records found it by",
            tag.Describe());
        Assert.Equal(
            "LogCurveType 'dev:reference-data--LogCurveType:Equinor-GR' no longer holds the values of NameAlias.AliasName and NameAlias.AliasNameTypeID together, in one item",
            tag.DescribeWithoutValues());
    }

    [Fact]
    public async Task A_version_moving_the_second_of_two_aliases_a_render_found_one_record_by_reaches_it()
    {
        // GR and GR_EDTC both found Equinor-GR in one render; the version moves GR_EDTC out of it and keeps GR.
        await DeliveredAsync("GR", Composite, 2, CurveTypes(), RepeatedArrayFindByTests.ByTwoAliases, unit: "GR_EDTC");

        var impact = await AnalyzeAsync(CurveTypes(), WithGr(("GR", Composite), ("LFP_GR", Lfp)));

        Assert.Equal(2, impact.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("unmatched", $"[\"GR_EDTC\",\"{Composite}\"]"), (tag.Change, tag.OldValue));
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
              $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = well
              $redirect: NameAlias.AliasName = RedirectAliasName and NameAlias.AliasNameTypeID = RedirectAliasNameType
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

    /// <summary>The unit a row's unit code stands for, found by the code the cached reference to it ends with.</summary>
    private const string ByUnit = """
        Symbol:
          $cache: WelldbUnits.Code
          $findBy: UnitOfMeasureID = mnemonic
          $required: false
        """;

    /// <summary>
    /// A well database's units, each holding the reference to the partition's unit of measure it stands for, as OSDU's
    /// <c>ExternalUnitOfMeasure</c> holds it in <c>data.UnitOfMeasureID</c>.
    /// </summary>
    private static ReferenceType Units(params (string Code, string UnitOfMeasureId)[] units)
        => new("WelldbUnits", "reference-data--ExternalUnitOfMeasure", units.Select(unit => ReferenceItem.FromText(
            $"dev:reference-data--ExternalUnitOfMeasure:WELLDB.{unit.Code}",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Code"] = unit.Code, ["UnitOfMeasureID"] = unit.UnitOfMeasureId })));

    [Fact]
    public async Task A_record_found_by_a_code_stays_found_while_the_reference_ends_in_it_and_is_reached_once_it_does_not()
    {
        var before = Units(("DEGC", "dev:reference-data--UnitOfMeasure:deg%20C:"), ("M", "dev:reference-data--UnitOfMeasure:m:"));
        var rendered = await DeliveredAsync("deg C", "unused", 2, before, ByUnit);
        Assert.Equal("DEGC", rendered.Document["data"]!["Symbol"]!.GetValue<string>());
        Assert.Contains(rendered.CacheUsages, u => (u.Kind, u.ItemId, u.Path, u.Value) == (CacheUsageKind.Match, "dev:reference-data--ExternalUnitOfMeasure:WELLDB.DEGC", "UnitOfMeasureID", "deg C"));

        // The reference now names a version of the same unit: it still ends in the code the record was found by.
        var versioned = Units(("DEGC", "dev:reference-data--UnitOfMeasure:deg%20C:1700000000000"), ("M", "dev:reference-data--UnitOfMeasure:m:"));
        Assert.Equal(0, (await AnalyzeAsync(before, versioned)).AffectedRecords);
        Assert.Empty(await TagsAsync());

        // It names another unit: the code no longer answers, and the records found by it are reached.
        var moved = await AnalyzeAsync(versioned, Units(("DEGC", "dev:reference-data--UnitOfMeasure:degF:"), ("M", "dev:reference-data--UnitOfMeasure:m:")));
        Assert.Equal(2, moved.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("unmatched", "dev:reference-data--ExternalUnitOfMeasure:WELLDB.DEGC", "UnitOfMeasureID"), (tag.Change, tag.ItemId, tag.Path));
    }

    [Fact]
    public async Task A_code_no_reference_ended_in_is_reached_by_a_version_bringing_in_one_that_does()
    {
        var before = Units(("M", "dev:reference-data--UnitOfMeasure:m:"));
        var missed = await DeliveredAsync("ft", "unused", 3, before, ByUnit);
        Assert.Null(missed.Document["data"]?["Symbol"]);
        Assert.Contains(missed.CacheUsages, u => (u.Kind, u.Path, u.Value) == (CacheUsageKind.Unlisted, "UnitOfMeasureID", "ft"));

        var impact = await AnalyzeAsync(before, Units(("M", "dev:reference-data--UnitOfMeasure:m:"), ("FOOT", "dev:reference-data--UnitOfMeasure:ft:")));

        Assert.Equal(3, impact.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("listed", "dev:reference-data--ExternalUnitOfMeasure:WELLDB.FOOT"), (tag.Change, tag.ItemId));
    }
}
