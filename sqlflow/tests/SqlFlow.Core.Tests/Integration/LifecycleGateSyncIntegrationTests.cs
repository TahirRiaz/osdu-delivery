using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Catalog;
using SqlFlow.Core.Identity;
using SqlFlow.Core.Runs;
using Xunit;

namespace SqlFlow.Tests.Integration;

/// <summary>
/// One repository, synced into the catalog of an environment that asks its flows to have reached a lifecycle: the flows
/// that have not are listed as ignored rather than imported, one imported before is switched off with its history kept and
/// comes back when it is promoted, and a sync or a recorded run that knows no environment keeps to what the last one that
/// did asked for. Everything runs on contexts that do not track, as the control plane's do.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LifecycleGateSyncIntegrationTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 1, 6, 0, 0, DateTimeKind.Utc);

    private static readonly LifecycleGate Prod = new(FlowLifecycle.Production);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sqlflow_gate_" + Guid.NewGuid().ToString("N"));

    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];

    public LifecycleGateSyncIntegrationTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Repo => "gate_" + _suffix;

    private Guid RepoId => FlowIdentity.FromName(Repo);

    private string Flow(string name) => $"gate_{name}_{_suffix}";

    private string Write(string name, string? lifecycle, string folder = "flows")
    {
        var path = Path.Combine(_dir, folder, name + ".flow.yaml");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $$"""
            name: {{Flow(name)}}
            batch: nightly
            mode: manual
            {{(lifecycle is null ? "" : "lifecycle: " + lifecycle)}}
            source:
              type: csv
              location: ./{{name}}.csv
            target:
              connection: ${env:SQLFlowSinkConStr}
              schema: dbo
              table: {{Flow(name)}}
            """);
        return path;
    }

    private static CatalogDbContext NoTracking(string cs)
    {
        var db = CatalogDatabase.Create(cs);
        db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        return db;
    }

    private async Task<CatalogSyncResult> SyncAsync(
        string cs, LifecycleGate? gate, DateTime at, IReadOnlySet<string>? excluded = null, ICatalogSyncExtension? extension = null)
    {
        await using var db = NoTracking(cs);
        var sync = extension is null ? new CatalogSync() : new CatalogSync(SqlFlow.Yaml.YamlDocumentLoader.CreateDefault(), [extension]);
        return await sync.SyncAsync(db, _dir, Repo, null, at, excludedFlowPaths: excluded, gate: gate);
    }

    private async Task<List<CatalogIgnoredPipeline>> IgnoredAsync(string cs)
    {
        await using var db = NoTracking(cs);
        return await db.IgnoredPipelines.Where(p => p.RepoId == RepoId).OrderBy(p => p.Name).ToListAsync();
    }

    private async Task<Dictionary<string, bool>> ActiveAsync(string cs)
    {
        await using var db = NoTracking(cs);
        return await db.Pipelines.Where(p => p.RepoId == RepoId).ToDictionaryAsync(p => p.Name, p => p.Active);
    }

    private async Task<string?> RequiredAsync(string cs)
    {
        await using var db = NoTracking(cs);
        return await db.Repos.Where(r => r.Id == RepoId).Select(r => r.RequiredLifecycle).SingleAsync();
    }

    private async Task<string> LifecycleOfAsync(string cs, string name)
    {
        var flow = Flow(name);
        await using var db = NoTracking(cs);
        return await db.Pipelines.Where(p => p.RepoId == RepoId && p.Name == flow).Select(p => p.Lifecycle).SingleAsync();
    }

    private async Task RemoveAsync(string cs)
    {
        await using var db = CatalogDatabase.Create(cs);
        await RepoStore.DeleteAsync(db, RepoId);
    }

    [SkippableFact]
    public async Task AFlowThatHasNotReachedTheLifecycle_IsListedAsIgnored_AndNeverImported()
    {
        var cs = IntegrationDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        Write("live", "prod");
        Write("tried", "test");
        Write("early", "dev", "lab");

        try
        {
            var first = await SyncAsync(cs, Prod, T0);

            Assert.Equal((1, 2, "production"), (first.PipelinesAdded, first.PipelinesIgnored, first.RequiredLifecycle));
            Assert.Equal([Flow("live")], (await ActiveAsync(cs)).Keys);
            Assert.Equal("production", await RequiredAsync(cs));
            Assert.Collection(
                await IgnoredAsync(cs),
                early => Assert.Equal(
                    (Flow("early"), "file", "nightly", "lab/early.flow.yaml", "development", T0),
                    (early.Name, early.Kind, early.Batch, early.RelativePath, early.Lifecycle, early.SinceUtc)),
                tried => Assert.Equal((Flow("tried"), "test"), (tried.Name, tried.Lifecycle)));

            // The list is rewritten by every sync, and keeps since when each flow has been ignored.
            Write("early", "test", "lab");
            Write("tried", "prod");
            var second = await SyncAsync(cs, Prod, T0.AddHours(1));

            Assert.Equal((1, 1), (second.PipelinesAdded, second.PipelinesIgnored));
            var left = Assert.Single(await IgnoredAsync(cs));
            Assert.Equal((Flow("early"), "test", T0), (left.Name, left.Lifecycle, left.SinceUtc));

            // The environment before production takes it from there on.
            var test = await SyncAsync(cs, new LifecycleGate(FlowLifecycle.Test), T0.AddHours(2));
            Assert.Equal((1, 0), (test.PipelinesAdded, test.PipelinesIgnored));
            Assert.Empty(await IgnoredAsync(cs));
            Assert.Equal("test", await RequiredAsync(cs));
        }
        finally
        {
            await RemoveAsync(cs);
        }

        Assert.Empty(await IgnoredAsync(cs));
    }

    [SkippableFact]
    public async Task AFlowThatNamesNoLifecycle_IsDevelopment_AndGoesNoFurtherUntilItsFileSaysSo()
    {
        var cs = IntegrationDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        Write("unsaid", null);

        try
        {
            foreach (var required in new[] { FlowLifecycle.Test, FlowLifecycle.Production })
            {
                Assert.Equal((0, 1), Counts(await SyncAsync(cs, new LifecycleGate(required), T0)));
                Assert.Equal((Flow("unsaid"), "development"), (await IgnoredAsync(cs)).Select(p => (p.Name, p.Lifecycle)).Single());
            }

            Assert.Equal((1, 0), Counts(await SyncAsync(cs, new LifecycleGate(FlowLifecycle.Development), T0.AddHours(1))));
            Assert.Equal("development", await LifecycleOfAsync(cs, "unsaid"));

            Write("unsaid", "production");
            Assert.Equal(0, (await SyncAsync(cs, Prod, T0.AddHours(2))).PipelinesIgnored);
            Assert.True((await ActiveAsync(cs))[Flow("unsaid")]);
        }
        finally
        {
            await RemoveAsync(cs);
        }

        static (int Added, int Ignored) Counts(CatalogSyncResult result) => (result.PipelinesAdded, result.PipelinesIgnored);
    }

    [SkippableFact]
    public async Task APipelineWhoseFileNobodyTouched_TakesTheLifecycleItsFileMeansNow()
    {
        // A catalog synced before a missing lifecycle meant development holds such a flow as production. Its file has not
        // changed, so nothing but the sync itself can put that right, and until it does the flow alerts as production.
        var cs = IntegrationDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        Write("unsaid", null);

        try
        {
            await SyncAsync(cs, LifecycleGate.Everything, T0);
            await using (var db = CatalogDatabase.Create(cs))
            {
                await db.Pipelines.Where(p => p.RepoId == RepoId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Lifecycle, PipelineLifecycles.Production));
            }

            var again = await SyncAsync(cs, LifecycleGate.Everything, T0.AddHours(1));

            Assert.Equal((0, 1), (again.PipelinesUpdated, again.PipelinesUnchanged));
            Assert.Equal("development", await LifecycleOfAsync(cs, "unsaid"));
        }
        finally
        {
            await RemoveAsync(cs);
        }
    }

    [SkippableFact]
    public async Task AFlowImportedBefore_IsSwitchedOffWhenIgnored_AndComesBackWhenPromoted()
    {
        var cs = IntegrationDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        Write("live", "production");
        var path = Write("moving", "production");

        try
        {
            Assert.Equal(2, (await SyncAsync(cs, Prod, T0)).PipelinesAdded);

            Write("moving", "development");
            var demoted = await SyncAsync(cs, Prod, T0.AddHours(1));
            Assert.Equal((1, 0, 1), (demoted.PipelinesDeactivated, demoted.PipelinesDeleted, demoted.PipelinesIgnored));
            var active = await ActiveAsync(cs);
            Assert.True(active[Flow("live")]);
            Assert.False(active[Flow("moving")]);

            // Moved while it is ignored: it is still the same flow, not one that left the repository.
            var elsewhere = Path.Combine(_dir, "lab");
            Directory.CreateDirectory(elsewhere);
            File.Move(path, Path.Combine(elsewhere, "moving.flow.yaml"));
            Assert.Equal(0, (await SyncAsync(cs, Prod, T0.AddHours(2))).PipelinesDeleted);
            Assert.False((await ActiveAsync(cs))[Flow("moving")]);

            Write("moving", "production", "lab");
            Assert.Equal(0, (await SyncAsync(cs, Prod, T0.AddHours(3))).PipelinesIgnored);
            Assert.True((await ActiveAsync(cs))[Flow("moving")]);
            await using var db = NoTracking(cs);
            Assert.Equal("production", await db.Pipelines.Where(p => p.RepoId == RepoId && p.Name == Flow("moving")).Select(p => p.Lifecycle).SingleAsync());
        }
        finally
        {
            await RemoveAsync(cs);
        }
    }

    [SkippableFact]
    public async Task ACallerThatKnowsNoEnvironment_KeepsToWhatTheLastOneAskedFor()
    {
        var cs = IntegrationDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        Write("live", "production");
        var early = Write("early", "development");

        try
        {
            await SyncAsync(cs, Prod, T0);

            // The command line's sync, and its write-back of a run made by hand: neither brings back what is ignored.
            var plain = await SyncAsync(cs, null, T0.AddHours(1));
            Assert.Equal((0, 1, "production"), (plain.PipelinesAdded, plain.PipelinesIgnored, plain.RequiredLifecycle));

            var runId = Guid.NewGuid();
            var runJson = Path.Combine(_dir, "run.json");
            await File.WriteAllTextAsync(runJson, RunJson(Flow("early"), runId, T0.AddHours(2)));
            await using (var db = NoTracking(cs))
            {
                var recorded = await new CatalogSync().RecordRunAsync(db, early, runJson, Repo, null, T0.AddHours(2));
                Assert.Equal((true, PipelineChange.None), (recorded.RunRecorded, recorded.PipelineChange));
                Assert.Contains(recorded.Warnings, w => w.Contains("lifecycle: development", StringComparison.Ordinal)
                    && w.Contains("from production on", StringComparison.Ordinal));
            }

            await using (var db = NoTracking(cs))
            {
                Assert.True(await db.Runs.AnyAsync(r => r.RunId == runId));
            }

            Assert.Equal([Flow("live")], (await ActiveAsync(cs)).Keys);

            // Asked for every flow, it takes every flow and forgets the lifecycle.
            var all = await SyncAsync(cs, LifecycleGate.Everything, T0.AddHours(3));
            Assert.Equal((1, 0, "development"), (all.PipelinesAdded, all.PipelinesIgnored, all.RequiredLifecycle));
            Assert.Null(await RequiredAsync(cs));
            Assert.Empty(all.Warnings);
        }
        finally
        {
            await RemoveAsync(cs);
        }
    }

    [SkippableFact]
    public async Task AFlowTheSourceLeavesOutByHand_IsNotListedAsIgnored_AndAModuleIsHandedEveryIgnoredDocument()
    {
        var cs = IntegrationDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        Write("live", "production");
        Write("early", "development");
        Write("left", "development");
        var module = new Listener();

        try
        {
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "flows/left.flow.yaml" };
            var result = await SyncAsync(cs, Prod, T0, excluded, module);

            Assert.Equal(1, result.PipelinesIgnored);
            Assert.Equal([Flow("early")], (await IgnoredAsync(cs)).Select(p => p.Name));
            Assert.Equal(["flows/early.flow.yaml", "flows/left.flow.yaml"], module.Ignored.Order(StringComparer.Ordinal));
        }
        finally
        {
            await RemoveAsync(cs);
        }
    }

    [SkippableFact]
    public async Task AnEnvironmentThatCannotSayItsLifecycle_TakesEveryFlow_AndSaysSoOnlyWhereItMatters()
    {
        var cs = IntegrationDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        var gate = LifecycleGate.Everything with { Doubt = "the environment does not say which it is." };
        Write("live", "production");

        try
        {
            Assert.Empty((await SyncAsync(cs, gate, T0)).Warnings);

            Write("early", "development");
            var result = await SyncAsync(cs, gate, T0.AddHours(1));
            Assert.Equal((1, 0), (result.PipelinesAdded, result.PipelinesIgnored));
            Assert.Equal(
                "1 flow(s) this sync takes have not reached production: the environment does not say which it is.",
                Assert.Single(result.Warnings));
        }
        finally
        {
            await RemoveAsync(cs);
        }
    }

    private static string RunJson(string flowName, Guid runId, DateTime writtenUtc) => $$"""
        {
          "schemaVersion": 1,
          "flowKind": "file",
          "flowName": "{{flowName}}",
          "runId": "{{runId}}",
          "success": true,
          "writtenUtc": "{{writtenUtc.ToString("O", CultureInfo.InvariantCulture)}}",
          "result": { "rowsLoaded": 5, "totalMs": 100.0 }
        }
        """;

    /// <summary>Keeps the documents it was handed as ignored.</summary>
    private sealed class Listener : ICatalogSyncExtension
    {
        public IReadOnlySet<string> Ignored { get; private set; } = new HashSet<string>();

        public Task<CatalogSyncExtensionResult> SyncAsync(
            CatalogDbContext context, Guid repoId, string root, IReadOnlySet<string> ignoredFlowPaths, DateTime nowUtc,
            ICollection<string> warnings, CancellationToken ct)
        {
            Ignored = ignoredFlowPaths;
            return Task.FromResult(CatalogSyncExtensionResult.Empty);
        }
    }
}
