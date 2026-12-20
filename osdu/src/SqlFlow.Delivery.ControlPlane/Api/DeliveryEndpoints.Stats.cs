using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Catalog;
using SqlFlow.Core;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.Catalog;
using SqlFlow.Delivery.Data;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Templates;

namespace SqlFlow.Delivery.ControlPlane.Api;

/// <summary>
/// A delivery flow's record counts by state, drift, throughput, and its last submission: the flow's dashboard card. For one
/// interface it carries the interface and its ledger identity; for a source as a whole it adds its interfaces up, carries
/// no single ledger identity (<see cref="Guid.Empty"/>) and no interface. A flow that names its partitions keeps a ledger
/// per partition: counted in one partition, <c>Partition</c> names it; counted as a whole, every partition's ledgers are
/// added up the way a source's interfaces are, and <c>Partitions</c> lists the partitions the counts cover. Both are null
/// for a flow that names none. A flow whose partition is its data-partition-id header is counted in the partition its
/// ledger is kept under, which <c>HeaderPartition</c> names as the ledger's directory holds it (null until it has run), so
/// the workbench's partition filters it as it filters the rest; a request never names it, since such a flow takes none.
/// <c>Blocked</c> counts the records blocked until their row moves or someone releases them, and <c>Stranded</c> the held or
/// failed ones nothing will move (what a release answered by a plan that left the record parked used to leave): together,
/// what a release of every blocked record reaches. <c>Removals</c> is what the flow's removals wait on a person for, null when
/// nothing does.
/// </summary>
public sealed record DeliveryFlowStatsDto(
    Guid PipelineId, string FlowName, Guid FlowId, long Total, long Pending, long Delivering, long Delivered, long Held, long Failed,
    long Deleted, long Drifted, long DeliveredLast24h, DateTime? LastDeliveredUtc, DateTime? LastVerifiedUtc, long Submissions,
    DeliverySubmissionDto? LastSubmission, string? Interface = null, int Interfaces = 1, long Waiting = 0, string? Partition = null,
    IReadOnlyList<string>? Partitions = null, string? HeaderPartition = null, IReadOnlyList<string>? RedeliverParts = null, long Reverted = 0,
    long Blocked = 0, long Stranded = 0, long Adoptable = 0, long StepsHeld = 0, long Restricted = 0, long RestrictedUntilComplete = 0,
    long AccessRestricted = 0, DeliveryRemovalAttentionDto? Removals = null);

/// <summary>
/// What a delivery flow's removals wait on a person for (osdu/docs/reference/flow/removal-guard.md), which its card shows beside
/// its held records: <c>Awaiting</c>, the removed keys a removal's guard holds for an approval, and <c>Held</c>, the removal that
/// holds them; <c>KeyMatch</c>, the note of a key match that withheld the marks a removal reads (its run is the one to approve),
/// and <c>KeyMatchRemoval</c>, the removal that read it; <c>Refused</c>, the deletions whose removal OSDU refused the flow's
/// credentials, as no owner of the record, which stay in OSDU until the credentials own them or an operator leaves them there.
/// </summary>
public sealed record DeliveryRemovalAttentionDto(
    long Awaiting, DeliveryRemovalHolderDto? Held, DeliveryRemovalKeyMatchDto? KeyMatch, DeliveryRemovalHolderDto? KeyMatchRemoval, long Refused = 0);

/// <summary>One removal of a removal flow in a partition: the flow's pipeline and name, the removal, the partition, and how many
/// deletions its latest run left waiting for approval.</summary>
public sealed record DeliveryRemovalHolderDto(Guid PipelineId, string Flow, string Entry, string Partition, long Awaiting);

/// <summary>
/// One delivery flow's counts as the pages that show every flow at once read them (the Delivery page's cards, the home
/// page's totals): <c>Stats</c> the flow as a whole, as <c>GET /flows/{pipelineId}/stats</c> answers it with no partition,
/// and <c>InPartition</c> its counts in the partition the request names, when the flow is counted there apart from its
/// whole (a flow naming several partitions, that one among them). A flow whose counts cannot be read says why in
/// <c>Problem</c> (its stats null, or its partition's), so one flow's problem never hides the other flows' counts.
/// </summary>
public sealed record DeliveryFlowCountsDto(
    Guid PipelineId, DeliveryFlowStatsDto? Stats, DeliveryFlowStatsDto? InPartition = null, DeliveryFlowProblemDto? Problem = null);

/// <summary>Why a flow's counts could not be read: the status, title and detail its own stats call answers with.</summary>
public sealed record DeliveryFlowProblemDto(int Status, string Title, string? Detail);

/// <summary>
/// One interface of a delivery flow (osdu/docs/reference/flow/interfaces.md): its ledger identity, how it is delivered
/// and why, the mapping and kind it delivers, the record table it reads, what it waits for, and its record counts. A
/// flow in the single form lists one, with no name.
/// <para><c>After</c> is what the document declares; <c>Wave</c>, <c>WaitsFor</c> and <c>NotWaitedFor</c> are the order a
/// run takes, from <c>after:</c> and the relationships the mappings fill. When that order cannot be worked out (a mapping
/// or template the catalog does not hold, interfaces that wait for each other), <c>OrderProblem</c> says why and the
/// order shown is the one <c>after:</c> alone gives.</para>
/// <para><c>Partition</c> is the partition the interface is described in, for a flow that names its partitions: each
/// partition keeps a ledger of its own (osdu/docs/reference/concepts/partitions.md, A ledger per partition). Null for a
/// flow that names none.</para>
/// <para><c>MappingId</c> is the synced mapping of the flow's repository that <c>Mapping</c> names, which a check of the
/// interface's rows reads (<c>GET /mappings/{mappingId}</c>); null while the repository's last sync holds no such
/// mapping.</para>
/// </summary>
public sealed record DeliveryInterfaceDto(
    string? Interface, Guid FlowId, string Ledger, string Route, string? RouteReason, string Mapping, string? Kind, string RecordObject,
    IReadOnlyList<string> After, DeliveryFlowStatsDto Stats,
    int Wave = 1, IReadOnlyList<DeliveryInterfaceWaitDto>? WaitsFor = null, IReadOnlyList<DeliveryInterfaceWaitDto>? NotWaitedFor = null,
    string? OrderProblem = null, IReadOnlyList<DeliveryParameterDto>? Parameters = null, IReadOnlyList<string>? KeyColumns = null,
    string? Partition = null, Guid? MappingId = null);

/// <summary>
/// A parameter the flow declares, whose value fills its record scope: its name, whether a value is required, its default,
/// and the record table's column <c>source.record.scope</c> binds it to (null for a parameter the scope does not read, such
/// as one naming the work location), whose values a page can offer for it.
/// </summary>
public sealed record DeliveryParameterDto(string Name, bool Required, string? Default, string? Description, string? ScopeColumn = null);

/// <summary>One interface another waits for, or does not wait for, with where that comes from (<c>after</c> or <c>schema</c>) and why.</summary>
public sealed record DeliveryInterfaceWaitDto(string Interface, string Origin, string Why);

/// <summary>
/// A delivery flow's dashboard card and its interfaces (osdu/docs/reference/flow/interfaces.md): the counts of one
/// ledger, or of a source's interfaces and a flow's partitions added up, and each interface with how it is delivered,
/// the order a run takes it in and what it waits for. Every count is read from the ledger.
/// </summary>
public static partial class DeliveryEndpoints
{
    /// <summary>
    /// A flow's dashboard card: one interface's counts when the request names it (or the flow has one), and the sum of
    /// every interface's otherwise, which is what a source as a whole holds. A flow that works in partitions is counted in
    /// the partition the request names, or, when it names none, as a whole: the ledgers of every partition it serves added
    /// up, as a source's interfaces are.
    /// </summary>
    private static async Task<Results<Ok<DeliveryFlowStatsDto>, ProblemHttpResult>> GetStatsAsync(
        Guid pipelineId, [FromQuery(Name = "interface")] string? interfaceName, [FromQuery] string? partition, CatalogDbContext db, DeliveryDocumentLoader documents,
        IPartitionRegistry partitions, ILedger ledger, TimeProvider clock, CancellationToken ct)
    {
        var (unbound, problem) = await ResolveSourceAsync(db, documents, pipelineId, ct).ConfigureAwait(false);
        if (unbound is null)
        {
            return problem!;
        }

        var (stats, refused) = await CountAsync(unbound, interfaceName, partition, new RegistryOnce(partitions), ledger, clock.GetUtcNow().UtcDateTime, ct)
            .ConfigureAwait(false);
        return stats is null ? refused! : TypedResults.Ok(stats);
    }

    /// <summary>
    /// Every delivery flow's counts in one answer, for a page that shows them all: each flow as a whole, and in
    /// <paramref name="partition"/> where the flow is counted there apart from its whole, each worked out as
    /// <see cref="GetStatsAsync"/> works out one flow's. One call in place of one or two per flow, which a page that keeps
    /// every flow's counts current would otherwise spend its caller's rate limit on. A flow whose counts cannot be read is
    /// listed with why, in the catalog's order, among the rest.
    /// </summary>
    private static async Task<Ok<IReadOnlyList<DeliveryFlowCountsDto>>> ListStatsAsync(
        [FromQuery] string? partition, CatalogDbContext db, DeliveryDocumentLoader documents, IPartitionRegistry partitions, ILedger ledger,
        TimeProvider clock, CancellationToken ct)
    {
        var pipelines = await db.Pipelines.AsNoTracking()
            .Where(p => p.Kind == FlowDefinition.FlowTypeName)
            .OrderBy(p => p.Name).ThenBy(p => p.Id)
            .ToListAsync(ct).ConfigureAwait(false);
        var named = string.IsNullOrWhiteSpace(partition) ? null : partition.Trim();
        var registry = new RegistryOnce(partitions);
        var now = clock.GetUtcNow().UtcDateTime;
        var counts = new List<DeliveryFlowCountsDto>(pipelines.Count);
        foreach (var pipeline in pipelines)
        {
            counts.Add(await CountFlowAsync(documents, pipeline, named, registry, ledger, now, ct).ConfigureAwait(false));
        }

        return TypedResults.Ok<IReadOnlyList<DeliveryFlowCountsDto>>(counts);
    }

    /// <summary>
    /// One flow's entry in <see cref="ListStatsAsync"/>: its counts as a whole, and in <paramref name="partition"/> when the
    /// whole covers that partition among others. A document that does not parse, a partition that cannot be settled, or any
    /// other refusal of the flow's own stats call is this flow's problem, not the list's.
    /// </summary>
    private static async Task<DeliveryFlowCountsDto> CountFlowAsync(
        DeliveryDocumentLoader documents, CatalogPipeline pipeline, string? partition, RegistryOnce registry, ILedger ledger, DateTime now, CancellationToken ct)
    {
        try
        {
            var (source, unparsed) = Parse(documents, pipeline);
            if (source is null)
            {
                return new DeliveryFlowCountsDto(pipeline.Id, null, Problem: ProblemOf(unparsed!));
            }

            var (whole, refused) = await CountAsync(source, null, null, registry, ledger, now, ct).ConfigureAwait(false);
            if (whole is null)
            {
                return new DeliveryFlowCountsDto(pipeline.Id, null, Problem: ProblemOf(refused!));
            }

            if (partition is null
                || whole.Partitions?.Contains(partition, StringComparer.Ordinal) != true
                || string.Equals(whole.Partition, partition, StringComparison.Ordinal))
            {
                return new DeliveryFlowCountsDto(pipeline.Id, whole);
            }

            var (there, refusedThere) = await CountAsync(source, null, partition, registry, ledger, now, ct).ConfigureAwait(false);
            return new DeliveryFlowCountsDto(pipeline.Id, whole, there, refusedThere is null ? null : ProblemOf(refusedThere));
        }
        catch (SqlFlowException ex)
        {
            // What the flow's own stats call answers 400 with (the control plane's exception handler), redacted the same way.
            return new DeliveryFlowCountsDto(pipeline.Id, null, Problem: new DeliveryFlowProblemDto(
                StatusCodes.Status400BadRequest, "Bad request", SecretHygiene.RedactedMessage(ex)));
        }
    }

    private static DeliveryFlowProblemDto ProblemOf(ProblemHttpResult problem)
        => new(problem.StatusCode, problem.ProblemDetails.Title ?? "Not counted", problem.ProblemDetails.Detail);

    /// <summary>
    /// A flow's dashboard card, read from its ledgers: one interface's counts when <paramref name="interfaceName"/> names it
    /// (or the flow has one) and every interface's added up otherwise; for a flow that works in partitions, in
    /// <paramref name="partition"/>, or as a whole (every partition it serves added up) when that names none. Null, with the
    /// problem to answer, when the interface or the partition is not one the flow has.
    /// </summary>
    private static async Task<(DeliveryFlowStatsDto? Stats, ProblemHttpResult? Problem)> CountAsync(
        SourceContext unbound, string? interfaceName, string? partition, RegistryOnce partitions, ILedger ledger, DateTime now, CancellationToken ct)
    {
        var (flows, problem) = await LedgersOfAsync(unbound, interfaceName, partition, partitions, ledger, ct).ConfigureAwait(false);
        if (flows is null)
        {
            return (null, problem);
        }

        var stats = new List<(FlowDefinition Flow, FlowStats Stats)>(flows.Count);
        var attention = new List<RemovalAttention>(flows.Count);
        foreach (var flow in flows)
        {
            stats.Add((flow, await ledger.StatsAsync(flow.Id, now, ct).ConfigureAwait(false)));
            attention.Add(await ledger.RemovalAttentionAsync(flow.Id, ct).ConfigureAwait(false));
        }

        return (StatsDto(unbound.Pipeline, stats, await HeaderPartitionAsync(ledger, flows, ct).ConfigureAwait(false), attention), null);
    }

    /// <summary>
    /// The ledgers a request about a whole flow reads: the one interface <paramref name="interfaceName"/> names, or every
    /// interface's; for a flow that works in partitions, in <paramref name="partition"/>, or in every partition it serves
    /// when that names none. Null, with the problem to answer, when the interface or the partition is not one the flow has.
    /// </summary>
    private static async Task<(IReadOnlyList<FlowDefinition>? Ledgers, ProblemHttpResult? Problem)> LedgersOfAsync(
        SourceContext unbound, string? interfaceName, string? partition, RegistryOnce partitions, ILedgerRegistry ledger, CancellationToken ct)
    {
        var whole = unbound.Source.Partitioned && string.IsNullOrWhiteSpace(partition);
        var registry = whole && unbound.Source.FollowsRegistry
            ? await partitions.ReadAsync(ct).ConfigureAwait(false)
            : await partitions.ForAsync(unbound.Source, partition, ct).ConfigureAwait(false);
        var source = unbound;
        if (!whole)
        {
            (source, var unpartitioned) = await BindKeptAsync(ledger, unbound, partition, registry, ct).ConfigureAwait(false);
            if (unpartitioned is not null)
            {
                return (null, unpartitioned);
            }
        }

        if (interfaceName is null)
        {
            return (whole ? source.Source.EveryLedger(registry).ToList() : source.Source.Interfaces, null);
        }

        if (Pick(source.Source, interfaceName, out var named) is { } unknown)
        {
            return (null, unknown);
        }

        return (whole
            ? source.Source.EveryLedger(registry).Where(f => string.Equals(f.Interface, named!.Interface, StringComparison.Ordinal)).ToList()
            : [named!], null);
    }

    /// <summary>
    /// The partition registry, read at most once however many flows one request settles partitions for, and only when
    /// settling one needs it (<see cref="SourceDefinition.NeedsRegistry"/>), as <see cref="RegistryForAsync"/> reads it.
    /// </summary>
    private sealed class RegistryOnce(IPartitionRegistry partitions)
    {
        private RegisteredPartitions? _read;

        public async Task<RegisteredPartitions> ReadAsync(CancellationToken ct)
            => _read ??= await partitions.ReadAsync(ct).ConfigureAwait(false);

        public Task<RegisteredPartitions> ForAsync(SourceDefinition source, string? partition, CancellationToken ct)
            => source.NeedsRegistry(partition) ? ReadAsync(ct) : Task.FromResult(RegisteredPartitions.None);
    }

    /// <summary>
    /// The partition the ledgers of <paramref name="flows"/> are kept under, for flows whose partition is their data-partition-id
    /// header, as the ledger's directory holds it; null for flows bound to a partition, and while none of them has run.
    /// </summary>
    private static async Task<string?> HeaderPartitionAsync(ILedgerRegistry ledger, IEnumerable<FlowDefinition> flows, CancellationToken ct)
    {
        foreach (var flow in flows)
        {
            if (flow.Partitioned)
            {
                return null;
            }

            if (await ledger.GetLedgerAsync(flow.Id, ct).ConfigureAwait(false) is { Partition: { } kept })
            {
                return kept;
            }
        }

        return null;
    }

    /// <summary>
    /// A flow's interfaces in document order, each with how it is delivered, the order a run takes it in and its counts. A
    /// flow that works in partitions lists them in the partition the request names, or, when it names none, in every
    /// partition it serves (the ones it names, in its order, or every registered one), each row naming its partition: the
    /// one listing that says which partitions a flow delivers to and how each stands.
    /// </summary>
    private static async Task<Results<Ok<IReadOnlyList<DeliveryInterfaceDto>>, ProblemHttpResult>> ListInterfacesAsync(
        Guid pipelineId, [FromQuery] string? partition, CatalogDbContext db, OsduDbContext osdu, DeliveryDocumentLoader documents, IPartitionRegistry partitions,
        EngineContext engine, ILedger ledger, TimeProvider clock, CancellationToken ct)
    {
        var (unbound, problem) = await ResolveSourceAsync(db, documents, pipelineId, ct).ConfigureAwait(false);
        if (unbound is null)
        {
            return problem!;
        }

        var whole = unbound.Source.Partitioned && string.IsNullOrWhiteSpace(partition);
        var registry = whole && unbound.Source.FollowsRegistry
            ? await partitions.ReadAsync(ct).ConfigureAwait(false)
            : await RegistryForAsync(partitions, unbound.Source, partition, ct).ConfigureAwait(false);
        var source = unbound;
        if (!whole)
        {
            (source, var unpartitioned) = await BindKeptAsync(ledger, unbound, partition, registry, ct).ConfigureAwait(false);
            if (unpartitioned is not null)
            {
                return unpartitioned;
            }
        }

        // The kind each mapping fills is what the repository sync read; a mapping it could not read has none yet. The
        // interfaces are described once per partition, so each partition listed has its own rows.
        var listedPartitions = whole ? source.Source.Served(registry).Select(p => (string?)p).ToList() : [source.Source.Partition];
        var described = new List<DeliveryInterface>();
        foreach (var named in listedPartitions)
        {
            described.AddRange(await DeliveryInterfaceCatalog.OfFlowAsync(osdu, source.Pipeline.RepoId, source.Pipeline.Name, named, ct).ConfigureAwait(false));
        }

        var (order, orderProblem) = await OrderAsync(osdu, documents, engine, source, ct).ConfigureAwait(false);
        var now = clock.GetUtcNow().UtcDateTime;
        var listed = whole ? source.Source.EveryLedger(registry).ToList() : source.Source.Interfaces;

        // The synced mapping each interface renders with, which a check of its rows reads. A reference is unique in its
        // repository, compared as the catalog's collation compares it.
        var references = listed.Select(f => f.Render.Mapping).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var mappings = await osdu.DeliveryMappings.AsNoTracking()
            .Where(m => m.RepoId == source.Pipeline.RepoId && references.Contains(m.Reference))
            .Select(m => new { m.Reference, m.Id })
            .ToListAsync(ct).ConfigureAwait(false);
        var mappingIds = mappings.ToDictionary(m => m.Reference, m => m.Id, StringComparer.OrdinalIgnoreCase);

        var result = new List<DeliveryInterfaceDto>(listed.Count);
        foreach (var flow in listed)
        {
            var stats = await ledger.StatsAsync(flow.Id, now, ct).ConfigureAwait(false);
            var attention = await ledger.RemovalAttentionAsync(flow.Id, ct).ConfigureAwait(false);
            var kind = described.FirstOrDefault(d => d.LedgerFlowId == flow.Id)?.Kind;
            var name = flow.Interface ?? string.Empty;
            result.Add(new DeliveryInterfaceDto(
                flow.Interface, flow.Id, flow.LedgerName, DeliveryProtocols.Name(flow.Target.Protocol), flow.RouteReason, flow.Render.Mapping,
                string.IsNullOrEmpty(kind) ? null : kind, flow.Source.Record.Object, flow.After,
                StatsDto(source.Pipeline, [(flow, stats)], await HeaderPartitionAsync(ledger, [flow], ct).ConfigureAwait(false), [attention]),
                order.WaveOf(name),
                order.WaitsFor(name).Select(d => Wait(d, d.DependsOn)).ToList(),
                order.NotWaitedFor.Where(d => string.Equals(d.Interface, name, StringComparison.OrdinalIgnoreCase)).Select(d => Wait(d, d.DependsOn)).ToList(),
                orderProblem,
                flow.Parameters.Select(p => new DeliveryParameterDto(
                    p.Key, p.Value.Required, p.Value.Default, p.Value.Description,
                    flow.Source.Record.Scope.FirstOrDefault(s => string.Equals(s.Value, p.Key, StringComparison.Ordinal)).Key)).ToList(),
                flow.Source.Record.Key,
                flow.Partition,
                mappingIds.TryGetValue(flow.Render.Mapping, out var mappingId) ? mappingId : null));
        }

        return TypedResults.Ok<IReadOnlyList<DeliveryInterfaceDto>>(result);
    }

    private static DeliveryInterfaceWaitDto Wait(InterfaceDependency dependency, string other)
        => new(other, dependency.Origin == DependencyOrigin.After ? "after" : "schema", dependency.Why);

    /// <summary>
    /// The order a run takes the source's interfaces in, worked out as the run's preflight works it out: from <c>after:</c>
    /// and the relationships the mappings fill, read from the repository's synced mappings and the templates the template
    /// folders its last sync recorded on each mapping's path hold. When a mapping or template is missing, or the interfaces
    /// wait for each other, the order <c>after:</c> alone gives is returned with the reason.
    /// </summary>
    private static async Task<(InterfaceOrderPlan Order, string? Problem)> OrderAsync(
        OsduDbContext osdu, DeliveryDocumentLoader documents, EngineContext engine, SourceContext source, CancellationToken ct)
    {
        var names = source.Source.Interfaces.Select(f => f.Interface ?? string.Empty).ToList();
        var declared = InterfaceOrder.Declared(source.Source);
        if (names.Count < 2)
        {
            return (InterfaceOrder.Plan(names, declared, []), null);
        }

        var references = source.Source.Interfaces.Select(f => f.Render.Mapping).Distinct(StringComparer.Ordinal).ToList();
        var rows = await osdu.DeliveryMappings.AsNoTracking()
            .Where(m => m.RepoId == source.Pipeline.RepoId && references.Contains(m.Reference) && m.Status == "valid")
            .Select(m => new { m.Reference, m.Yaml, m.RelativePath })
            .ToListAsync(ct).ConfigureAwait(false);
        var schemas = new List<InterfaceSchema>(names.Count);
        Catalog.SyncedTemplates? folders = null;
        foreach (var flow in source.Source.Interfaces)
        {
            var row = rows.FirstOrDefault(r => r.Reference == flow.Render.Mapping);
            if (row is null)
            {
                return (InterfaceOrder.Plan(names, declared, []), $"Mapping {flow.Render.Mapping} of interface '{flow.Interface}' is not among the repository's valid mappings, so only after: orders the interfaces.");
            }

            try
            {
                folders ??= await Catalog.SyncedTemplates.ReadAsync(osdu, engine.RepositoryFolders, source.Pipeline.RepoId, ct).ConfigureAwait(false);
                var mapping = documents.ParseMapping(row.Yaml, row.RelativePath, folders.For(row.RelativePath));
                var resolved = await folders.ResolveAsync(mapping.TemplateDocument, mapping.Template.Kind, mapping.Template.Version, ct).ConfigureAwait(false);
                if (resolved.Schema is not { } schema)
                {
                    return (InterfaceOrder.Plan(names, declared, []), $"Only after: orders the interfaces, since the template of mapping {mapping.Reference} of interface '{flow.Interface}' cannot be read: {resolved.Problem}");
                }

                schemas.Add(InterfaceSchemas.Describe(flow.Interface ?? string.Empty, mapping, OsduTemplate.From(schema)));
            }
            catch (FlowValidationException ex)
            {
                return (InterfaceOrder.Plan(names, declared, []), $"Mapping {flow.Render.Mapping} of interface '{flow.Interface}' could not be read ({ex.Message}), so only after: orders the interfaces.");
            }
        }

        try
        {
            return (InterfaceOrder.Plan(names, declared, schemas), null);
        }
        catch (DeliveryException ex)
        {
            return (InterfaceOrder.Plan(names, declared, []), ex.Message + " Until then a run refuses to start, and only after: orders the interfaces here.");
        }
    }

    /// <summary>
    /// The dashboard card of one ledger, or of several added up: a source's interfaces, a flow's partitions, or both. It
    /// names the interface and the partition when every ledger counted shares one, and lists the partitions it covers.
    /// </summary>
    private static DeliveryFlowStatsDto StatsDto(
        CatalogPipeline pipeline, IReadOnlyList<(FlowDefinition Flow, FlowStats Stats)> stats, string? headerPartition, IReadOnlyList<RemovalAttention> attention)
    {
        var one = stats.Count == 1 ? stats[0].Flow : null;
        var interfaces = stats.Select(s => s.Flow.Interface ?? string.Empty).Distinct(StringComparer.Ordinal).ToList();
        var partitions = stats.Select(s => s.Flow.Partition).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var last = stats.Select(s => s.Stats.LastSubmission).OfType<SubmissionState>().OrderByDescending(s => s.ReceivedUtc).FirstOrDefault();
        return new DeliveryFlowStatsDto(
            pipeline.Id, pipeline.Name, one?.Id ?? Guid.Empty,
            stats.Sum(s => s.Stats.Total), stats.Sum(s => s.Stats.Pending), stats.Sum(s => s.Stats.Delivering), stats.Sum(s => s.Stats.Delivered),
            stats.Sum(s => s.Stats.Held), stats.Sum(s => s.Stats.Failed), stats.Sum(s => s.Stats.Deleted), stats.Sum(s => s.Stats.Drifted),
            stats.Sum(s => s.Stats.DeliveredLast24h), stats.Max(s => s.Stats.LastDeliveredUtc), stats.Max(s => s.Stats.LastVerifiedUtc),
            stats.Sum(s => s.Stats.Submissions), last is null ? null : ToDto(last),
            interfaces.Count == 1 && stats.Count > 0 ? stats[0].Flow.Interface : null,
            interfaces.Count,
            stats.Sum(s => s.Stats.Waiting),
            partitions.Count == 1 ? partitions[0] : null,
            partitions.Count > 0 ? partitions : null,
            headerPartition,
            one is null ? null : RedeliverScopes.For(one),
            stats.Sum(s => s.Stats.Reverted),
            stats.Sum(s => s.Stats.Blocked),
            stats.Sum(s => s.Stats.Stranded),
            stats.Sum(s => s.Stats.Adoptable),
            stats.Sum(s => s.Stats.StepsHeld),
            stats.Sum(s => s.Stats.Restricted),
            stats.Sum(s => s.Stats.RestrictedUntilComplete),
            stats.Sum(s => s.Stats.AccessRestricted),
            RemovalsDto(pipeline, attention));
    }

    /// <summary>
    /// What the removals of one ledger, or of several added up, wait on a person for: the deletions a guard holds, with the latest
    /// removal run holding some, the newest note of a withheld key match a removal read, and the deletions OSDU refused; null when
    /// nothing waits.
    /// </summary>
    private static DeliveryRemovalAttentionDto? RemovalsDto(CatalogPipeline pipeline, IReadOnlyList<RemovalAttention> attention)
    {
        var asking = attention.Where(a => a.Asks).ToList();
        if (asking.Count == 0)
        {
            return null;
        }

        var held = asking.Select(a => a.Held).OfType<RemovalRunState>().OrderByDescending(r => r.StartedUtc).FirstOrDefault();
        var withheld = asking.Select(a => a.Withheld).OfType<RemovalRunState>().OrderByDescending(r => r.StartedUtc).FirstOrDefault();
        return new DeliveryRemovalAttentionDto(
            asking.Sum(a => a.Awaiting),
            held is null ? null : Holder(pipeline, held),
            withheld is null ? null : DeliveryRemovalEndpoints.ToDto(withheld).KeyMatch,
            withheld is null ? null : Holder(pipeline, withheld),
            asking.Sum(a => a.Refused));
    }

    private static DeliveryRemovalHolderDto Holder(CatalogPipeline pipeline, RemovalRunState run)
        => new(CatalogIdentity.Pipeline(pipeline.RepoId, run.FlowName), run.FlowName, run.Entry, run.Partition, run.Tally.AwaitingApproval);
}
