using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A findBy comparison on a cached field holding OSDU references (<c>UnitOfMeasureID</c>,
/// <c>NameAlias.AliasNameTypeID</c>) is met by each reference's id and by the code it ends with, encoded or decoded, as a
/// line on <c>id</c> is met by the record id: a row naming reference data by its code, with no partition, finds the record.
/// What a field holds as written is compared first, at every tier, so a value that finds a record that way finds exactly
/// what it found before.
/// </summary>
public sealed class ReferenceCodeFindByTests
{
    private static ReferenceItem Unit(string code, string unitOfMeasureId)
        => ReferenceItem.FromText(
            $"dev:reference-data--ExternalUnitOfMeasure:WELLDB.{code}",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Code"] = code, ["UnitOfMeasureID"] = unitOfMeasureId });

    /// <summary>A well database's units, each holding the reference to the partition's unit it stands for.</summary>
    private static ReferenceType Units(params ReferenceItem[] extra) => new("WelldbUnits", "reference-data--ExternalUnitOfMeasure",
    [
        Unit("M", "dev:reference-data--UnitOfMeasure:m:"),
        Unit("FT", "dev:reference-data--UnitOfMeasure:ft:"),
        Unit("DEGC", "dev:reference-data--UnitOfMeasure:deg%20C:"),
        .. extra,
    ]);

    private static string? Code(ReferenceMatch match) => match.Item?.Fields["Code"].Text;

    [Fact]
    public void A_code_finds_the_record_holding_a_reference_that_ends_in_it_and_so_do_the_id_and_the_reference()
    {
        var units = Units();

        Assert.Equal(("M", ReferenceMatchKind.Exact), (Code(units.Find("UnitOfMeasureID", "m")), units.Find("UnitOfMeasureID", "m").Kind));
        Assert.Equal("M", Code(units.Find("UnitOfMeasureID", "dev:reference-data--UnitOfMeasure:m")));
        Assert.Equal("M", Code(units.Find("data.UnitOfMeasureID", " dev:reference-data--UnitOfMeasure:m: ")));
        Assert.Equal("FT", Code(units.Find("UnitOfMeasureID", "ft")));
        Assert.Null(units.Find("UnitOfMeasureID", "km").Item);
        Assert.Null(units.Find("UnitOfMeasureID", "dev:reference-data--UnitOfMeasure").Item);
    }

    [Fact]
    public void A_code_with_a_space_finds_the_reference_that_encodes_it_at_every_tier()
    {
        var units = Units();

        Assert.Equal(("DEGC", ReferenceMatchKind.Exact), (Code(units.Find("UnitOfMeasureID", "deg C")), units.Find("UnitOfMeasureID", "deg C").Kind));
        Assert.Equal(("DEGC", ReferenceMatchKind.Exact), (Code(units.Find("UnitOfMeasureID", "deg%20C")), units.Find("UnitOfMeasureID", "deg%20C").Kind));
        Assert.Equal(("DEGC", ReferenceMatchKind.IgnoringCase), (Code(units.Find("UnitOfMeasureID", "DEG c")), units.Find("UnitOfMeasureID", "DEG c").Kind));
        Assert.Null(units.Find("UnitOfMeasureID", "DEG c", caseSensitive: true).Item);
        Assert.Null(units.Find("UnitOfMeasureID", "deg-C").Item);
        var folded = units.Find("UnitOfMeasureID", "deg-C", ignoreSeparators: true);
        Assert.Equal(("DEGC", ReferenceMatchKind.IgnoringSeparators), (Code(folded), folded.Kind));
    }

    [Fact]
    public void A_code_several_references_end_in_names_them_all_and_each_still_answers_it()
    {
        var units = Units(Unit("METRE", "dev:reference-data--UnitOfMeasure:m:"));

        var several = units.Find("UnitOfMeasureID", "m");
        Assert.True(several.IsCaseAmbiguous);
        Assert.Equal(["M", "METRE"], several.CaseVariants.Select(item => item.Fields["Code"].Text));
        Assert.Equal(ReferenceMatchKind.Exact, several.Kind);

        // A $findAll compares what the field holds alone, and asks for a reference's forms itself.
        Assert.Empty(units.FindAll("UnitOfMeasureID", "m"));
        Assert.Equal(["M", "METRE"], units.FindAll("UnitOfMeasureID", "dev:reference-data--UnitOfMeasure:m:").Select(item => item.Fields["Code"].Text));

        var degC = units.Items[2];
        Assert.True(units.Answers(degC, "UnitOfMeasureID", "deg C"));
        Assert.True(units.Answers(degC, "UnitOfMeasureID", "DEG C"));
        Assert.False(units.Answers(degC, "UnitOfMeasureID", "DEG C", caseSensitive: true));
        Assert.True(units.Answers(degC, "UnitOfMeasureID", "dev:reference-data--UnitOfMeasure:deg%20C:"));
        Assert.False(units.Answers(degC, "UnitOfMeasureID", "deg F"));
        Assert.True(units.Answers(degC, "Code", "degc"));
    }

    [Fact]
    public void A_value_held_as_written_wins_over_a_reference_ending_in_it_at_any_tier()
    {
        // One family is held as its name, the other as a reference whose code differs from that name by case alone.
        var families = new ReferenceType("CurveMap", "reference-data--LogCurveType",
        [
            ReferenceItem.FromText("dev:reference-data--LogCurveType:A", new Dictionary<string, string> { ["Family"] = "Gamma", ["Well"] = "W-1" }),
            ReferenceItem.FromText("dev:reference-data--LogCurveType:B", new Dictionary<string, string> { ["Family"] = "dev:reference-data--LogCurveFamily:gamma:", ["Well"] = "W-1" }),
        ]);

        // As before: the name found once case is ignored, never the reference whose code it is exactly.
        var single = families.Find("Family", "gamma");
        Assert.Equal(("dev:reference-data--LogCurveType:A", ReferenceMatchKind.IgnoringCase), (single.Item?.Id, single.Kind));
        var paired = families.Find([("Family", "gamma"), ("Well", "W-1")]);
        Assert.Equal(("dev:reference-data--LogCurveType:A", ReferenceMatchKind.IgnoringCase), (paired.Item?.Id, paired.Kind));

        // Kept case, the name finds nothing as written, and the reference's code does.
        Assert.Equal("dev:reference-data--LogCurveType:B", families.Find("Family", "gamma", caseSensitive: true).Item?.Id);
        Assert.Equal("dev:reference-data--LogCurveType:B", families.Find([("Family", "gamma"), ("Well", "W-1")], caseSensitive: true).Item?.Id);
    }

    [Fact]
    public void A_code_references_in_two_partitions_end_in_names_both_and_each_reference_names_its_own()
    {
        var types = new ReferenceType("Curves", "reference-data--LogCurveType",
        [
            ReferenceItem.FromText("dev:reference-data--LogCurveType:A", new Dictionary<string, string> { ["FamilyID"] = "dev:reference-data--LogCurveFamily:Sonic:" }),
            ReferenceItem.FromText("dev:reference-data--LogCurveType:B", new Dictionary<string, string> { ["FamilyID"] = "osdu:reference-data--LogCurveFamily:Sonic:" }),
        ]);

        var both = types.Find("FamilyID", "Sonic");
        Assert.True(both.IsCaseAmbiguous);
        Assert.Equal(["dev:reference-data--LogCurveType:A", "dev:reference-data--LogCurveType:B"], both.CaseVariants.Select(item => item.Id));
        Assert.Equal("dev:reference-data--LogCurveType:B", types.Find("FamilyID", "osdu:reference-data--LogCurveFamily:Sonic:").Item?.Id);
        Assert.Equal("dev:reference-data--LogCurveType:A", types.Find("FamilyID", "dev:reference-data--LogCurveFamily:Sonic").Item?.Id);
    }

    [Fact]
    public void A_line_on_id_and_a_field_holding_no_reference_answer_as_they_did()
    {
        var units = Units();

        Assert.Equal("M", Code(units.Find("id", "WELLDB.M")));
        Assert.Equal("M", Code(units.Find("Code", "m")));
        Assert.Null(units.Find("Code", "dev:reference-data--UnitOfMeasure:m:").Item);
        Assert.Equal(["dev:reference-data--UnitOfMeasure:m", "m"], ReferenceType.ReferenceTerms("dev:reference-data--UnitOfMeasure:m:"));
        Assert.Equal(["m"], ReferenceType.ReferenceTerms("dev:reference-data--UnitOfMeasure:m"));
        Assert.Equal(["dev:reference-data--UnitOfMeasure:deg%20C", "deg%20C", "deg C"], ReferenceType.ReferenceTerms("dev:reference-data--UnitOfMeasure:deg%20C:1700000000000"));
        Assert.Empty(ReferenceType.ReferenceTerms("deg C"));
        Assert.Empty(ReferenceType.ReferenceTerms("dev:reference-data--CoordinateReferenceSystem:Projected:EPSG::23031:"));
    }

    [Fact]
    public void A_render_finds_the_unit_by_the_code_and_records_the_code_it_was_found_by()
    {
        const string ByUnit = """
            Symbol:
              $cache: WelldbUnits.Code
              $findBy: UnitOfMeasureID = mnemonic
            """;
        var renderer = new MappingRenderer(TestSchema.Mapping(ByUnit), TestSchema.Build(),
            new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(Units())), TestSchema.Context());

        var found = renderer.Render(CompositeFindByTests.Record(null, "deg C"));

        Assert.Empty(found.Holds);
        Assert.Equal("DEGC", found.Document["data"]?["Symbol"]?.GetValue<string>());
        Assert.Contains(found.CacheUsages, u => (u.Kind, u.ItemId, u.Path, u.Value) == (CacheUsageKind.Match, "dev:reference-data--ExternalUnitOfMeasure:WELLDB.DEGC", "UnitOfMeasureID", "deg C"));
    }
}
