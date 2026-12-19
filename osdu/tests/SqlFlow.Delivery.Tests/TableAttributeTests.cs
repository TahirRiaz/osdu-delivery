using System.Text.Json.Nodes;
using SqlFlow.Core;
using SqlFlow.Core.Lineage;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Snapshots;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Templates;
using SqlFlow.Delivery.Validation;
using Xunit;
using static SqlFlow.Delivery.Tests.RepeatedArrayFindByTests;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A table type's attributes (osdu/docs/reference/flow/cache-table-attributes.md) and the well log alias cache built with
/// them: one row per alias of a curve type, from a table the estate loads from git, keyed by its identity, holding the alias,
/// where it redirects, and, attached as the type is captured, the id and families of the LogCurveType record its <c>key</c>
/// names in the partition's cache. A mapping finds the row by the alias name and set, follows its redirect columns with
/// <c>$redirect</c>, and writes what the row it ends at was given; a source with no alias set falls back to the curve types
/// by name.
/// </summary>
public sealed class TableAttributeTests
{
    private const string Composite = "Composite_Interpreted";
    private const string Cpi = "Image_GR_Interpreted";
    private const string Lfp = "Petrophysics_Interpreted";
    private const string CurveTypeKind = "test:wks:work-product-component--Curve:1.0.0";

    /// <summary>The alias cache as the estate declares it: one row per alias, given the curve type's id and families.</summary>
    internal const string AliasCacheFlow = """
        flowType: cache
        name: logcurvetype-alias-cache
        source:
          connection: ${env:INGESTION_DB}
          headers: { data-partition-id: dev }
        types:
          - table: OsduData.silver.CurveTypeAlias
            name: LogCurveTypeAlias
            key: RecId
            fields: [key, AliasName, AliasNameType, RedirectAliasName, RedirectAliasNameType]
            attributes:
              LogCurveTypeID: { cache: LogCurveType.id, findBy: Code = key }
              LogCurveFamilyID: { cache: LogCurveType.LogCurveFamilyID, findBy: Code = key }
              LogCurveMainFamilyID: { cache: LogCurveType.LogCurveMainFamilyID, findBy: Code = key }
        """;

    private static ReferenceTypeSpec AliasSpec() => new DeliveryDocumentLoader().ParseCache(AliasCacheFlow, "cache-osdu/logcurvetype-alias-cache.yaml").Types[0];

    /// <summary>A curve type with its families, as the estate's LogCurveType cache keeps them from its extension properties.</summary>
    private static ReferenceItem Typed(string code, string family, string mainFamily, params (string Name, string Set)[] aliases)
    {
        var item = CurveType(code, aliases);
        var fields = new Dictionary<string, ReferenceValue>(item.Fields, StringComparer.OrdinalIgnoreCase)
        {
            ["LogCurveFamilyID"] = ReferenceValue.Of($"dev:reference-data--LogCurveFamily:{family}:"),
            ["LogCurveMainFamilyID"] = ReferenceValue.Of($"dev:reference-data--LogCurveMainFamily:{mainFamily}:"),
        };
        return new ReferenceItem(item.Id, fields);
    }

    /// <summary>
    /// The partition's curve types. GRX is an alias of Acme-GR in two sets, so a name alone finds it; GR1 is an alias of
    /// Acme-GR and of Acme-IMAGE_GR, so a name alone finds both.
    /// </summary>
    private static ReferenceType Curves(params ReferenceItem[] extra) => new("LogCurveType", "reference-data--LogCurveType",
    [
        Typed("Acme-GR", "Gamma%20Ray", "Radioactivity", ("GR", Composite), ("GRX", Composite), ("GRX", Lfp), ("GR1", Lfp)),
        Typed("Acme-IMAGE_GR", "Image%20Gamma", "Radioactivity", ("GR1", Cpi)),
        Typed("Acme-DT", "Sonic", "Acoustic", ("DT", Composite)),
        .. extra,
    ]);

    private static IReadOnlyDictionary<string, string?> Alias(string key, string name, string set, string? redirectName = null, string? redirectSet = null)
        => new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["key"] = key,
            ["AliasName"] = name,
            ["AliasNameType"] = set,
            ["RedirectAliasName"] = redirectName,
            ["RedirectAliasNameType"] = redirectSet,
        };

    /// <summary>
    /// The alias table, one row per alias, as its ingestion table holds it: rows with empty text in the redirect columns name
    /// no redirect, and a curve type without aliases keeps one row with an empty AliasName.
    /// </summary>
    private static ReferenceType AliasRows() => LookupCacheTests.Lookup("LogCurveTypeAlias", "RecId",
        ("1", Alias("Acme-GR", "GR", Composite, string.Empty, string.Empty)),
        ("2", Alias("Acme-IMAGE_GR", "GR1", Cpi, "GR", Composite)),
        ("3", Alias("Acme-GR", "GR1", Lfp)),
        ("4", Alias("Acme-DT", "DT", Composite)),
        ("5", Alias("Acme-IMAGE_GR", "GRC", Cpi, "GR1", Cpi)),
        ("6", Alias("Acme-IMAGE_GR", "A1", Cpi, "A2", Cpi)),
        ("7", Alias("Acme-IMAGE_GR", "A2", Cpi, "A1", Cpi)),
        ("8", Alias("Acme-IMAGE_GR", "GRM", Cpi, "GONE", Composite)),
        ("9", Alias("Acme-NEW", "NEW", Composite)),
        ("10", Alias("Acme-DT", string.Empty, string.Empty)),
        ("11", Alias("Acme-GR", "GRX", Composite)),
        ("12", Alias("Acme-GR", "GRX", Lfp)));

    /// <summary>The alias rows, each given its curve type's values from <paramref name="curves"/> as a capture gives them.</summary>
    private static ReferenceType Attached(ReferenceType curves)
        => TableAttributes.Attach("logcurvetype-alias-cache", AliasSpec(), AliasRows(), new CachedTypes([curves], null, "dev"), Samples.Logger<CacheRefresher>());

    private static ReferenceSnapshot Cache(ReferenceType? curves = null)
    {
        var types = curves ?? Curves();
        return new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, [types, Attached(types)]);
    }

    /// <summary>A template of curves, each pointing to its curve type and family, as WellLog's curves do.</summary>
    private static SchemaSnapshot Schema() => SchemaSnapshot.Parse(CurveTypeKind, """
        {
          "$id": "https://example.org/Curve.1.0.0.json",
          "type": "object",
          "properties": {
            "kind": { "type": "string" },
            "acl": { "$ref": "#/definitions/AbstractAccessControlList.1.0.0" },
            "legal": { "type": "object", "properties": { "legaltags": { "type": "array", "items": { "type": "string" } }, "otherRelevantDataCountries": { "type": "array", "items": { "type": "string" } } }, "required": ["legaltags", "otherRelevantDataCountries"] },
            "data": {
              "type": "object",
              "properties": {
                "Name": { "type": "string" },
                "LogCurveTypeID": { "type": "string", "pattern": "^[\\w\\-\\.]+:reference-data\\-\\-LogCurveType:[\\w\\-\\.\\:\\%]+:[0-9]*$", "x-osdu-relationship": [ { "GroupType": "reference-data", "EntityType": "LogCurveType" } ] },
                "LogCurveFamilyID": { "type": "string", "x-osdu-relationship": [ { "GroupType": "reference-data", "EntityType": "LogCurveFamily" } ] }
              }
            }
          },
          "required": ["kind", "acl", "legal"],
          "definitions": {
            "AbstractAccessControlList.1.0.0": { "type": "object", "properties": { "owners": { "type": "array", "items": { "type": "string" } }, "viewers": { "type": "array", "items": { "type": "string" } } }, "required": ["owners", "viewers"] }
          }
        }
        """, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    /// <summary>A curve's type and family: its alias row, redirected, and with no alias set the curve type holding the name.</summary>
    private const string CurveNodes = """
        LogCurveTypeID:
          $coalesce:
            - $cache: LogCurveTypeAlias.LogCurveTypeID
              $findBy: AliasName = curve_id and AliasNameType = $dataset.alias_name_type
              $redirect: AliasName = RedirectAliasName and AliasNameType = RedirectAliasNameType
            - $cache: LogCurveType.id
              $findBy: NameAlias.AliasName = curve_id
          $required: false
        LogCurveFamilyID:
          $coalesce:
            - $cache: LogCurveTypeAlias.LogCurveFamilyID
              $findBy: AliasName = curve_id and AliasNameType = $dataset.alias_name_type
              $redirect: AliasName = RedirectAliasName and AliasNameType = RedirectAliasNameType
            - $cache: LogCurveType.LogCurveFamilyID
              $findBy: NameAlias.AliasName = curve_id
          $required: false
        """;

    private static MappingDefinition Mapping(string nodes = CurveNodes)
    {
        var data = string.Concat("Name: { $from: name }\n", nodes).Replace("\n", "\n    ", StringComparison.Ordinal);
        return new DeliveryDocumentLoader().ParseMapping($$"""
            documentType: mapping
            name: Curve
            version: 1.0.0
            template:
              kind: {{CurveTypeKind}}
              version: {{Schema().Version}}
            dataset:
              system: test
              key: [name]
            parameters:
              dataPartition: { required: true }
            record:
              acl:
                owners: [owners@x]
                viewers: [viewers@x]
              legal:
                legaltags: [tag]
                otherRelevantDataCountries: [US]
              data:
                {{data}}
            """, "curve.yaml");
    }

    private static RenderContext Context() => new()
    {
        MappingReference = "Curve@1.0.0",
        CacheScope = "dev",
        CacheVersion = "refs-1",
        SchemaSnapshotVersion = Schema().Version,
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal) { [RenderContext.DataPartitionParameter] = "dev" },
    };

    private static RenderResult Render(string curve, string? set, ReferenceSnapshot? cache = null, string nodes = CurveNodes)
        => new MappingRenderer(Mapping(nodes), Schema(), cache ?? Cache(), Context()).Render(new SourceRecord
        {
            Row = SourceRow.FromStrings(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["name"] = "curve-1", ["curve_id"] = curve, ["alias_name_type"] = set }),
            Scopes = new Dictionary<string, IReadOnlyList<SourceRow>>(StringComparer.OrdinalIgnoreCase),
        });

    private static (string? Type, string? Family) Written(RenderResult result)
        => (result.Document["data"]?["LogCurveTypeID"]?.GetValue<string>(), result.Document["data"]?["LogCurveFamilyID"]?.GetValue<string>());

    [Fact]
    public void A_table_type_reads_attributes_of_the_records_its_rows_name_in_the_partitions_cache()
    {
        var spec = AliasSpec();

        Assert.Equal(["key", "AliasName", "AliasNameType", "RedirectAliasName", "RedirectAliasNameType", "LogCurveTypeID", "LogCurveFamilyID", "LogCurveMainFamilyID"], spec.Fields.Select(f => f.Name));
        var typeId = Assert.Single(spec.Fields, f => f.IsTableAttribute && f.Name == "LogCurveTypeID");
        Assert.Equal(("LogCurveType", "id", "Code = key"), (typeId.TableAttribute!.Type, typeId.TableAttribute.Field, typeId.TableAttribute.Lines));
        Assert.Equal("{ cache: LogCurveType.id, findBy: Code = key }", typeId.Path);
        Assert.False(typeId.IsAttribute);

        // The catalog keeps the attribute with the type's fields, and reads it back as it was declared.
        var stored = ReferenceFieldSpec.FromJson(JsonNode.Parse(typeId.ToJson().ToJsonString())!.AsObject());
        Assert.Equal(typeId, stored);
        Assert.Equal(typeId.TableAttribute.Definition, stored!.TableAttribute!.Definition);
        Assert.True(ReferenceFieldSpec.IsDefinition(stored.Path));

        // Several lines, tried in order, are kept as a list.
        var lines = new DeliveryDocumentLoader().ParseCache(AliasCacheFlow.Replace("findBy: Code = key }\n      LogCurveFamilyID", "findBy: [Code = key, id = key and Code = key] }\n      LogCurveFamilyID", StringComparison.Ordinal), "cache.yaml");
        Assert.Equal("{ cache: LogCurveType.id, findBy: [Code = key, id = key and Code = key] }", lines.Types[0].Fields.Single(f => f.Name == "LogCurveTypeID").Path);
    }

    [Theory]
    [InlineData("LogCurveTypeID: LogCurveType.id", "names the record of another cached type the row reads and how the row finds it")]
    [InlineData("LogCurveTypeID: { cache: LogCurveType.id }", "findBy is required")]
    [InlineData("LogCurveTypeID: { findBy: Code = key }", "needs cache, the cached type and the field read of its record")]
    [InlineData("LogCurveTypeID: { cache: LogCurveType, findBy: Code = key }", "'LogCurveType' is not one")]
    [InlineData("LogCurveTypeID: { cache: LogCurveType.id, findBy: Code = key, keep: id }", "has no 'keep' setting")]
    [InlineData("LogCurveTypeID: { cache: LogCurveType.id, findBy: \"Code = 'Acme-GR'\" }", "compares with a fixed text")]
    [InlineData("LogCurveTypeID: { cache: LogCurveType.id, findBy: Code = curve_code }", "the type keeps no column 'curve_code'")]
    [InlineData("LogCurveTypeID: { cache: LogCurveType.id, findBy: Code = key }\n      Family: { cache: LogCurveType.LogCurveFamilyID, findBy: id = LogCurveTypeID }", "'LogCurveTypeID' is an attribute, which a row holds only once it is attached")]
    [InlineData("LogCurveTypeID: { cache: LogCurveTypeAlias.key, findBy: AliasName = AliasName }", "its own type")]
    [InlineData("id: { cache: LogCurveType.id, findBy: Code = key }", "a lookup row's key is its id")]
    [InlineData("AliasName: { cache: LogCurveType.Name, findBy: Code = key }", "keeps two values under the name 'AliasName'")]
    [InlineData("LogCurveTypeID: { cache: LogCurveType.id, findBy: Code = key and Code = AliasName }", "compares Code twice")]
    public void A_table_attribute_is_refused_when_it_names_no_record_a_row_can_find(string attribute, string message)
    {
        var yaml = AliasCacheFlow[..AliasCacheFlow.IndexOf("      LogCurveTypeID:", StringComparison.Ordinal)] + "      " + attribute + "\n";
        Assert.Contains(message, Assert.Throws<FlowValidationException>(() => new DeliveryDocumentLoader().ParseCache(yaml, "cache.yaml")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_a_table_type_takes_attributes_read_from_the_cache_and_no_lookup_kinds()
    {
        var loader = new DeliveryDocumentLoader();
        var withKinds = AliasCacheFlow + "\n    lookupKinds: [osdu:wks:reference-data--LogCurveType:1.0.0]\n";
        Assert.Contains("which takes no 'lookupKinds'", Assert.Throws<FlowValidationException>(() => loader.ParseCache(withKinds, "cache.yaml")).Message, StringComparison.Ordinal);

        var decoded = AliasCacheFlow.Replace("fields: [key, AliasName,", "fields: [{ column: key, decode: json }, AliasName,", StringComparison.Ordinal);
        Assert.Contains("is read as JSON, which holds an object rather than a value a record is found by",
            Assert.Throws<FlowValidationException>(() => loader.ParseCache(decoded, "cache.yaml")).Message, StringComparison.Ordinal);

        var spec = AliasSpec();
        var osdu = spec with { Origin = CacheOrigin.Osdu, Kind = "osdu:wks:reference-data--LogCurveType:*", Table = null, Key = null, EntityType = "reference-data--LogCurveType" };
        Assert.Contains("which takes no attribute read from another cached type (LogCurveTypeID)", Assert.Throws<FlowValidationException>(osdu.Validate).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_row_is_given_the_values_of_the_record_its_key_names_and_a_row_naming_none_keeps_none()
    {
        var aliases = Attached(Curves());

        string? Given(string row, string attribute) => aliases.Value(aliases.Items.Single(i => i.Id == row), attribute)?.Text;
        Assert.Equal(
            ("dev:reference-data--LogCurveType:Acme-IMAGE_GR", "dev:reference-data--LogCurveFamily:Image%20Gamma:", "dev:reference-data--LogCurveMainFamily:Radioactivity:"),
            (Given("2", "LogCurveTypeID"), Given("2", "LogCurveFamilyID"), Given("2", "LogCurveMainFamilyID")));
        Assert.Equal("GR1", Given("2", "AliasName"));

        // Acme-NEW is not in the partition yet: its row is kept, without the values.
        Assert.Equal(("NEW", null), (Given("9", "AliasName"), Given("9", "LogCurveTypeID")));
        Assert.Equal(12, aliases.Items.Count);

        // A curve type whose code the cache holds twice gives its rows nothing rather than one nobody chose.
        var twice = Attached(Curves(Typed("Acme-DT", "Sonic", "Acoustic") with { Id = "dev:reference-data--LogCurveType:Acme-DT-COPY" }));
        Assert.Null(twice.Value(twice.Items.Single(i => i.Id == "4"), "LogCurveTypeID"));
    }

    [Fact]
    public void A_type_the_cache_does_not_hold_or_a_field_none_of_its_records_holds_refuses_the_capture()
    {
        var logger = Samples.Logger<CacheRefresher>();
        var none = Assert.Throws<DeliveryException>(() => TableAttributes.Attach("logcurvetype-alias-cache", AliasSpec(), AliasRows(), CachedTypes.None("dev"), logger));
        Assert.Equal(
            "Cache flow 'logcurvetype-alias-cache': type LogCurveTypeAlias reads LogCurveTypeID, LogCurveFamilyID, LogCurveMainFamilyID from LogCurveType, which neither this capture nor the cache of partition 'dev' holds, so nothing of LogCurveTypeAlias was captured. "
            + "Run the cache flow that fills LogCurveType first, or declare LogCurveTypeAlias in that flow, beside it, so every refresh of LogCurveType gives the rows their values.",
            none.Message);

        var misspelt = new DeliveryDocumentLoader().ParseCache(AliasCacheFlow.Replace("LogCurveType.LogCurveFamilyID", "LogCurveType.LogCurveFamilyId2", StringComparison.Ordinal), "cache.yaml").Types[0];
        var unread = Assert.Throws<DeliveryException>(() => TableAttributes.Attach("logcurvetype-alias-cache", misspelt, AliasRows(), new CachedTypes([Curves()], null, "dev"), logger));
        Assert.StartsWith("Cache flow 'logcurvetype-alias-cache': no LogCurveType record of this capture holds the fields LogCurveFamilyID (LogCurveFamilyId2) read", unread.Message, StringComparison.Ordinal);

        // The capture's own type is read before the version's, so a flow declaring both attaches what it just captured.
        var older = new ReferenceSnapshot("refs-0", DateTimeOffset.UnixEpoch, [new ReferenceType("LogCurveType", "reference-data--LogCurveType", [Typed("Acme-GR", "Old", "Old")])]);
        var fresh = TableAttributes.Attach("logcurvetype-alias-cache", AliasSpec(), AliasRows(), new CachedTypes([Curves()], older, "dev"), logger);
        Assert.Equal("dev:reference-data--LogCurveFamily:Gamma%20Ray:", fresh.Value(fresh.Items.Single(i => i.Id == "1"), "LogCurveFamilyID")!.Text);
        var fromVersion = TableAttributes.Attach("logcurvetype-alias-cache", AliasSpec(), AliasRows(), new CachedTypes([], older, "dev"), logger);
        Assert.Equal("dev:reference-data--LogCurveFamily:Old:", fromVersion.Value(fromVersion.Items.Single(i => i.Id == "1"), "LogCurveFamilyID")!.Text);
    }

    [Fact]
    public void An_alias_finds_its_row_and_writes_the_curve_type_and_family_the_row_was_given_as_references()
    {
        var found = Render("GR", Composite);

        Assert.Empty(found.Holds);
        Assert.Equal(("dev:reference-data--LogCurveType:Acme-GR:", "dev:reference-data--LogCurveFamily:Gamma%20Ray:"), Written(found));

        // What the record was built from: the row the alias found, the value it gave, and the curve type that value names,
        // which a later version dropping it reaches.
        Assert.Contains(found.CacheUsages, u => (u.TypeName, u.ItemId, u.Path, u.Value, u.Kind) == ("LogCurveTypeAlias", "1", "AliasName", "GR", CacheUsageKind.Match));
        Assert.Contains(found.CacheUsages, u => (u.TypeName, u.ItemId, u.Path, u.Value, u.Kind) == ("LogCurveTypeAlias", "1", "AliasNameType", Composite, CacheUsageKind.Match));
        Assert.Contains(found.CacheUsages, u => (u.TypeName, u.ItemId, u.Path, u.Kind) == ("LogCurveTypeAlias", "1", "LogCurveTypeID", CacheUsageKind.Value));
        Assert.Contains(found.CacheUsages, u => (u.TypeName, u.ItemId, u.Kind) == ("LogCurveType", "dev:reference-data--LogCurveType:Acme-GR", CacheUsageKind.Match));

        // Empty text in the redirect columns is no redirect: the row is read as found, and what it held there is recorded.
        Assert.Contains(found.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind) == ("1", "RedirectAliasName", string.Empty, CacheUsageKind.Value));
    }

    [Fact]
    public void An_alias_redirected_to_another_alias_writes_the_curve_type_of_the_row_it_names()
    {
        // GR1 in the CPI set is Acme-IMAGE_GR's alias, redirected to GR in the composite set, which is Acme-GR's.
        var redirected = Render("GR1", Cpi);

        Assert.Empty(redirected.Holds);
        Assert.Equal(("dev:reference-data--LogCurveType:Acme-GR:", "dev:reference-data--LogCurveFamily:Gamma%20Ray:"), Written(redirected));
        Assert.Contains(redirected.CacheUsages, u => (u.ItemId, u.Path, u.Value) == ("2", "RedirectAliasNameType", Composite));
        Assert.DoesNotContain(redirected.CacheUsages, u => u.ItemId == "dev:reference-data--LogCurveType:Acme-IMAGE_GR");

        // GR1 in the LFP set is not redirected: the row of another set of the same name changes nothing.
        Assert.Equal("dev:reference-data--LogCurveType:Acme-GR:", Written(Render("GR1", Lfp)).Type);
    }

    [Fact]
    public void Redirects_are_followed_to_the_last_alias_and_a_circle_holds_the_record()
    {
        // GRC names GR1 in the CPI set, which names GR in the composite set.
        Assert.Equal("dev:reference-data--LogCurveType:Acme-GR:", Written(Render("GRC", Cpi)).Type);

        var circle = Render("A1", Cpi);
        Assert.Equal((null, null), Written(circle));
        Assert.Contains(
            "osdu.data.LogCurveTypeID: the LogCurveTypeAlias redirects in version refs-1 of the cache of partition 'dev' lead in a circle ('6' to '7' to '6'), so no record of them is the one to use; one of them names no other",
            circle.Holds);
    }

    [Fact]
    public void A_redirect_to_an_alias_no_row_holds_holds_the_record()
    {
        var held = Render("GRM", Cpi);

        Assert.Equal((null, null), Written(held));
        Assert.Contains(
            $"osdu.data.LogCurveTypeID: LogCurveTypeAlias '8' redirects by 'AliasName = RedirectAliasName and AliasNameType = RedirectAliasNameType' to AliasName 'GONE' and AliasNameType '{Composite}', and version refs-1 of the cache of partition 'dev' holds no such LogCurveTypeAlias record, so the record to use instead cannot be read",
            held.Holds);
    }

    [Fact]
    public void A_row_whose_curve_type_the_cache_does_not_hold_gives_nothing_until_a_version_brings_the_record_in()
    {
        var without = Render("NEW", Composite);

        // The row is found and holds nothing at LogCurveTypeID; no curve type holds the name either, so the curve goes out
        // without its type, and the empty read is recorded, so the version whose rows hold it reaches this record.
        Assert.Empty(without.Holds);
        Assert.Equal((null, null), Written(without));
        Assert.Contains(without.CacheUsages, u => (u.TypeName, u.ItemId, u.Path, u.Kind) == ("LogCurveTypeAlias", "9", "LogCurveTypeID", CacheUsageKind.Empty));

        // Once the partition holds Acme-NEW, the capture gives the row its values, and the record is built with them.
        var arrived = Cache(Curves(Typed("Acme-NEW", "New", "Radioactivity", ("NEW", Composite))));
        var alias = arrived.Type("LogCurveTypeAlias")!;
        Assert.Equal("dev:reference-data--LogCurveType:Acme-NEW", alias.Value(alias.Items.Single(i => i.Id == "9"), "LogCurveTypeID")!.Text);
        Assert.Equal("dev:reference-data--LogCurveType:Acme-NEW:", Written(Render("NEW", Composite, arrived)).Type);
    }

    [Fact]
    public void A_name_alone_under_several_sets_of_one_curve_type_is_found_by_the_curve_types_and_one_of_two_curve_types_holds_the_record()
    {
        // With no alias set the alias line cannot decide, and the curve types find GRX, an alias of Acme-GR in two sets.
        var byName = Render("GRX", null);
        Assert.Empty(byName.Holds);
        Assert.Equal("dev:reference-data--LogCurveType:Acme-GR:", Written(byName).Type);

        // GR1 is an alias of two curve types, so the name alone holds the record, naming both.
        var two = Render("GR1", null);
        Assert.Null(Written(two).Type);
        Assert.Contains(two.Holds, h => h.StartsWith("osdu.data.LogCurveTypeID: 'GR1' matches 2 LogCurveType records", StringComparison.Ordinal));

        // The alias rows by name alone would not do: GRX is two rows of one curve type, which a lookup cannot choose between.
        var rows = Render("GRX", null, nodes: """
            LogCurveTypeID:
              $cache: LogCurveTypeAlias.LogCurveTypeID
              $findBy: AliasName = curve_id
              $required: false
            """);
        Assert.Contains(rows.Holds, h => h.StartsWith("osdu.data.LogCurveTypeID: 'GRX' matches 2 LogCurveTypeAlias records by AliasName exactly (11, 12)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_mapping_reading_an_alias_row_is_checked_as_any_lookup_table_and_a_redirect_named_half_way_is_warned_of()
    {
        IReadOnlyList<ValidationIssue> Check(ReferenceType aliases)
            => Preflight.Check(Mapping(), Schema(), new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, [Curves(), aliases]), Context(), sourceColumns: null);

        Assert.DoesNotContain(Check(Attached(Curves())), i => i.Severity == IssueSeverity.Error);

        // A row naming the alias to use by its name alone is read as found, which the preflight says.
        var halfway = LookupCacheTests.Lookup("LogCurveTypeAlias", "RecId", ("1", Alias("Acme-GR", "GR", Composite)), ("2", Alias("Acme-IMAGE_GR", "GR1", Cpi, "GR", null)));
        var attached = TableAttributes.Attach("logcurvetype-alias-cache", AliasSpec(), halfway, new CachedTypes([Curves()], null, "dev"), Samples.Logger<CacheRefresher>());
        Assert.Contains(Check(attached), i => i.Severity == IssueSeverity.Warning && i.Message.Contains(
            "1 LogCurveTypeAlias record(s) of cache version 'refs-1' of LogCurveTypeAlias hold some of the fields a $redirect line reads and nothing at the rest, so they are read as found, not redirected; "
            + "the first: LogCurveTypeAlias '2' holds RedirectAliasName and nothing at RedirectAliasNameType, so 'AliasName = RedirectAliasName and AliasNameType = RedirectAliasNameType' does not apply to it",
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_flow_whose_table_reads_another_flows_type_is_ordered_after_it_and_one_declaring_both_is_not()
    {
        var flow = new DeliveryDocumentLoader().ParseCache(AliasCacheFlow, "cache-osdu/logcurvetype-alias-cache.yaml");
        var read = Assert.Single(CacheLineage.Describe(flow).Datasets, d => d.Relation == LineageRelation.Reads);
        Assert.Equal(("dev", "LogCurveType"), (read.Namespace, read.Name));

        var both = new DeliveryDocumentLoader().ParseCache(AliasCacheFlow.Replace("types:\n", """
            types:
              - table: OsduData.silver.CurveType
                name: LogCurveType
                key: Code
                fields: [LogCurveFamilyID, LogCurveMainFamilyID]

            """, StringComparison.Ordinal), "cache-osdu/logcurvetype-alias-cache.yaml");
        Assert.DoesNotContain(CacheLineage.Describe(both).Datasets, d => d.Relation == LineageRelation.Reads);
    }

    [Fact]
    public void The_mapping_builder_leaves_a_mapping_reading_alias_rows_to_its_file()
    {
        // The alias node redirects, which the builder leaves to the file, as every redirecting mapping.
        Assert.Contains("which the mapping builder does not lay out", Assert.Throws<FlowValidationException>(() => MappingBuilder.FromDefinition(Mapping())).Message, StringComparison.Ordinal);
    }
}
