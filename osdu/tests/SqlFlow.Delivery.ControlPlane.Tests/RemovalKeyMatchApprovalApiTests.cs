using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Catalog;
using SqlFlow.ControlPlane.Api;
using SqlFlow.Core.Identity;
using SqlFlow.Core.Ingestion;
using SqlFlow.Delivery.ControlPlane;
using SqlFlow.Delivery.ControlPlane.Api;
using SqlFlow.Delivery.Data;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Tests;
using Xunit;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// A large removal of source rows let through with one approval (osdu/docs/reference/flow/removal-marks.md, Approving the rows a
/// key match held): the ingestion flow's key match withheld its marks, a removal of the marks alone read its note, and its guard
/// holds keys of its own. The delivery flow's card says so with what to approve, the approval of the key match's run names that
/// removal as what follows it, with a guard of exactly the rows shown plus what it holds, in its partition, and leaves out a
/// removal that reads current keys of its own and one that reads another table; and approving queues both as one group. The
/// ledger is seeded as a removal run writes it; nothing reaches an OSDU.
/// </summary>
[Trait("Category", "Integration")]
[Trait("Suite", "Removal")]
[Collection(SqlServerSuite.Name)]
public sealed class RemovalKeyMatchApprovalApiTests
{
    private const string Partition = TestLedgers.Partition;

    [Fact]
    public async Task One_approval_of_the_rows_a_key_match_held_lets_the_removal_that_reads_its_marks_through_and_the_card_says_so()
    {
        var cs = OsduTestServer.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await SampleEstate.MigrateModuleAsync(cs);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var ingName = "kma-ing-" + suffix;
        var deliveryName = "kma-delivery-" + suffix;
        var removalName = "kma-removal-" + suffix;
        var keyedName = "kma-keyed-" + suffix;
        var otherName = "kma-other-" + suffix;
        var repoId = FlowIdentity.FromName("repo/cp-kma-" + suffix);
        var deliveryPipeline = CatalogIdentity.Pipeline(repoId, deliveryName);
        var removalPipeline = CatalogIdentity.Pipeline(repoId, removalName);
        var flowId = FlowId.Of(deliveryName);
        var withheldRun = Guid.CreateVersion7();
        var now = new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);

        await SeedCatalogAsync(cs, repoId, suffix, ingName, deliveryName, removalName, keyedName, otherName, withheldRun, now);
        var ledger = new OsduLedger(() => SampleEstate.Context(cs));
        try
        {
            await ledger.RegisterAsync(flowId, Partition, deliveryName);
            await SeedInterfaceAsync(cs, repoId, deliveryName, flowId, now);

            // The removal of the marks alone read the key match's note on its last run, and its guard held 3 keys before.
            var note = new MatchKeyNote
            {
                Flow = ingName, RunId = withheldRun, AtUtc = now.AddMinutes(-20), Action = "tag", Reason = MatchKeyWithheldReasons.Threshold,
                CandidateRows = 21, TotalRows = 24, ThresholdPercent = 20,
            };
            var run = await ledger.StartRemovalRunAsync(flowId, new RemovalRunStart
            {
                FlowName = removalName, Entry = "wellbores", DeliveryFlow = deliveryName, Operation = DeliveryOperations.Remove,
                Actor = "schedule:welldb-removal", StartedUtc = now.AddMinutes(-10), GuardPercent = 20, KeyMatch = note,
            });
            await ledger.AddRemovalTallyAsync(flowId, run, new RemovalTally { Compared = 24, Detected = 3, AwaitingApproval = 3 });
            await ledger.CompleteRemovalRunAsync(flowId, run, SourceRemovals.Guarded, "3 key(s) found removed wait for an operator's approval", null, now.AddMinutes(-9));
            await SeedAwaitingAsync(cs, flowId, removalName, run, now);

            await using var factory = Factory(cs);
            using var client = factory.CreateClient();
            var operate = await TokenAsync(client, ["read", "operate"]);

            // The Delivery page's card: what the flow's removals wait on, and what to approve, without opening a tab.
            var counts = await JsonAsync(client, operate, HttpMethod.Get, $"/api/v1/delivery/flows/stats?partition={Partition}");
            var card = Assert.Single(counts.EnumerateArray().ToList(), c => c.GetProperty("pipelineId").GetGuid() == deliveryPipeline).GetProperty("stats");
            var removals = card.GetProperty("removals");
            Assert.Equal(3L, removals.GetProperty("awaiting").GetInt64());
            Assert.Equal((removalPipeline, removalName, "wellbores", Partition), (
                removals.GetProperty("held").GetProperty("pipelineId").GetGuid(), removals.GetProperty("held").GetProperty("flow").GetString(),
                removals.GetProperty("held").GetProperty("entry").GetString(), removals.GetProperty("held").GetProperty("partition").GetString()));
            Assert.Equal((ingName, withheldRun, 21L, 24L, "threshold"), (
                removals.GetProperty("keyMatch").GetProperty("flow").GetString(), removals.GetProperty("keyMatch").GetProperty("runId").GetGuid(),
                removals.GetProperty("keyMatch").GetProperty("withheld").GetInt64(), removals.GetProperty("keyMatch").GetProperty("rows").GetInt64(),
                removals.GetProperty("keyMatch").GetProperty("reason").GetString()));
            Assert.Contains("approve them (Approve removals, on the delivery flow's Delivery tab", removals.GetProperty("keyMatch").GetProperty("message").GetString(), StringComparison.Ordinal);
            Assert.Equal(removalName, removals.GetProperty("keyMatchRemoval").GetProperty("flow").GetString());

            // The approval of the key match's run: the removal of the marks alone follows it, in its partition, with a guard of
            // the rows shown and the keys it holds; the removal with keys of its own and the one of another table do not.
            var plan = await JsonAsync(client, operate, HttpMethod.Get, $"/api/v1/runs/{withheldRun:D}/key-match-approval");
            Assert.True(plan.GetProperty("approvable").GetBoolean(), plan.ToString());
            Assert.Equal((21L, "[OsduData].[arc].[Wellbore]", Partition), (plan.GetProperty("rows").GetInt64(), plan.GetProperty("target").GetString(), plan.GetProperty("confirm").GetString()));
            var follower = Assert.Single(plan.GetProperty("followers").EnumerateArray().ToList());
            Assert.Equal((removalName, RemovalFlowDefinition.FlowTypeName, 24L, Partition), (
                follower.GetProperty("flowName").GetString(), follower.GetProperty("flowKind").GetString(), follower.GetProperty("bound").GetInt64(),
                follower.GetProperty("confirm").GetString()));
            var does = follower.GetProperty("does").GetString();
            Assert.Contains($"out of OSDU in partition {Partition} (removal wellbores), with the 3 key(s) its earlier runs hold for approval", does, StringComparison.Ordinal);
            Assert.Contains("at most 24 key(s) under your name", does, StringComparison.Ordinal);

            // Approving what was shown queues the ingestion flow, then the removal with that guard, as one group.
            var accepted = await JsonAsync(client, operate, HttpMethod.Post, $"/api/v1/runs/{withheldRun:D}/key-match-approval",
                JsonSerializer.Serialize(new { expected = 21, followers = new Dictionary<string, long> { [removalName] = 24 }, confirm = Partition }), HttpStatusCode.Accepted);
            var groupId = accepted.GetProperty("groupId").GetGuid();
            await using (var db = CatalogDatabase.Create(cs))
            {
                var members = await db.Runs.AsNoTracking().Where(r => r.GroupId == groupId).OrderBy(r => r.GroupWave).ToListAsync();
                Assert.Equal([ingName, removalName], members.Select(m => m.FlowName).ToArray());
                Assert.Equal((0, 100, 21L), (members[0].GroupWave, members[0].MatchKeysThresholdPercent, members[0].MatchKeysThresholdRows));
                Assert.Equal((1, DeliveryOperations.Remove), (members[1].GroupWave, members[1].Operation));
                var payload = DeliveryRunPayload.Parse(members[1].Payload);
                Assert.Equal(["wellbores"], payload.Entries);
                Assert.Equal((100, 24L), (payload.GuardPercent, payload.GuardRecords));
                Assert.Null(payload.Approve);
                Assert.Contains(Partition, members[1].ValuesJson, StringComparison.Ordinal);
            }
        }
        finally
        {
            await CleanAsync(cs, repoId, flowId);
        }
    }

    [Fact]
    public async Task Rows_the_key_match_already_marked_are_let_through_by_the_removal_alone_until_it_reads_them()
    {
        var cs = OsduTestServer.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await SampleEstate.MigrateModuleAsync(cs);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var ingName = "kmm-ing-" + suffix;
        var deliveryName = "kmm-delivery-" + suffix;
        var removalName = "kmm-removal-" + suffix;
        var repoId = FlowIdentity.FromName("repo/cp-kmm-" + suffix);
        var flowId = FlowId.Of(deliveryName);
        var withheldRun = Guid.CreateVersion7();
        var markingRun = Guid.CreateVersion7();
        var now = new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);

        await SeedCatalogAsync(cs, repoId, suffix, ingName, deliveryName, removalName, "kmm-keyed-" + suffix, "kmm-other-" + suffix, withheldRun, now);
        var ledger = new OsduLedger(() => SampleEstate.Context(cs));
        try
        {
            await ledger.RegisterAsync(flowId, Partition, deliveryName);
            await SeedInterfaceAsync(cs, repoId, deliveryName, flowId, now);

            // The removal read the note of the key match that held the rows; then a run of the flow given its own bound marked them.
            var note = new MatchKeyNote
            {
                Flow = ingName, RunId = withheldRun, AtUtc = now.AddMinutes(-20), Action = "tag", Reason = MatchKeyWithheldReasons.Threshold,
                CandidateRows = 21, TotalRows = 24, ThresholdPercent = 20,
            };
            var read = await ledger.StartRemovalRunAsync(flowId, new RemovalRunStart
            {
                FlowName = removalName, Entry = "wellbores", DeliveryFlow = deliveryName, Operation = DeliveryOperations.Remove,
                Actor = "schedule:welldb-removal", StartedUtc = now.AddMinutes(-10), GuardPercent = 20, KeyMatch = note,
            });
            await ledger.CompleteRemovalRunAsync(flowId, read, SourceRemovals.Completed, null, null, now.AddMinutes(-9));
            await using (var db = CatalogDatabase.Create(cs))
            {
                db.Runs.Add(new CatalogRun
                {
                    RunId = markingRun, PipelineId = CatalogIdentity.Pipeline(repoId, ingName), RepoId = repoId, FlowName = ingName, FlowKind = "ing",
                    Status = RunStatuses.Succeeded, Success = true, StartUtc = now.AddMinutes(-5), EndUtc = now.AddMinutes(-4), WrittenUtc = now.AddMinutes(-4),
                    MatchKeysThresholdPercent = 100, MatchKeysThresholdRows = 21,
                    MatchKeysJson = """
                        {"action":"tag","thresholdPercent":100,"flowThresholdPercent":20,"thresholdFromRun":true,"thresholdRows":21,"sourceKeys":3,
                         "totalRows":24,"candidateRows":21,"affectedRows":21,"resurrectedRows":0}
                        """,
                });
                await db.SaveChangesAsync();
            }

            await using var factory = Factory(cs);
            using var client = factory.CreateClient();
            var operate = await TokenAsync(client, ["read", "operate"]);

            // The card still names the run that held the rows; the approval stands on the one that marked them, and lets them through
            // the removal alone, which has not read them since.
            var plan = await JsonAsync(client, operate, HttpMethod.Get, $"/api/v1/runs/{withheldRun:D}/key-match-approval");
            Assert.True(plan.GetProperty("approvable").GetBoolean(), plan.ToString());
            Assert.True(plan.GetProperty("marked").GetBoolean());
            Assert.Equal((markingRun, 21L), (plan.GetProperty("laterRunId").GetGuid(), plan.GetProperty("rows").GetInt64()));
            var follower = Assert.Single(plan.GetProperty("followers").EnumerateArray().ToList());
            Assert.Equal((removalName, 21L), (follower.GetProperty("flowName").GetString(), follower.GetProperty("bound").GetInt64()));
            Assert.Contains("Takes the records of the 21 row(s) the key match marked out of OSDU", follower.GetProperty("does").GetString(), StringComparison.Ordinal);

            var accepted = await JsonAsync(client, operate, HttpMethod.Post, $"/api/v1/runs/{withheldRun:D}/key-match-approval",
                JsonSerializer.Serialize(new { expected = 21, followers = new Dictionary<string, long> { [removalName] = 21 }, confirm = Partition }), HttpStatusCode.Accepted);
            var groupId = accepted.GetProperty("groupId").GetGuid();
            await using (var db = CatalogDatabase.Create(cs))
            {
                var member = await db.Runs.AsNoTracking().SingleAsync(r => r.GroupId == groupId);
                Assert.Equal((removalName, 0, DeliveryOperations.Remove), (member.FlowName, member.GroupWave, member.Operation));
                Assert.Equal((100, 21L), (DeliveryRunPayload.Parse(member.Payload).GuardPercent, DeliveryRunPayload.Parse(member.Payload).GuardRecords));

                // The queued removal ran; what is left of the plan is what follows from it, not from the marks.
                await db.Runs.Where(r => r.GroupId == groupId).ExecuteDeleteAsync();
                await db.RunGroups.Where(g => g.GroupId == groupId).ExecuteDeleteAsync();
            }

            // Once a remove run of the removal has compared since the rows were marked, nothing of them is left to follow with.
            var compared = await ledger.StartRemovalRunAsync(flowId, new RemovalRunStart
            {
                FlowName = removalName, Entry = "wellbores", DeliveryFlow = deliveryName, Operation = DeliveryOperations.Remove,
                Actor = "approval", StartedUtc = now.AddMinutes(-2), GuardPercent = 100,
            });
            await ledger.CompleteRemovalRunAsync(flowId, compared, SourceRemovals.Completed, null, null, now.AddMinutes(-1));
            var done = await JsonAsync(client, operate, HttpMethod.Get, $"/api/v1/runs/{withheldRun:D}/key-match-approval");
            Assert.False(done.GetProperty("approvable").GetBoolean());
            Assert.Contains("ran the key match and marked 21 row(s), so nothing waits for an approval", done.GetProperty("refusal").GetString(), StringComparison.Ordinal);
        }
        finally
        {
            await CleanAsync(cs, repoId, flowId);
        }
    }

    private static async Task SeedCatalogAsync(
        string cs, Guid repoId, string suffix, string ingName, string deliveryName, string removalName, string keyedName, string otherName, Guid withheldRun, DateTime now)
    {
        var ingYaml = $$"""
            flowType: ing
            name: {{ingName}}
            connections:
              osduData: ${env:OSDU_DATA_DB}
            source:
              server: osduData
              object: OsduData.pre.v_Wellbore
            target:
              server: osduData
              object: OsduData.arc.Wellbore
            load:
              keyColumns: [facility_name]
              matchKeysInSourceAndTarget: true
            matchKeys:
              action: tag
              thresholdPercent: 20
            """;
        var deliveryYaml = $$"""
            flowType: delivery
            name: {{deliveryName}}
            source:
              connection: ${env:OSDU_DATA_DB}
              record: { object: OsduData.arc.Wellbore, key: [facility_name] }
              work: ../.work/removals
            render:
              mapping: Wellbore@1.0.0
            target:
              endpoint: ${env:OSDU_URL}
              protocol: storage
              headers: { data-partition-id: {{Partition}} }
            """;
        var otherDeliveryYaml = deliveryYaml
            .Replace(deliveryName, "kma-logs-" + suffix, StringComparison.Ordinal)
            .Replace("OsduData.arc.Wellbore", "OsduData.arc.WellLog", StringComparison.Ordinal);
        string Removal(string name, string delivery, string keys) => $$"""
            flowType: removal
            name: {{name}}
            partitions: [{{Partition}}]
            removals:
              - name: wellbores
                flow: {{delivery}}{{keys}}
            """;

        await using var db = CatalogDatabase.Create(cs);
        db.Repos.Add(new CatalogRepo
        {
            Id = repoId, Name = "cp-kma-" + suffix, RemoteUrl = "https://example/cp-kma.git", RootPath = Path.GetTempPath(), FirstSeenUtc = now, LastSyncUtc = now,
        });
        db.Pipelines.Add(Pipeline(repoId, ingName, "ing", ingYaml, now));
        db.Pipelines.Add(Pipeline(repoId, deliveryName, "delivery", deliveryYaml, now));
        db.Pipelines.Add(Pipeline(repoId, "kma-logs-" + suffix, "delivery", otherDeliveryYaml, now));
        db.Pipelines.Add(Pipeline(repoId, removalName, RemovalFlowDefinition.FlowTypeName, Removal(removalName, deliveryName, string.Empty), now));
        db.Pipelines.Add(Pipeline(repoId, keyedName, RemovalFlowDefinition.FlowTypeName,
            Removal(keyedName, deliveryName, "\n    keys: { type: csv, location: ../keys/wellbores }"), now));
        db.Pipelines.Add(Pipeline(repoId, otherName, RemovalFlowDefinition.FlowTypeName, Removal(otherName, "kma-logs-" + suffix, string.Empty), now));
        db.Runs.Add(new CatalogRun
        {
            RunId = withheldRun, PipelineId = CatalogIdentity.Pipeline(repoId, ingName), RepoId = repoId, FlowName = ingName, FlowKind = "ing",
            Status = RunStatuses.Succeeded, Success = true, StartUtc = now.AddMinutes(-21), EndUtc = now.AddMinutes(-20), WrittenUtc = now.AddMinutes(-20),
            WarningCount = 1,
            // What its key match came to, as the catalog keeps it on an ingestion run's row from the run's run.json.
            MatchKeysJson = """
                {"action":"tag","thresholdPercent":20,"flowThresholdPercent":20,"thresholdFromRun":false,"sourceKeys":3,
                 "totalRows":24,"candidateRows":21,"affectedRows":0,"resurrectedRows":0,"withheld":"threshold"}
                """,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>The read model's row of the delivery flow, as a repository sync writes it: what a removal finds its ledger by.</summary>
    private static async Task SeedInterfaceAsync(string cs, Guid repoId, string deliveryName, Guid flowId, DateTime now)
    {
        await using var osdu = SampleEstate.Context(cs);
        osdu.DeliveryInterfaces.Add(new DeliveryInterface
        {
            Id = Guid.NewGuid(), RepoId = repoId, FlowName = deliveryName, Interface = string.Empty, Partition = string.Empty, TargetPartition = Partition,
            Ordinal = 0, LedgerFlowId = flowId, LedgerName = deliveryName, Route = "storage", MappingReference = "Wellbore@1.0.0",
            Kind = "osdu:wks:master-data--Wellbore:1.3.0", RecordObject = "OsduData.arc.Wellbore", RelativePath = "flows/" + deliveryName + ".yaml",
            Active = true, FirstSeenUtc = now, LastSeenUtc = now,
        });
        await osdu.SaveChangesAsync();
    }

    /// <summary>The 3 deletions the removal's guard held, as its comparison writes them.</summary>
    private static async Task SeedAwaitingAsync(string cs, Guid flowId, string removalName, long run, DateTime now)
    {
        await using var osdu = SampleEstate.Context(cs);
        var partitionId = await osdu.DeliveryLedgers.Where(l => l.FlowId == flowId).Select(l => l.PartitionId).SingleAsync();
        for (var i = 0; i < 3; i++)
        {
            var key = DeliveryKey.Derive("kma-tests", ["awaiting-" + i.ToString(CultureInfo.InvariantCulture)]);
            osdu.DeliveryRemovedKeys.Add(new DeliveryRemovedKey
            {
                PartitionId = partitionId, FlowId = flowId, DeliveryKey = key.Value, SourceKeyJson = "[\"" + key.Value.ToString("N") + "\"]", Reason = SourceRemovals.Marked,
                RemovedUtc = now.AddHours(-1), State = SourceRemovals.AwaitingApproval, RemovalFlow = removalName, Entry = "wellbores", DetectedRunId = run,
                CreatedUtc = now.AddMinutes(-9), UpdatedUtc = now.AddMinutes(-9),
            });
        }

        await osdu.SaveChangesAsync();
    }

    private static async Task CleanAsync(string cs, Guid repoId, Guid flowId)
    {
        await using (var osdu = SampleEstate.Context(cs))
        {
            await osdu.DeliveryRemovedKeys.Where(k => k.FlowId == flowId).ExecuteDeleteAsync();
            var runs = osdu.DeliveryRemovalRuns.Where(r => r.LedgerFlowId == flowId).Select(r => r.RemovalRunId);
            await osdu.DeliveryRemovalKeys.Where(k => runs.Contains(k.RemovalRunId)).ExecuteDeleteAsync();
            await osdu.DeliveryRemovalRuns.Where(r => r.LedgerFlowId == flowId).ExecuteDeleteAsync();
            await osdu.DeliveryRecords.Where(r => r.FlowId == flowId).ExecuteDeleteAsync();
            await osdu.DeliveryInterfaces.Where(i => i.RepoId == repoId).ExecuteDeleteAsync();
        }

        await using (var db = CatalogDatabase.Create(cs))
        {
            await db.Runs.Where(r => r.RepoId == repoId).ExecuteDeleteAsync();
            await db.RunGroups.Where(g => g.RepoId == repoId).ExecuteDeleteAsync();
            await db.Pipelines.Where(p => p.RepoId == repoId).ExecuteDeleteAsync();
            await db.Repos.Where(r => r.Id == repoId).ExecuteDeleteAsync();
        }
    }

    private static CatalogPipeline Pipeline(Guid repoId, string name, string kind, string yaml, DateTime now) => new()
    {
        Id = CatalogIdentity.Pipeline(repoId, name),
        RepoId = repoId,
        Name = name,
        Kind = kind,
        RelativePath = "flows/" + name + ".yaml",
        ContentHash = new string('0', 64),
        Yaml = yaml,
        DefinitionJson = string.Create(CultureInfo.InvariantCulture, $$"""{"name":"{{name}}","flowKind":"{{kind}}"}"""),
        Active = true,
        Wave = 0,
        FirstSeenUtc = now,
        LastSeenUtc = now,
    };

    private static ControlPlaneAppFactory Factory(string cs) => new ControlPlaneAppFactory()
        .WithCatalog(cs)
        .WithModules(new DeliveryControlPlaneModule())
        .WithSetting("ControlPlane:Worker:Enabled", "false")
        .WithSetting("Osdu:SchemaRepository:WarmOnStart", "false");

    private static async Task<JsonElement> JsonAsync(HttpClient client, string token, HttpMethod method, string path, string? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add(WorkbenchPartition.Header, Partition);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{method} {path} {body} answered {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task<string> TokenAsync(HttpClient client, string[] scopes)
    {
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/auth/token", UriKind.Relative),
            new TokenRequest(ControlPlaneAppFactory.BootstrapSecret, null, scopes));
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(token);
        return token.AccessToken;
    }
}
