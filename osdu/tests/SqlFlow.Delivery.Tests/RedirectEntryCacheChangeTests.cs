using Microsoft.Extensions.Logging.Abstractions;
using SqlFlow.Delivery.Engine.Snapshots;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using Xunit;
using static SqlFlow.Delivery.Tests.RedirectEntryTests;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// What a refresh does to records built through a <c>$redirect</c> read from an entry: a version giving the record found an
/// entry for the alias it was found by, changing what that entry names or removing it reaches the records built from it, as
/// does one giving the record redirected to an entry for the alias it was reached under; a version changing an entry for
/// any other alias reaches none of them. Two aliases of one record a render found are both kept in its set.
/// </summary>
[Collection(SqlServerSuite.Name)]
[Trait("Category", "Integration")]
public sealed class RedirectEntryCacheChangeTests : IAsyncLifetime, IDisposable
{
    private const string Scope = "dev";

    private readonly OsduTestDatabase _db = new();
    private readonly TestClock _clock = new();
    private readonly Guid _flow = FlowId.Of("redirect-entry-flow");
    private readonly OsduLedger _ledger;

    public RedirectEntryCacheChangeTests() => _ledger = _db.Ledger(_clock);

    public Task InitializeAsync() => _ledger.RegisterAsync(_flow);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _db.Dispose();

    /// <summary>Renders <paramref name="data"/> for a row against <paramref name="types"/>, and delivers <paramref name="count"/> records built from what it read.</summary>
    private async Task<RenderResult> DeliveredAsync(string mnemonic, string set, int count, ReferenceType types, string? data = null, string? unit = null)
    {
        var cache = new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(types));
        var rendered = new MappingRenderer(TestSchema.Mapping(data ?? RedirectEntryTests.Node()), TestSchema.Build(), cache, TestSchema.Context()).Render(CompositeFindByTests.Record(set, mnemonic, unit));
        Assert.Empty(rendered.Holds);
        await LandedAsync(rendered, $"{mnemonic}-{unit}-{set}", count);
        return rendered;
    }

    /// <summary>Keeps <paramref name="count"/> records in the ledger as built from what <paramref name="rendered"/> read.</summary>
    private async Task LandedAsync(RenderResult rendered, string source, int count)
    {
        var submission = Guid.NewGuid();
        await _ledger.RegisterSubmissionAsync(new SubmissionState
        {
            SubmissionId = submission,
            FlowId = _flow,
            FlowName = "redirect-entry-flow",
            MappingReference = "Thing@1.0.0",
            RenderContext = "{}",
            RecordCount = count,
            Status = SubmissionStatus.Planned,
            ReceivedUtc = _clock.GetUtcNow().UtcDateTime,
        });

        var setId = await _ledger.EnsureCacheSetAsync(Scope, rendered.CacheUsages);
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
    }

    private Task<CacheImpactResult> AnalyzeAsync(ReferenceType previous, ReferenceType current)
        => new CacheImpactAnalyzer(_ledger, _clock, NullLogger.Instance).AnalyzeAsync(Scope, previous, current, CacheChangeMode.Auto, "v1", "v2");

    private Task<IReadOnlyList<UpdateTag>> TagsAsync() => _ledger.ListTagsAsync("approved", 50, 0);

    private static string Id(string code) => $"dev:reference-data--LogCurveType:{code}";

    /// <summary>The curve types with the record <paramref name="code"/> replaced by <paramref name="replacement"/>.</summary>
    private static ReferenceType Replacing(string code, ReferenceItem replacement)
        => new("LogCurveType", "reference-data--LogCurveType", Curves().Items.Select(item => item.Id == Id(code) ? replacement : item));

    /// <summary>Acme-IMAGE_GR with its aliases, and <paramref name="redirects"/> as its entries.</summary>
    private static ReferenceItem Image(params (string Name, string Set, string? ToName, string? ToSet)[] redirects) => Curve(
        "Acme-IMAGE_GR",
        [("GR1", RedirectEntryTests.Image), ("GRC", RedirectEntryTests.Image), ("GR2", RedirectEntryTests.Image), ("GRX", RedirectEntryTests.Image), ("A1", RedirectEntryTests.Image), ("A2", RedirectEntryTests.Image), ("GRM", RedirectEntryTests.Image), ("DUP", RedirectEntryTests.Image)],
        redirects);

    private static readonly (string, string, string?, string?)[] Gr1ToGr = [("GR1", RedirectEntryTests.Image, "GR", Composite)];

    [Fact]
    public async Task A_version_giving_the_record_found_an_entry_for_its_alias_reaches_the_records_built_from_it()
    {
        var rendered = await DeliveredAsync("GRX", RedirectEntryTests.Image, 2, Curves());
        Assert.Equal("Acme-IMAGE_GR", rendered.Document["data"]!["Symbol"]!.GetValue<string>());

        var current = Replacing("Acme-IMAGE_GR", Image([.. Gr1ToGr, ("GRX", RedirectEntryTests.Image, "DT", Composite)]));
        var impact = await AnalyzeAsync(Replacing("Acme-IMAGE_GR", Image(Gr1ToGr)), current);

        Assert.Equal(2, impact.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal(("changed", Id("Acme-IMAGE_GR"), "NameAliasRedirect[AliasName and AliasNameType] to RedirectAliasName and RedirectAliasNameType"), (tag.Change, tag.ItemId, tag.Path));
        Assert.Equal(
            $"LogCurveType '{Id("Acme-IMAGE_GR")}': what its NameAliasRedirect entries name for AliasName 'GRX' and AliasNameType '{RedirectEntryTests.Image}' changed from nothing "
            + $"to RedirectAliasName 'DT' and RedirectAliasNameType '{Composite}'",
            tag.Describe());
    }

    [Fact]
    public async Task A_version_changing_or_removing_the_entry_for_the_alias_reaches_them_and_one_changing_another_entry_does_not()
    {
        await DeliveredAsync("GR1", RedirectEntryTests.Image, 3, Curves());

        var other = await AnalyzeAsync(Curves(), Replacing("Acme-IMAGE_GR", Image([.. Gr1ToGr, ("GR2", RedirectEntryTests.Image, "GR", Composite), ("A1", RedirectEntryTests.Image, "DT", Composite)])));
        Assert.Equal(0, other.AffectedRecords);
        Assert.Empty(await TagsAsync());

        var changed = await AnalyzeAsync(Replacing("Acme-IMAGE_GR", Image(Gr1ToGr)), Replacing("Acme-IMAGE_GR", Image(("GR1", RedirectEntryTests.Image, "DT", Composite))));
        Assert.Equal(3, changed.AffectedRecords);
        Assert.Equal($"[[\"DT\",\"{Composite}\"]]", JsonNames(Assert.Single(await TagsAsync()).NewValue));
    }

    [Fact]
    public async Task A_version_removing_the_entry_reaches_the_records_built_through_it()
    {
        await DeliveredAsync("GR1", RedirectEntryTests.Image, 2, Curves());

        var impact = await AnalyzeAsync(Replacing("Acme-IMAGE_GR", Image(Gr1ToGr)), Replacing("Acme-IMAGE_GR", Image(("GR2", RedirectEntryTests.Image, "GRX", RedirectEntryTests.Image))));

        Assert.Equal(2, impact.AffectedRecords);
        Assert.Equal("[]", JsonNames(Assert.Single(await TagsAsync()).NewValue));
    }

    [Fact]
    public async Task A_version_giving_the_record_redirected_to_an_entry_for_the_alias_reached_reaches_them()
    {
        var rendered = await DeliveredAsync("GR1", RedirectEntryTests.Image, 2, Curves());
        Assert.Equal("Acme-GR", rendered.Document["data"]!["Symbol"]!.GetValue<string>());

        var impact = await AnalyzeAsync(Curves(), Replacing("Acme-GR", Curve("Acme-GR", [("GR", Composite), ("GR_EDTC", Composite)], ("GR", Composite, "DT", Composite))));

        Assert.Equal(2, impact.AffectedRecords);
        Assert.Equal(Id("Acme-GR"), Assert.Single(await TagsAsync()).ItemId);
    }

    [Fact]
    public async Task Two_aliases_of_one_record_a_render_found_are_both_kept_and_a_version_moving_either_reaches_the_record()
    {
        var data = RedirectEntryTests.Node() + "\n" + RedirectEntryTests.Node("Description").Replace("= mnemonic", "= unit", StringComparison.Ordinal);
        await DeliveredAsync("GR1", RedirectEntryTests.Image, 2, Curves(), data, unit: "GRX");

        // The second alias's entry moves alone; the first alias's is kept.
        var impact = await AnalyzeAsync(Curves(), Replacing("Acme-IMAGE_GR", Image([.. Gr1ToGr, ("GRX", RedirectEntryTests.Image, "DT", Composite)])));

        Assert.Equal(2, impact.AffectedRecords);
        Assert.Contains("'GRX'", Assert.Single(await TagsAsync()).Describe(), StringComparison.Ordinal);
    }

    /// <summary>What an entry question's stored answer says the entries named.</summary>
    private static string JsonNames(string? value) => System.Text.Json.Nodes.JsonNode.Parse(value!)!["names"]!.ToJsonString();

    [Fact]
    public async Task A_version_changing_only_the_name_an_entry_gives_reaches_the_records_whose_mapping_takes_it()
    {
        // The same entry, naming another curve: AMP is still read as Acme-CBL's CBL, and is now to be sent as CBLF.
        var before = RedirectAlsoSetTests.Types();
        var after = RedirectAlsoSetTests.Types(("AMP", System.Text.Json.Nodes.JsonValue.Create("CBLF")));

        await BuiltFromAsync(RedirectAlsoSetTests.TypeNode(), before, "takes-the-name", 2);
        await BuiltFromAsync(RedirectAlsoSetTests.TypeNode(string.Empty), before, "takes-the-type-alone", 3);
        var impact = await AnalyzeAsync(before, after);

        Assert.Equal(2, impact.AffectedRecords);
        var tag = Assert.Single(await TagsAsync());
        Assert.Equal("NameAliasRedirect[AliasName and AliasNameType] to RedirectAliasName and RedirectAliasNameType and RedirectCurveID", tag.Path);
        Assert.Contains("RedirectCurveID 'CBL' to ", tag.Describe(), StringComparison.Ordinal);
        Assert.EndsWith("RedirectCurveID 'CBLF'", tag.Describe(), StringComparison.Ordinal);

        // Entries for curves these records do not have reach none of them.
        Assert.Equal(0, (await AnalyzeAsync(before, RedirectAlsoSetTests.Types(("TT", System.Text.Json.Nodes.JsonValue.Create("OTHER"))))).AffectedRecords);
    }

    /// <summary>Records of a log with the curve AMP, built by a mapping whose curves have <paramref name="typeNode"/>.</summary>
    private async Task BuiltFromAsync(string typeNode, ReferenceType types, string name, int count)
    {
        var rendered = new MappingRenderer(
            RedirectAlsoSetTests.Mapping("CurveID: { $from: curve_id }", typeNode), RedirectAlsoSetTests.Schema, RedirectAlsoSetTests.Cache(types), RedirectAlsoSetTests.Context)
            .Render(RedirectAlsoSetTests.Log("AMP"));
        Assert.Empty(rendered.Holds);
        await LandedAsync(rendered, name, count);
    }
}
