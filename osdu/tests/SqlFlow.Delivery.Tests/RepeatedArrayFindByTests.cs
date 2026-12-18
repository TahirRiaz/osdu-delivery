using System.Text.Json.Nodes;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Validation;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A findBy line comparing several paths into one repeated array of the cached record (<c>NameAlias.AliasName</c> and
/// <c>NameAlias.AliasNameType</c>): the values are met in one item of the array, never one value in one item and the other
/// in another, at every tier, indexed or not. Paths into different arrays keep their own sets, and paths the cache keeps
/// apart (each captured as a field of its own) are refused rather than matched across items.
/// </summary>
public sealed class RepeatedArrayFindByTests
{
    private const string Composite = "Composite_STAT_COMP_Interpreted";
    private const string Lfp = "LFP_STAT_LFP_Interpreted";
    private const string Image = "CPI_STAT_IMAGE_GR_Interpreted";

    private static readonly string[] Pair = ["NameAlias.AliasName", "NameAlias.AliasNameType"];

    /// <summary>A curve type's record, its aliases cached whole as the array of objects OSDU holds.</summary>
    internal static ReferenceItem CurveType(string code, params (string Name, string Type)[] aliases)
        => new($"dev:reference-data--LogCurveType:{code}", new Dictionary<string, ReferenceValue>(StringComparer.OrdinalIgnoreCase)
        {
            ["Code"] = ReferenceValue.Of(code),
            ["NameAlias"] = ReferenceValue.From(new JsonArray(aliases.Select(a => (JsonNode?)new JsonObject { ["AliasName"] = a.Name, ["AliasNameType"] = a.Type }).ToArray())),
        });

    /// <summary>
    /// Curve types whose alias names are unique within an alias name type, not across types: <c>GR</c> is an alias of
    /// Equinor-GR in the composite set and of Equinor-IMAGE_GR in the image set, and Equinor-GR holds an alias in the LFP set
    /// too, under another name.
    /// </summary>
    internal static ReferenceType CurveTypes(params ReferenceItem[] extra)
        => new("LogCurveType", "reference-data--LogCurveType",
        [
            CurveType("Equinor-GR", ("GR", Composite), ("GR_EDTC", Composite), ("LFP_GR", Lfp)),
            CurveType("Equinor-IMAGE_GR", ("GR", Image), ("GR", "CPI_X_IMAGE_GR_Interpreted")),
            CurveType("Equinor-DT", ("DT", Composite), ("DT-LFP", Lfp)),
            .. extra,
        ]);

    /// <summary>A curve type with eleven aliases over six alias sets: 66 name and set combinations, eleven pairs.</summary>
    private static ReferenceItem Caliper()
        => CurveType("Equinor-CALI", Enumerable.Range(0, 11).Select(i => ($"CALI{i}", $"Set{i % 6}")).ToArray());

    /// <summary>A curve type with more aliases than a combination is indexed for, so its pairs are matched by reading candidates.</summary>
    private static ReferenceItem Wide()
        => CurveType("Equinor-WIDE", Enumerable.Range(0, ReferenceType.MaxCombinationsPerItem + 1).Select(i => ($"W_{i}", i == 3 ? "Wide Set" : "Other")).ToArray());

    private static ReferenceMatch Find(ReferenceType type, string name, string set, bool ignoreSeparators = false, bool caseSensitive = false)
        => type.Find([(Pair[0], name), (Pair[1], set)], ignoreSeparators, caseSensitive);

    private static string? Code(ReferenceMatch match) => match.Item?.Fields["Code"].Text;

    [Fact]
    public void The_name_and_the_set_of_one_alias_find_the_curve_type_and_values_in_different_aliases_find_none()
    {
        var types = CurveTypes();

        Assert.Equal("Equinor-GR", Code(Find(types, "GR", Composite)));
        Assert.Equal("Equinor-IMAGE_GR", Code(Find(types, "GR", Image)));
        Assert.Equal("Equinor-GR", Code(Find(types, "LFP_GR", Lfp)));

        // Equinor-GR holds GR under the composite set and an alias under the LFP set, never GR under the LFP set.
        var apart = Find(types, "GR", Lfp);
        Assert.Null(apart.Item);
        Assert.Empty(apart.CaseVariants);
        Assert.Equal(ReferenceMatchKind.None, apart.Kind);
        Assert.Null(Find(types, "DT-LFP", Composite).Item);
    }

    [Fact]
    public void Of_two_records_holding_the_name_only_the_one_holding_it_under_the_set_is_found()
    {
        // Each holds GR and the LFP set; only Equinor-LFP_GR holds them in one alias. Read apart, both would answer.
        var types = CurveTypes(CurveType("Equinor-LFP_GR", ("GR", Lfp)));

        var found = Find(types, "GR", Lfp);

        Assert.Equal("Equinor-LFP_GR", Code(found));
        Assert.Equal(ReferenceMatchKind.Exact, found.Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_tier_pairs_the_values_in_one_item_whether_the_combination_is_indexed_or_read_from_candidates(bool wide)
    {
        var types = wide ? CurveTypes(Wide()) : CurveTypes();
        Assert.Equal(!wide, types.Indexes(Pair));

        // Exactly, then ignoring case, then with separators folded away only when asked; and never across aliases.
        Assert.Equal(("Equinor-GR", ReferenceMatchKind.Exact), (Code(Find(types, "GR", Composite)), Find(types, "GR", Composite).Kind));
        Assert.Equal(("Equinor-GR", ReferenceMatchKind.IgnoringCase), (Code(Find(types, "gr_edtc", Composite.ToUpperInvariant())), Find(types, "gr_edtc", Composite.ToUpperInvariant()).Kind));
        Assert.Null(Find(types, "GR EDTC", "composite stat comp interpreted").Item);
        var folded = Find(types, "GR EDTC", "composite stat comp interpreted", ignoreSeparators: true);
        Assert.Equal(("Equinor-GR", ReferenceMatchKind.IgnoringSeparators), (Code(folded), folded.Kind));
        Assert.Null(Find(types, "GR", Lfp, ignoreSeparators: true).Item);
        Assert.Null(Find(types, "gr", Composite, caseSensitive: true).Item);
        Assert.Null(Find(types, "LFP GR", "composite", ignoreSeparators: true).Item);

        if (wide)
        {
            Assert.Equal("Equinor-WIDE", Code(Find(types, "W_3", "Wide Set")));
            Assert.Equal("Equinor-WIDE", Code(Find(types, "w 3", "wide-set", ignoreSeparators: true)));
            Assert.Null(Find(types, "W_4", "Wide Set").Item);
        }
    }

    [Fact]
    public void A_record_over_64_name_and_set_combinations_holds_one_pair_per_alias_and_stays_indexed()
    {
        var types = CurveTypes(Caliper());

        // 11 names by 6 sets would be 66 combinations, past the 64 a combination is indexed for; its aliases are 11 pairs.
        Assert.Equal(66, 11 * 6);
        Assert.True(types.Indexes(Pair));
        Assert.Equal("Equinor-CALI", Code(Find(types, "CALI7", "Set1")));
        Assert.Null(Find(types, "CALI7", "Set2").Item);

        // The same names and sets read as two fields of their own multiply, and that combination is not indexed.
        var apart = new ReferenceType("LogCurveType", "reference-data--LogCurveType", [Captured(Caliper(), separate: true)]);
        Assert.False(apart.Indexes(Pair));
    }

    [Fact]
    public void Paths_into_different_arrays_keep_their_own_sets_and_a_line_of_one_reads_every_alias()
    {
        var item = new ReferenceItem("dev:reference-data--LogCurveType:Equinor-NGR", new Dictionary<string, ReferenceValue>(StringComparer.OrdinalIgnoreCase)
        {
            ["Code"] = ReferenceValue.Of("Equinor-NGR"),
            ["NameAlias"] = ReferenceValue.From(JsonNode.Parse("""[{ "AliasName": "NGR", "AliasNameType": "A" }, { "AliasName": "SGR", "AliasNameType": "B" }]""")!),
            ["Families"] = ReferenceValue.From(JsonNode.Parse("""[{ "Name": "Gamma" }, { "Name": "Natural" }]""")!),
        });
        var types = new ReferenceType("LogCurveType", "reference-data--LogCurveType", [item]);

        // One alias and one family, each in an item of its own array: as before, any of each.
        Assert.Equal(item, types.Find([("NameAlias.AliasName", "SGR"), ("Families.Name", "Gamma")]).Item);
        Assert.Equal(item, types.Find([("NameAlias.AliasNameType", "A"), ("Families.Name", "Natural")]).Item);
        Assert.Equal(item, types.Find([("Code", "Equinor-NGR"), ("NameAlias.AliasName", "SGR")]).Item);
        Assert.Equal(item, types.Find("NameAlias.AliasName", "SGR").Item);
        var held = Assert.Single(types.HeldTogether(item, ["NameAlias.AliasName", "NameAlias.AliasNameType", "Families.Name"]));
        Assert.Equal([0, 1], held);
        Assert.Empty(types.HeldTogether(item, ["NameAlias.AliasName", "Families.Name"]));
    }

    [Fact]
    public void A_record_holds_values_together_only_while_one_item_holds_them_all()
    {
        var types = CurveTypes();
        var gr = types.Items[0];

        Assert.True(types.HoldsTogether(gr, [("NameAlias.AliasName", "gr"), ("data.NameAlias.AliasNameType", Composite)]));
        Assert.False(types.HoldsTogether(gr, [("NameAlias.AliasName", "gr"), ("NameAlias.AliasNameType", Composite)], caseSensitive: true));
        Assert.False(types.HoldsTogether(gr, [("NameAlias.AliasName", "GR"), ("NameAlias.AliasNameType", Lfp)]));
        Assert.True(types.HoldsTogether(gr, [("Code", "Equinor-GR"), ("NameAlias.AliasName", "LFP_GR")]));
    }

    /// <summary>
    /// The record as a cache flow capturing the two paths as fields of their own keeps it (<c>data.NameAlias.AliasName</c>
    /// and <c>data.NameAlias.AliasNameType</c>): each a set of every alias's value, with which alias gave which lost.
    /// </summary>
    private static ReferenceItem Captured(ReferenceItem whole, bool separate)
    {
        var aliases = (JsonArray)whole.Fields["NameAlias"].Node;
        var fields = new Dictionary<string, ReferenceValue>(StringComparer.OrdinalIgnoreCase) { ["Code"] = whole.Fields["Code"] };
        if (separate)
        {
            fields["NameAlias.AliasName"] = ReferenceValue.OfMany(aliases.Select(a => a!["AliasName"]!).ToList());
            fields["NameAlias.AliasNameType"] = ReferenceValue.OfMany(aliases.Select(a => a!["AliasNameType"]!).ToList());
        }

        return new ReferenceItem(whole.Id, fields);
    }

    private static ReferenceType Apart(params ReferenceItem[] items)
        => new("LogCurveType", "reference-data--LogCurveType", items.Select(item => Captured(item, separate: true)));

    [Fact]
    public void Paths_into_one_array_kept_as_separate_fields_cannot_be_paired_once_a_record_holds_several()
    {
        var apart = Apart(CurveTypes().Items.ToArray());

        var unpaired = apart.Unpaired(["data.NameAlias.AliasName", "NameAlias.AliasNameType"]);

        Assert.NotNull(unpaired);
        Assert.Equal(("NameAlias.AliasName", "NameAlias.AliasNameType", "NameAlias", "dev:reference-data--LogCurveType:Equinor-GR", 3),
            (unpaired.First, unpaired.Second, unpaired.Shared, unpaired.ItemId, unpaired.Count));
        Assert.Equal(
            "NameAlias.AliasName and NameAlias.AliasNameType are paths into NameAlias, which cache version 'v1' keeps as separate fields, and LogCurveType "
            + "'dev:reference-data--LogCurveType:Equinor-GR' holds 3 values at NameAlias.AliasName, so which of them one NameAlias item holds together is lost; "
            + "capture data.NameAlias whole in the cache flow that fills LogCurveType, and a line comparing them is met in one item of it",
            unpaired.Reason("LogCurveType", "cache version 'v1'"));

        // Records holding one alias each pair trivially; the array cached whole, beside the two fields or in their place, pairs them.
        Assert.Null(Apart(CurveType("Equinor-X", ("X", Composite))).Unpaired(Pair));
        var both = new ReferenceType("LogCurveType", "reference-data--LogCurveType", CurveTypes().Items.Select(item =>
            new ReferenceItem(item.Id, new Dictionary<string, ReferenceValue>(Captured(item, separate: true).Fields, StringComparer.OrdinalIgnoreCase) { ["NameAlias"] = item.Fields["NameAlias"] })));
        Assert.Null(both.Unpaired(Pair));
        Assert.Null(Find(both, "GR", Lfp).Item);
        Assert.Null(CurveTypes().Unpaired(Pair));

        // Fields sharing no leading path, and the record id, are never in question.
        Assert.Null(apart.Unpaired(["Code", "NameAlias.AliasName"]));
        Assert.Null(apart.Unpaired(["id", "NameAlias.AliasName"]));
    }

    /// <summary>The curve type of the alias the row names in the set it names, else of the alias name alone.</summary>
    private const string ByAlias = """
        Symbol:
          $cache: LogCurveType.Code
          $findBy:
            - NameAlias.AliasName = mnemonic and NameAlias.AliasNameType = well
            - NameAlias.AliasName = mnemonic
          $required: false
        """;

    private static MappingRenderer Renderer(ReferenceType types, string data = ByAlias)
        => new(TestSchema.Mapping(data), TestSchema.Build(), new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(types)), TestSchema.Context());

    private static string? Written(RenderResult result) => result.Document["data"]?["Symbol"]?.GetValue<string>();

    [Fact]
    public void A_render_finds_the_alias_in_its_set_and_records_the_pair_it_was_found_by_together()
    {
        var renderer = Renderer(CurveTypes(CurveType("Equinor-LFP_GR", ("GR", Lfp))));

        var found = renderer.Render(CompositeFindByTests.Record(Lfp, "GR"));

        Assert.Empty(found.Holds);
        Assert.Equal("Equinor-LFP_GR", Written(found));
        var usage = Assert.Single(found.CacheUsages, u => u.Kind == CacheUsageKind.Match);
        Assert.Equal(("dev:reference-data--LogCurveType:Equinor-LFP_GR", "NameAlias.AliasName and NameAlias.AliasNameType", $"[\"GR\",\"{Lfp}\"]"),
            (usage.ItemId, usage.Path, usage.Value));
        Assert.Equal([("NameAlias.AliasName", "GR"), ("NameAlias.AliasNameType", Lfp)], CacheUsage.FoundTogether(usage.Path, usage.Value));
        Assert.Null(CacheUsage.FoundTogether("NameAlias.AliasName", "GR"));

        // With no alias GR in the LFP set, the line finds nothing, and the alias name alone names two curve types: held.
        var held = Renderer(CurveTypes()).Render(CompositeFindByTests.Record(Lfp, "GR"));
        var reason = Assert.Single(held.Holds);
        Assert.Contains("'GR' matches 2 LogCurveType records by NameAlias.AliasName exactly", reason, StringComparison.Ordinal);
        Assert.EndsWith("make the incoming value exact with a replace modifier, or compare another field that tells them apart", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_line_pairing_fields_the_cache_keeps_apart_holds_the_record_and_the_preflight_refuses_it()
    {
        var apart = Apart(CurveTypes().Items.ToArray());

        var held = Renderer(apart).Render(CompositeFindByTests.Record(Lfp, "GR"));

        Assert.Null(Written(held));
        Assert.Contains(held.Holds, h => h.StartsWith("osdu.data.Symbol: NameAlias.AliasName and NameAlias.AliasNameType are paths into NameAlias, which version refs-1 of the cache of partition 'dev' keeps as separate fields", StringComparison.Ordinal));

        var issues = Preflight.Check(TestSchema.Mapping(ByAlias), TestSchema.Build(),
            new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(apart)), TestSchema.Context(), sourceColumns: null);
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error
            && i.Message.Contains("finds LogCurveType by NameAlias.AliasName and NameAlias.AliasNameType: NameAlias.AliasName and NameAlias.AliasNameType are paths into NameAlias, which cache version 'refs-1' keeps as separate fields", StringComparison.Ordinal)
            && i.Message.Contains("capture data.NameAlias whole", StringComparison.Ordinal));

        var whole = Preflight.Check(TestSchema.Mapping(ByAlias), TestSchema.Build(),
            new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(CurveTypes())), TestSchema.Context(), sourceColumns: null);
        Assert.DoesNotContain(whole, i => i.Message.Contains("separate fields", StringComparison.Ordinal));
    }
}
