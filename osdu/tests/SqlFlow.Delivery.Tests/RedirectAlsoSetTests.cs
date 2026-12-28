using System.Text.Json.Nodes;
using SqlFlow.Core;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.SearchTerms;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Validation;
using Xunit;
using static SqlFlow.Delivery.Tests.RedirectEntryTests;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// <c>$alsoSet</c> beside a <c>$redirect</c> read from an entry (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md,
/// Changing what belongs with the value): where the redirect follows an entry, other properties of the same item take what the
/// entry holds, so a curve read as another curve's alias is given that curve's name with its type. The property keeps the
/// value of its own node where no entry is followed or the entry holds nothing for it, the last entry of a chain decides, and
/// nothing hangs on the order the properties are written in.
/// </summary>
public sealed class RedirectAlsoSetTests
{
    private const string Set = "$alsoSet: { CurveID: RedirectCurveID }";

    /// <summary>A template whose curves have a name, a mnemonic, a type and a depth, as a well log's do.</summary>
    internal static SchemaSnapshot Schema { get; } = SchemaSnapshot.Parse(TestSchema.Kind, """
        {
          "$id": "https://example.org/Thing.1.0.0.json",
          "type": "object",
          "properties": {
            "id": { "type": "string" },
            "kind": { "type": "string" },
            "acl": { "type": "object", "properties": { "owners": { "type": "array", "items": { "type": "string" } }, "viewers": { "type": "array", "items": { "type": "string" } } } },
            "legal": { "type": "object", "properties": { "legaltags": { "type": "array", "items": { "type": "string" } }, "otherRelevantDataCountries": { "type": "array", "items": { "type": "string" } } } },
            "data": {
              "type": "object",
              "properties": {
                "Name": { "type": "string" },
                "Depth": { "type": "number" },
                "Curves": { "type": "array", "items": { "type": "object", "properties": {
                  "CurveID": { "type": "string" },
                  "Mnemonic": { "type": "string" },
                  "LogCurveTypeID": { "type": "string" },
                  "TopDepth": { "type": "number" },
                  "Inner": { "type": "object", "properties": { "Name": { "type": "string" } } }
                } } }
              }
            }
          },
          "required": ["kind", "acl", "legal"]
        }
        """, DateTimeOffset.UnixEpoch);

    /// <summary>The curve's type, by its alias, redirected by the record's entries, with <paramref name="also"/> beside the redirect.</summary>
    internal static string TypeNode(string also = Set) => RedirectEntryTests.Node("LogCurveTypeID") + (also.Length == 0 ? string.Empty : "\n" + also.ReplaceLineEndings("\n").Replace("\n", "\n  ", StringComparison.Ordinal).Insert(0, "  "));

    private const string CurveId = "CurveID: { $from: curve_id }";

    internal static string Curves(params string[] properties) => "Curves:\n  $forEach: curves\n  $item:\n" + string.Concat(properties.Select(p => TestSchema.Indented(p, 4)));

    internal static MappingDefinition Mapping(params string[] properties)
        => new DeliveryDocumentLoader().ParseMapping(
            TestSchema.MappingDocument(Curves(properties)).Replace(TestSchema.Build().Version, Schema.Version, StringComparison.Ordinal), "thing.yaml");

    /// <summary>
    /// The curve types of <see cref="RedirectEntryTests"/>'s kind, with the new name each entry gives its curve: AMP to
    /// Acme-CBL's CBL named CBL; TT to TTRA named TTRA; NONAME to CBL with no name; TWO to TT, whose own entry leads on to TTRA;
    /// and LAST to NONAME, whose entry names none.
    /// </summary>
    internal static ReferenceType Types(params (string Name, JsonNode? CurveId)[] names)
    {
        var given = names.ToDictionary(n => n.Name, n => n.CurveId, StringComparer.Ordinal);
        JsonNode Entry(string name, string to, string? curve)
        {
            var entry = new JsonObject { ["AliasName"] = name, ["AliasNameType"] = Composite, ["RedirectAliasName"] = to, ["RedirectAliasNameType"] = Composite };
            var value = given.TryGetValue(name, out var other) ? other?.DeepClone() : curve is null ? null : JsonValue.Create(curve);
            if (value is not null)
            {
                entry["RedirectCurveID"] = value;
            }

            return entry;
        }

        var old = RedirectEntryTests.Curve("Acme-OLD", [("AMP", Composite), ("TT", Composite), ("NONAME", Composite), ("TWO", Composite), ("LAST", Composite), ("GR", Composite)]);
        var redirected = new Dictionary<string, ReferenceValue>(old.Fields, StringComparer.OrdinalIgnoreCase)
        {
            ["NameAliasRedirect"] = ReferenceValue.From(new JsonArray(
                Entry("AMP", "CBL", "CBL"), Entry("TT", "TTRA", "TTRA"), Entry("NONAME", "CBL", null), Entry("TWO", "TT", "NOT-LAST"), Entry("LAST", "NONAME", "NOT-LAST"))),
        };
        return new ReferenceType("LogCurveType", "reference-data--LogCurveType",
        [
            new ReferenceItem(old.Id, redirected),
            RedirectEntryTests.Curve("Acme-CBL", [("CBL", Composite)]),
            RedirectEntryTests.Curve("Acme-TTRA", [("TTRA", Composite)]),
        ]);
    }

    internal static ReferenceSnapshot Cache(ReferenceType types) => new("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(types));

    internal static RenderContext Context => TestSchema.Context() with { SchemaSnapshotVersion = Schema.Version };

    internal static SourceRecord Log(params string[] curves) => new()
    {
        Row = SourceRow.FromStrings(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["name"] = "log-1", ["depth"] = "1" }),
        Scopes = new Dictionary<string, IReadOnlyList<SourceRow>>(StringComparer.OrdinalIgnoreCase)
        {
            ["curves"] = curves.Select(c => SourceRow.FromStrings(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["curve_id"] = c, ["mnemonic"] = c, ["well"] = Composite, ["top"] = "5",
            })).ToList(),
        },
    };

    private static RenderResult Render(MappingDefinition mapping, ReferenceType types, params string[] curves)
        => new MappingRenderer(mapping, Schema, Cache(types), Context).Render(Log(curves));

    private static List<string?> Values(RenderResult result, string property = "CurveID")
        => result.Document["data"]!["Curves"]!.AsArray().Select(c => c![property]?.ToString()).ToList();

    [Fact]
    public void A_curve_an_entry_redirects_takes_the_name_the_entry_gives_and_the_others_keep_their_own()
    {
        var result = Render(Mapping(CurveId, "Mnemonic: { $from: mnemonic }", TypeNode()), Types(), "MD", "AMP", "GR", "NONAME", "TT");

        Assert.Empty(result.Holds);
        Assert.Equal(["MD", "CBL", "GR", "NONAME", "TTRA"], Values(result));

        // The source's name stays where the mapping keeps it, and the type is the one the entry leads to.
        Assert.Equal(["MD", "AMP", "GR", "NONAME", "TT"], Values(result, "Mnemonic"));
        Assert.Equal([null, "Acme-CBL", "Acme-OLD", "Acme-CBL", "Acme-TTRA"], Values(result, "LogCurveTypeID"));

        // What was changed is said, with the old value, the new one and the entry that decided it.
        Assert.Equal(
            [
                ("osdu.data.Curves[].CurveID", 1, "AMP", "CBL", "osdu.data.Curves[].LogCurveTypeID", "RedirectCurveID"),
                ("osdu.data.Curves[].CurveID", 4, "TT", "TTRA", "osdu.data.Curves[].LogCurveTypeID", "RedirectCurveID"),
            ],
            result.Redirects.Select(r => (r.Target, r.Item, r.From?.ToString() ?? string.Empty, r.To.ToString(), r.By, r.Field)));
        Assert.All(result.Redirects, r => Assert.Equal(("LogCurveType", "dev:reference-data--LogCurveType:Acme-OLD"), (r.Type, r.Record)));
    }

    [Fact]
    public void The_last_entry_of_a_chain_decides_with_no_fallback_to_one_before_it()
    {
        // TWO leads to TT, whose entry leads to TTRA and names it; LAST leads to NONAME, whose entry names no curve.
        var result = Render(Mapping(CurveId, TypeNode()), Types(), "TWO", "LAST");
        Assert.Empty(result.Holds);
        Assert.Equal(["TTRA", "LAST"], Values(result));
        Assert.Equal(["Acme-TTRA", "Acme-CBL"], Values(result, "LogCurveTypeID"));
    }

    [Fact]
    public void The_order_the_properties_are_written_in_changes_nothing()
    {
        var first = Render(Mapping(CurveId, TypeNode()), Types(), "AMP", "GR", "TT");
        var last = Render(Mapping(TypeNode(), CurveId), Types(), "AMP", "GR", "TT");
        Assert.Equal(["CBL", "GR", "TTRA"], Values(last));
        Assert.Equal(Values(first), Values(last));
        Assert.Equal(first.MetadataHash, last.MetadataHash);
        Assert.Equal(first.Redirects.Select(r => (r.Item, r.From!.ToString(), r.To.ToString())), last.Redirects.Select(r => (r.Item, r.From!.ToString(), r.To.ToString())));
    }

    [Fact]
    public void Any_properties_of_the_item_are_set_each_as_its_own_type()
    {
        var types = Types(("AMP", JsonValue.Create("CBL")));
        var entry = types.Items[0].Fields["NameAliasRedirect"].Node.AsArray()[0]!.AsObject();
        entry["Top"] = "12.5";
        entry["Said"] = new JsonObject { ["As"] = "cement bond" };
        var item = new ReferenceItem(types.Items[0].Id, new Dictionary<string, ReferenceValue>(types.Items[0].Fields, StringComparer.OrdinalIgnoreCase)
        {
            ["NameAliasRedirect"] = ReferenceValue.From(new JsonArray(entry.DeepClone())),
        });
        var mapping = Mapping(
            CurveId, "TopDepth: { $from: top }", "Inner:\n  Name: { $from: mnemonic }",
            TypeNode("$alsoSet:\n  CurveID: NameAliasRedirect.RedirectCurveID\n  TopDepth: Top\n  Inner.Name: Said.As"));

        var result = Render(mapping, new ReferenceType(types.Name, types.EntityType, [item, .. types.Items.Skip(1)]), "AMP", "GR");
        Assert.Empty(result.Holds);
        var curves = result.Document["data"]!["Curves"]!.AsArray();
        Assert.Equal(("CBL", 12.5, "cement bond"), (curves[0]!["CurveID"]!.GetValue<string>(), Number(curves[0]!["TopDepth"]), curves[0]!["Inner"]!["Name"]!.GetValue<string>()));
        Assert.Equal(("GR", 5d, "GR"), (curves[1]!["CurveID"]!.GetValue<string>(), Number(curves[1]!["TopDepth"]), curves[1]!["Inner"]!["Name"]!.GetValue<string>()));
        Assert.Equal(3, result.Redirects.Count);
    }

    private static double Number(JsonNode? value) => double.Parse(value!.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void A_name_the_curve_has_already_is_no_change()
    {
        var result = Render(Mapping(CurveId, TypeNode()), Types(("AMP", JsonValue.Create("AMP"))), "AMP");
        Assert.Equal(["AMP"], Values(result));
        Assert.Empty(result.Redirects);
    }

    [Fact]
    public void A_property_with_no_value_of_its_own_is_given_one_and_one_whose_condition_does_not_hold_stays_out()
    {
        var empty = Render(Mapping("CurveID: { $from: nothing, $required: false }", TypeNode()), Types(), "AMP");
        Assert.Equal(["CBL"], Values(empty));
        Assert.Null(Assert.Single(empty.Redirects).From);

        var not = Render(Mapping("CurveID:\n  $from: curve_id\n  $when: curve_id = 'GR'", TypeNode()), Types(), "AMP", "GR");
        Assert.Equal([null, "GR"], Values(not));
        Assert.Empty(not.Redirects);
    }

    [Fact]
    public void An_entry_naming_several_values_holds_the_record_and_so_does_one_the_property_cannot_take()
    {
        var several = Render(Mapping(CurveId, TypeNode()), Types(("AMP", new JsonArray("CBL", "CBLF"))), "AMP");
        Assert.Contains(
            "osdu.data.Curves[].CurveID: the NameAliasRedirect entry of LogCurveType 'dev:reference-data--LogCurveType:Acme-OLD' in version refs-1 of the cache of partition 'dev' holds 2 values at 'RedirectCurveID'",
            Assert.Single(several.Holds), StringComparison.Ordinal);

        var number = Render(Mapping(CurveId, "TopDepth: { $from: top }", TypeNode("$alsoSet: { TopDepth: RedirectCurveID }")), Types(), "AMP");
        Assert.StartsWith("osdu.data.Curves[].LogCurveTypeID, in 1 of 1 items: osdu.data.Curves[].TopDepth: ", Assert.Single(number.Holds), StringComparison.Ordinal);
    }

    [Fact]
    public void Every_hold_a_redirect_makes_stays_as_it_was()
    {
        var types = Types();
        var twice = types.Items[0].Fields["NameAliasRedirect"].Node.AsArray();
        var item = new ReferenceItem(types.Items[0].Id, new Dictionary<string, ReferenceValue>(types.Items[0].Fields, StringComparer.OrdinalIgnoreCase)
        {
            ["NameAliasRedirect"] = ReferenceValue.From(new JsonArray(twice[0]!.DeepClone(), twice[0]!.DeepClone())),
        });
        var both = new ReferenceType(types.Name, types.EntityType, [item, .. types.Items.Skip(1)]);
        Assert.Equal(Render(Mapping(CurveId, TypeNode(string.Empty)), both, "AMP").Holds, Render(Mapping(CurveId, TypeNode()), both, "AMP").Holds);
        Assert.NotEmpty(Render(Mapping(CurveId, TypeNode()), both, "AMP").Holds);
    }

    [Fact]
    public void A_coalesce_sets_what_belongs_with_the_alternative_it_took()
    {
        static string Coalesce(string firstRequired) => $$"""
            LogCurveTypeID:
              $coalesce:
                - $cache: LogCurveType.{{firstRequired}}
                  $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = well
                  $redirect: { $entry: {{EntryLine}}, $to: {{ToLine}} }
                  $alsoSet: { CurveID: RedirectCurveID }
                - $from: mnemonic
            """;

        Assert.Equal(["CBL"], Values(Render(Mapping(CurveId, Coalesce("Code")), Types(), "AMP")));

        // The first alternative follows the entry and gives no value, so what its entry names belongs with a value not taken.
        var passed = Render(Mapping(CurveId, Coalesce("Nothing")), Types(), "AMP");
        Assert.Equal(["AMP"], Values(passed));
        Assert.Equal(["AMP"], Values(passed, "LogCurveTypeID"));
        Assert.Empty(passed.Redirects);
    }

    [Fact]
    public void What_the_entry_named_is_recorded_so_a_change_to_it_alone_reaches_the_record()
    {
        var with = Render(Mapping(CurveId, TypeNode()), Types(), "AMP").CacheUsages.Where(u => u.Kind == CacheUsageKind.Entry).ToList();
        Assert.Contains(with, u => u.Path == "NameAliasRedirect[AliasName and AliasNameType] to RedirectAliasName and RedirectAliasNameType and RedirectCurveID"
            && u.Value == $$"""{"for":["AMP","{{Composite}}"],"names":[["CBL","{{Composite}}","CBL"]]}""");

        // A mapping without the setting asks what it always asked, so nothing the ledger holds of it moves.
        var without = Render(Mapping(CurveId, TypeNode(string.Empty)), Types(), "AMP");
        Assert.Contains(without.CacheUsages, u => u.Path == "NameAliasRedirect[AliasName and AliasNameType] to RedirectAliasName and RedirectAliasNameType"
            && u.Value == $$"""{"for":["AMP","{{Composite}}"],"names":[["CBL","{{Composite}}"]]}""");
        Assert.Equal(["AMP"], Values(without));
        Assert.Empty(without.Redirects);
    }

    [Theory]
    [InlineData("$alsoSet: { Mnemonic: RedirectCurveID }", "$alsoSet sets Mnemonic, which record.data.Curves.$item does not write; the property keeps the value of its own node where no entry is followed, so give it one. The item writes CurveID.")]
    [InlineData("$alsoSet: { LogCurveTypeID: RedirectCurveID }", "$alsoSet sets LogCurveTypeID, the property the node itself fills")]
    [InlineData("$alsoSet: { CurveID: NameAlias.AliasName }", "takes 'NameAlias.AliasName', which is not a field of an entry of NameAliasRedirect")]
    [InlineData("$alsoSet: { CurveID: NameAliasRedirect }", "takes 'NameAliasRedirect', which is not a field of an entry")]
    [InlineData("$alsoSet: { CurveID: \"'CBL'\" }", "it is never a text, a column or a node")]
    [InlineData("$alsoSet: { CurveID: { $from: x } }", "it is never a text, a column or a node")]
    [InlineData("$alsoSet: { $from: RedirectCurveID }", "it names a property of the item by its name in the item")]
    [InlineData("$alsoSet: CurveID", "names each property of the item to set, with the field of the entry it takes")]
    [InlineData("$alsoSet: {}", "names each property of the item to set, with the field of the entry it takes")]
    public void A_setting_that_cannot_be_followed_is_refused_where_it_is_written(string also, string message)
        => Assert.Contains(message, Assert.Throws<FlowValidationException>(() => Mapping(CurveId, TypeNode(also))).Message, StringComparison.Ordinal);

    [Fact]
    public void It_is_refused_without_the_redirect_it_belongs_to_and_where_two_nodes_set_one_property()
    {
        static string Refused(params string[] item) => Assert.Throws<FlowValidationException>(() => Mapping(item)).Message;

        Assert.Contains("$alsoSet sets other properties of the item from the entry a $redirect: { $entry, $to } follows, and this node has no $redirect",
            Refused(CurveId, "LogCurveTypeID:\n  $cache: LogCurveType.Code\n  $findBy: NameAlias.AliasName = mnemonic\n  $alsoSet: { CurveID: RedirectCurveID }"), StringComparison.Ordinal);
        Assert.Contains("and this node reads ",
            Refused(CurveId, "LogCurveTypeID:\n  $from: mnemonic\n  $alsoSet: { CurveID: RedirectCurveID }"), StringComparison.Ordinal);
        Assert.Contains("names the record to use by fields of the record itself, not by an entry of a list; remove $alsoSet",
            Refused(CurveId, "LogCurveTypeID:\n  $cache: LogCurveType.Code\n  $findBy: Code = mnemonic\n  $redirect: Code = UseInstead\n  $alsoSet: { CurveID: RedirectCurveID }"), StringComparison.Ordinal);
        Assert.Contains("$alsoSet sets CurveID, which the $alsoSet of ",
            Refused(CurveId, TypeNode(), TypeNode().Replace("LogCurveTypeID:", "Mnemonic:", StringComparison.Ordinal)), StringComparison.Ordinal);

        // A property of the record is in no item, and a lookup is found once for the record.
        Assert.Contains("this node is in no item of a $forEach", Assert.Throws<FlowValidationException>(() => TestSchema.Mapping(RedirectEntryTests.Node() + "\n  $alsoSet: { Name: RedirectCurveID }")).Message, StringComparison.Ordinal);
        var lookup = TestSchema.MappingDocument("Symbol: { $lookup: curve.Code }").Replace("parameters:", $"""
            lookups:
              curve:
                $cache: LogCurveType
                $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = well
                $redirect:
                  $entry: {EntryLine}
                  $to: {ToLine}
                $alsoSet: {"{"} CurveID: RedirectCurveID {"}"}
            parameters:
            """, StringComparison.Ordinal);
        Assert.Contains("a lookup is found once, by the record's row; write the item's node as a $cache node", Assert.Throws<FlowValidationException>(() => new DeliveryDocumentLoader().ParseMapping(lookup, "thing.yaml")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_preflight_refuses_a_field_no_entry_holds_and_accepts_one_some_entry_holds()
    {
        static List<ValidationIssue> Check(string field) => Preflight.Check(Mapping(CurveId, TypeNode($"$alsoSet: {{ CurveID: {field} }}")), Schema, Cache(Types()), Context, sourceColumns: null)
            .Where(i => i.Message.Contains("$alsoSet", StringComparison.Ordinal)).ToList();

        Assert.Empty(Check("RedirectCurveID"));
        var issue = Assert.Single(Check("RedirectCurveId2"));
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Contains(
            "gives CurveID the 'RedirectCurveId2' of the NameAliasRedirect entry followed ($alsoSet), and no entry of cache version 'refs-1' holds it, so it would never change; "
            + "check the name, or capture the field in the cache flow that fills LogCurveType. The entries hold: AliasName, AliasNameType, RedirectAliasName, RedirectAliasNameType, RedirectCurveID.",
            issue.Message, StringComparison.Ordinal);
    }

    private static IEnumerable<MappingOutlineNode> Walk(IEnumerable<MappingOutlineNode> nodes) => nodes.SelectMany(node => Walk(node.Children).Prepend(node));

    [Fact]
    public void The_outline_says_on_both_properties_that_the_redirect_changes_the_name()
    {
        var nodes = Walk(MappingOutline.Of(Mapping(CurveId, TypeNode())).Record).ToList();
        var type = nodes.Single(n => n.Name == "LogCurveTypeID");
        var curve = nodes.Single(n => n.Name == "CurveID");

        var redirect = Assert.Single(type.Flow!.Steps.Single(s => s.Kind == "find").Lookups).Redirect!;
        Assert.Equal([new MappingOutlineAlsoSet("CurveID", curve.Path, "RedirectCurveID")], redirect.AlsoSet);
        Assert.Contains("The last entry followed also gives CurveID its RedirectCurveID, where it holds one.", redirect.Detail, StringComparison.Ordinal);
        Assert.EndsWith("\n$alsoSet: { CurveID: RedirectCurveID }", redirect.Text, StringComparison.Ordinal);
        Assert.EndsWith("redirected by its NameAliasRedirect entry, which also sets CurveID", type.Flow.Summary, StringComparison.Ordinal);
        Assert.Equal(new MappingOutlineReplacement(type.Path, "RedirectCurveID"), curve.ReplacedBy);
        Assert.Null(type.ReplacedBy);

        var plain = Walk(MappingOutline.Of(Mapping(CurveId, TypeNode(string.Empty))).Record).ToList();
        Assert.All(plain, node => Assert.Null(node.ReplacedBy));
        Assert.Null(Assert.Single(plain.Single(n => n.Name == "LogCurveTypeID").Flow!.Steps.Single(s => s.Kind == "find").Lookups).Redirect!.AlsoSet);
    }

    [Fact]
    public void A_search_does_not_look_for_a_name_the_record_may_not_carry()
    {
        var terms = SearchTermCompiler.Compile(
            [new SearchTermSource(Mapping(CurveId, "Mnemonic: { $from: mnemonic }", TypeNode()), "Db.dbo.Log", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["curves"] = "Db.dbo.Curve" })],
            _ => null, []);
        var routes = terms.SelectMany(t => t.Routes).ToList();
        Assert.Contains(routes, r => r.Problem?.StartsWith("its value may be replaced by the one the $redirect of osdu.data.Curves[].LogCurveTypeID gives it ($alsoSet)", StringComparison.Ordinal) == true);
        Assert.Contains(routes, r => r.Path.Contains("Mnemonic", StringComparison.Ordinal) && r.Problem is null);
    }

    [Fact]
    public void The_shape_of_the_record_says_that_the_name_may_come_from_the_entry()
    {
        var notes = MappingRenderer.Shape(Mapping(CurveId, TypeNode()), Schema, new Dictionary<string, string>(StringComparer.Ordinal) { [RenderContext.DataPartitionParameter] = "dev" }).Notes;
        Assert.Contains("osdu.data.Curves[].CurveID: takes RedirectCurveID of the NameAliasRedirect entry that redirects osdu.data.Curves[].LogCurveTypeID, where one is followed and holds it; its own value otherwise", notes);
    }
}
