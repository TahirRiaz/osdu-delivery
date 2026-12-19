using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Dimensions;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A dimension's lookups in datasets its records hold, built end to end (osdu/docs/reference/flow/dimension-lookups.md): the
/// records read whole from storage, since the search index leaves <c>data.ExtensionProperties</c> out; each element's and
/// each key's item found, its fields written to the dimension's table; and how each value was found, or why none was, kept
/// in the ledger beside it and read with the table's page, for a person to check. Every request is held to the pinned
/// search and storage contracts.
/// </summary>
[Collection(SqlServerSuite.Name)]
[Trait("Category", "Integration")]
public sealed class DimensionLookupRunTests : IDisposable
{
    private const string Head = """
        flowType: dimension
        name: lookup-dimensions
        partitions: [dev]
        source:
          endpoint: http://localhost
          aggregationSize: 50
        reliability: { retry: { attempts: 1, baseDelayMs: 1, maxDelayMs: 1 } }
        parallelism: { recordsAtOnce: 2 }

        """;

    private const string Dataset = "data.ExtensionProperties.CurveTypes";

    private readonly OsduTestDatabase _db = new();
    private readonly TestClock _clock = new();
    private readonly FakeDimensionPlatform _platform = new() { AggregationSize = 50, IndexLeavesOutExtensionProperties = true };

    public void Dispose()
    {
        _db.Dispose();
        _platform.Dispose();
    }

    private (DimensionRunner Runner, OsduLedger Ledger, DimensionFlowDefinition Flow) Runner(string yaml)
    {
        var ledger = _db.Ledger(_clock);
        var engine = Samples.Engine(ledger, _clock);
        var flow = new DeliveryDocumentLoader().ParseDimension(Head + yaml, "flows/lookups.yaml").ForPartition("dev");
        return (new DimensionRunner(engine, flow, new Dictionary<string, string>(), Samples.Logger<DimensionRunner>(), _platform, allowLoopback: true), ledger, flow);
    }

    private async Task<List<string>> SqlAsync(string sql)
    {
        await using var connection = new SqlConnection(_db.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i)
                ? "(null)"
                : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return rows;
    }

    /// <summary>A well log whose curves name their mnemonics, and whose extension properties hold its curve types, one per alias.</summary>
    private void Log(string name, string[] mnemonics, params JsonObject[] curveTypes)
        => _platform.Add($"dev:work-product-component--WellLog:{name}", "osdu:wks:work-product-component--WellLog:1.4.0", new JsonObject
        {
            ["Name"] = name,
            ["Curves"] = new JsonArray(mnemonics.Select(m => (JsonNode?)new JsonObject { ["Mnemonic"] = m }).ToArray()),
            ["ExtensionProperties"] = new JsonObject
            {
                ["AliasSet"] = "Composite_Interpreted",
                ["CurveTypes"] = new JsonArray(curveTypes.Select(c => (JsonNode?)c).ToArray()),
            },
        });

    private static JsonObject CurveType(string alias, string set, string code, string? family = null, string? replacedBy = null)
    {
        var item = new JsonObject { ["AliasName"] = alias, ["AliasSetID"] = $"dev:reference-data--AliasNameType:{set}:", ["Code"] = code };
        if (family is not null)
        {
            item["Family"] = new JsonObject { ["Name"] = family };
        }

        if (replacedBy is not null)
        {
            item["ReplacedBy"] = replacedBy;
        }

        return item;
    }

    private static string Curves(bool fetchRecords) => $$"""
        dimensions:
          - name: LookedUpCurve
            kind: "osdu:wks:work-product-component--WellLog:*"
            path: id
            label: data.Name
            fetchRecords: {{(fetchRecords ? "true" : "false")}}
            columns: { key: WellLogID, value: WellLogName }
            elements:
              path: data.Curves
              lookups:
                curveType:
                  in: data.ExtensionProperties.CurveTypes
                  findBy:
                    - AliasName = Mnemonic and AliasSetID = $record.data.ExtensionProperties.AliasSet
                    - AliasName = Mnemonic
                  redirect: Code = ReplacedBy
              fields:
                Mnemonic: Mnemonic
                CurveType: { lookup: curveType, read: Code }
                Family: { lookup: curveType, read: Family.Name }

        """;

    [Fact]
    public async Task Each_curve_row_carries_what_its_log_s_dataset_says_of_it_and_how_it_was_found()
    {
        Log("LOG-1", ["GR", "DT", "XX"],
            CurveType("GR", "Image_Interpreted", "Acme-IMG_GR", "Image"),
            CurveType("GR", "Composite_Interpreted", "Acme-GR_OLD", replacedBy: "Acme-GR"),
            CurveType("GR_NEW", "Composite_Interpreted", "Acme-GR", "Gamma Ray"),
            CurveType("DT", "Other", "Acme-DT", "Sonic"));
        var (runner, ledger, flow) = Runner(Curves(fetchRecords: true));

        var outcome = await runner.BuildAsync([], Guid.NewGuid(), "tests", CancellationToken.None);

        Assert.Equal((1, 0), (outcome.Built, outcome.Failed));
        // GR is found in the log's alias set and redirected to the curve type to use; DT by its name alone; XX by neither.
        Assert.Equal(
            ["1|GR|Acme-GR|Gamma Ray", "2|DT|Acme-DT|Sonic", "3|XX|(null)|(null)"],
            await SqlAsync("SELECT [element], [Mnemonic], [CurveType], [Family] FROM [osdu].[dim_LookedUpCurve] ORDER BY [element];"));

        // Beside each value the ledger keeps how its item was found, and why for a field with none.
        var curves = (await ledger.Dimensions.FindAsync(flow.LedgerId, "LookedUpCurve"))!;
        var gr = $"item 2 of {Dataset}, by line 1 (AliasName 'GR' and AliasSetID 'Composite_Interpreted'), exactly, redirected to item 3";
        var dt = $"no item meets line 1 (AliasName 'DT' and AliasSetID 'Composite_Interpreted'); item 4 of {Dataset}, by line 2 (AliasName 'DT'), exactly";
        var xx = $"no item of {Dataset} is found: no item meets line 1 (AliasName 'XX' and AliasSetID 'Composite_Interpreted'); no item meets line 2 (AliasName 'XX')";
        Assert.Equal(
            [$"1|CurveType|Acme-GR|{gr}", $"1|Family|Gamma Ray|{gr}", "1|Mnemonic|GR|(null)", $"2|CurveType|Acme-DT|{dt}", $"2|Family|Sonic|{dt}", "2|Mnemonic|DT|(null)",
                $"3|CurveType|(null)|{xx}", $"3|Family|(null)|{xx}", "3|Mnemonic|XX|(null)"],
            await SqlAsync(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"""
                SELECT e.[Seq], n.[Name], e.[Value], e.[How]
                FROM [osdu].[DimensionElement] AS e
                INNER JOIN [osdu].[DimensionAttributeName] AS n ON n.[PartitionId] = e.[PartitionId] AND n.[AttributeId] = e.[AttributeId]
                WHERE e.[DimensionId] = {curves.DimensionId}
                ORDER BY e.[Seq], n.[Name];
                """)));

        // The table's page reads each row's explanations with its values, a field read at a path explaining nothing.
        var page = await DimensionTable.ReadAsync(ledger.Dimensions, curves, new DimensionTableQuery(OrderBy: "Mnemonic"), CancellationToken.None);
        Assert.Equal(["Mnemonic", "CurveType", "Family"], page.Attributes);
        Assert.Equal(
            [(2, (string?)null, dt, dt), (1, null, gr, gr), (3, null, xx, xx)],
            page.Rows.Select(r => (r.Element!.Value, r.Hows![0], r.Hows[1], r.Hows[2])).ToList());

        // The records were found by the search and read whole from storage, each as its contract says.
        Assert.Contains(_platform.Calls, c => c.Uri.AbsolutePath.EndsWith("/api/storage/v2/query/records", StringComparison.Ordinal));
        OsduContracts.AssertConform(_platform.Calls, null, OsduContracts.Search, OsduContracts.Storage);
    }

    [Fact]
    public async Task Without_whole_records_the_dataset_is_not_in_the_index_and_every_row_says_so()
    {
        Log("LOG-1", ["GR"], CurveType("GR", "Composite_Interpreted", "Acme-GR", "Gamma Ray"));
        var (runner, ledger, flow) = Runner(Curves(fetchRecords: false));

        await runner.BuildAsync([], Guid.NewGuid(), "tests", CancellationToken.None);

        Assert.Equal(["1|GR|(null)"], await SqlAsync("SELECT [element], [Mnemonic], [CurveType] FROM [osdu].[dim_LookedUpCurve];"));
        var curves = (await ledger.Dimensions.FindAsync(flow.LedgerId, "LookedUpCurve"))!;
        var page = await DimensionTable.ReadAsync(ledger.Dimensions, curves, new DimensionTableQuery(), CancellationToken.None);
        Assert.Equal($"the record holds nothing at {Dataset}", Assert.Single(page.Rows).Hows![1]);
        Assert.DoesNotContain(_platform.Calls, c => c.Uri.AbsolutePath.Contains("/api/storage/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_key_attribute_reads_the_item_of_its_record_s_dataset_and_a_key_given_none_keeps_why()
    {
        foreach (var (name, codes) in new[] { ("W1", new[] { ("SourceB", "B1"), ("sourcea", "A1") }), ("W2", new[] { ("SourceB", "B2") }) })
        {
            _platform.Add($"dev:master-data--Wellbore:{name}", "osdu:wks:master-data--Wellbore:1.0.0", new JsonObject
            {
                ["FacilityName"] = name,
                ["ExtensionProperties"] = new JsonObject
                {
                    ["Codes"] = new JsonArray(codes.Select(c => (JsonNode?)new JsonObject { ["System"] = c.Item1, ["Code"] = c.Item2 }).ToArray()),
                },
            });
        }

        var (runner, ledger, flow) = Runner("""
            dimensions:
              - name: LookedUpWellbore
                kind: "osdu:wks:master-data--Wellbore:*"
                path: id
                label: data.FacilityName
                fetchRecords: true
                unlabelled: Not specified
                columns: { key: WellboreID, value: WellboreName }
                lookups:
                  code:
                    in: data.ExtensionProperties.Codes
                    findBy: System = 'SourceA'
                attributes:
                  SourceCode: { lookup: code, read: Code }

            """);

        var outcome = await runner.BuildAsync([], Guid.NewGuid(), "tests", CancellationToken.None);

        Assert.Equal((1, 0), (outcome.Built, outcome.Failed));
        Assert.Equal(["W1|A1", "W2|Not specified"], await SqlAsync("SELECT [WellboreName], [SourceCode] FROM [osdu].[dim_LookedUpWellbore] ORDER BY [WellboreName];"));

        // The value read keeps the record it was read in and how; the value a key holding none is given keeps why.
        var wellbores = (await ledger.Dimensions.FindAsync(flow.LedgerId, "LookedUpWellbore"))!;
        var keys = await ledger.Dimensions.ListValuesAsync(wellbores.DimensionId, new DimensionValueQuery(null, null, false, false, null, 10));
        Assert.Equal(
            [
                ("A1", (string?)"dev:master-data--Wellbore:W1", (string?)"item 2 of data.ExtensionProperties.Codes, by line 1 (System 'SourceA'), once case is ignored"),
                ("Not specified", null, "no item of data.ExtensionProperties.Codes is found: no item meets line 1 (System 'SourceA')"),
            ],
            keys.OrderBy(k => k.Original, StringComparer.Ordinal).Select(k => Assert.Single(k.Attributes!)).Select(a => (a.Value, a.From, a.How)).ToList());
        Assert.Contains(outcome.Dimensions.Single().Notes, note => note.Contains("1 key(s) have no SourceCode, since no item of data.ExtensionProperties.Codes meets a line", StringComparison.Ordinal));
        OsduContracts.AssertConform(_platform.Calls, null, OsduContracts.Search, OsduContracts.Storage);
    }
}
