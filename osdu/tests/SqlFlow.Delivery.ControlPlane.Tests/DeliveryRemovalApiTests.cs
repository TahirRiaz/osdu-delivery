using System.Diagnostics;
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
using SqlFlow.Delivery.ControlPlane;
using SqlFlow.Delivery.ControlPlane.Api;
using SqlFlow.Delivery.Data;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Tests;
using Xunit;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// Removal flows as the control plane serves them (osdu/docs/reference/concepts/api.md, Removal flows): the partition's
/// removal flows, one flow with each removal, its delivery ledger's deletions by state and its last run, the runs, a
/// delivery ledger's deletions a page at a time by key, the record's own deletion on its page, the approval of what a guard
/// held with every refusal it answers, and lifting deletions for one record and for many. The ledger is seeded as a removal
/// run writes it, under a delivery flow's ledger, so what the API is held to is what a run leaves; nothing reaches an OSDU.
/// </summary>
[Trait("Category", "Integration")]
[Trait("Suite", "Removal")]
[Collection(SqlServerSuite.Name)]
public sealed class DeliveryRemovalApiTests
{
    private const string Partition = TestLedgers.Partition;

    [Fact]
    public async Task A_removal_flow_its_runs_its_deletions_their_approval_and_their_lift_are_served_in_its_partition()
    {
        var cs = OsduTestServer.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await SampleEstate.MigrateModuleAsync(cs);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var deliveryName = "api-removal-delivery-" + suffix;
        var removalName = "api-removal-" + suffix;
        var repoId = FlowIdentity.FromName("repo/cp-removals-" + suffix);
        var deliveryPipeline = CatalogIdentity.Pipeline(repoId, deliveryName);
        var removalPipeline = CatalogIdentity.Pipeline(repoId, removalName);
        var flowId = FlowId.Of(deliveryName);
        var now = new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        var removalYaml = $$"""
            flowType: removal
            name: {{removalName}}
            description: The wellbores the source no longer holds.
            partitions: [{{Partition}}]
            guard: { maxPercent: 10, maxRecords: 500 }
            removals:
              - name: wellbores
                flow: {{deliveryName}}
                keys: { type: csv, location: ../keys/wellbores }
                removed:
                  connection: ${env:WELLDB_SOURCE_DB}
                  object: WellDB.dbo.DeletedWellbore
                  removedAt: { name: deleted_at }
            """;

        await SeedCatalogAsync(cs, repoId, deliveryPipeline, deliveryName, removalPipeline, removalName, removalYaml, now);
        var ledger = new OsduLedger(() => SampleEstate.Context(cs));
        try
        {
            await ledger.RegisterAsync(flowId, Partition, deliveryName);
            await SeedInterfaceAsync(cs, repoId, deliveryName, flowId, now);

            // Two records delivered, one the removal took out: it is deleted, and its key is removed.
            var live = await DeliveredAsync(cs, ledger, flowId, $"WB-{suffix}-live");
            var held = await DeliveredAsync(cs, ledger, flowId, $"WB-{suffix}-held");
            var gone = await DeliveredAsync(cs, ledger, flowId, $"WB-{suffix}-gone");
            await ledger.MarkRemovedAsync(flowId, [gone], RemovalScope.Record, "removal", now, deliverAgain: false);

            // A run whose guard held what it found, and the deletions it left: 3 waiting for approval (the held record's key
            // among them), 2 pending, and 250 removed (the gone record's key among them).
            var run = await ledger.StartRemovalRunAsync(flowId, new RemovalRunStart
            {
                FlowName = removalName, Entry = "wellbores", DeliveryFlow = deliveryName, Operation = DeliveryOperations.Remove,
                Actor = "schedule:welldb-removal", StartedUtc = now.AddMinutes(-10), GuardPercent = 10, GuardRecords = 500,
            });
            await ledger.AddRemovalTallyAsync(flowId, run, new RemovalTally { SourceKeys = 2200, Compared = 2455, Detected = 3, AwaitingApproval = 3 });
            await ledger.CompleteRemovalRunAsync(flowId, run, SourceRemovals.Guarded, "3 key(s) found removed wait for an operator's approval", null, now.AddMinutes(-9));
            var keys = await SeedDeletionsAsync(cs, flowId, removalName, run, held, gone, now);

            await using var factory = Factory(cs);
            using var client = factory.CreateClient();
            var reader = await TokenAsync(client, ["read"]);
            var operate = await TokenAsync(client, ["operate"]);

            // Every removal flow of the partition, as the workbench reads it: this one with its removal's ledger and deletions.
            var all = await ReadAsync(client, reader, "/api/v1/delivery/removals", Partition);
            var listed = Assert.Single(all.EnumerateArray().ToList(), f => f.GetProperty("name").GetString() == removalName);
            Assert.Equal((removalPipeline, Partition, 10, 500L), (listed.GetProperty("pipelineId").GetGuid(), listed.GetProperty("partition").GetString(), listed.GetProperty("guardPercent").GetInt32(), listed.GetProperty("guardRecords").GetInt64()));

            var flow = await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/flows/{removalPipeline:D}?partition={Partition}");
            Assert.Equal("The wellbores the source no longer holds.", flow.GetProperty("description").GetString());
            var removal = Assert.Single(flow.GetProperty("removals").EnumerateArray().ToList());
            Assert.Equal(("wellbores", deliveryName, flowId, deliveryPipeline, 3L), (
                removal.GetProperty("name").GetString(), removal.GetProperty("flow").GetString(), removal.GetProperty("ledgerFlowId").GetGuid(),
                removal.GetProperty("deliveryPipelineId").GetGuid(), removal.GetProperty("awaitingApproval").GetInt64()));
            var deletions = removal.GetProperty("deletions");
            Assert.Equal((2L, 3L, 250L), (deletions.GetProperty(SourceRemovals.Pending).GetInt64(), deletions.GetProperty(SourceRemovals.AwaitingApproval).GetInt64(), deletions.GetProperty(SourceRemovals.Done).GetInt64()));
            Assert.Equal(("files", "csv", "../keys/wellbores"), (removal.GetProperty("keys").GetProperty("reads").GetString(), removal.GetProperty("keys").GetProperty("type").GetString(), removal.GetProperty("keys").GetProperty("where").GetString()));
            Assert.Equal(("table", "mssql", "deleted_at"), (removal.GetProperty("removed").GetProperty("reads").GetString(), removal.GetProperty("removed").GetProperty("type").GetString(), removal.GetProperty("removed").GetProperty("removedAt").GetProperty("name").GetString()));
            Assert.False(removal.GetProperty("removed").TryGetProperty("connection", out _));
            Assert.Equal((run, SourceRemovals.Guarded, 3L), (removal.GetProperty("lastRun").GetProperty("removalRunId").GetInt64(), removal.GetProperty("lastRun").GetProperty("status").GetString(), removal.GetProperty("lastRun").GetProperty("tally").GetProperty("detected").GetInt64()));

            // A partition the flow does not remove in is answered with the flow as declared and why, not refused.
            var elsewhere = await ReadAsync(client, reader, $"/api/v1/delivery/removals/flows/{removalPipeline:D}", "test");
            Assert.Contains("does not remove in partition 'test'", elsewhere.GetProperty("problem").GetString(), StringComparison.Ordinal);
            Assert.False(Assert.Single(elsewhere.GetProperty("removals").EnumerateArray().ToList()).TryGetProperty("ledgerFlowId", out _));
            await StatusAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/flows/{deliveryPipeline:D}", HttpStatusCode.NotFound);

            // The runs, of the flow in the partition and of the ledger, and one by its number.
            var runs = await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/flows/{removalPipeline:D}/runs?partition={Partition}&entry=wellbores");
            Assert.Equal(run, Assert.Single(runs.EnumerateArray().ToList()).GetProperty("removalRunId").GetInt64());
            await StatusAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/flows/{removalPipeline:D}/runs?partition={Partition}&entry=nope", HttpStatusCode.NotFound);
            Assert.Equal(run, Assert.Single((await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/ledgers/{flowId:D}/runs")).EnumerateArray().ToList()).GetProperty("removalRunId").GetInt64());
            var one = await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/{Partition}/runs/{run.ToString(CultureInfo.InvariantCulture)}");
            Assert.Equal((removalName, "wellbores", 2455L), (one.GetProperty("flowName").GetString(), one.GetProperty("entry").GetString(), one.GetProperty("tally").GetProperty("compared").GetInt64()));
            await StatusAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/{Partition}/runs/987654321", HttpStatusCode.NotFound);
            await StatusAsync(client, reader, HttpMethod.Get, "/api/v1/delivery/removals/not%20a%20partition/runs/1", HttpStatusCode.BadRequest);

            // The deletions a page at a time in key order: every page carries the counts, and the next key until the last.
            var seen = new List<Guid>();
            string? after = null;
            do
            {
                var page = await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/ledgers/{flowId:D}/keys?limit=100{(after is null ? string.Empty : "&after=" + after)}");
                Assert.Equal(250L, page.GetProperty("counts").GetProperty(SourceRemovals.Done).GetInt64());
                var items = page.GetProperty("keys").EnumerateArray().ToList();
                Assert.InRange(items.Count, 1, 100);
                seen.AddRange(items.Select(k => k.GetProperty("deliveryKey").GetGuid()));
                after = page.TryGetProperty("next", out var next) ? next.GetGuid().ToString("D") : null;
            }
            while (after is not null);
            Assert.Equal(keys.Count, seen.Count);
            Assert.Equal(seen.Count, seen.Distinct().Count());
            Assert.Equal(keys.Select(k => k.Value).ToHashSet(), seen.ToHashSet());

            var pending = await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/ledgers/{flowId:D}/keys?state={SourceRemovals.Pending}");
            Assert.Equal(2, pending.GetProperty("keys").GetArrayLength());
            Assert.False(pending.TryGetProperty("next", out _));
            var awaiting = (await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/ledgers/{flowId:D}/keys?state=awaiting-approval")).GetProperty("keys").EnumerateArray().ToList();
            Assert.Contains(awaiting, k => k.GetProperty("deliveryKey").GetGuid() == held.Value && k.GetProperty("recordStatus").GetString() == "delivered");
            Assert.Contains(awaiting, k => !k.TryGetProperty("recordStatus", out _));
            await StatusAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/ledgers/{flowId:D}/keys?state=lost", HttpStatusCode.BadRequest);

            // A record's page says its key was removed, by which flow and why.
            var detail = await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/records/{flowId:D}/{gone.Value:D}");
            var removedKey = detail.GetProperty("removedKey");
            Assert.Equal((SourceRemovals.Done, SourceRemovals.Listed, removalName, "deleted"), (removedKey.GetProperty("state").GetString(), removedKey.GetProperty("reason").GetString(), removedKey.GetProperty("removalFlow").GetString(), removedKey.GetProperty("recordStatus").GetString()));
            Assert.Equal(JsonValueKind.Null, (await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/records/{flowId:D}/{live.Value:D}")).GetProperty("removedKey").ValueKind);

            // An approval names the removal, the count shown and the partition; each refusal says what is wrong, and nothing is queued.
            var approve = $"/api/v1/delivery/removals/flows/{removalPipeline:D}/approve";
            await RefusedAsync(client, operate, approve, """{"expected":3,"confirm":"dev"}""", HttpStatusCode.BadRequest, "Removal required");
            await RefusedAsync(client, operate, approve, """{"entry":"wellbores","confirm":"dev"}""", HttpStatusCode.BadRequest, "Count required");
            await RefusedAsync(client, operate, approve, """{"entry":"wellbores","expected":3}""", HttpStatusCode.BadRequest, "Confirmation required");
            await RefusedAsync(client, operate, approve, """{"entry":"wellbores","expected":3,"confirm":"test"}""", HttpStatusCode.Conflict, "does not remove in partition 'test'");
            await RefusedAsync(client, operate, approve, """{"entry":"logs","expected":3,"confirm":"dev"}""", HttpStatusCode.NotFound, "declares no removal named 'logs'");
            await RefusedAsync(client, operate, approve, """{"entry":"wellbores","expected":2,"confirm":"dev"}""", HttpStatusCode.Conflict, "has 3 removed key(s) waiting for approval");

            var accepted = await JsonAsync(client, operate, HttpMethod.Post, approve, """{"entry":"WELLBORES","expected":3,"confirm":"DEV"}""", HttpStatusCode.Accepted);
            var queued = accepted.GetProperty("runId").GetGuid();
            Assert.Equal((Partition, "wellbores", 3L), (accepted.GetProperty("partition").GetString(), accepted.GetProperty("entry").GetString(), accepted.GetProperty("expected").GetInt64()));
            await using (var db = CatalogDatabase.Create(cs))
            {
                var queuedRun = await db.Runs.SingleAsync(r => r.RunId == queued);
                Assert.Equal((removalPipeline, DeliveryOperations.Remove, RunStatuses.Queued), (queuedRun.PipelineId, queuedRun.Operation, queuedRun.Status));
                var payload = DeliveryRunPayload.Parse(queuedRun.Payload);
                Assert.Equal(["wellbores"], payload.Entries);
                Assert.Equal((3L, Partition), (payload.Approve!.Expected, payload.Confirm));
                Assert.Contains(Partition, queuedRun.ValuesJson, StringComparison.Ordinal);
            }

            // While that run is queued the flow is busy: a second approval waits.
            await RefusedAsync(client, operate, approve, """{"entry":"wellbores","expected":3,"confirm":"dev"}""", HttpStatusCode.Conflict, "is queued or running");

            // A record's deletion lifted: it goes, and the record is asked to be planned again; one never removed answers 409.
            // This control plane cannot reach the delivery flow's record table, so the lift stands and says the row keeps its mark.
            var lifted = await JsonAsync(client, operate, HttpMethod.Post, $"/api/v1/delivery/records/{flowId:D}/{gone.Value:D}/lift-removal", "{}");
            Assert.Equal(1, lifted.GetProperty("lifted").GetInt32());
            Assert.Contains("keep any deleted mark, which could not be taken off from here", lifted.GetProperty("marksKept").GetString(), StringComparison.Ordinal);
            Assert.NotNull((await ledger.GetRecordAsync(flowId, gone))!.PlanRequestedUtc);
            Assert.Null(await ledger.GetRemovedKeyAsync(flowId, gone));
            await RefusedAsync(client, operate, $"/api/v1/delivery/records/{flowId:D}/{gone.Value:D}/lift-removal", "{}", HttpStatusCode.Conflict, "Not removed by its source");

            // Many lifted at once in one activity, a key the ledger keeps out for no removal passed over; too many is refused.
            var lift = $"/api/v1/delivery/flows/{deliveryPipeline:D}/lift-removal";
            var many = await JsonAsync(client, operate, HttpMethod.Post, lift, JsonSerializer.Serialize(new { keys = new[] { keys[10].Value, keys[11].Value, live.Value } }));
            Assert.Equal(2, many.GetProperty("lifted").GetInt32());
            await RefusedAsync(client, operate, lift, """{"keys":[]}""", HttpStatusCode.BadRequest, "name from 1 to 1000 records");
            await RefusedAsync(client, operate, lift, JsonSerializer.Serialize(new { keys = Enumerable.Range(0, 1001).Select(_ => Guid.NewGuid()) }), HttpStatusCode.BadRequest, "name from 1 to 1000 records");
            var activity = Assert.Single(await ledger.ListActivitiesAsync(new ActivityQuery { FlowId = flowId, Kind = SourceRemovals.LiftActivityKind, Max = 10 }), a => a.ParametersJson!.Contains("\"count\":3", StringComparison.Ordinal));
            Assert.StartsWith("user:", activity.Actor, StringComparison.Ordinal);
        }
        finally
        {
            await CleanAsync(cs, repoId, flowId);
        }
    }

    [Fact]
    public void The_interface_a_removal_names_is_found_by_the_rule_its_run_resolves_it_by()
    {
        var now = DateTime.UtcNow;
        var repoId = Guid.NewGuid();
        DeliveryInterface Named(string name) => Interface(repoId, "wells", name, 0, Guid.NewGuid(), now);
        var single = Named(string.Empty);
        var smda = Named("smda");
        var other = Named("other");

        // No name: the flow's only interface, named or not; none when it has several, or none at all.
        Assert.Same(single, DeliveryRemovalEndpoints.InterfaceOf([single], null));
        Assert.Same(smda, DeliveryRemovalEndpoints.InterfaceOf([smda], null));
        Assert.Same(smda, DeliveryRemovalEndpoints.InterfaceOf([smda], "  "));
        Assert.Null(DeliveryRemovalEndpoints.InterfaceOf([smda, other], null));
        Assert.Null(DeliveryRemovalEndpoints.InterfaceOf([], null));

        // A name: that interface, ignoring case and surrounding space, and nothing else.
        Assert.Same(other, DeliveryRemovalEndpoints.InterfaceOf([smda, other], " OTHER "));
        Assert.Null(DeliveryRemovalEndpoints.InterfaceOf([smda], "nope"));
    }

    [Fact]
    public async Task A_removal_naming_no_interface_reaches_the_only_interface_its_delivery_flow_names_as_its_run_does()
    {
        var cs = OsduTestServer.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await SampleEstate.MigrateModuleAsync(cs);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var deliveryName = "api-named-delivery-" + suffix;
        var removalName = "api-named-" + suffix;
        var repoId = FlowIdentity.FromName("repo/cp-named-" + suffix);
        var deliveryPipeline = CatalogIdentity.Pipeline(repoId, deliveryName);
        var removalPipeline = CatalogIdentity.Pipeline(repoId, removalName);
        var now = new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        var removalYaml = $$"""
            flowType: removal
            name: {{removalName}}
            partitions: [{{Partition}}]
            removals:
              - name: wellbores
                flow: {{deliveryName}}
            """;

        // The delivery flow declares one interface, by name, as a flow that moved its records to one interface does.
        var deliveryYaml = $$"""
            flowType: delivery
            name: {{deliveryName}}
            source:
              connection: ${env:OSDU_DATA_DB}
              work: ../.work/removals
            target:
              endpoint: ${env:OSDU_URL}
              headers: { data-partition-id: {{Partition}} }
            interfaces:
              smda:
                record: { object: OsduData.arc.Wellbore, key: [facility_name] }
                mapping: Wellbore@1.0.0
            """;

        await SeedCatalogAsync(cs, repoId, deliveryPipeline, deliveryName, removalPipeline, removalName, removalYaml, now, deliveryYaml);
        var ledger = new OsduLedger(() => SampleEstate.Context(cs));
        var flowId = Guid.Empty;
        try
        {
            await using var factory = Factory(cs);
            using var client = factory.CreateClient();
            var reader = await TokenAsync(client, ["read"]);
            var operate = await TokenAsync(client, ["operate"]);

            // The control plane describes the interface once it starts; its ledger is the one the removal's run wrote to, and
            // its guard held 3 keys there.
            var described = await DescribedAsync(cs, repoId, deliveryName);
            Assert.Equal("smda", described.Interface);
            flowId = described.LedgerFlowId;
            await ledger.RegisterAsync(flowId, Partition, described.LedgerName);
            await using (var osdu = SampleEstate.Context(cs))
            {
                var partitionId = await osdu.DeliveryLedgers.Where(l => l.FlowId == flowId).Select(l => l.PartitionId).SingleAsync();
                for (var i = 0; i < 3; i++)
                {
                    var key = DeliveryKey.Derive("removal-api-tests", [$"named-{suffix}-{i}"]);
                    osdu.DeliveryRemovedKeys.Add(new DeliveryRemovedKey
                    {
                        PartitionId = partitionId, FlowId = flowId, DeliveryKey = key.Value, SourceKeyJson = "[\"" + key.Value.ToString("N") + "\"]",
                        Reason = SourceRemovals.Marked, RemovedUtc = now.AddHours(-1), State = SourceRemovals.AwaitingApproval,
                        RemovalFlow = removalName, Entry = "wellbores", DetectedRunId = 1, CreatedUtc = now.AddMinutes(-9), UpdatedUtc = now.AddMinutes(-9),
                    });
                }

                await osdu.SaveChangesAsync();
            }

            // The removal's page counts what its run held in that interface's ledger, and its approval of them is queued.
            var flow = await JsonAsync(client, reader, HttpMethod.Get, $"/api/v1/delivery/removals/flows/{removalPipeline:D}?partition={Partition}");
            var removal = Assert.Single(flow.GetProperty("removals").EnumerateArray().ToList());
            Assert.Equal((flowId, 3L), (removal.GetProperty("ledgerFlowId").GetGuid(), removal.GetProperty("awaitingApproval").GetInt64()));
            await JsonAsync(client, operate, HttpMethod.Post, $"/api/v1/delivery/removals/flows/{removalPipeline:D}/approve",
                """{"entry":"wellbores","expected":3,"confirm":"dev"}""", HttpStatusCode.Accepted);
        }
        finally
        {
            if (flowId != Guid.Empty)
            {
                await CleanAsync(cs, repoId, flowId);
            }
            else
            {
                await CleanAsync(cs, repoId, Guid.NewGuid());
            }
        }
    }

    /// <summary>The read model's active row of a delivery flow, once the control plane described it after starting (30 seconds at most).</summary>
    private static async Task<DeliveryInterface> DescribedAsync(string cs, Guid repoId, string deliveryName)
    {
        for (var attempt = 0; attempt < 120; attempt++)
        {
            await using var osdu = SampleEstate.Context(cs);
            if (await osdu.DeliveryInterfaces.AsNoTracking().SingleOrDefaultAsync(i => i.RepoId == repoId && i.FlowName == deliveryName && i.Active) is { } row)
            {
                return row;
            }

            await Task.Delay(250);
        }

        Assert.Fail($"The control plane did not describe delivery flow '{deliveryName}' within 30 seconds of starting.");
        throw new UnreachableException();
    }

    /// <summary>A read model row of an interface of a delivery flow, active, delivering by storage to the partition its header names.</summary>
    private static DeliveryInterface Interface(Guid repoId, string deliveryName, string name, int ordinal, Guid ledgerFlowId, DateTime now) => new()
    {
        Id = Guid.NewGuid(), RepoId = repoId, FlowName = deliveryName, Interface = name, Partition = string.Empty, TargetPartition = Partition,
        Ordinal = ordinal, LedgerFlowId = ledgerFlowId, LedgerName = deliveryName + "/" + name, Route = "storage", MappingReference = "Wellbore@1.0.0",
        Kind = "osdu:wks:master-data--Wellbore:1.3.0", RecordObject = "OsduData.arc.Wellbore", RelativePath = "flows/" + deliveryName + ".yaml",
        Active = true, FirstSeenUtc = now, LastSeenUtc = now,
    };

    [Fact]
    public async Task Removals_osdu_refused_are_counted_on_the_flow_and_left_in_osdu_only_as_a_person_decides()
    {
        var cs = OsduTestServer.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await SampleEstate.MigrateModuleAsync(cs);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var deliveryName = "api-refused-delivery-" + suffix;
        var removalName = "api-refused-" + suffix;
        var repoId = FlowIdentity.FromName("repo/cp-refused-" + suffix);
        var deliveryPipeline = CatalogIdentity.Pipeline(repoId, deliveryName);
        var removalPipeline = CatalogIdentity.Pipeline(repoId, removalName);
        var flowId = FlowId.Of(deliveryName);
        var now = new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        var removalYaml = $$"""
            flowType: removal
            name: {{removalName}}
            partitions: [{{Partition}}]
            removals:
              - name: wellbores
                flow: {{deliveryName}}
                keys: { type: csv, location: ../keys/wellbores }
            """;

        await SeedCatalogAsync(cs, repoId, deliveryPipeline, deliveryName, removalPipeline, removalName, removalYaml, now);
        var ledger = new OsduLedger(() => SampleEstate.Context(cs));
        try
        {
            await ledger.RegisterAsync(flowId, Partition, deliveryName);
            await SeedInterfaceAsync(cs, repoId, deliveryName, flowId, now);

            // Two removals OSDU refused the flow's credentials, as a removal run leaves them: one of a delivered record, one of a
            // key only the record table held; and one pending for another reason, which leaving does not touch.
            var owned = await DeliveredAsync(cs, ledger, flowId, $"WB-{suffix}-owned");
            var tableOnly = DeliveryKey.Derive("removal-api-tests", [$"table-only-{suffix}"]);
            var busy = DeliveryKey.Derive("removal-api-tests", [$"busy-{suffix}"]);
            await using (var osdu = SampleEstate.Context(cs))
            {
                var partitionId = await osdu.DeliveryLedgers.Where(l => l.FlowId == flowId).Select(l => l.PartitionId).SingleAsync();
                foreach (var (key, outcome) in new[] { (owned, SourceRemovals.Refused), (tableOnly, SourceRemovals.Refused), (busy, SourceRemovals.Busy) })
                {
                    osdu.DeliveryRemovedKeys.Add(new DeliveryRemovedKey
                    {
                        PartitionId = partitionId, FlowId = flowId, DeliveryKey = key.Value, SourceKeyJson = "[\"" + key.Value.ToString("N") + "\"]",
                        Reason = SourceRemovals.Absent, RemovedUtc = now.AddHours(-1), State = SourceRemovals.Pending, Outcome = outcome,
                        Detail = "OSDU refused to remove it (403): the flow's credentials are no owner of the record", Tries = 1,
                        RemovalFlow = removalName, Entry = "wellbores", DetectedRunId = 1, CreatedUtc = now.AddMinutes(-9), UpdatedUtc = now.AddMinutes(-8),
                    });
                }

                await osdu.SaveChangesAsync();
            }

            await using var factory = Factory(cs);
            using var client = factory.CreateClient();
            var operate = await TokenAsync(client, ["read", "operate"]);

            // The flow's counts say how many OSDU refused, as the card and the Delivery tab show them.
            // The flow names its partition in its headers, so its routes take none.
            var stats = await JsonAsync(client, operate, HttpMethod.Get, $"/api/v1/delivery/flows/{deliveryPipeline:D}/stats");
            Assert.Equal(2L, stats.GetProperty("removals").GetProperty("refused").GetInt64());

            // Nothing is left without the count shown, for another count, or for an AI client.
            var leave = $"/api/v1/delivery/flows/{deliveryPipeline:D}/leave-in-osdu";
            await RefusedAsync(client, operate, leave, "{}", HttpStatusCode.BadRequest, "give how many removals OSDU refused you were shown");
            await RefusedAsync(client, operate, leave, """{"expected":3}""", HttpStatusCode.Conflict, "holds 2 removal(s) OSDU refused, and 3 were to be left in OSDU");
            using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri(leave, UriKind.Relative)))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", operate);
                request.Headers.Add(AssistantScope.HeaderName, AssistantScope.McpValue);
                request.Content = new StringContent("""{"expected":2}""", Encoding.UTF8, "application/json");
                using var refusedToAi = await client.SendAsync(request);
                Assert.Equal(HttpStatusCode.Forbidden, refusedToAi.StatusCode);
            }

            Assert.Equal(SourceRemovals.Refused, (await ledger.GetRemovedKeyAsync(flowId, owned))!.Outcome);

            // A person's leaving of the count shown: both are done in the ledger, the record retired and kept out, under their name.
            var left = await JsonAsync(client, operate, HttpMethod.Post, leave, """{"expected":2}""");
            Assert.Equal((2, 0), (left.GetProperty("left").GetInt32(), left.GetProperty("passed").GetInt32()));
            foreach (var key in new[] { owned, tableOnly })
            {
                var deletion = (await ledger.GetRemovedKeyAsync(flowId, key))!;
                Assert.Equal((SourceRemovals.Done, SourceRemovals.Left), (deletion.State, deletion.Outcome));
                Assert.Contains("left in OSDU by user:", deletion.Detail, StringComparison.Ordinal);
            }

            Assert.Equal(RecordStatus.Deleted, (await ledger.GetRecordAsync(flowId, owned))!.Status);
            Assert.Equal((SourceRemovals.Pending, SourceRemovals.Busy), ((await ledger.GetRemovedKeyAsync(flowId, busy))!.State, (await ledger.GetRemovedKeyAsync(flowId, busy))!.Outcome));
            // The audit trail keeps both: the leaving refused for another count, and the one that left them, under the person's name.
            var activities = await ledger.ListActivitiesAsync(new ActivityQuery { FlowId = flowId, Kind = SourceRemovals.LeaveActivityKind, Max = 10 });
            Assert.Equal(2, activities.Count);
            Assert.All(activities, a => Assert.StartsWith("user:", a.Actor, StringComparison.Ordinal));
            Assert.Contains(activities, a => a.Summary is { } said && said.StartsWith("left 2 record(s) in OSDU", StringComparison.Ordinal));
            Assert.Contains(activities, a => a.Summary is { } said && said.Contains("and 3 were to be left in OSDU. Nothing was left", StringComparison.Ordinal));
            var after = await JsonAsync(client, operate, HttpMethod.Get, $"/api/v1/delivery/flows/{deliveryPipeline:D}/stats");
            Assert.True(after.GetProperty("removals").ValueKind == JsonValueKind.Null || after.GetProperty("removals").GetProperty("refused").GetInt64() == 0, after.ToString());

            // Any record can be left in OSDU as it is, the Remove dialog's choice: named by keys or a filter, never by none, and
            // never by an AI client. Deleting them from the ledger too asks no row to be read again, so no run sends them back.
            var kept = await DeliveredAsync(cs, ledger, flowId, $"WB-{suffix}-kept");

            // The removal dialog's preview tells a record left in OSDU, which OSDU still holds, from one taken out of it.
            var preview = $"/api/v1/delivery/flows/{deliveryPipeline:D}/records/remove/preview";
            var byKeys = await JsonAsync(client, operate, HttpMethod.Post, preview, $$"""{"scope":"record","keys":["{{owned.Value:D}}","{{kept.Value:D}}"]}""");
            Assert.Equal((2, 0, 1), (byKeys.GetProperty("records").GetInt32(), byKeys.GetProperty("removed").GetInt32(), byKeys.GetProperty("left").GetInt32()));
            var byFilter = await JsonAsync(client, operate, HttpMethod.Post, preview, """{"scope":"record","filter":{"status":"deleted"}}""");
            Assert.Equal((1, 0, 1), (byFilter.GetProperty("records").GetInt32(), byFilter.GetProperty("removed").GetInt32(), byFilter.GetProperty("left").GetInt32()));

            var records = $"/api/v1/delivery/flows/{deliveryPipeline:D}/records/leave-in-osdu";
            await RefusedAsync(client, operate, records, "{}", HttpStatusCode.BadRequest, "Leaving records in OSDU names no records. Name them by keys or by a filter.");
            using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri(records, UriKind.Relative)))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", operate);
                request.Headers.Add(AssistantScope.HeaderName, AssistantScope.McpValue);
                request.Content = new StringContent($$"""{"keys":["{{kept.Value:D}}"]}""", Encoding.UTF8, "application/json");
                using var refusedToAi = await client.SendAsync(request);
                Assert.Equal(HttpStatusCode.Forbidden, refusedToAi.StatusCode);
            }

            Assert.Equal(RecordStatus.Delivered, (await ledger.GetRecordAsync(flowId, kept))!.Status);
            var gone = await JsonAsync(client, operate, HttpMethod.Post, records, $$"""{"keys":["{{kept.Value:D}}","{{owned.Value:D}}"],"purgeLedger":true}""");
            Assert.Equal(
                (2, 1, 1, 0, 2),
                (gone.GetProperty("selected").GetInt32(), gone.GetProperty("left").GetInt32(), gone.GetProperty("alreadyRemoved").GetInt32(),
                    gone.GetProperty("passed").GetInt32(), gone.GetProperty("purged").GetInt32()));
            foreach (var key in new[] { kept, owned })
            {
                Assert.Null(await ledger.GetRecordAsync(flowId, key));
                Assert.Null((await ledger.FindPurgedAsync(flowId, key))!.PlanRequestedUtc);
            }

            Assert.Contains(
                await ledger.ListActivitiesAsync(new ActivityQuery { FlowId = flowId, Kind = SourceRemovals.LeaveActivityKind, Max = 10 }),
                a => a.Summary is { } said && said.StartsWith("left 1 of 2 record(s) in OSDU", StringComparison.Ordinal) && said.Contains("2 deleted from the ledger", StringComparison.Ordinal));
        }
        finally
        {
            await CleanAsync(cs, repoId, flowId);
        }
    }

    private static async Task SeedCatalogAsync(
        string cs, Guid repoId, Guid deliveryPipeline, string deliveryName, Guid removalPipeline, string removalName, string removalYaml, DateTime now,
        string? declared = null)
    {
        var deliveryYaml = declared ?? $$"""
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
        await using var db = CatalogDatabase.Create(cs);
        db.Repos.Add(new CatalogRepo
        {
            Id = repoId, Name = "cp-removals-" + repoId.ToString("N")[..8], RemoteUrl = "https://example/cp-removals.git",
            RootPath = Path.GetTempPath(), FirstSeenUtc = now, LastSyncUtc = now,
        });
        db.Pipelines.Add(Pipeline(deliveryPipeline, repoId, deliveryName, "delivery", deliveryYaml, now));
        db.Pipelines.Add(Pipeline(removalPipeline, repoId, removalName, RemovalFlowDefinition.FlowTypeName, removalYaml, now));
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

    /// <summary>A record of the ledger delivered at an id of its own.</summary>
    private static async Task<DeliveryKey> DeliveredAsync(string cs, OsduLedger ledger, Guid flowId, string sourceKey)
    {
        var key = DeliveryKey.Derive("removal-api-tests", [sourceKey]);
        var targetId = $"{Partition}:master-data--Wellbore:{sourceKey}";
        await ledger.UpsertPendingAsync(flowId, [new RecordState
        {
            DeliveryKey = key, FlowId = flowId, SourceKey = sourceKey, MappingName = "Wellbore", TargetId = targetId, LastSubmissionId = Guid.NewGuid(),
            PendingDocumentRef = "0:0:10", PendingRenderContext = "{}", PendingMetadataHash = "mh", PendingMetadata = true,
        }]);
        await using var osdu = SampleEstate.Context(cs);
        await osdu.DeliveryRecords
            .Where(r => r.FlowId == flowId && r.DeliveryKey == key.Value)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, "delivered").SetProperty(r => r.TargetVersion, 7L).SetProperty(r => r.ClaimedTargetId, targetId)
                .SetProperty(r => r.PendingDocumentRef, (string?)null));
        return key;
    }

    /// <summary>
    /// The deletions a removal run leaves, written as its comparison and take-out write them: 3 waiting for approval (the held
    /// record's key first), 2 pending, and 250 removed (the gone record's key first). Returns every key, in no order.
    /// </summary>
    private static async Task<List<DeliveryKey>> SeedDeletionsAsync(string cs, Guid flowId, string removalName, long run, DeliveryKey held, DeliveryKey gone, DateTime now)
    {
        await using var osdu = SampleEstate.Context(cs);
        var partitionId = await osdu.DeliveryLedgers.Where(l => l.FlowId == flowId).Select(l => l.PartitionId).SingleAsync();
        var keys = new List<DeliveryKey>();
        void Add(DeliveryKey key, string state, string reason)
        {
            keys.Add(key);
            var done = state == SourceRemovals.Done;
            osdu.DeliveryRemovedKeys.Add(new DeliveryRemovedKey
            {
                PartitionId = partitionId, FlowId = flowId, DeliveryKey = key.Value, SourceKeyJson = "[\"" + key.Value.ToString("N") + "\"]", Reason = reason,
                RemovedUtc = now.AddHours(-1), FileName = reason == SourceRemovals.Listed ? "WellDB.dbo.DeletedWellbore" : null, RowNumber = reason == SourceRemovals.Listed ? 3 : null,
                State = state, Outcome = done ? SourceRemovals.Removed : null, Tries = done ? 1 : 0, RemovalFlow = removalName, Entry = "wellbores",
                DetectedRunId = run, DoneRunId = done ? run : null, CreatedUtc = now.AddMinutes(-9), DoneUtc = done ? now.AddMinutes(-8) : null, UpdatedUtc = now.AddMinutes(-8),
            });
        }

        Add(held, SourceRemovals.AwaitingApproval, SourceRemovals.Absent);
        Add(DeliveryKey.Derive("removal-api-tests", ["awaiting-1"]), SourceRemovals.AwaitingApproval, SourceRemovals.Absent);
        Add(DeliveryKey.Derive("removal-api-tests", ["awaiting-2"]), SourceRemovals.AwaitingApproval, SourceRemovals.Absent);
        Add(DeliveryKey.Derive("removal-api-tests", ["pending-1"]), SourceRemovals.Pending, SourceRemovals.Absent);
        Add(DeliveryKey.Derive("removal-api-tests", ["pending-2"]), SourceRemovals.Pending, SourceRemovals.Listed);
        Add(gone, SourceRemovals.Done, SourceRemovals.Listed);
        for (var i = 1; i < 250; i++)
        {
            Add(DeliveryKey.Derive("removal-api-tests", ["removed-" + i.ToString(CultureInfo.InvariantCulture)]), SourceRemovals.Done, SourceRemovals.Absent);
        }

        await osdu.SaveChangesAsync();
        return keys;
    }

    private static async Task CleanAsync(string cs, Guid repoId, Guid flowId)
    {
        await using (var osdu = SampleEstate.Context(cs))
        {
            await osdu.DeliveryRemovedKeys.Where(k => k.FlowId == flowId).ExecuteDeleteAsync();
            var runs = osdu.DeliveryRemovalRuns.Where(r => r.LedgerFlowId == flowId).Select(r => r.RemovalRunId);
            await osdu.DeliveryRemovalKeys.Where(k => runs.Contains(k.RemovalRunId)).ExecuteDeleteAsync();
            await osdu.DeliveryRemovalRuns.Where(r => r.LedgerFlowId == flowId).ExecuteDeleteAsync();
            await osdu.DeliveryActivityRecords.Where(l => l.FlowId == flowId).ExecuteDeleteAsync();
            await osdu.DeliveryActivities.Where(a => a.FlowId == flowId).ExecuteDeleteAsync();
            await osdu.DeliveryAttempts.Where(a => a.FlowId == flowId).ExecuteDeleteAsync();
            await osdu.DeliveryRecordIdentities.Where(i => i.FlowId == flowId).ExecuteDeleteAsync();
            await osdu.DeliveryRecords.Where(r => r.FlowId == flowId).ExecuteDeleteAsync();
            await osdu.DeliveryInterfaces.Where(i => i.RepoId == repoId).ExecuteDeleteAsync();
        }

        await using (var db = CatalogDatabase.Create(cs))
        {
            await db.RunEvents.Where(e => e.RepoId == repoId).ExecuteDeleteAsync();
            await db.Runs.Where(r => r.RepoId == repoId).ExecuteDeleteAsync();
            await db.RunGroups.Where(g => g.RepoId == repoId).ExecuteDeleteAsync();
            await db.Pipelines.Where(p => p.RepoId == repoId).ExecuteDeleteAsync();
            await db.Repos.Where(r => r.Id == repoId).ExecuteDeleteAsync();
        }
    }

    private static CatalogPipeline Pipeline(Guid id, Guid repoId, string name, string kind, string yaml, DateTime now) => new()
    {
        Id = id,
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

    private static async Task<JsonElement> JsonAsync(
        HttpClient client, string token, HttpMethod method, string path, string? body = null, HttpStatusCode expected = HttpStatusCode.OK, string? workbenchPartition = null)
    {
        using var response = await SendAsync(client, token, method, path, body, workbenchPartition);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{method} {path} {body} answered {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    /// <summary>A GET as the workbench sends it, with the partition picked in its title bar.</summary>
    private static Task<JsonElement> ReadAsync(HttpClient client, string token, string path, string workbenchPartition)
        => JsonAsync(client, token, HttpMethod.Get, path, null, HttpStatusCode.OK, workbenchPartition);

    private static async Task StatusAsync(HttpClient client, string token, HttpMethod method, string path, HttpStatusCode expected, string? body = null)
    {
        using var response = await SendAsync(client, token, method, path, body, null);
        Assert.True(response.StatusCode == expected, $"{method} {path} answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task RefusedAsync(HttpClient client, string token, string path, string body, HttpStatusCode status, string says)
    {
        using var response = await SendAsync(client, token, HttpMethod.Post, path, body, null);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"POST {path} answered {(int)response.StatusCode}, not {(int)status}: {text}");
        Assert.Contains(says, text, StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string token, HttpMethod method, string path, string? body, string? workbenchPartition)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (workbenchPartition is not null)
        {
            request.Headers.Add(WorkbenchPartition.Header, workbenchPartition);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request);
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
