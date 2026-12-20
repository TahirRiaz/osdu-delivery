using SqlFlow.Core;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Source;
using SqlFlow.Delivery.Templates;
using SqlFlow.Delivery.Validation;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A <c>$required</c> written as a condition (osdu/docs/reference/flow/mapping-values.md, $required: what an empty value
/// does), without a database: what the loader takes and refuses, what a render does where the condition holds, where it does
/// not and where it cannot be tested, on a value node, a <c>$coalesce</c>, a <c>$lookup</c>, a <c>$forEach</c> and a property
/// of its items, beside <c>$restrictWhenMissing</c>, and what the outline, the coverage, the builder and the shape say of it.
/// </summary>
public sealed class ConditionalRequiredTests
{
    private static MappingDefinition Mapping(string data) => TestSchema.Mapping(data);

    private static string Refusal(string data) => Assert.Throws<FlowValidationException>(() => Mapping(data)).Message;

    private static MappingRenderer Renderer(MappingDefinition mapping)
        => new(mapping, TestSchema.Build(), TestSchema.References(), TestSchema.Context());

    private static SourceRecord Row(params (string Column, string? Value)[] columns) => Row([], columns);

    private static SourceRecord Row(IReadOnlyList<SourceRow> curves, params (string Column, string? Value)[] columns)
    {
        var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["name"] = "log-1", ["depth"] = "1" };
        foreach (var (column, value) in columns)
        {
            row[column] = value;
        }

        return new SourceRecord
        {
            Row = SourceRow.FromStrings(row),
            Scopes = new Dictionary<string, IReadOnlyList<SourceRow>>(StringComparer.OrdinalIgnoreCase) { ["curves"] = curves },
        };
    }

    private static SourceRow Curve(string? id, string? unit = "m")
        => SourceRow.FromStrings(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["curve_id"] = id, ["curve_unit"] = unit, ["top"] = "1" });

    private const string BySource = """
        Symbol:
          $from: symbol
          $required: log_source = "COMPOSITE"
        """;

    /// <summary>The nested iif the well log estate writes: required for one source, for two others only in some units, else never.</summary>
    private const string Nested = """
        Count:
          $from: count
          $required: >
            iif(log_source = "COMPOSITE", true,
              iif(log_source in ["INTERPRETED", "PRESSURE"], index_unit in ["M", "FT"],
                false))
        """;

    [Fact]
    public void A_condition_is_read_in_the_nodes_scope_and_true_or_false_keeps_the_flag_it_always_was()
    {
        var mapping = Mapping(BySource + "\nCount: { $from: count, $required: false }");

        var symbol = mapping.Entries.Single(e => e.Target.Text == "osdu.data.Symbol");
        Assert.True(symbol.Required);
        Assert.Equal("log_source = \"COMPOSITE\"", symbol.RequiredWhen!.Text);
        Assert.Contains(new DatasetColumn(null, "log_source"), symbol.Columns);
        Assert.Contains(new DatasetColumn(null, "log_source"), mapping.Entries.SelectMany(e => e.Columns));

        var count = mapping.Entries.Single(e => e.Target.Text == "osdu.data.Count");
        Assert.False(count.Required);
        Assert.Null(count.RequiredWhen);
        Assert.All(TestSchema.Mapping().Entries, entry => Assert.Null(entry.RequiredWhen));
    }

    [Fact]
    public void True_and_false_render_as_they_always_did()
    {
        // An explicit true is the default: the same record, the same hash.
        var explicitTrue = Renderer(Mapping("Symbol: { $from: symbol, $required: true }")).Render(Row(("symbol", "GR")));
        var unwritten = Renderer(Mapping("Symbol: { $from: symbol }")).Render(Row(("symbol", "GR")));
        Assert.Equal(unwritten.MetadataHash, explicitTrue.MetadataHash);
        Assert.Equal(["osdu.data.Symbol: dataset.symbol is empty, and the entry is required"], Renderer(Mapping("Symbol: { $from: symbol, $required: true }")).Render(Row()).Holds);
        Assert.False(Renderer(Mapping("Symbol: { $from: symbol, $required: false }")).Render(Row()).IsHeld);
    }

    [Fact]
    public void Where_the_condition_holds_a_missing_value_holds_the_record_naming_the_condition_and_elsewhere_it_is_left_out()
    {
        var renderer = Renderer(Mapping(BySource));

        var held = renderer.Render(Row(("log_source", "COMPOSITE"), ("symbol", "")));
        Assert.True(held.IsHeld);
        Assert.Equal(["osdu.data.Symbol: dataset.symbol is empty, and the entry is required where log_source = \"COMPOSITE\""], held.Holds);

        var sent = renderer.Render(Row(("log_source", "COMPOSITE"), ("symbol", "GR")));
        Assert.False(sent.IsHeld, string.Join("; ", sent.Holds));
        Assert.Equal("GR", sent.Document["data"]!["Symbol"]!.GetValue<string>());

        var leftOut = renderer.Render(Row(("log_source", "INTERPRETED"), ("symbol", null)));
        Assert.False(leftOut.IsHeld, string.Join("; ", leftOut.Holds));
        Assert.Null(leftOut.Document["data"]!["Symbol"]);

        // No value under the condition's column is no match: the record may go without the property.
        Assert.False(renderer.Render(Row(("symbol", null))).IsHeld);
    }

    [Fact]
    public void A_nested_iif_decides_by_several_columns_branch_by_branch()
    {
        var renderer = Renderer(Mapping(Nested));
        bool Held(string source, string? unit) => renderer.Render(Row(("log_source", source), ("index_unit", unit), ("count", null))).IsHeld;

        Assert.True(Held("COMPOSITE", null));
        Assert.True(Held("INTERPRETED", "M"));
        Assert.True(Held("PRESSURE", "FT"));
        Assert.False(Held("PRESSURE", "S"));
        Assert.False(Held("INTERPRETED", null));
        Assert.False(Held("OTHER", "M"));

        var reason = Assert.Single(renderer.Render(Row(("log_source", "INTERPRETED"), ("index_unit", "M"))).Holds);
        Assert.Equal(
            "osdu.data.Count: dataset.count is empty, and the entry is required where iif(log_source = \"COMPOSITE\", true, iif(log_source in [\"INTERPRETED\", \"PRESSURE\"], index_unit in [\"M\", \"FT\"], false))",
            reason);
        Assert.Equal(2, renderer.Render(Row(("log_source", "COMPOSITE"), ("count", "2"))).Document["data"]!["Count"]!.GetValue<long>());
    }

    [Fact]
    public void A_long_condition_is_shortened_in_the_hold_and_the_preview_lists_it_whole()
    {
        var sources = string.Join(", ", Enumerable.Range(1, 20).Select(i => $"\"LOG_SOURCE_{i}\""));
        var mapping = Mapping($"""
            Symbol:
              $from: symbol
              $required: log_source in [{sources}]
            """);
        var condition = mapping.Entries.Single(e => e.Target.Text == "osdu.data.Symbol").RequiredWhen!;
        Assert.True(EntryValues.IsShortened(condition));

        var reason = Assert.Single(Renderer(mapping).Render(Row(("log_source", "LOG_SOURCE_20"), ("symbol", null))).Holds);
        Assert.StartsWith("osdu.data.Symbol: dataset.symbol is empty, and the entry is required where log_source in [\"LOG_SOURCE_1\"", reason, StringComparison.Ordinal);
        Assert.EndsWith("...", reason, StringComparison.Ordinal);
        Assert.InRange(EntryValues.ShownCondition(condition).Length, EntryValues.ShownConditionLength - 3, EntryValues.ShownConditionLength);
        Assert.DoesNotContain("LOG_SOURCE_20", reason, StringComparison.Ordinal);

        // A short one is never shortened, its line breaks made spaces.
        Assert.Equal(
            "iif(log_source = \"COMPOSITE\", true, iif(log_source in [\"INTERPRETED\", \"PRESSURE\"], index_unit in [\"M\", \"FT\"], false))",
            EntryValues.ShownCondition(Mapping(Nested).Entries.Single(e => e.Target.Text == "osdu.data.Count").RequiredWhen!));
    }

    [Fact]
    public void A_condition_the_row_cannot_be_tested_for_holds_the_record_whatever_the_value()
    {
        var renderer = Renderer(Mapping("""
            Symbol:
              $from: symbol
              $required: depth_limit > 100
            """));

        var untestable = renderer.Render(Row(("depth_limit", "deep"), ("symbol", "GR")));
        Assert.True(untestable.IsHeld);
        var reason = Assert.Single(untestable.Holds);
        Assert.StartsWith("osdu.data.Symbol: $required cannot be decided for the row: depth_limit > 100", reason, StringComparison.Ordinal);

        Assert.False(renderer.Render(Row(("depth_limit", "50"), ("symbol", null))).IsHeld);
        Assert.True(renderer.Render(Row(("depth_limit", "150"), ("symbol", null))).IsHeld);
    }

    [Fact]
    public void A_when_that_does_not_hold_leaves_the_property_out_before_the_condition_is_asked()
    {
        var renderer = Renderer(Mapping("""
            Symbol:
              $from: symbol
              $when: kind = "curve"
              $required: depth_limit > 100
            """));

        // The condition could not be tested for this row, and is never asked, since the property is not written for it.
        var notWritten = renderer.Render(Row(("kind", "log"), ("depth_limit", "deep"), ("symbol", null)));
        Assert.False(notWritten.IsHeld, string.Join("; ", notWritten.Holds));
        Assert.True(renderer.Render(Row(("kind", "curve"), ("depth_limit", "150"), ("symbol", null))).IsHeld);
    }

    [Fact]
    public void Under_a_for_each_a_bare_column_reads_the_item_and_dataset_columns_the_record()
    {
        var renderer = Renderer(Mapping("""
            Curves:
              $forEach: curves
              $item:
                CurveID:
                  $from: curve_id
                  $required: $dataset.log_source = "COMPOSITE" and curve_unit != "UNITLESS"
                TopDepth: { $from: top }
            """));
        var curves = new[] { Curve(null, "m"), Curve(null, "UNITLESS"), Curve("GR") };

        var held = renderer.Render(Row(curves, ("log_source", "COMPOSITE")));
        Assert.True(held.IsHeld);
        var reason = Assert.Single(held.Holds);
        Assert.Equal(
            "osdu.data.Curves[].CurveID, in 1 of 3 items: dataset.curves.curve_id is empty, and the entry is required where $dataset.log_source = \"COMPOSITE\" and curve_unit != \"UNITLESS\"",
            reason);

        var sent = renderer.Render(Row(curves, ("log_source", "INTERPRETED")));
        Assert.False(sent.IsHeld, string.Join("; ", sent.Holds));
        Assert.Equal([null, null, "GR"], sent.Document["data"]!["Curves"]!.AsArray().Select(c => c!["CurveID"]?.GetValue<string>()));
    }

    [Fact]
    public void A_for_each_node_decides_for_the_whole_array_by_the_records_row()
    {
        var mapping = Mapping("""
            Curves:
              $forEach: curves
              $required: log_source = "COMPOSITE"
              $item:
                CurveID: { $from: curve_id }
            """);
        var repeater = mapping.Entries.Single(e => e.IsRepeater);
        Assert.Equal("log_source = \"COMPOSITE\"", repeater.RequiredWhen!.Text);
        var renderer = Renderer(mapping);

        var held = renderer.Render(Row([], ("log_source", "COMPOSITE")));
        Assert.True(held.IsHeld);
        Assert.Equal(["osdu.data.Curves: dataset.curves has no rows with values, and the entry is required where log_source = \"COMPOSITE\""], held.Holds);

        var leftOut = renderer.Render(Row([], ("log_source", "INTERPRETED")));
        Assert.False(leftOut.IsHeld, string.Join("; ", leftOut.Holds));
        Assert.False(renderer.Render(Row([Curve("GR")], ("log_source", "COMPOSITE"))).IsHeld);

        // Its condition reads the record's row: a bare name is a column of it, as in its $when.
        var own = Mapping("""
            Curves:
              $forEach: curves
              $required: not empty(log_id)
              $item:
                CurveID: { $from: curve_id }
            """).Entries.Single(e => e.IsRepeater).RequiredWhen!;
        Assert.Equal([new DatasetColumn(null, "log_id")], own.Columns);
    }

    [Fact]
    public void A_coalesce_is_required_where_its_condition_holds_naming_why_each_alternative_gave_nothing()
    {
        var renderer = Renderer(Mapping("""
            Symbol:
              $coalesce:
                - $from: symbol
                - $from: alias
              $required: log_source = "COMPOSITE"
            """));

        var held = renderer.Render(Row(("log_source", "COMPOSITE")));
        var reason = Assert.Single(held.Holds);
        Assert.Equal(
            "osdu.data.Symbol: none of the 2 alternatives of $coalesce gives a value, and the entry is required where log_source = \"COMPOSITE\": 1. dataset.symbol is empty; 2. dataset.alias is empty",
            reason);
        Assert.False(renderer.Render(Row(("log_source", "INTERPRETED"))).IsHeld);
        Assert.Equal("A1", renderer.Render(Row(("log_source", "COMPOSITE"), ("alias", "A1"))).Document["data"]!["Symbol"]!.GetValue<string>());

        // The node decides for all of them: an alternative takes no $required of its own.
        Assert.Contains("$required decides for the whole $coalesce node", Refusal("""
            Symbol:
              $coalesce:
                - $from: symbol
                  $required: log_source = "COMPOSITE"
                - $from: alias
            """), StringComparison.Ordinal);
    }

    [Fact]
    public void A_cache_node_that_finds_nothing_holds_only_where_the_condition_holds()
    {
        var renderer = Renderer(Mapping("""
            Unit:
              $cache: UnitOfMeasure.id
              $findBy: Code = unit
              $required: log_source = "COMPOSITE"
            """));

        var reason = Assert.Single(renderer.Render(Row(("log_source", "COMPOSITE"), ("unit", "furlong"))).Holds);
        Assert.StartsWith("osdu.data.Unit: ", reason, StringComparison.Ordinal);
        Assert.EndsWith(", and the entry is required where log_source = \"COMPOSITE\"", reason, StringComparison.Ordinal);
        Assert.False(renderer.Render(Row(("log_source", "INTERPRETED"), ("unit", "furlong"))).IsHeld);
        Assert.False(renderer.Render(Row(("log_source", "COMPOSITE"), ("unit", "m"))).IsHeld);
    }

    [Fact]
    public void A_lookup_node_is_required_where_its_condition_holds()
    {
        var mapping = AccessListTests.Mapping(
            record: TestSchema.Envelope,
            data: """
                WellboreID:
                  $lookup: wellbore.id
                  $required: log_source = "COMPOSITE"
                """);
        var node = mapping.Entries.Single(e => e.Target.Text == "osdu.data.WellboreID");
        Assert.Equal("log_source = \"COMPOSITE\"", node.RequiredWhen!.Text);
        var renderer = AccessListTests.Renderer(mapping);

        SourceRecord Record(string source) => AccessListTests.Record("NO SUCH WELLBORE") with
        {
            Row = SourceRow.FromStrings(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["name"] = "log-1", ["depth"] = "1", ["wellbore_uwi"] = "NO SUCH WELLBORE", ["log_source"] = source,
            }),
        };

        var reason = Assert.Single(renderer.Render(Record("COMPOSITE")).Holds);
        Assert.EndsWith(", and the entry is required where log_source = \"COMPOSITE\"", reason, StringComparison.Ordinal);
        Assert.False(renderer.Render(Record("INTERPRETED")).IsHeld);
    }

    [Fact]
    public void Restrict_when_missing_restricts_only_where_the_condition_holds()
    {
        var mapping = new DeliveryDocumentLoader().ParseMapping(
            TestSchema.MappingDocument("""
                Symbol:
                  $from: symbol
                  $required: log_source = "COMPOSITE"
                  $restrictWhenMissing: true
                """).Replace("\nrecord:\n", "\nrestrictedAccess: unclassified\nrecord:\n", StringComparison.Ordinal),
            "thing.yaml");
        var restriction = new RenderRestriction(3, "unclassified", ["data.restricted.viewers@x"], ["data.restricted.owners@x"]);
        var renderer = new MappingRenderer(mapping, TestSchema.Build(), TestSchema.References(), TestSchema.Context() with { RestrictedAccess = restriction });

        var restricted = renderer.Render(Row(("log_source", "COMPOSITE"), ("symbol", null)));
        Assert.False(restricted.IsHeld, string.Join("; ", restricted.Holds));
        Assert.Equal(restriction, restricted.Restriction);
        Assert.Equal(["osdu.data.Symbol: dataset.symbol is empty"], restricted.Missing);

        var open = renderer.Render(Row(("log_source", "INTERPRETED"), ("symbol", null)));
        Assert.False(open.IsHeld, string.Join("; ", open.Holds));
        Assert.Null(open.Restriction);
        Assert.Empty(open.Missing);
    }

    [Theory]
    [InlineData("$required: upper(log_source)", "$required 'upper(log_source)' gives a value, and $required is a condition, which gives true or false")]
    [InlineData("$required: \"true\"", "$required 'true' reads no column, so it decides the same way for every row; write $required: true or $required: false, or compare a column")]
    [InlineData("$required: 1 = 1", "$required '1 = 1' reads no column")]
    [InlineData("$required: 3", "$required is true, false, or a condition the node is required where")]
    [InlineData("$required: [a]", "$required is true, false, or a condition the node is required where")]
    [InlineData("$required: log_source = ", "$required 'log_source =':")]
    public void A_condition_is_refused_for_what_a_when_is_refused_for(string setting, string expected)
        => Assert.Contains(expected, Refusal($"Symbol:\n  $from: symbol\n  {setting}"), StringComparison.Ordinal);

    [Fact]
    public void A_child_a_link_and_a_literal_still_take_no_required_and_omit_is_refused_beside_a_condition()
    {
        Assert.Contains("a literal $value takes only $when and $description beside it", Refusal("""
            Symbol:
              $value: x
              $required: log_source = "COMPOSITE"
            """), StringComparison.Ordinal);
        Assert.Contains("a $child node never holds its record", Refusal($$"""
            Symbol:
              $child: {{LinkedTemplates.CustomKind}}
              $required: log_source = "COMPOSITE"
            """), StringComparison.Ordinal);
        Assert.Contains("a $link node never holds its record", Refusal("""
            Symbol:
              $link: lasfile
              $required: log_source = "COMPOSITE"
            """), StringComparison.Ordinal);

        var omit = Refusal("""
            Symbol:
              $from: symbol
              $required: log_source = "COMPOSITE"
              $assert:
                - { stage: incoming, notIn: [NONE], onFail: omit }
            """);
        Assert.Contains("onFail: omit leaves the value out of the record, and the node is required where log_source = \"COMPOSITE\" ($required)", omit, StringComparison.Ordinal);

        // Hold and report are taken beside it.
        Assert.NotNull(Mapping("""
            Symbol:
              $from: symbol
              $required: log_source = "COMPOSITE"
              $assert:
                - { stage: incoming, notIn: [NONE], onFail: report }
            """));
    }

    [Fact]
    public void The_preflight_checks_the_conditions_columns_against_the_ingestion_tables()
    {
        var mapping = Mapping(BySource + "\n" + """
            Curves:
              $forEach: curves
              $item:
                CurveID:
                  $from: curve_id
                  $required: curve_kind = "MAIN"
            """);
        IReadOnlyDictionary<string, IReadOnlySet<string>> Tables(params string[] curveColumns) => new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase)
        {
            [SourceDatasets.Record] = new HashSet<string>(["name", "depth", "symbol"], StringComparer.OrdinalIgnoreCase),
            ["curves"] = new HashSet<string>(curveColumns, StringComparer.OrdinalIgnoreCase),
        };

        var issues = Preflight.Check(mapping, TestSchema.Build(), TestSchema.References(), TestSchema.Context(), Tables("curve_id"));
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Message.Contains("record.data.Symbol reads dataset.log_source, which the record table does not hold", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Message.Contains("reads dataset.curves.curve_kind, which child dataset 'curves' does not hold", StringComparison.Ordinal));

        var whole = new Dictionary<string, IReadOnlySet<string>>(Tables("curve_id", "curve_kind"), StringComparer.OrdinalIgnoreCase)
        {
            [SourceDatasets.Record] = new HashSet<string>(["name", "depth", "symbol", "log_source"], StringComparer.OrdinalIgnoreCase),
        };
        Assert.DoesNotContain(Preflight.Check(mapping, TestSchema.Build(), TestSchema.References(), TestSchema.Context(), whole), i => i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public void A_template_required_property_is_refused_a_condition_by_the_gate()
    {
        var mapping = TestSchema.Mapping(baseData: "Name: { $from: name }", data: """
            Depth:
              $from: depth
              $required: log_source = "COMPOSITE"
            """);
        var issue = Assert.Single(MappingCoverage.RequiredIssues(mapping, TestSchema.Build(), "m.yaml"));
        Assert.Contains("is required only where log_source = \"COMPOSITE\" ($required), but the template requires osdu.data.Depth", issue.Message, StringComparison.Ordinal);
        Assert.False(MappingCoverage.FillsEveryRow(mapping.Entries.Single(e => e.Target.Text == "osdu.data.Depth")));
    }

    [Fact]
    public void The_outline_says_where_a_node_is_required_and_reads_the_conditions_columns()
    {
        var outline = MappingOutline.Of(Mapping(BySource), TestSchema.Build());
        var symbol = Flatten(outline.Record).Single(n => n.Path == "data.Symbol");
        Assert.True(symbol.Required);
        Assert.Equal("log_source = \"COMPOSITE\"", symbol.RequiredWhen);
        Assert.Contains(symbol.Flow!.Reads, read => read.Field == "log_source" && read.Role == "condition");
        Assert.Null(Flatten(outline.Record).Single(n => n.Path == "data.Name").RequiredWhen);

        static IEnumerable<MappingOutlineNode> Flatten(IEnumerable<MappingOutlineNode> nodes) => nodes.SelectMany(n => Flatten(n.Children).Prepend(n));
    }

    [Fact]
    public void A_shape_names_the_condition_in_its_placeholder()
    {
        var shape = MappingRenderer.Shape(Mapping(BySource), TestSchema.Build(), new Dictionary<string, string>(StringComparer.Ordinal) { ["dataPartition"] = "dev" });
        Assert.Equal("<string from dataset.symbol, required where log_source = \"COMPOSITE\">", shape.Document["data"]!["Symbol"]!.GetValue<string>());
    }

    [Fact]
    public void The_builder_reads_a_condition_into_its_draft_and_writes_it_back_as_written()
    {
        var mapping = Mapping(Nested + "\n" + BySource + "\n" + """
            Curves:
              $forEach: curves
              $required: log_source = "COMPOSITE"
              $item:
                CurveID:
                  $from: curve_id
                  $required: $dataset.log_source = "COMPOSITE"
            """);
        var draft = MappingBuilder.FromDefinition(mapping);
        Assert.Empty(MappingBuilder.Incomplete(draft));
        Assert.Equal("log_source = \"COMPOSITE\"", draft.Entries.Single(e => e.Target == "osdu.data.Symbol").RequiredWhen);

        var yaml = MappingBuilder.ToYaml(draft).ReplaceLineEndings("\n");
        Assert.Contains("$required: log_source = \"COMPOSITE\"", yaml, StringComparison.Ordinal);
        var again = new DeliveryDocumentLoader().ParseMapping(yaml, "again.yaml");
        Assert.Equal(
            mapping.Entries.Select(e => (e.Target.Text, e.Required, e.RequiredWhen?.Text)),
            again.Entries.Select(e => (e.Target.Text, e.Required, e.RequiredWhen?.Text)));
        Assert.Equal(yaml, MappingBuilder.ToYaml(MappingBuilder.FromDefinition(again)).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void The_builder_says_what_the_loader_would_refuse_of_a_condition()
    {
        var draft = MappingBuilder.FromDefinition(Mapping(BySource));
        MappingDraft With(Func<MappingDraftEntry, MappingDraftEntry> change)
            => draft with { Entries = draft.Entries.Select(e => e.Target == "osdu.data.Symbol" ? change(e) : e).ToList() };

        Assert.Contains(MappingBuilder.Incomplete(With(e => e with { RequiredWhen = "upper(log_source)" })), i => i.Message.Contains("gives a value, and $required is a condition", StringComparison.Ordinal));
        Assert.Contains(MappingBuilder.Incomplete(With(e => e with { Required = false })), i => i.Message.Contains("the entry is not required on any row", StringComparison.Ordinal));
        Assert.Contains(
            MappingBuilder.Incomplete(With(e => e with { Input = MappingDraftInput.Static, Static = "\"x\"", Column = null })),
            i => i.Message.Contains("a fixed value always gives its value", StringComparison.Ordinal));
        Assert.Contains(
            MappingBuilder.Incomplete(With(e => e with { Assertions = [new MappingDraftAssertion { Operator = "notIn", Operand = "[NONE]", Stage = "incoming", OnFail = "omit" }] })),
            i => i.Message.Contains("the property is required where log_source = \"COMPOSITE\"", StringComparison.Ordinal));
    }
}
