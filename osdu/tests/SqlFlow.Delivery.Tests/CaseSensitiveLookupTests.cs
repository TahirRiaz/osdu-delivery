using SqlFlow.Core;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Templates;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A lookup whose case tells records apart (<c>$caseSensitive: true</c>, and <c>caseSensitive: true</c> beside a replace): a
/// value finds only the record holding it as written, never one holding it in another case, so keys that differ only by case
/// (<c>GR</c> and <c>gr</c>) are two entries and a third spelling (<c>Gr</c>) is none of them. Off by default, where a value
/// no record holds exactly still finds the one record holding it in another case. Read, matched, rendered, recorded, outlined
/// and written back by the builder.
/// </summary>
public sealed class CaseSensitiveLookupTests
{
    /// <summary>A lookup table whose keys differ only by case: <c>GR</c> and <c>gr</c> are two curves.</summary>
    internal static ReferenceType CurveCodes(params (string Code, string Curve)[] extra)
    {
        (string Code, string Curve)[] rows = [("GR", "GammaRay"), ("gr", "gamma lower"), ("DT", "Sonic"), .. extra];
        return LookupCacheTests.Lookup("CurveCode", "code", rows.Select(row => (row.Code, (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>
        {
            ["curve"] = row.Curve,
        })).ToArray());
    }

    internal static ReferenceSnapshot References(ReferenceType? curveCodes = null)
        => new("refs-1", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), TestSchema.References().Types.Append(curveCodes ?? CurveCodes()));

    internal static SourceRecord Record(string? mnemonic) => new()
    {
        Row = SourceRow.FromStrings(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["name"] = "log-1", ["depth"] = "1", ["mnemonic"] = mnemonic }),
        Scopes = new Dictionary<string, IReadOnlyList<SourceRow>>(StringComparer.OrdinalIgnoreCase),
    };

    /// <summary>The curve of the code the row's mnemonic is, as written.</summary>
    internal const string ByCode = """
        Symbol:
          $cache: CurveCode.curve
          $findBy: code = mnemonic
          $caseSensitive: true
          $required: false
        """;

    private static MappingRenderer Renderer(string data, ReferenceSnapshot? references = null)
        => new(TestSchema.Mapping(data), TestSchema.Build(), references ?? References(), TestSchema.Context());

    private static string? Written(RenderResult result) => result.Document["data"]?["Symbol"]?.GetValue<string>();

    private static string Refusal(string data)
        => Assert.Throws<FlowValidationException>(() => TestSchema.Mapping(data)).Message;

    private static string WithLookups(string data, string lookups)
        => TestSchema.MappingDocument(data).Replace("parameters:", lookups + "\nparameters:", StringComparison.Ordinal);

    [Fact]
    public void A_value_that_keeps_case_finds_only_the_record_holding_it_as_written()
    {
        var codes = CurveCodes();

        // By default a spelling no key holds exactly finds the one key holding it in another case, and several hold it.
        Assert.Equal(ReferenceMatchKind.IgnoringCase, codes.Find("code", "dt").Kind);
        Assert.True(codes.Find("code", "Gr").IsCaseAmbiguous);

        // Keeping case, each key is found by itself alone, and every other spelling by nothing at all.
        Assert.Equal("GR", codes.Find("code", "GR", caseSensitive: true).Item?.Id);
        Assert.Equal("gr", codes.Find("code", " gr ", caseSensitive: true).Item?.Id);
        var other = codes.Find("code", "Gr", caseSensitive: true);
        Assert.Null(other.Item);
        Assert.Empty(other.CaseVariants);
        Assert.Equal(ReferenceMatchKind.None, codes.Find("code", "dt", caseSensitive: true).Kind);
    }

    [Fact]
    public void Records_holding_a_value_exactly_are_still_named_rather_than_one_being_picked()
    {
        var units = new ReferenceType("UnitOfMeasure", "reference-data--UnitOfMeasure",
        [
            ReferenceItem.FromText("dev:reference-data--UnitOfMeasure:a", new Dictionary<string, string> { ["Code"] = "X" }),
            ReferenceItem.FromText("dev:reference-data--UnitOfMeasure:b", new Dictionary<string, string> { ["Code"] = "X" }),
        ]);

        var found = units.Find("Code", "X", caseSensitive: true);

        Assert.Null(found.Item);
        Assert.Equal(ReferenceMatchKind.Exact, found.Kind);
        Assert.Equal(["dev:reference-data--UnitOfMeasure:a", "dev:reference-data--UnitOfMeasure:b"], found.CaseVariants.Select(v => v.Id));
    }

    [Fact]
    public void A_line_of_several_comparisons_that_keeps_case_keeps_it_for_every_value()
    {
        var curveMap = CompositeFindByTests.CurveMap();

        Assert.Equal("4", curveMap.Find([("well", "C-3"), ("mnemonic", "gr")], caseSensitive: true).Item?.Id);
        Assert.Equal("5", curveMap.Find([("well", "C-3"), ("mnemonic", "Gr")], caseSensitive: true).Item?.Id);
        Assert.Equal(ReferenceMatchKind.None, curveMap.Find([("well", "c-3"), ("mnemonic", "gr")], caseSensitive: true).Kind);
        Assert.Equal(ReferenceMatchKind.None, curveMap.Find([("well", "C-3"), ("mnemonic", "GR")], caseSensitive: true).Kind);

        // By default the same values answer to both rows of C-3 once case is ignored, and select neither.
        Assert.True(curveMap.Find([("well", "C-3"), ("mnemonic", "GR")]).IsCaseAmbiguous);
    }

    [Fact]
    public void A_match_is_never_asked_both_to_keep_case_and_to_fold_it_away()
    {
        var codes = CurveCodes();

        Assert.Throws<ArgumentException>(() => codes.Find("code", "GR", ignoreSeparators: true, caseSensitive: true));
        Assert.Throws<ArgumentException>(() => codes.Find([("code", "GR"), ("curve", "GammaRay")], ignoreSeparators: true, caseSensitive: true));
    }

    [Fact]
    public void A_cache_node_a_lookup_and_a_search_node_read_the_setting_and_it_is_off_by_default()
    {
        var mapping = new DeliveryDocumentLoader().ParseMapping(WithLookups("""
            Symbol:
              $cache: CurveCode.curve
              $findBy: code = mnemonic
              $caseSensitive: true
            Description: { $lookup: curve.curve }
            Unit:
              $cache: UnitOfMeasure.id
              $findBy: Code = unit
            """, """
            lookups:
              curve:
                $cache: CurveCode
                $findBy: code = mnemonic
                $caseSensitive: true
            """), "thing.yaml");

        Assert.True(Assert.Single(mapping.Entries, e => e.Target.Text == "osdu.data.Symbol").CaseSensitive);
        Assert.True(Assert.Single(mapping.Lookups.Values).CaseSensitive);
        Assert.True(Assert.Single(mapping.Entries, e => e.Target.Text == "osdu.data.Description").CaseSensitive);
        Assert.False(Assert.Single(mapping.Entries, e => e.Target.Text == "osdu.data.Unit").CaseSensitive);

        var searched = SearchSourceTests.Mapping("""
              WellboreID:
                $search: Wellbore
                $findBy: data.FacilityName = wb
                $caseSensitive: true
            """);
        Assert.True(Assert.Single(searched.Entries, e => e.Target.Text == "osdu.data.WellboreID").CaseSensitive);
    }

    [Theory]
    [InlineData("""
        Symbol:
          $from: mnemonic
          $caseSensitive: true
        """, "$caseSensitive says how a value finds its record, case included, so it applies to a $cache or a $search node that finds one with $findBy; this node reads dataset.mnemonic.")]
    [InlineData("""
        Symbol:
          $value: GR
          $caseSensitive: true
        """, "$ignoreSeparators, $caseSensitive and $unverified belong to a node that reads the dataset, the cache or a search.")]
    [InlineData("""
        Symbol:
          $cache: CurveCode.curve
          $findBy: code = mnemonic
          $caseSensitive: true
          $ignoreSeparators: true
        """, "$caseSensitive matches a value as written, case included, and $ignoreSeparators folds case away with punctuation and spacing; keep one")]
    [InlineData("""
        Aliases:
          $cache: CurveCode.curve
          $findAll: code = mnemonic
          $caseSensitive: true
        """, "$caseSensitive says how a value finds one record with $findBy, and $findAll reads every row whose key holds the value, ignoring case; remove $caseSensitive")]
    [InlineData("""
        Symbol:
          $cache: CurveCode.curve
          $findBy: code = mnemonic
          $caseSensitive: sometimes
        """, "$caseSensitive is true or false.")]
    public void A_node_that_cannot_keep_case_is_refused_naming_why(string data, string message)
        => Assert.Contains(message, Refusal(data), StringComparison.Ordinal);

    [Fact]
    public void A_lookup_says_how_its_record_is_found_so_the_setting_goes_on_the_lookup()
    {
        var onNode = Assert.Throws<FlowValidationException>(() => new DeliveryDocumentLoader().ParseMapping(WithLookups("""
            Symbol:
              $lookup: curve.curve
              $caseSensitive: true
            """, """
            lookups:
              curve:
                $cache: CurveCode
                $findBy: code = mnemonic
            """), "thing.yaml"));
        Assert.Contains("$caseSensitive says how a record is found, and a $lookup node reads the record its lookup finds; write $caseSensitive on the lookup under lookups.", onNode.Message, StringComparison.Ordinal);

        var both = Assert.Throws<FlowValidationException>(() => new DeliveryDocumentLoader().ParseMapping(WithLookups("Symbol: { $lookup: curve.curve }", """
            lookups:
              curve:
                $cache: CurveCode
                $findBy: code = mnemonic
                $caseSensitive: true
                $ignoreSeparators: true
            """), "thing.yaml"));
        Assert.Contains("lookups.curve: $caseSensitive matches a value as written", both.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_node_that_keeps_case_finds_each_key_by_itself_and_no_other_spelling()
    {
        var kept = Renderer(ByCode);
        var loose = Renderer(ByCode.Replace("  $caseSensitive: true\n", string.Empty, StringComparison.Ordinal));

        Assert.Equal("GammaRay", Written(kept.Render(Record("GR"))));
        Assert.Equal("gamma lower", Written(kept.Render(Record("gr"))));

        // A spelling no key holds as written is no key: left out where the node is optional, never matched to a neighbour.
        var other = kept.Render(Record("Gr"));
        Assert.False(other.IsHeld, string.Join("; ", other.Holds));
        Assert.Null(Written(other));
        Assert.Null(Written(kept.Render(Record("dt"))));

        // Without it, the same spellings find the one key holding them in another case, or hold the record on several.
        Assert.Equal("Sonic", Written(loose.Render(Record("dt"))));
        Assert.Contains("matches 2 CurveCode records by code once case is ignored (GR, gr)", Assert.Single(loose.Render(Record("Gr")).Holds), StringComparison.Ordinal);
    }

    [Fact]
    public void A_required_node_that_keeps_case_says_so_when_it_holds_the_record()
    {
        var held = Renderer(ByCode.Replace("$required: false", "$required: true", StringComparison.Ordinal)).Render(Record("dt"));

        Assert.Equal(
            "osdu.data.Symbol: no CurveCode matches 'dt' by code, case included, in version refs-1 of the cache of partition 'dev'",
            Assert.Single(held.Holds));
    }

    [Fact]
    public void A_record_found_while_keeping_case_is_noted_as_an_exact_match_and_a_miss_as_a_value_asked_again_as_written()
    {
        var found = Renderer(ByCode).Render(Record("gr"));
        Assert.Contains(found.CacheUsages, u => (u.TypeName, u.ItemId, u.Path, u.Value, u.Kind) == ("CurveCode", "gr", "code", "gr", CacheUsageKind.ExactMatch));

        var missed = Renderer(ByCode).Render(Record("Gr"));
        var noted = Assert.Single(missed.CacheUsages, u => u.TypeName == "CurveCode");
        Assert.Equal(CacheUsageKind.Unlisted, noted.Kind);
        Assert.True(CacheUsage.IsComposite(noted.ItemId));
        var asked = CacheUsage.Composite(noted.ItemId, noted.Path, noted.Value);
        Assert.NotNull(asked);
        Assert.True(asked.CaseSensitive);
        Assert.False(asked.IgnoreSeparators);
        Assert.Equal([("code", "Gr")], asked.Comparisons);
    }

    [Fact]
    public void A_lookup_that_keeps_case_finds_one_record_for_every_node_reading_it()
    {
        var mapping = new DeliveryDocumentLoader().ParseMapping(WithLookups("Symbol: { $lookup: curve.curve, $required: false }", """
            lookups:
              curve:
                $cache: CurveCode
                $findBy: code = mnemonic
                $caseSensitive: true
            """), "thing.yaml");
        var renderer = new MappingRenderer(mapping, TestSchema.Build(), References(), TestSchema.Context());

        Assert.Equal("gamma lower", Written(renderer.Render(Record("gr"))));
        var other = renderer.Render(Record("Gr"));
        Assert.False(other.IsHeld, string.Join("; ", other.Holds));
        Assert.Null(Written(other));
    }

    [Fact]
    public void A_written_replace_that_keeps_case_takes_each_key_as_its_own_entry()
    {
        const string Replaced = """
            Symbol:
              $from: mnemonic
              $modifiers:
                - replace: { GR: GammaRay, gr: gamma lower }
                  caseSensitive: true
                  otherwise: ~
              $required: false
            """;
        var kept = Renderer(Replaced);

        Assert.Equal("GammaRay", Written(kept.Render(Record("GR"))));
        Assert.Equal("gamma lower", Written(kept.Render(Record("gr"))));
        var other = kept.Render(Record("Gr"));
        Assert.False(other.IsHeld, string.Join("; ", other.Holds));
        Assert.Null(Written(other));

        // Without it, a spelling both keys answer to once case is ignored, with different values, holds the record.
        var loose = Renderer(Replaced.Replace("      caseSensitive: true\n", string.Empty, StringComparison.Ordinal)).Render(Record("Gr"));
        Assert.Contains("only once case is ignored, and they replace it with different values; make the incoming value exact, or write caseSensitive: true beside the replace", Assert.Single(loose.Holds), StringComparison.Ordinal);
    }

    [Fact]
    public void A_replace_from_the_cache_that_keeps_case_notes_its_row_as_an_exact_match()
    {
        var renderer = Renderer("""
            Symbol:
              $from: mnemonic
              $modifiers:
                - replace: $cache.CurveCode
                  caseSensitive: true
              $required: false
            """);

        var found = renderer.Render(Record("gr"));
        Assert.Equal("gamma lower", Written(found));
        Assert.Contains(found.CacheUsages, u => (u.ItemId, u.Path, u.Kind) == ("gr", "code", CacheUsageKind.ExactMatch));

        // A spelling the table does not list passes on unchanged, and is noted to be asked again as it was written.
        var other = renderer.Render(Record("Gr"));
        Assert.Equal("Gr", Written(other));
        var noted = Assert.Single(other.CacheUsages, u => u.TypeName == "CurveCode");
        Assert.True(CacheUsage.Composite(noted.ItemId, noted.Path, noted.Value)?.CaseSensitive);
    }

    [Fact]
    public void A_replace_reads_its_case_setting_and_refuses_one_that_is_not_true_or_false()
    {
        var mapping = TestSchema.Mapping("""
            Symbol:
              $from: mnemonic
              $modifiers:
                - replace: $cache.CurveCode
                  caseSensitive: true
            """);
        var replace = Assert.Single(Assert.Single(mapping.Entries, e => e.Target.Text == "osdu.data.Symbol").Modifiers);
        Assert.True(replace.CaseSensitive);
        Assert.Equal("replace from $cache.CurveCode, case sensitive", replace.ToString());

        Assert.Contains("replace's caseSensitive is true or false.", Refusal("""
            Symbol:
              $from: mnemonic
              $modifiers:
                - replace: { GR: GammaRay }
                  caseSensitive: often
            """), StringComparison.Ordinal);
    }

    [Fact]
    public void A_miss_kept_as_written_is_read_back_as_written_and_as_its_key_when_the_text_was_cut()
    {
        var noted = CacheUsage.CompositeMiss("CurveCode", [("code", "Gr")], ignoreSeparators: false, caseSensitive: true);
        Assert.NotNull(noted);
        Assert.Equal(" =[\"GR\"]", noted.ItemId);
        var read = CacheUsage.Composite(noted.ItemId, noted.Path, noted.Value);
        Assert.NotNull(read);
        Assert.True(read.CaseSensitive);
        Assert.Equal([("code", "Gr")], read.Comparisons);

        // A value the ledger cut short is read from the key, folded without case, so it is asked ignoring case: every record it
        // could have found, and more, never fewer.
        var fromKey = CacheUsage.Composite(noted.ItemId, noted.Path, "[\"Gr");
        Assert.NotNull(fromKey);
        Assert.False(fromKey.CaseSensitive);
        Assert.Equal([("code", "GR")], fromKey.Comparisons);

        // What a change listing the value answers includes the key a node keeping case noted it under.
        Assert.Contains(noted.ItemId, CacheUsage.CompositeKeys("code", "[\"Gr\"]"));
        Assert.Throws<ArgumentException>(() => CacheUsage.CompositeMiss("CurveCode", [("code", "Gr")], ignoreSeparators: true, caseSensitive: true));
    }

    [Fact]
    public void The_overview_says_a_value_matches_only_as_written()
    {
        var outline = MappingOutline.Of(TestSchema.Mapping(ByCode));

        var find = Walk(outline.Record).Single(node => node.Path == "data.Symbol").Flow!.Steps.Single(step => step.Kind == "find");
        Assert.Equal("The line has to find exactly one record. A value matches as written, case included, and only so. Several matching records hold the record; finding none gives no value.", find.Detail);
    }

    [Fact]
    public void The_builder_writes_the_setting_back_on_a_node_a_lookup_and_a_replace()
    {
        var original = new DeliveryDocumentLoader().ParseMapping(WithLookups("""
            Symbol:
              $cache: CurveCode.curve
              $findBy: code = mnemonic
              $caseSensitive: true
              $required: false
            Description:
              $from: mnemonic
              $modifiers:
                - replace: { GR: GammaRay, gr: gamma lower }
                  caseSensitive: true
            Unit: { $lookup: curve.curve }
            """, """
            lookups:
              curve:
                $cache: CurveCode
                $findBy: code = mnemonic
                $caseSensitive: true
            """), "thing.yaml");

        var draft = MappingBuilder.FromDefinition(original);
        var yaml = MappingBuilder.ToYaml(draft);
        var reread = new DeliveryDocumentLoader().ParseMapping(yaml, "thing.yaml");

        Assert.True(Assert.Single(reread.Entries, e => e.Target.Text == "osdu.data.Symbol").CaseSensitive);
        Assert.True(Assert.Single(reread.Lookups.Values).CaseSensitive);
        Assert.True(Assert.Single(Assert.Single(reread.Entries, e => e.Target.Text == "osdu.data.Description").Modifiers).CaseSensitive);
        Assert.Equal(yaml, MappingBuilder.ToYaml(MappingBuilder.FromDefinition(reread)));
    }

    [Fact]
    public void The_builder_refuses_a_lookup_or_an_entry_that_both_keeps_case_and_folds_it_away()
    {
        var draft = MappingBuilder.FromDefinition(new DeliveryDocumentLoader().ParseMapping(WithLookups("""
            Symbol:
              $cache: CurveCode.curve
              $findBy: code = mnemonic
            Unit: { $lookup: curve.curve }
            """, """
            lookups:
              curve:
                $cache: CurveCode
                $findBy: code = mnemonic
            """), "thing.yaml"));
        var both = draft with
        {
            Lookups = [draft.Lookups[0] with { CaseSensitive = true, IgnoreSeparators = true }],
            Entries = [.. draft.Entries.Select(e => e.Target == "osdu.data.Symbol" ? e with { CaseSensitive = true, IgnoreSeparators = true } : e)],
        };

        var issues = MappingBuilder.Incomplete(both).Where(i => i.Message.Contains("case sensitivity matches a value as written", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, issues.Count);
    }

    private static IEnumerable<MappingOutlineNode> Walk(IEnumerable<MappingOutlineNode> nodes)
        => nodes.SelectMany(node => Walk(node.Children).Prepend(node));
}
