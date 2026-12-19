using Microsoft.Data.SqlClient;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Snapshots;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Snapshots;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A table type's attributes captured from a real ingestion table on SQL Server (osdu/docs/reference/flow/cache-table-attributes.md):
/// the well log alias table, one row per alias, each live row given the id and family of the LogCurveType record its key names
/// in the partition's cache, and read again when a later version changes those records. Runs on the suites' test database
/// (<see cref="OsduTestServer"/>), in a schema of its own dropped afterwards.
/// </summary>
[Collection(SqlServerSuite.Name)]
[Trait("Category", "Integration")]
public sealed class SqlServerTableAttributeTests : IAsyncLifetime, IDisposable
{
    private const string Scope = "dev";
    private const string Composite = "Composite_Interpreted";
    private const string Cpi = "Image_GR_Interpreted";

    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
    private readonly string _root = Samples.NewTempDirectory();
    private readonly OsduTestDatabase _db = new();

    private string Schema => "la_" + _suffix;

    private string Variable => "SQLFLOW_ALIAS_DB_" + _suffix;

    private static string Database => new SqlConnectionStringBuilder(OsduTestServer.ConnectionString).InitialCatalog;

    private string Table => $"{Database}.{Schema}.CurveTypeAlias";

    public async Task InitializeAsync()
    {
        Environment.SetEnvironmentVariable(Variable, OsduTestServer.ConnectionString);
        await ExecuteAsync($"CREATE SCHEMA [{Schema}];");
        await ExecuteAsync($"""
            CREATE TABLE [{Schema}].[CurveTypeAlias] (
                RecId int IDENTITY(1, 1) NOT NULL,
                [key] nvarchar(100) NULL,
                AliasName nvarchar(100) NULL,
                AliasNameType nvarchar(200) NULL,
                RedirectAliasName nvarchar(100) NULL,
                RedirectAliasNameType nvarchar(200) NULL,
                DeletedDate_DW datetime2 NULL);
            INSERT INTO [{Schema}].[CurveTypeAlias] ([key], AliasName, AliasNameType, RedirectAliasName, RedirectAliasNameType, DeletedDate_DW) VALUES
                (N'Acme-GR', N'GR', N'{Composite}', N'', N'', NULL),
                (N'Acme-IMAGE_GR', N'GR1', N'{Cpi}', N'GR', N'{Composite}', NULL),
                (N'Acme-NEW', N'NEW', N'{Composite}', NULL, NULL, NULL),
                (N'Acme-GR', N'OLD', N'{Composite}', NULL, NULL, '2026-01-01'),
                (N'Acme-DT', N'', N'', NULL, NULL, NULL);
            """);
    }

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    public async Task DisposeAsync()
    {
        await ExecuteAsync($"DROP TABLE IF EXISTS [{Schema}].[CurveTypeAlias]; DROP SCHEMA IF EXISTS [{Schema}];");
        Environment.SetEnvironmentVariable(Variable, null);
    }

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(OsduTestServer.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The alias cache flow over the test's table, as <see cref="TableAttributeTests.AliasCacheFlow"/> declares it.</summary>
    private CacheDefinition Flow()
    {
        var path = Path.Combine(_root, "cache", "logcurvetype-alias-cache.yaml");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, TableAttributeTests.AliasCacheFlow
            .Replace("${env:INGESTION_DB}", "${env:" + Variable + "}", StringComparison.Ordinal)
            .Replace("OsduData.silver.CurveTypeAlias", Table, StringComparison.Ordinal));
        return new DeliveryDocumentLoader().LoadCache(path);
    }

    /// <summary>The partition's curve types, as the LogCurveType cache flow keeps them: id, code and family.</summary>
    private static ReferenceType Curves(string grFamily, bool withNew = false)
    {
        IEnumerable<(string Code, string Family)> types = [("Acme-GR", grFamily), ("Acme-IMAGE_GR", "Image%20Gamma"), ("Acme-DT", "Sonic")];
        if (withNew)
        {
            types = types.Append(("Acme-NEW", "New"));
        }

        return new ReferenceType("LogCurveType", "reference-data--LogCurveType", types.Select(t => ReferenceItem.FromText(
            $"dev:reference-data--LogCurveType:{t.Code}",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Code"] = t.Code,
                ["LogCurveFamilyID"] = $"dev:reference-data--LogCurveFamily:{t.Family}:",
                ["LogCurveMainFamilyID"] = "dev:reference-data--LogCurveMainFamily:Radioactivity:",
            })));
    }

    private static DateTimeOffset T(int minutes) => new DateTimeOffset(2026, 12, 19, 8, 0, 0, TimeSpan.Zero).AddMinutes(minutes);

    private static ReferenceItem Row(ReferenceType aliases, string name)
        => aliases.Items.Single(row => string.Equals(aliases.Value(row, "AliasName")?.Text ?? string.Empty, name, StringComparison.Ordinal));

    [Fact]
    public async Task Each_live_row_is_given_its_curve_types_values_and_a_version_changing_the_curve_types_reads_the_rows_again()
    {
        var store = _db.Caches();
        var capture = new CacheCapture(null, "tests", "tests");
        await store.MergeAsync(Scope, "logcurvetype-cache", [Curves("Gamma%20Ray")], capture, T(0));
        var engine = Samples.Engine(ledger: null, cache: store);

        var outcome = await new CacheRefresher(engine, Samples.Logger<CacheRefresher>())
            .RefreshAsync(Flow(), new Dictionary<string, string>(), Guid.NewGuid(), "tests", CancellationToken.None);

        // Four live rows, the deleted one left out, keyed by RecId; the row of a curve type without aliases is kept, and the
        // row of a curve type the cache does not hold is kept without its values.
        Assert.True(outcome.Written);
        var aliases = (await store.LoadAsync(Scope, outcome.Version))!.Type("LogCurveTypeAlias")!;
        Assert.Equal(4, aliases.Items.Count);
        Assert.DoesNotContain(aliases.Items, row => aliases.Value(row, "AliasName")?.Text == "OLD");
        Assert.Equal("dev:reference-data--LogCurveType:Acme-GR", aliases.Value(Row(aliases, "GR"), "LogCurveTypeID")!.Text);
        Assert.Equal("dev:reference-data--LogCurveFamily:Gamma%20Ray:", aliases.Value(Row(aliases, "GR"), "LogCurveFamilyID")!.Text);
        Assert.Equal("dev:reference-data--LogCurveType:Acme-DT", aliases.Value(Row(aliases, string.Empty), "LogCurveTypeID")!.Text);
        Assert.Null(aliases.Value(Row(aliases, "NEW"), "LogCurveTypeID"));
        Assert.Equal(
            new[] { "key", "AliasName", "AliasNameType", "RedirectAliasName", "RedirectAliasNameType", "LogCurveTypeID", "LogCurveFamilyID", "LogCurveMainFamilyID" }.Order(StringComparer.Ordinal),
            Assert.Single(outcome.Types).Fields.Where(f => f != "RecId").Order(StringComparer.Ordinal));

        // The curve types' own flow writes a version changing Acme-GR's family and bringing Acme-NEW in: the alias table,
        // as the partition declares it, is read again from its table and its rows follow.
        await _db.DeclareCacheAsync(Scope, "logcurvetype-alias-cache", "${env:" + Variable + "}", Flow().Types[0]);
        var write = await store.MergeAsync(Scope, "logcurvetype-cache", [Curves("Natural%20Gamma", withNew: true)], capture, T(1));
        var keeper = new CacheKeeper(engine, Samples.Logger<CacheKeeper>());
        var followed = await keeper.FollowAsync(
            Scope, await store.DeclarationAsync(Scope), write.Snapshot, CacheKeeper.Moved(write), [], null, "tests", "after the test's curve types moved", CancellationToken.None);

        Assert.NotNull(followed.Version);
        var after = (await store.LoadAsync(Scope, followed.Version!))!.Type("LogCurveTypeAlias")!;
        Assert.Equal("dev:reference-data--LogCurveFamily:Natural%20Gamma:", after.Value(Row(after, "GR"), "LogCurveFamilyID")!.Text);
        Assert.Equal("dev:reference-data--LogCurveType:Acme-NEW", after.Value(Row(after, "NEW"), "LogCurveTypeID")!.Text);

        // A version moving nothing the table reads reads nothing again; nor does a table the caller has just captured.
        var unread = await store.MergeAsync(Scope, "other-cache", [LookupCacheTests.Lookup("Other", "code", ("a", new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["value"] = "1" }))], capture, T(2));
        Assert.Null((await keeper.FollowAsync(Scope, await store.DeclarationAsync(Scope), unread.Snapshot, CacheKeeper.Moved(unread), [], null, "tests", "in the test", CancellationToken.None)).Version);
        var fresh = await store.MergeAsync(Scope, "logcurvetype-cache", [Curves("Gamma%20Ray", withNew: true)], capture, T(3));
        Assert.Null((await keeper.FollowAsync(Scope, await store.DeclarationAsync(Scope), fresh.Snapshot, CacheKeeper.Moved(fresh), ["LogCurveTypeAlias"], null, "tests", "in the test", CancellationToken.None)).Version);
    }
}
