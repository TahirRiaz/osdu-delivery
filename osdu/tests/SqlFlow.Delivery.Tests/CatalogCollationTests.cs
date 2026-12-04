using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Delivery.Data;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Engine.Dimensions;
using SqlFlow.Delivery.Engine.Worker;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// The ledger on a catalog whose collation is not <c>tempdb</c>'s (osdu/docs/reference/concepts/database.md, The
/// database's collation): an Azure SQL database created with a collation of its own, or a server whose databases were
/// created under another default. A temporary table's text column takes <c>tempdb</c>'s collation unless it names one, and
/// SQL Server refuses to compare it with a catalog column of another ("Cannot resolve the collation conflict"), so every
/// staging table the ledger writes names the collation of the columns it meets. The suites' own database takes the
/// server's collation, which is <c>tempdb</c>'s, so these tests build the module in the scratch database under a collation
/// other than <c>tempdb</c>'s and run what a delivery and a dimension build write there.
/// </summary>
[Collection(SqlServerSuite.Name)]
[Trait("Category", "Integration")]
public sealed class CatalogCollationTests : IDisposable
{
    /// <summary>Collations a server has whatever its own default: one of them always differs from <c>tempdb</c>'s.</summary>
    private static readonly string[] Candidates = ["Latin1_General_CI_AS", "SQL_Latin1_General_CP1_CI_AS"];

    private const string WellLog = Samples.WellLogKind;

    private const string Wellbore = Samples.WellboreKind;

    private readonly TestClock _clock = new();
    private readonly string _root = Samples.NewTempDirectory();

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A file still open on a slow agent; the temp directory is the agent's to clear.
        }
    }

    [Fact]
    public async Task A_delivery_in_steps_stages_lands_and_undoes_its_records_on_a_catalog_whose_collation_is_not_tempdbs()
    {
        await using var catalog = await CatalogAsync();
        var ledger = catalog.Ledger(_clock);
        var tables = await SampleEstate.BuildAsync(_root, Now.AddMinutes(-5), time: _clock);
        var route = new StagedRoute();
        var engine = Samples.Engine(ledger, _clock, sources: tables) with { Protocols = new FakeProtocolFactory(route) };
        using var runtime = await FlowRuntime.CreateAsync(engine, Samples.LocalFlow(_root), SampleEstate.Values);
        await ledger.RegisterAsync(runtime.Flow);
        runtime.Actor = "tests:collation";
        var keys = Enumerable.Range(0, SampleEstate.Logs().Count).Select(SampleEstate.Key).ToList();
        var held = keys[0];
        route.FailAt = (work, step) => work.Key == held && step == "commit" ? new RecordHeldException("the DDMS refused the bulk data: 422 reference curve does not cover the bulk") : null;

        var summary = await RunAsync(runtime, route, ledger);

        // Staged, leased and settled: every record but the held one lands, with the dataset its unit registered live.
        Assert.Equal((keys.Count - 1L, 1L), (summary.Delivered, summary.Held));
        var landed = Assert.Single(await ledger.RecordArtifactsAsync(runtime.Flow.Id, keys[1], 50));
        Assert.Equal((ArtifactRoles.Dataset, ArtifactStatus.Live), (landed.Role, landed.Status));

        // The held record's unit is undone, and the undo settles every artifact it created.
        var undone = await ledger.RecordArtifactsAsync(runtime.Flow.Id, held, 50);
        Assert.Equal([ArtifactRoles.Dataset, ArtifactRoles.Record, ArtifactRoles.Session], undone.OrderBy(a => a.ArtifactId).Select(a => a.Role));
        Assert.All(undone, a => Assert.Equal(ArtifactStatus.Removed, a.Status));
        Assert.Equal(ArtifactCounts.None, await ledger.ArtifactCountsAsync(runtime.Flow.Id));

        // A delivery of a record that holds a delivered version replaces its dataset, which it supersedes.
        var log = SampleWellLogs.Logs()[1];
        var moved = log.WithValues(log.Columns()[1], value => value is null ? null : value + 10);
        _clock.Advance(TimeSpan.FromMinutes(10));
        await SampleEstate.RewritePayloadAsync(_root, tables.Records[1], moved, Now);
        var again = await RunAsync(runtime, route, ledger, force: true);

        Assert.Equal(1, again.Delivered);
        var replaced = (await ledger.RecordArtifactsAsync(runtime.Flow.Id, keys[1], 50)).OrderBy(a => a.ArtifactId).ToList();
        Assert.Equal([ArtifactStatus.Superseded, ArtifactStatus.Live], replaced.Select(a => a.Status));
        Assert.Equal(landed.TargetId, replaced[0].TargetId);
    }

    [Fact]
    public async Task A_dimension_build_writes_and_rebuilds_its_values_on_a_catalog_whose_collation_is_not_tempdbs()
    {
        await using var catalog = await CatalogAsync();
        var ledger = catalog.Ledger(_clock);
        using var platform = new FakeDimensionPlatform { AggregationSize = 50 };
        platform.Add("dev:master-data--Wellbore:A", Wellbore, new JsonObject { ["FacilityName"] = "A/1-A" });
        platform.Add("dev:master-data--Wellbore:B", Wellbore, new JsonObject { ["FacilityName"] = "A/1-B" });
        foreach (var (log, wellbore, mnemonic) in new[] { ("1", "A", "gr "), ("2", "A", "GR"), ("3", "B", "DT"), ("4", "Z", "  ") })
        {
            platform.Add($"dev:work-product-component--WellLog:{log}", WellLog, new JsonObject
            {
                ["WellboreID"] = $"dev:master-data--Wellbore:{wellbore}:",
                ["Curves"] = new JsonArray(new JsonObject { ["Mnemonic"] = mnemonic }),
            });
        }

        var flow = new DeliveryDocumentLoader().ParseDimension("""
            flowType: dimension
            name: collation-dimensions
            partitions: [dev]
            source:
              endpoint: http://localhost
              aggregationSize: 50
            reliability: { retry: { attempts: 1, baseDelayMs: 1, maxDelayMs: 1 } }
            parallelism: { recordsAtOnce: 2 }
            dimensions:
              - name: Wellbore
                kind: "osdu:wks:work-product-component--WellLog:*"
                path: data.WellboreID
                label: data.FacilityName
              - name: CurveMnemonic
                kind: "osdu:wks:work-product-component--WellLog:*"
                path: data.Curves.Mnemonic
                clean: [trim, upper]
            """, "flows/collation-dimensions.yaml").ForPartition("dev");
        var runner = new DimensionRunner(Samples.Engine(ledger, _clock), flow, new Dictionary<string, string>(), Samples.Logger<DimensionRunner>(), platform, allowLoopback: true);

        var first = await runner.BuildAsync([], Guid.NewGuid(), "tests", CancellationToken.None);

        Assert.Equal((2, 0), (first.Built, first.Failed));
        Assert.All(first.Dimensions, d => Assert.Equal(DimensionRunStatus.Completed, d.Status));
        var mnemonics = (await ledger.Dimensions.FindAsync(flow.LedgerId, "CurveMnemonic"))!;
        var members = await ledger.Dimensions.ListMembersAsync(mnemonics.DimensionId, new DimensionMemberQuery(null, false, null, DimensionStore.MaxPage));
        Assert.Equal(["DT", "GR"], members.Select(m => m.Value).Order(StringComparer.Ordinal));

        // A second build reads a wellbore renamed, a log gone and one added: the merge compares what it read with what the
        // ledger holds, updates, removes and adds.
        platform.Records.RemoveAll(r => r["id"]!.GetValue<string>() is "dev:work-product-component--WellLog:3" or "dev:master-data--Wellbore:A");
        platform.Add("dev:master-data--Wellbore:A", Wellbore, new JsonObject { ["FacilityName"] = "A/1-A renamed" });
        platform.Add("dev:work-product-component--WellLog:5", WellLog, new JsonObject
        {
            ["WellboreID"] = "dev:master-data--Wellbore:B:",
            ["Curves"] = new JsonArray(new JsonObject { ["Mnemonic"] = "rhob" }),
        });
        var second = await runner.BuildAsync([], Guid.NewGuid(), "tests", CancellationToken.None);

        Assert.Equal((2, 0), (second.Built, second.Failed));
        var changes = second.Dimensions.Single(d => d.Dimension == "CurveMnemonic").Changes;
        Assert.Equal((1, 1), (changes.KeysAdded, changes.KeysRemoved));
        var wellbores = (await ledger.Dimensions.FindAsync(flow.LedgerId, "Wellbore"))!;
        var keys = await ledger.Dimensions.ListValuesAsync(wellbores.DimensionId, new DimensionValueQuery(null, null, false, false, null, 10));
        Assert.Equal("A/1-A renamed", keys.Single(k => k.Original == "dev:master-data--Wellbore:A:").Label);
    }

    /// <summary>The scratch database under a collation other than <c>tempdb</c>'s, the module migrated into it.</summary>
    private static async Task<ScratchCatalog> CatalogAsync()
    {
        var collation = await CollationOtherThanTempdbAsync();
        var scratch = await OsduScratchDatabase.CreateAsync(collation);
        try
        {
            await scratch.AllowSnapshotIsolationAsync();
            await using var db = new OsduDbContext(OsduDbContext.SqlServerOptions(scratch.ConnectionString));
            await db.Database.MigrateAsync();
            Assert.Equal(collation, await DatabaseCollationAsync(scratch.ConnectionString));
        }
        catch
        {
            await scratch.DisposeAsync();
            throw;
        }

        return new ScratchCatalog(scratch);
    }

    private static async Task<string> CollationOtherThanTempdbAsync()
    {
        await using var connection = new SqlConnection(OsduTestServer.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CONVERT(nvarchar(128), DATABASEPROPERTYEX(N'tempdb', 'Collation'));";
        var tempdb = (string)(await command.ExecuteScalarAsync())!;
        return Candidates.First(c => !string.Equals(c, tempdb, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<string> DatabaseCollationAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CONVERT(nvarchar(128), DATABASEPROPERTYEX(DB_NAME(), 'Collation'));";
        return (string)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>One run's planning and draining, as a deliver run does, with the worker over the staged route.</summary>
    private async Task<WorkerSummary> RunAsync(FlowRuntime runtime, StagedRoute route, OsduLedger ledger, bool force = false)
    {
        var intake = await runtime.Intake.IntakeAsync(runtime.Flow, runtime.Mapping, runtime.Parameters, runtime.Request, force);
        if (intake.NothingToDo)
        {
            return WorkerSummary.Empty;
        }

        var worker = new DeliveryWorker(
            ledger, runtime.Context.Payloads, runtime.Context.Stores, route, runtime.Flow, _clock,
            CompositeDeliveryListener.Empty, Samples.Logger<DeliveryWorker>(), "collation-worker") { MaxWait = null };
        var summary = await worker.DrainAsync(intake.Submission.SubmissionId);
        await runtime.Intake.CompleteAsync(intake.Submission.SubmissionId, runtime.Flow.Id);
        return summary;
    }

    /// <summary>The scratch database, with the ledger built over it.</summary>
    private sealed class ScratchCatalog(OsduScratchDatabase scratch) : IAsyncDisposable
    {
        public OsduLedger Ledger(TimeProvider clock) => new(() => new OsduDbContext(OsduDbContext.SqlServerOptions(scratch.ConnectionString)), clock);

        public ValueTask DisposeAsync() => scratch.DisposeAsync();
    }
}
