using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Json;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A list of values (osdu/docs/reference/flow/mapping-values.md, Lists of values): what its items give, in the order they
/// are written, each converted to the type the template gives the list's items. A text given twice, whatever its case, is
/// written once, since a list of text is a set (groups, tags, ids); a number or a boolean is written every time it is
/// given, since its place is what it means: the dimensions of a 4 by 4 array are [4, 4], never [4].
/// </summary>
public sealed class ListOfValuesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private const string Kind = "test:wks:work-product-component--Gridded:1.0.0";

    private static SchemaSnapshot Schema() => SchemaSnapshot.Parse(Kind, """
        {
          "$id": "https://example.org/Gridded.1.0.0.json",
          "type": "object",
          "properties": {
            "id": { "type": "string" },
            "kind": { "type": "string" },
            "acl": { "type": "object", "properties": { "owners": { "type": "array", "items": { "type": "string" } }, "viewers": { "type": "array", "items": { "type": "string" } } }, "required": ["owners", "viewers"] },
            "legal": { "type": "object", "properties": { "legaltags": { "type": "array", "items": { "type": "string" } }, "otherRelevantDataCountries": { "type": "array", "items": { "type": "string" } } }, "required": ["legaltags", "otherRelevantDataCountries"] },
            "data": {
              "type": "object",
              "properties": {
                "Name": { "type": "string" },
                "Aliases": { "type": "array", "items": { "type": "string" } },
                "Dimensions": { "type": "array", "items": { "type": "integer" } },
                "Coordinates": { "type": "array", "items": { "type": "number" } },
                "Flags": { "type": "array", "items": { "type": "boolean" } }
              }
            }
          },
          "required": ["kind", "acl", "legal"]
        }
        """, T0);

    private static RenderContext Context() => new()
    {
        MappingReference = "Gridded@1.0.0",
        CacheScope = "dev",
        CacheVersion = "refs-1",
        SchemaSnapshotVersion = Schema().Version,
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal) { [RenderContext.DataPartitionParameter] = "dev" },
    };

    private static MappingDefinition Mapping(string data) => new DeliveryDocumentLoader().ParseMapping($"""
        documentType: mapping
        name: Gridded
        version: 1.0.0
        template:
          kind: {Kind}
          version: {Schema().Version}
        dataset:
          system: test
          key: [name]
        parameters:
          dataPartition: {"{"} required: true {"}"}

        record:
        {TestSchema.Indented(TestSchema.Envelope, 2)}  data:
            Name: {"{"} $from: name {"}"}
        {TestSchema.Indented(data, 4)}
        """, "gridded.yaml");

    /// <summary>The list rendered at <paramref name="property"/> from a row of text columns, canonical.</summary>
    private static string? Rendered(string data, string property, params (string Column, string? Value)[] values)
    {
        var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["name"] = "grid-1" };
        foreach (var (column, value) in values)
        {
            row[column] = value;
        }

        var result = new MappingRenderer(Mapping(data), Schema(), new ReferenceSnapshot("refs-1", T0, []), Context()).Render(new SourceRecord
        {
            Row = SourceRow.FromStrings(row),
            Scopes = new Dictionary<string, IReadOnlyList<SourceRow>>(StringComparer.OrdinalIgnoreCase),
        });
        Assert.False(result.IsHeld, string.Join("; ", result.Holds));
        return result.Document["data"]![property] is { } list ? CanonicalJson.ToString(list) : null;
    }

    [Fact]
    public void The_dimensions_of_a_square_array_read_from_two_columns_are_both_written()
    {
        const string Data = """
            Dimensions:
              - $from: slowest
              - $from: fastest
            """;

        Assert.Equal("[4,4]", Rendered(Data, "Dimensions", ("slowest", "4"), ("fastest", "4")));
        Assert.Equal("[4,3]", Rendered(Data, "Dimensions", ("slowest", "4"), ("fastest", "3")));
    }

    [Fact]
    public void A_number_or_a_boolean_given_again_keeps_its_place_beside_a_literal()
    {
        Assert.Equal("[0.5,0.5]", Rendered("""
            Coordinates:
              - $from: x
              - $from: y
            """, "Coordinates", ("x", "0.5"), ("y", "0.5")));
        Assert.Equal("[1,7,1]", Rendered("""
            Dimensions:
              - 1
              - $from: n
              - 1
            """, "Dimensions", ("n", "7")));
        Assert.Equal("[true,true]", Rendered("""
            Flags:
              - $from: checked
              - $from: approved
            """, "Flags", ("checked", "true"), ("approved", "true")));
    }

    [Fact]
    public void A_text_given_twice_whatever_its_case_is_written_once_where_it_is_first_given()
    {
        const string Data = """
            Aliases:
              - $from: alias
              - $from: other
              - WELL-1
            """;

        Assert.Equal("""["well-1"]""", Rendered(Data, "Aliases", ("alias", "well-1"), ("other", "Well-1 ")));
        Assert.Equal("""["A","WELL-1"]""", Rendered(Data, "Aliases", ("alias", "A"), ("other", "a")));

        // A number the template takes as text is text, and a set: 4 given twice is one alias.
        Assert.Equal("""["4","WELL-1"]""", Rendered(Data, "Aliases", ("alias", "4"), ("other", "4")));
    }

    [Fact]
    public void An_item_that_gives_nothing_adds_nothing_to_a_list_of_numbers()
    {
        Assert.Equal("[4]", Rendered("""
            Dimensions:
              - $from: slowest
              - $from: fastest
                $required: false
            """, "Dimensions", ("slowest", "4"), ("fastest", null)));
    }
}
