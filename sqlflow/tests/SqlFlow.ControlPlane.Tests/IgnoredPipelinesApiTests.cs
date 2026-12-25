using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Catalog;
using SqlFlow.ControlPlane.Api;
using SqlFlow.Core.Identity;
using Xunit;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// A control plane whose environment asks its flows to have reached a lifecycle: its managed sync and its local-path sync
/// ignore the ones that have not, the repository says which lifecycle it takes and how many it ignored,
/// <c>GET /api/v1/repos/{id}/ignored-pipelines</c> lists them, and a lifecycle setting that is none refuses both syncs
/// with a message naming it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class IgnoredPipelinesApiTests
{
    private static string Flow(string name, string lifecycle) => $$"""
        name: {{name}}
        mode: manual
        lifecycle: {{lifecycle}}
        source:
          type: csv
          location: ./data.csv
        target:
          connection: ${env:SQLFLOW_NOT_SET_HERE}
          schema: dbo
          table: {{name}}
        """;

    [SkippableFact]
    public async Task ProductionsManagedSync_IgnoresAFlowThatHasNotReachedIt_AndTheRepositoryListsIt()
    {
        var cs = CatalogTestDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await using var factory = new ControlPlaneAppFactory().WithCatalog(cs)
            .WithSetting("ControlPlane:Worker:Enabled", "false")
            .WithSetting("ControlPlane:Environments:Current", "prod");
        using var client = factory.CreateClient();
        var token = await AiContextTestKit.IssueTokenAsync(client, ["read", "operate", "admin"]);
        // The estate's own flow, land, names no lifecycle: it is development, like early, which says so.
        await using var estate = TriggerEstate.Seed(cs, "src_gate", [new("land", "nightly")]);
        estate.Commit("live.flow.yaml", Flow("live", "prod"));
        estate.Commit("lab/early.flow.yaml", Flow("early", "dev"));
        estate.Commit("lab/tried.flow.yaml", Flow("tried", "test"));

        var source = await estate.RegisterAsync(client, token);

        Assert.Null(source.LastError);
        var repo = await TriggerEstate.Get<RepoDto>(client, token, $"/api/v1/repos/{estate.RepoId:D}");
        Assert.Equal(("production", 3), (repo.RequiredLifecycle, repo.IgnoredPipelines));
        var listed = await TriggerEstate.Get<PagedResult<RepoDto>>(client, token, "/api/v1/repos?pageSize=200");
        Assert.Equal(repo, listed.Items.Single(r => r.Id == estate.RepoId));

        var ignored = await TriggerEstate.Get<PagedResult<IgnoredPipelineDto>>(client, token, $"/api/v1/repos/{estate.RepoId:D}/ignored-pipelines");
        Assert.Equal(3, ignored.Total);
        Assert.Collection(
            ignored.Items,
            early => Assert.Equal(("early", "file", "lab/early.flow.yaml", "development"), (early.Name, early.Kind, early.RelativePath, early.Lifecycle)),
            land => Assert.Equal(("land", "development"), (land.Name, land.Lifecycle)),
            tried => Assert.Equal(("tried", "test"), (tried.Name, tried.Lifecycle)));
        var second = await TriggerEstate.Get<PagedResult<IgnoredPipelineDto>>(client, token, $"/api/v1/repos/{estate.RepoId:D}/ignored-pipelines?page=2&pageSize=1");
        Assert.Equal((3L, "land"), (second.Total, Assert.Single(second.Items).Name));
        var taken = await estate.WithCatalogAsync(db => db.Pipelines.AsNoTracking()
            .Where(p => p.RepoId == estate.RepoId).Select(p => p.Name).ToListAsync());
        Assert.Equal(["live"], taken);

        var said = await estate.WithCatalogAsync(db => db.ActivityEvents.AsNoTracking()
            .Where(e => e.Kind == ActivityKinds.RepoSync && e.SubjectKey == estate.SourceId.ToString())
            .Select(e => e.Message).ToListAsync());
        Assert.Contains(said, m => m.StartsWith("Ignored: 3 pipeline(s) that have not reached production", StringComparison.Ordinal));

        using var missing = await TriggerEstate.Send(client, token, HttpMethod.Get, $"/api/v1/repos/{Guid.NewGuid():D}/ignored-pipelines");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [SkippableTheory]
    [InlineData("test", 1)]
    [InlineData("staging", null)]
    public async Task TheLocalPathSync_TakesWhatItsEnvironmentAsksFor_AndRefusesOnALifecycleThatIsNone(string lifecycle, int? ignored)
    {
        var cs = CatalogTestDb.Require();
        await CatalogDatabase.MigrateAsync(cs);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var repoId = FlowIdentity.FromName("cp_gate_" + suffix);
        var root = Path.Combine(Path.GetTempPath(), "sqlflow_gate_" + suffix);
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "early.flow.yaml"), Flow("early_" + suffix, "development"));
        await File.WriteAllTextAsync(Path.Combine(root, "tried.flow.yaml"), Flow("tried_" + suffix, "test"));
        await using var factory = new ControlPlaneAppFactory().WithCatalog(cs)
            .WithSetting("ControlPlane:Environments:Current", "acceptance")
            .WithSetting("ControlPlane:Environments:Lifecycle", lifecycle);

        try
        {
            await using (var db = CatalogDatabase.Create(cs))
            {
                db.Repos.Add(new CatalogRepo { Id = repoId, Name = "cp_gate_" + suffix, RootPath = root, FirstSeenUtc = DateTime.UtcNow, LastSyncUtc = DateTime.UtcNow });
                await db.SaveChangesAsync();
            }

            using var client = factory.CreateClient();
            var token = await AiContextTestKit.IssueTokenAsync(client, ["read", "operate"]);
            using var response = await TriggerEstate.Send(client, token, HttpMethod.Post, $"/api/v1/repos/{repoId:D}/sync", new { });

            await using var after = CatalogDatabase.Create(cs);
            var pipelines = await after.Pipelines.AsNoTracking().Where(p => p.RepoId == repoId).Select(p => p.Name).ToListAsync();
            if (ignored is null)
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Contains("ControlPlane:Environments:Lifecycle", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                Assert.Empty(pipelines);
                Assert.Contains(factory.Logs, line => line.Contains("The repository syncs are refused", StringComparison.Ordinal));
                return;
            }

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await response.Content.ReadFromJsonAsync<RepoSyncResultDto>(TriggerEstate.Json);
            Assert.Equal((1, ignored.Value), (result!.PipelinesAdded, result.PipelinesIgnored));
            Assert.Equal(["tried_" + suffix], pipelines);
        }
        finally
        {
            await using (var db = CatalogDatabase.Create(cs))
            {
                await RepoStore.DeleteAsync(db, repoId);
            }

            Directory.Delete(root, recursive: true);
        }
    }
}
