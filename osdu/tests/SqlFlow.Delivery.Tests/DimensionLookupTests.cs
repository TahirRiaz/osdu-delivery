using System.Text.Json.Nodes;
using SqlFlow.Core;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Dimensions;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A dimension's lookup in a dataset its record holds (osdu/docs/reference/flow/dimension-lookups.md): an item of an array of
/// objects in the record found as a mapping's findBy lines find a cached record (one item, several fields of it together, by
/// tiers, a reference met by its code, several items answering giving none), followed through redirects in the dataset, and
/// read by an attribute or an element field, with how it was found, or why nothing was, kept beside the value.
/// </summary>
public sealed class DimensionLookupTests
{
    private const string Dataset = "data.ExtensionProperties.CurveTypes";

    /// <summary>A record whose extension properties hold a curve type table, one item per alias, as the document says.</summary>
    private static JsonObject Record() => JsonNode.Parse("""
        {
          "id": "dev:work-product-component--WellLog:LOG-1",
          "data": {
            "Name": "LOG-1",
            "ExtensionProperties": {
              "AliasSet": "Composite_Interpreted",
              "CurveTypes": [
                { "AliasName": "GR", "AliasSetID": "dev:reference-data--AliasNameType:Image_Interpreted:", "Code": "Acme-IMG_GR", "Family": { "Name": "Image" } },
                { "AliasName": "GR", "AliasSetID": "dev:reference-data--AliasNameType:Composite_Interpreted:", "Code": "Acme-GR_OLD", "ReplacedBy": "Acme-GR" },
                { "AliasName": "GR_NEW", "AliasSetID": "dev:reference-data--AliasNameType:Composite_Interpreted:", "Code": "Acme-GR", "Family": { "Name": "Gamma Ray", "Main": "Nuclear" } },
                { "AliasName": "DT", "AliasSetID": "dev:reference-data--AliasNameType:Other:", "Code": "Acme-DT", "Family": { "Name": "Sonic" } },
                { "AliasName": "Cal 1", "AliasSetID": "dev:reference-data--AliasNameType:Other:", "Code": "Acme-CAL" },
                { "AliasName": "SP", "AliasSetID": "dev:reference-data--AliasNameType:Other:", "Code": "Acme-SP_A" },
                { "AliasName": "sp", "AliasSetID": "dev:reference-data--AliasNameType:Other:", "Code": "Acme-SP_B" }
              ]
            }
          }
        }
        """)!.AsObject();

    private static DimensionLookupLine Line(params (string Field, string? Path, string? Literal)[] comparisons)
        => new([.. comparisons.Select(c => new DimensionLookupComparison(c.Field, c.Path, c.Literal))]);

    private static DimensionLookupSpec Lookup(IReadOnlyList<DimensionLookupLine> lines, IReadOnlyList<RedirectBy>? redirect = null, bool ignoreSeparators = false, bool caseSensitive = false)
        => new("curveType", [Dataset], lines, redirect ?? [], ignoreSeparators, caseSensitive);

    /// <summary>The item the lookup finds in <see cref="Record"/>, the values its lines compare read from <paramref name="values"/> by path.</summary>
    private static DimensionLookupOutcome Find(DimensionLookupSpec lookup, Dictionary<string, string[]>? values = null)
    {
        var record = Record();
        return DimensionLookups.Find(lookup, DimensionPath.Parse(Dataset).Path!.Nodes(record),
            c => c.Path is null ? [] : values?.GetValueOrDefault(c.Path) is { } given ? given : DimensionPath.Parse(c.Path).Path!.Read(record));
    }

    private static string? Code(DimensionLookupOutcome outcome) => outcome.Item?["Code"]?.GetValue<string>();

    [Fact]
    public void The_item_meeting_every_comparison_of_a_line_in_one_item_is_found_and_says_how()
    {
        var found = Find(Lookup([Line(("AliasName", null, "GR"), ("AliasSetID", "data.ExtensionProperties.AliasSet", null))]));

        // GR is an alias of two items; only the second holds it in the composite set, met by the code its reference ends with.
        Assert.Equal("Acme-GR_OLD", Code(found));
        Assert.Equal($"item 2 of {Dataset}, by line 1 (AliasName 'GR' and AliasSetID 'Composite_Interpreted'), exactly", found.How);
        Assert.Null(found.Reason);
    }

    [Fact]
    public void Lines_are_tried_in_order_and_one_finding_nothing_is_said_before_the_one_that_finds()
    {
        var lookup = Lookup([Line(("AliasName", null, "DT"), ("AliasSetID", null, "Composite_Interpreted")), Line(("AliasName", null, "DT"))]);

        var found = Find(lookup);

        Assert.Equal("Acme-DT", Code(found));
        Assert.Equal(
            $"no item meets line 1 (AliasName 'DT' and AliasSetID 'Composite_Interpreted'); item 4 of {Dataset}, by line 2 (AliasName 'DT'), exactly",
            found.How);
    }

    [Fact]
    public void Case_and_separators_are_tiers_and_case_is_kept_when_asked()
    {
        Assert.Equal(("Acme-CAL", $"item 5 of {Dataset}, by line 1 (AliasName 'cal 1'), once case is ignored"),
            (Code(Find(Lookup([Line(("AliasName", null, "cal 1"))]))), Find(Lookup([Line(("AliasName", null, "cal 1"))])).How));
        Assert.Null(Find(Lookup([Line(("AliasName", null, "CAL-1"))])).Item);
        Assert.Equal("Acme-CAL", Code(Find(Lookup([Line(("AliasName", null, "CAL-1"))], ignoreSeparators: true))));
        Assert.Null(Find(Lookup([Line(("AliasName", null, "cal 1"))], caseSensitive: true)).Item);

        // sp and SP are two items: the exact one wins, and kept case still tells them apart.
        Assert.Equal("Acme-SP_B", Code(Find(Lookup([Line(("AliasName", null, "sp"))]))));
        Assert.Equal("Acme-SP_A", Code(Find(Lookup([Line(("AliasName", null, "SP"))], caseSensitive: true))));
    }

    [Fact]
    public void Several_items_answering_give_none_and_name_them()
    {
        var several = Find(Lookup([Line(("AliasSetID", null, "Other"))]));

        Assert.Null(several.Item);
        Assert.Equal($"items 4, 5, 6 and 7 of {Dataset} meet line 1 (AliasSetID 'Other') exactly, and a value several items answer to is none of them", several.How);
        Assert.Equal($"several items of {Dataset} meet a line", several.Reason);
    }

    [Fact]
    public void An_item_found_is_followed_through_its_redirect_and_a_redirect_leading_nowhere_gives_none()
    {
        RedirectBy[] byCode = [new([new RedirectComparison("Code", "ReplacedBy")])];
        var redirected = Find(Lookup([Line(("AliasName", null, "GR"), ("AliasSetID", null, "Composite_Interpreted"))], byCode));

        Assert.Equal("Acme-GR", Code(redirected));
        Assert.Equal("Gamma Ray", redirected.Item!["Family"]!["Name"]!.GetValue<string>());
        Assert.Equal($"item 2 of {Dataset}, by line 1 (AliasName 'GR' and AliasSetID 'Composite_Interpreted'), exactly, redirected to item 3", redirected.How);

        // An item none redirects is read as found.
        Assert.Equal("Acme-DT", Code(Find(Lookup([Line(("AliasName", null, "DT"))], byCode))));

        // A redirect to a code no item holds names no item to use.
        RedirectBy[] nowhere = [new([new RedirectComparison("Code", "Family.Name")])];
        var lost = Find(Lookup([Line(("AliasName", null, "DT"))], nowhere));
        Assert.Null(lost.Item);
        Assert.Equal($"item 4 of {Dataset}, by line 1 (AliasName 'DT'), exactly, and item 4 redirects by 'Code = Family.Name' to Code 'Sonic', which no item of {Dataset} meets", lost.How);
        Assert.Equal($"an item of {Dataset} found redirects to no item to use", lost.Reason);
    }

    [Fact]
    public void A_line_whose_value_is_missing_or_several_is_not_tried_and_a_later_line_decides()
    {
        var lookup = Lookup([Line(("AliasName", "data.Mnemonic", null)), Line(("AliasName", null, "DT"))]);

        var missing = Find(lookup);
        Assert.Equal("Acme-DT", Code(missing));
        Assert.StartsWith("line 1 is not tried, since nothing is at data.Mnemonic; item 4", missing.How, StringComparison.Ordinal);

        var several = Find(lookup, new Dictionary<string, string[]> { ["data.Mnemonic"] = ["GR", "DT"] });
        Assert.StartsWith("line 1 is not tried, since 2 values are at data.Mnemonic (GR, DT); item 4", several.How, StringComparison.Ordinal);
    }

    [Fact]
    public void A_record_without_the_dataset_or_one_of_no_objects_gives_none_saying_so()
    {
        var lookup = Lookup([Line(("AliasName", null, "GR"))]);
        var none = DimensionLookups.Find(lookup, [], _ => []);
        Assert.Equal(($"the record holds nothing at {Dataset}", $"the record holds nothing at {Dataset}"), (none.How, none.Reason));

        var plain = DimensionLookups.Find(lookup, [JsonValue.Create("GR")!], _ => []);
        Assert.Equal($"{Dataset} holds no object to look up in", plain.How);

        var nothingMet = Find(Lookup([Line(("AliasName", null, "NPHI"))]));
        Assert.Equal(($"no item of {Dataset} is found: no item meets line 1 (AliasName 'NPHI')", $"no item of {Dataset} meets a line"), (nothingMet.How, nothingMet.Reason));
    }

    [Fact]
    public void A_read_of_an_object_keeps_it_whole_as_json_and_a_read_of_text_its_text()
    {
        var item = Find(Lookup([Line(("Code", null, "Acme-GR"))])).Item!;

        Assert.Equal(["Gamma Ray"], DimensionLookups.Read(item, DimensionPath.Parse("Family.Name").Path!));
        Assert.Equal(["""{"Main":"Nuclear","Name":"Gamma Ray"}"""], DimensionLookups.Read(item, DimensionPath.Parse("Family").Path!));
        Assert.Empty(DimensionLookups.Read(item, DimensionPath.Parse("Missing").Path!));
    }

    private const string Head = """
        flowType: dimension
        name: lookup-dimensions
        partitions: [dev]
        source:
          endpoint: http://localhost
        dimensions:

        """;

    private static DimensionSpec Parse(string dimension) => new DeliveryDocumentLoader().ParseDimension(Head + dimension, "flows/lookups.yaml").Dimensions[0];

    private static string Refused(string dimension) => Assert.Throws<FlowValidationException>(() => Parse(dimension)).Message;

    [Fact]
    public void A_dimension_declares_its_lookups_and_its_attributes_and_fields_read_them()
    {
        var dimension = Parse("""
              - name: LookedUp
                kind: "osdu:wks:work-product-component--WellLog:*"
                path: id
                columns: { key: WellLogID, value: WellLogName }
                fetchRecords: true
                lookups:
                  code:
                    in: data.ExtensionProperties.Codes
                    findBy: System = 'SourceA'
                attributes:
                  SourceCode: { lookup: code, read: Code, keep: key }
                elements:
                  path: data.Curves
                  lookups:
                    curveType:
                      in: data.ExtensionProperties.CurveTypes
                      findBy:
                        - AliasName = Mnemonic and AliasSetID = $record.data.ExtensionProperties.AliasSet
                        - AliasName = Mnemonic
                      redirect: Code = ReplacedBy
                      ignoreSeparators: true
                  fields:
                    Mnemonic: Mnemonic
                    Family: { lookup: curveType, read: Family.Name }
            """);

        Assert.True(dimension.FetchRecords);
        var code = Assert.Single(dimension.Lookups);
        Assert.Equal(("code", "data.ExtensionProperties.Codes", "System = 'SourceA'"), (code.Name, code.Dataset, code.FindBy[0].ToString()));
        var attribute = Assert.Single(dimension.Attributes);
        Assert.Equal(["data.ExtensionProperties.Codes"], attribute.Steps);
        Assert.Equal(("Code", DimensionValueKeep.Key), (attribute.Lookup!.Read, attribute.Keep));

        var curveType = Assert.Single(dimension.Elements!.Lookups);
        Assert.Equal(
            ["AliasName = Mnemonic and AliasSetID = $record.data.ExtensionProperties.AliasSet", "AliasName = Mnemonic"],
            curveType.FindBy.Select(l => l.ToString()));
        Assert.True(curveType.FindBy[0].Comparisons[1].FromRecord);
        Assert.False(curveType.FindBy[0].Comparisons[0].FromRecord);
        Assert.Equal(("Code = ReplacedBy", true), (curveType.Redirect[0].ToString(), curveType.IgnoreSeparators));
        Assert.Equal(("Family", "Family.Name", "curveType"), (dimension.Elements.Fields[1].Name, dimension.Elements.Fields[1].Path, dimension.Elements.Fields[1].Lookup!.Lookup.Name));

        // The search returns the dataset and what the element's lookup compares, beside the plain fields.
        Assert.Contains("data.ExtensionProperties.CurveTypes", dimension.Elements.ReturnedFields());
        Assert.Contains("data.ExtensionProperties.AliasSet", dimension.Elements.ReturnedFields());
        Assert.Contains("data.Curves.Mnemonic", dimension.Elements.ReturnedFields());
    }

    [Fact]
    public void A_dimension_declaring_no_lookup_hashes_as_one_written_before_lookups_and_one_declaring_them_does_not()
    {
        const string Plain = """
              - name: Plain
                kind: "osdu:wks:master-data--Wellbore:*"
                path: id
                columns: { key: WellboreID, value: WellboreName }
                attributes:
                  Name: data.FacilityName
            """;
        const string Looking = """
              - name: Plain
                kind: "osdu:wks:master-data--Wellbore:*"
                path: id
                columns: { key: WellboreID, value: WellboreName }
                lookups:
                  code: { in: data.ExtensionProperties.Codes, findBy: "System = 'SourceA'" }
                attributes:
                  Name: data.FacilityName
                  Code: { lookup: code, read: Code }
            """;
        var plain = Parse(Plain).DefinitionHash;

        // The defaults written out change nothing; a lookup and whole records do.
        Assert.Equal(plain, Parse(Plain + "\n    fetchRecords: false\n    lookups: {}").DefinitionHash);
        Assert.NotEqual(plain, Parse(Looking).DefinitionHash);
        Assert.NotEqual(plain, Parse(Plain + "\n    fetchRecords: true").DefinitionHash);
    }

    [Theory]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System = 'A'" } }
            attributes: { Code: { lookup: other, read: Code } }
        """, "attributes.Code.lookup names 'other', which is not declared under lookups; it declares code")]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System = 'A'" } }
            attributes: { Name: data.FacilityName }
        """, "lookups.code is read by none of the attributes")]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System" } }
            attributes: { Code: { lookup: code, read: Code } }
        """, "must read <field of an item> = <path>, or <field of an item> = 'text'")]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System = 'A' and" } }
            attributes: { Code: { lookup: code, read: Code } }
        """, "has nothing on one side of an and")]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System = 'A' and System = 'B'" } }
            attributes: { Code: { lookup: code, read: Code } }
        """, "compares System twice")]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System = 'A'", ignoreSeparators: true, caseSensitive: true } }
            attributes: { Code: { lookup: code, read: Code } }
        """, "names ignoreSeparators and caseSensitive")]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System = 'A'", redirect: "Code = 'X'" } }
            attributes: { Code: { lookup: code, read: Code } }
        """, "an item is redirected by what it holds itself")]
    [InlineData("""
            lookups: { code: { in: "data.ExtensionProperties.Codes[Type->data.Code=A]", findBy: "System = 'A'" } }
            attributes: { Code: { lookup: code, read: Code } }
        """, "filters through a reference")]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System = 'A'" } }
            attributes: { Code: { lookup: code } }
        """, "attributes.Code.read is the path inside the item code finds that is read")]
    [InlineData("""
            lookups: { code: { in: data.ExtensionProperties.Codes, findBy: "System = 'A'", order: 1 } }
            attributes: { Code: { lookup: code, read: Code } }
        """, "lookups.code names order; a lookup takes in, findBy, redirect, ignoreSeparators, caseSensitive")]
    public void A_lookup_written_wrong_is_refused_saying_what_it_takes(string settings, string refusal)
    {
        // Each case's settings are written at the depth of a dimension's keys.
        var message = Refused("""
              - name: LookedUp
                kind: "osdu:wks:master-data--Wellbore:*"
                path: id
            """ + "\n" + settings);

        Assert.Contains(refusal, message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_element_lookup_takes_one_path_and_a_cache_type_declares_no_lookups()
    {
        Assert.Contains("elements.lookups.curveType.in is one path of the element's record", Refused("""
              - name: LookedUp
                kind: "osdu:wks:work-product-component--WellLog:*"
                path: id
                elements:
                  path: data.Curves
                  lookups:
                    curveType: { in: [data.WellboreID, data.ExtensionProperties.CurveTypes], findBy: AliasName = Mnemonic }
                  fields:
                    Family: { lookup: curveType, read: Family.Name }
            """), StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_found_travels_to_the_ledger_with_how_and_a_key_read_before_keeps_its_text()
    {
        DimensionAttributeState[] plain = [new("Name", "WB-1", "dev:master-data--Wellbore:1")];
        var (before, _) = DimensionStage.AttributesOf(plain);
        Assert.Equal("""[["Name","WB-1","dev:master-data--Wellbore:1"]]""", before);

        var (looked, _) = DimensionStage.AttributesOf([.. plain, new("SourceCode", "A1", "dev:master-data--Wellbore:1") { How = "item 2 of data.ExtensionProperties.Codes, by line 1 (System 'SourceA'), exactly" }]);
        Assert.Equal(
            """[["Name","WB-1","dev:master-data--Wellbore:1"],["SourceCode","A1","dev:master-data--Wellbore:1","item 2 of data.ExtensionProperties.Codes, by line 1 (System 'SourceA'), exactly"]]""",
            looked);

        IReadOnlyList<IReadOnlyList<KeyValuePair<string, string>>> objects = [[new("Mnemonic", "GR"), new("Family", "Gamma Ray")], [new("Mnemonic", "XX")]];
        Assert.Equal("""[{"Mnemonic":"GR","Family":"Gamma Ray"},{"Mnemonic":"XX"}]""", DimensionStage.ElementsOf(objects).Json);
        var (explained, _) = DimensionStage.ElementsOf(objects, [
            new Dictionary<string, string> { ["Family"] = "item 3 of data.ExtensionProperties.CurveTypes, by line 2 (AliasName 'GR'), exactly" },
            new Dictionary<string, string> { ["Family"] = "no item of data.ExtensionProperties.CurveTypes meets a line" },
        ]);
        Assert.Equal(
            """[{"Mnemonic":"GR","Family":["Gamma Ray","item 3 of data.ExtensionProperties.CurveTypes, by line 2 (AliasName 'GR'), exactly"]},{"Mnemonic":"XX","Family":[null,"no item of data.ExtensionProperties.CurveTypes meets a line"]}]""",
            explained);
    }

    /// <summary>Records by id, as the search or storage hands them to a labeler.</summary>
    private sealed class Held(params JsonObject[] records) : ILabelRecords
    {
        public Task<IReadOnlyList<JsonObject>> FindAsync(string kind, IReadOnlyList<string> ids, IReadOnlyList<string> fields, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<JsonObject>>(records.Where(r => ids.Contains(r["id"]!.GetValue<string>(), StringComparer.Ordinal)).Select(r => (JsonObject)r.DeepClone()).ToList());
    }

    [Fact]
    public async Task A_key_attribute_reads_the_item_its_record_holds_with_how_and_a_key_with_none_says_why()
    {
        static JsonObject Wellbore(string name, params (string System, string Code)[] codes) => new()
        {
            ["id"] = $"dev:master-data--Wellbore:{name}",
            ["kind"] = "osdu:wks:master-data--Wellbore:1.0.0",
            ["data"] = new JsonObject
            {
                ["FacilityName"] = name,
                ["ExtensionProperties"] = new JsonObject
                {
                    ["Codes"] = new JsonArray(codes.Select(c => (JsonNode?)new JsonObject { ["System"] = c.System, ["Code"] = c.Code }).ToArray()),
                },
            },
        };

        var lookup = new DimensionLookupSpec("code", ["data.ExtensionProperties.Codes"], [new([new DimensionLookupComparison("System", null, "SourceA")])], []);
        var attribute = new DimensionAttributeSpec("SourceCode", lookup.In) { Lookup = new DimensionLookupRead(lookup, "Code") };
        var labeler = new DimensionLabeler(new Held(Wellbore("W1", ("SourceB", "B1"), ("sourcea", "A1")), Wellbore("W2", ("SourceB", "B2"))), 1);

        var read = await labeler.ReadAsync(["dev:master-data--Wellbore:W1", "dev:master-data--Wellbore:W2"], [], [attribute], null, CancellationToken.None);

        var found = Assert.Single(read.Attributes["dev:master-data--Wellbore:W1"]);
        Assert.Equal(("A1", "dev:master-data--Wellbore:W1", "item 2 of data.ExtensionProperties.Codes, by line 1 (System 'SourceA'), once case is ignored"), (found.Value, found.From, found.How));
        Assert.False(read.Attributes.ContainsKey("dev:master-data--Wellbore:W2"));
        Assert.Equal(("SourceCode", "no item of data.ExtensionProperties.Codes is found: no item meets line 1 (System 'SourceA')"), Assert.Single(read.Misses["dev:master-data--Wellbore:W2"]));
        Assert.Contains(read.Notes, note => note.Contains("no SourceCode, since no item of data.ExtensionProperties.Codes meets a line", StringComparison.Ordinal));
    }
}
