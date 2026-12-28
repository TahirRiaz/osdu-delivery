using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using SqlFlow.Core;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Planning;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Source;
using SqlFlow.Delivery.Storage;
using SqlFlow.Delivery.Validation;

namespace SqlFlow.Delivery.Engine.Planning;

/// <summary>One record's place in a plan.</summary>
public sealed record PlanEntry
{
    public DeliveryKey? Key { get; init; }

    public required string SourceKey { get; init; }

    /// <summary>The record's key tuple as the source read it, a JSON array of strings in key order.</summary>
    public string? SourceKeyJson { get; init; }

    public string? Label { get; init; }

    /// <summary>
    /// The values of the mapping's <c>dataset.identity</c> columns for the row: what an operator holds when they look
    /// the record up. The ledger indexes them; they never enter the record.
    /// </summary>
    public IReadOnlyList<string> Identities { get; init; } = [];

    public string? TargetId { get; init; }

    public required PlannedAction Action { get; init; }

    public SkipTier SkipTier { get; init; }

    public required string Reason { get; init; }

    public RenderResult? Render { get; init; }

    /// <summary>The ingestion fingerprint of the rows the record was read from.</summary>
    public string? SourceFingerprint { get; init; }

    /// <summary>When the record row last changed in business terms, when the flow declares <c>source.lastModified</c>.</summary>
    public DateTime? SourceModifiedUtc { get; init; }

    /// <summary>The file, row and update time the record row carries, which every attempt of it is traced by.</summary>
    public SourceOrigin Origin { get; init; }

    /// <summary>
    /// When the ingestion table marked the record row deleted, for the entry that holds the record because of it; null
    /// for every other entry. The hold's attempt records it, so the record's history dates the deletion.
    /// </summary>
    public DateTime? SourceDeletedUtc { get; init; }

    /// <summary>The payload's content hash: its files', or one over both when curves of it are sent under another name (<see cref="BulkNames"/>).</summary>
    public string? PayloadHash { get; init; }

    /// <summary>
    /// The curves the payload is sent under another name for, as the ledger keeps them, because the mapping's <c>$alsoSet</c>
    /// changed their <c>CurveID</c>; null when each column keeps the name its file gives it.
    /// </summary>
    public string? BulkNames { get; init; }

    /// <summary>The newest modified time among the payload's files, when the flow takes them as the payload watermark.</summary>
    public DateTime? PayloadModifiedUtc { get; init; }

    /// <summary>Where the payload's files are listed from: the folder and the pattern, as one text.</summary>
    public string? PayloadLocation { get; init; }

    public int? ChunkCount { get; init; }

    public RecordState? Existing { get; init; }

    /// <summary>The OSDU ids the rendered document refers to, when the delivery sends it: what the record may wait for.</summary>
    public IReadOnlyList<RecordReference> References { get; init; } = [];

    public bool DeliverMetadata { get; init; }

    public bool DeliverPayload { get; init; }

    /// <summary>
    /// For a delivery: why it is sent (osdu/docs/reference/concepts/delivery-reasons.md), which the work batch carries to the
    /// attempt that delivers it. For a render identical to what OSDU holds: what moved to render it, which the skip's attempt
    /// keeps. Null for every other entry.
    /// </summary>
    public DeliveryReason? Why { get; init; }

    /// <summary>
    /// The paths of the rendered document and a hash of each value: for a delivery that sends the document, what the ledger
    /// keeps of it once it lands; for a skip of a record whose paths the ledger never kept, what it keeps now, since OSDU holds
    /// that very document. Null otherwise.
    /// </summary>
    public RenderPaths? Paths { get; init; }

    /// <summary>
    /// Whether the delivery replaces work already queued for the record whose document the run could not read
    /// (<see cref="QueueComparison.UnreadableQueued"/>): the run counts them, so its trace says how many records it rendered
    /// again for that and why.
    /// </summary>
    public bool ReplacesUnreadable { get; init; }

    public bool IsDelivery => DeliverMetadata || DeliverPayload;
}

/// <summary>What the planner established before reading a single record: the opened source, the checks, the tier-0 decision.</summary>
public sealed record PlanHeader
{
    public required FlowDefinition Flow { get; init; }

    /// <summary>The opened read: its window, the tables' columns, the key columns and what the selection could not find.</summary>
    public required SourceHeader Source { get; init; }

    public required ResolvedMapping Mapping { get; init; }

    public required IReadOnlyDictionary<string, string> Parameters { get; init; }

    public required IReadOnlyList<ValidationIssue> Issues { get; init; }

    /// <summary>
    /// The cache sets an unapproved change is holding back, read once per plan. Membership is the whole gate, so a
    /// run that must skip millions of records reads a handful of ids rather than a column on every one of them.
    /// </summary>
    public IReadOnlySet<long> GatedCacheSets { get; init; } = new HashSet<long>();

    /// <summary>Reads what a rendered record refers to, from the relationships of the template the mapping pins.</summary>
    public ReferenceReader References { get; init; } = ReferenceReader.None;

    public bool SkippedWholeRun { get; init; }

    public string? SkipReason { get; init; }

    /// <summary>The payload set the protocol streams, or null for record-only protocols and for routes that send parts.</summary>
    public string? PayloadName { get; init; }

    /// <summary>The payload sets a route that sends parts reads, in the order it sends them; null for every other route.</summary>
    public IReadOnlyList<PayloadPart>? Parts { get; init; }

    /// <summary>
    /// Whether the flow sends its records' bulk data to a DDMS that knows it by the <c>CurveID</c> of their curves, so a curve
    /// a redirect renamed takes its column with it (<see cref="Protocols.BulkNames"/>).
    /// </summary>
    public bool NamesBulkByCurve { get; init; }

    /// <summary>How many key slices this plan is cut into; 1 when it runs on one node.</summary>
    public int Slices { get; init; } = 1;

    /// <summary>
    /// Whether every record read is rendered, an unchanged one included, so its hashes rather than its source version
    /// decide: what a plan that says what bringing records up to date would send asks for.
    /// </summary>
    public bool RenderEvery { get; init; }

    /// <summary>
    /// What the mapping's rules judged once a run (<c>dataset.assert</c> with <c>per: run</c>) found of the run's rows, which
    /// every record the plan renders carries among its assertion findings.
    /// </summary>
    public RunRowsFindings RunRows { get; init; } = RunRowsFindings.None;

    /// <summary>
    /// Says whether the run this plan is made for can read the document of work already queued for a record
    /// (<see cref="QueuedDocuments"/>), so a record queued where the run cannot read is rendered again rather than passed
    /// over. Null for a plan that sends nothing itself (a plan run, a preview, a check): it takes queued work as it stands.
    /// </summary>
    public QueuedDocuments? Queued { get; init; }

    private DeliveryReasons? _reasons;

    /// <summary>
    /// Builds the reason of each delivery the plan makes, from the run's render context and commit. A header built without
    /// one (a test's) builds one of the mapping's context, knowing no commit, the first time it is asked.
    /// </summary>
    public DeliveryReasons Reasons
    {
        get => _reasons ?? Interlocked.CompareExchange(ref _reasons, new DeliveryReasons(Mapping.Context, null, Flow.Change), null) ?? _reasons!;
        init => _reasons = value;
    }

    /// <summary>The cache changes a plan has read to name in its reasons, by the version a record was last rendered against.</summary>
    internal ConcurrentDictionary<string, Task<IReadOnlyList<UpdateTag>>> CacheChanges { get; } = new(StringComparer.Ordinal);
}

/// <summary>Running totals of a plan, safe to add to from the parallel renderers.</summary>
public sealed class PlanSummary
{
    private long _records;
    private long _deliveries;
    private long _skips;
    private long _awaitingApproval;

    private long _sourceRemoved;
    private long _stale;
    private long _holds;
    private long _blocked;
    private long _untracked;
    private long _metadata;
    private long _payload;
    private long _failingAssertions;
    private long _heldByAssertions;

    public long Records => Interlocked.Read(ref _records);

    public long Deliveries => Interlocked.Read(ref _deliveries);

    /// <summary>Of the deliveries, those that send the record's document.</summary>
    public long Metadata => Interlocked.Read(ref _metadata);

    /// <summary>Of the deliveries, those that send the record's payload (its files, bulk data or a part of them).</summary>
    public long Payload => Interlocked.Read(ref _payload);

    /// <summary>Records skipped because nothing about them changed.</summary>
    public long Skips => Interlocked.Read(ref _skips);

    /// <summary>
    /// Records a cache change waiting for approval holds back. They are not unchanged: the change is rendered and
    /// ready, and an approval (or a rejection) is what decides whether it is sent, so a run says how many wait
    /// rather than counting them with the records it had no reason to send.
    /// </summary>
    public long AwaitingApproval => Interlocked.Read(ref _awaitingApproval);

    /// <summary>Rows of keys the source removed, which the ledger keeps out: counted among the unchanged, and apart here.</summary>
    public long SourceRemoved => Interlocked.Read(ref _sourceRemoved);

    /// <summary>Records skipped because the source carries an older version than the ledger already holds.</summary>
    public long Stale => Interlocked.Read(ref _stale);

    public long Holds => Interlocked.Read(ref _holds);

    public long Blocked => Interlocked.Read(ref _blocked);

    /// <summary>Records without a derivable delivery key: they cannot be tracked and are not delivered.</summary>
    public long Untracked => Interlocked.Read(ref _untracked);

    /// <summary>
    /// Of the deliveries, those whose document fails an assertion of the mapping (osdu/docs/reference/flow/mapping-assertions.md),
    /// whatever the failure does.
    /// </summary>
    public long FailingAssertions => Interlocked.Read(ref _failingAssertions);

    /// <summary>Of the deliveries, those the check before sending would hold for an assertion whose action is hold.</summary>
    public long HeldByAssertions => Interlocked.Read(ref _heldByAssertions);

    public void Add(PlanEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Interlocked.Increment(ref _records);
        if (entry.Key is null)
        {
            Interlocked.Increment(ref _untracked);
            return;
        }

        switch (entry.Action)
        {
            case PlannedAction.Skip when entry.SkipTier == SkipTier.Stale:
                Interlocked.Increment(ref _stale);
                break;
            case PlannedAction.Skip when entry.SkipTier == SkipTier.Approval:
                Interlocked.Increment(ref _awaitingApproval);
                break;
            case PlannedAction.Skip when entry.SkipTier == SkipTier.SourceRemoved:
                Interlocked.Increment(ref _sourceRemoved);
                Interlocked.Increment(ref _skips);
                break;
            case PlannedAction.Skip:
                Interlocked.Increment(ref _skips);
                break;
            case PlannedAction.Hold:
                Interlocked.Increment(ref _holds);
                break;
            case PlannedAction.Blocked:
                Interlocked.Increment(ref _blocked);
                break;
            default:
                if (entry.IsDelivery)
                {
                    Interlocked.Increment(ref _deliveries);
                }

                if (entry.DeliverMetadata)
                {
                    Interlocked.Increment(ref _metadata);
                }

                if (entry.DeliverPayload)
                {
                    Interlocked.Increment(ref _payload);
                }

                if (entry.IsDelivery && entry.Render?.Assertions is { Failed: > 0 } findings)
                {
                    Interlocked.Increment(ref _failingAssertions);
                    if (findings.Holds)
                    {
                        Interlocked.Increment(ref _heldByAssertions);
                    }
                }

                break;
        }
    }

    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"{Records} record(s): {Deliveries} to deliver, {Skips} unchanged, {AwaitingApproval} awaiting approval, {Stale} stale, {Holds} held, {Blocked} blocked, {Untracked} untracked")
            + (SourceRemoved > 0 ? string.Create(CultureInfo.InvariantCulture, $"; of the unchanged, {SourceRemoved} removed by the source and kept out") : string.Empty)
            + (FailingAssertions > 0
                ? string.Create(CultureInfo.InvariantCulture, $"; of the deliveries, {FailingAssertions} fail an assertion of the mapping, {HeldByAssertions} of them to be held before they are sent")
                : string.Empty);
}

/// <summary>What a run would do (plan changes nothing: osdu/docs/reference/concepts/submissions.md, The operations of a
/// delivery flow), with every entry collected. For the volumes the engine is built for, consume
/// <see cref="Planner.EntriesAsync"/> instead and keep only the summary.</summary>
public sealed record DeliveryPlan
{
    public required PlanHeader Header { get; init; }

    public required IReadOnlyList<PlanEntry> Entries { get; init; }

    public required PlanSummary Summary { get; init; }

    public FlowDefinition Flow => Header.Flow;

    public ResolvedMapping Mapping => Header.Mapping;

    public IReadOnlyDictionary<string, string> Parameters => Header.Parameters;

    public IReadOnlyList<ValidationIssue> Issues => Header.Issues;

    public bool SkippedWholeRun => Header.SkippedWholeRun;

    public string? SkipReason => Header.SkipReason;

    public int Count(PlannedAction action) => Entries.Count(e => e.Action == action);

    public int Deliveries => Entries.Count(e => e.IsDelivery);

    public int Skips => Entries.Count(e => e.Action == PlannedAction.Skip && e.SkipTier != SkipTier.Approval);

    /// <summary>Records a cache change waiting for approval holds back, counted apart from the unchanged.</summary>
    public int AwaitingApproval => Entries.Count(e => e.Action == PlannedAction.Skip && e.SkipTier == SkipTier.Approval);

    /// <summary>Rows of keys the source removed, which the ledger keeps out; counted among the unchanged too.</summary>
    public int SourceRemoved => Entries.Count(e => e.Action == PlannedAction.Skip && e.SkipTier == SkipTier.SourceRemoved);

    public int Holds => Entries.Count(e => e.Action == PlannedAction.Hold);

    public int Blocked => Entries.Count(e => e.Action == PlannedAction.Blocked);
}

/// <summary>
/// Reads a flow's ingestion tables against the ledger and decides per record what would change
/// (osdu/docs/reference/concepts/change-detection.md, What is decided for each record read). Works without a ledger, in
/// which case every record is a create. Records stream from the source in key order through a bounded channel to a set of
/// parallel renderers, so a plan of any size runs in bounded memory and uses every core
/// (osdu/docs/reference/concepts/submissions.md, Planning in bounded memory).
/// </summary>
public sealed class Planner
{
    /// <summary>Records per render batch: one ledger lookup, one unit of parallelism.</summary>
    public const int RenderBatch = 200;

    private readonly IIngestionSource _source;
    private readonly IPayloadFiles _payloads;
    private readonly ILedger? _ledger;
    private readonly ILogger<Planner> _logger;

    /// <summary>Set once the mapping's preflight warnings are on the trace, so a run that opens its read twice says them once.</summary>
    private int _warned;

    /// <summary>Set once what the rules judged once a run found is on the trace, so a run that opens its read twice says it once.</summary>
    private int _runRowsSaid;

    public Planner(IIngestionSource source, IPayloadFiles payloads, ILedger? ledger, ILogger<Planner> logger)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(logger);
        _source = source;
        _payloads = payloads;
        _ledger = ledger;
        _logger = logger;
    }

    /// <summary>The opened source, for the callers that read its slices or reopen a submission's window.</summary>
    public IIngestionSource Source => _source;

    /// <summary>
    /// The estate commit the run executes, when its run is pinned to one: what the reasons of the plan's deliveries quote
    /// beside the mapping they were rendered with, and what the ledger keeps with each record's render context.
    /// </summary>
    public string? Commit { get; init; }

    /// <summary>
    /// Opens the read, checks the flow and the mapping against the tables, and applies the tier-0 gate.
    /// </summary>
    /// <param name="flow">The flow being planned.</param>
    /// <param name="resolved">The pinned render inputs (mapping, template and cache version).</param>
    /// <param name="parameters">The resolved flow parameter values.</param>
    /// <param name="selection">Which records to read: an incremental window, everything, named keys, or a submission's.</param>
    /// <param name="gate">Apply the tier-0 whole-run gate; false plans the selection whatever the window holds.</param>
    /// <param name="stored">The window a submission already recorded, so every run of it reads the same rows.</param>
    /// <param name="renderEvery">Render every record read, an unchanged one included (<see cref="PlanHeader.RenderEvery"/>).</param>
    /// <param name="ct">Cancellation.</param>
    public async Task<PlanHeader> OpenAsync(
        FlowDefinition flow,
        ResolvedMapping resolved,
        IReadOnlyDictionary<string, string> parameters,
        SourceSelection selection,
        bool gate = true,
        SourceWindow? stored = null,
        bool renderEvery = false,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(selection);
        var where = KeyPaths.Where(flow);
        var source = await _source.OpenAsync(selection, stored, ct).ConfigureAwait(false);

        var issues = Preflight.Check(resolved.Mapping, resolved.Schema, resolved.References, resolved.Context, source.Columns, resolved.Renderer.Searches, RouteFilledPaths.Of(flow));
        Preflight.ThrowIfFailed(issues, where);
        SourceBindings.Check(flow, resolved.Mapping, source, where);
        RouteChecks.CheckPreserved(flow, resolved.Mapping, where);

        // What the preflight let through it still says, on the run that renders with it rather than on a plan run alone.
        if (Interlocked.Exchange(ref _warned, 1) == 0)
        {
            foreach (var issue in issues.Where(i => i.Severity == IssueSeverity.Warning))
            {
                _logger.LogWarning("Mapping {Mapping}: {Issue}{Target}", resolved.Mapping.Reference, issue.Message, issue.Target is { } target ? $" ({target})" : string.Empty);
            }
        }

        var gatedSets = _ledger is null ? [] : (await _ledger.GatedCacheSetsAsync(ct).ConfigureAwait(false)).ToHashSet();
        var header = new PlanHeader
        {
            Flow = flow,
            Source = source,
            Mapping = resolved,
            Parameters = parameters,
            Issues = issues,
            PayloadName = PayloadParts.Streamed(flow),
            Parts = PayloadParts.Of(flow),
            NamesBulkByCurve = DeliveryProtocols.ReachesDdms(flow.Target.Protocol) && DdmsRouting.Of(flow).NamesBulkByCurve(resolved.Mapping.EntityType),
            GatedCacheSets = gatedSets,
            References = ReferenceReader.Of(Templates.OsduTemplate.From(resolved.Schema)),
            RenderEvery = renderEvery,
            Reasons = new DeliveryReasons(resolved.Context, Commit, flow.Change),
        };

        foreach (var missing in source.MissingKeys)
        {
            _logger.LogWarning("The record table {Object} holds no record with key {Key}; it cannot be planned.", flow.Source.Record.Object, missing);
        }

        foreach (var outside in source.OutOfScopeKeys)
        {
            _logger.LogWarning("Record {Key} is outside this run's scope ({Scope}); the run of its own scope plans it.", outside, ScopeKey(parameters));
        }

        // Tier 0: nothing changed in the window and no record is waiting to be planned again, so the whole run is
        // skipped without reading a row. A run under moved rules reads the whole scope instead of a window, and a moved
        // cache version is handled by the cache rollout, which asks for exactly the records it reaches.
        if (gate && selection.CoversScope && flow.Change.UseSourceVersions && !source.HasChanges)
        {
            var waiting = _ledger is not null && (await _ledger.ListPlanRequestedAsync(flow.Id, null, 1, ct).ConfigureAwait(false)).Count > 0;
            if (!waiting)
            {
                _logger.LogInformation(
                    "Tier 0: no row of {Object} changed in the window for scope {Scope}, and no record waits to be planned again; skipping the whole run.",
                    flow.Source.Record.Object, ScopeKey(parameters));
                return header with
                {
                    SkippedWholeRun = true,
                    SkipReason = source.Window.LowerUtc is { } lower
                        ? $"no row changed between {Moment(lower)} and {Moment(source.Window.UpperUtc)}"
                        : $"no row changed up to {Moment(source.Window.UpperUtc)}",
                };
            }

            _logger.LogInformation("Tier 0: no row changed in the window, but records wait to be planned again; planning those.");
        }

        return await JudgeRunRowsAsync(header, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Judges the mapping's rules over every row of the run's scope (<c>dataset.assert</c> with <c>per: run</c>,
    /// osdu/docs/reference/flow/mapping-dataset-assertions.md) before any record renders: the source counts and compares the
    /// record table's rows, and what a rule that fails reaches is carried to each record the plan renders. What failed is
    /// said on the run's trace, naming the rule, whether or not a record of this run is among those it reaches.
    /// </summary>
    private async Task<PlanHeader> JudgeRunRowsAsync(PlanHeader header, CancellationToken ct)
    {
        var mapping = header.Mapping.Mapping;
        var rules = mapping.Dataset.Assertions.Where(r => r.Per == DatasetAssertionPer.Run).ToList();
        if (rules.Count == 0)
        {
            return header;
        }

        var answers = await _source.JudgeRunAsync(rules, RunRowsFindings.MaxListed, ct).ConfigureAwait(false);
        var found = RunRowsFindings.Judge(mapping.Reference, answers);
        if (Interlocked.Exchange(ref _runRowsSaid, 1) == 0)
        {
            if (found.Failures.Count == 0)
            {
                _logger.LogInformation("Mapping {Mapping}: the {Rules} rule(s) judged over the run's rows hold.", mapping.Reference, rules.Count);
            }

            foreach (var failure in found.Failures)
            {
                _logger.LogWarning("Mapping {Mapping}: {Failure}", mapping.Reference, failure);
            }
        }

        return header with { RunRows = found };
    }

    /// <summary>The key bounds that cut this read into <paramref name="slices"/> contiguous ranges.</summary>
    public Task<IReadOnlyList<KeyRange>> SliceBoundsAsync(PlanHeader header, int slices, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(header);
        return _source.SliceBoundsAsync(header.Source, slices, ct);
    }

    /// <summary>
    /// Streams the plan entries of the opened read (or of one key range of it), rendering <paramref name="parallelism"/>
    /// batches at a time. Entries arrive in no particular order. The summary is updated as entries are produced.
    /// </summary>
    public IAsyncEnumerable<PlanEntry> EntriesAsync(
        PlanHeader header,
        KeyRange? range,
        int parallelism,
        PlanSummary summary,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(header);
        return EntriesOfAsync(header, _source.ReadAsync(header.Source, range, ct), parallelism, summary, ct);
    }

    /// <summary>
    /// Streams the plan entries of the given records, rendering <paramref name="parallelism"/> batches at a time: the one
    /// plan every source takes, the ingestion tables and a test's rows alike. Entries arrive in no particular order.
    /// </summary>
    public async IAsyncEnumerable<PlanEntry> EntriesOfAsync(
        PlanHeader header,
        IAsyncEnumerable<SourceRecord> records,
        int parallelism,
        PlanSummary summary,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(summary);
        if (header.SkippedWholeRun)
        {
            yield break;
        }

        var workers = Math.Clamp(parallelism, 1, 256);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = stop.Token;
        var input = Channel.CreateBounded<List<SourceRecord>>(new BoundedChannelOptions(workers * 2) { SingleWriter = true, SingleReader = false });
        var output = Channel.CreateBounded<List<PlanEntry>>(new BoundedChannelOptions(workers * 2) { SingleWriter = false, SingleReader = true });

        var reader = Task.Run(async () =>
        {
            try
            {
                var batch = new List<SourceRecord>(RenderBatch);
                await foreach (var record in records.WithCancellation(token).ConfigureAwait(false))
                {
                    batch.Add(record);
                    if (batch.Count == RenderBatch)
                    {
                        await input.Writer.WriteAsync(batch, token).ConfigureAwait(false);
                        batch = new List<SourceRecord>(RenderBatch);
                    }
                }

                if (batch.Count > 0)
                {
                    await input.Writer.WriteAsync(batch, token).ConfigureAwait(false);
                }

                input.Writer.Complete();
            }
            catch (Exception ex)
            {
                input.Writer.TryComplete(ex);
                stop.Cancel();
            }
        }, CancellationToken.None);

        var renderers = Enumerable.Range(0, workers).Select(_ => Task.Run(async () =>
        {
            try
            {
                await foreach (var batch in input.Reader.ReadAllAsync(token).ConfigureAwait(false))
                {
                    var entries = new List<PlanEntry>(batch.Count);
                    await PlanBatchAsync(header, batch, entries, token).ConfigureAwait(false);
                    foreach (var entry in entries)
                    {
                        summary.Add(entry);
                    }

                    await output.Writer.WriteAsync(entries, token).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                output.Writer.TryComplete(ex);
                stop.Cancel();
                throw;
            }
        }, CancellationToken.None)).ToList();

        var completion = Task.Run(async () =>
        {
            try
            {
                await Task.WhenAll(renderers).ConfigureAwait(false);
                output.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                output.Writer.TryComplete(ex);
            }
        }, CancellationToken.None);

        try
        {
            await foreach (var entries in output.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                foreach (var entry in entries)
                {
                    yield return entry;
                }
            }
        }
        finally
        {
            stop.Cancel();
            await Task.WhenAll(reader, completion).ConfigureAwait(false);
        }

        await reader.ConfigureAwait(false);
    }

    /// <summary>The whole plan collected in memory: for the CLI's check, the tests and small scopes.</summary>
    public async Task<DeliveryPlan> PlanAsync(
        FlowDefinition flow,
        ResolvedMapping resolved,
        IReadOnlyDictionary<string, string> parameters,
        SourceSelection selection,
        bool force = false,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(flow);
        var header = await OpenAsync(flow, resolved, parameters, selection, gate: !force, stored: null, ct: ct).ConfigureAwait(false);
        var summary = new PlanSummary();
        var entries = new List<PlanEntry>();
        await foreach (var entry in EntriesAsync(header, null, flow.Parallelism.EffectiveRenderThreads, summary, ct).ConfigureAwait(false))
        {
            entries.Add(entry);
        }

        return new DeliveryPlan { Header = header, Entries = entries, Summary = summary };
    }

    /// <summary>The tier-0 scope key: one flow instance per distinct parameter set.</summary>
    public static string ScopeKey(IReadOnlyDictionary<string, string> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return string.Join(";", parameters.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
    }

    private async Task PlanBatchAsync(PlanHeader header, List<SourceRecord> batch, List<PlanEntry> entries, CancellationToken ct)
    {
        var flow = header.Flow;
        var resolved = header.Mapping;
        var payloadName = header.PayloadName;
        var payload = payloadName is null ? null : flow.Source.Payloads.GetValueOrDefault(payloadName);
        var parts = header.Parts;
        var roles = PayloadParts.Roles(flow);
        var renderer = resolved.Renderer;
        var context = resolved.Context.Canonical();
        var rules = resolved.Context.RulesHash();
        var gatedSets = header.GatedCacheSets;
        var ordered = flow.Source.LastModified is not null;
        var fileWatermark = (payload is not null || parts is not null) && flow.Change.PayloadDetect == ChangeDetection.LastModified;
        var keyed = new List<(SourceRecord Record, DeliveryKey? Key, string SourceKey, string? Label, IReadOnlyList<string> Identities)>(batch.Count);
        foreach (var record in batch)
        {
            var key = renderer.DeriveKey(record.Row, out var values);
            keyed.Add((record, key, SourceKey.Display(resolved.Mapping.Dataset.System, values), renderer.Label(record.Row), renderer.Identities(record.Row)));
        }

        var existing = _ledger is null
            ? new Dictionary<DeliveryKey, RecordState>()
            : await _ledger.GetRecordsAsync(flow.Id, keyed.Where(k => k.Key is not null).Select(k => k.Key!.Value), ct).ConfigureAwait(false);

        // The keys of the page a source removed, with the moment each removal stands for (osdu/docs/reference/flow/removal.md):
        // one read a page, as the records are read.
        var removedKeys = _ledger is null
            ? new Dictionary<DeliveryKey, DateTime>()
            : await _ledger.RemovedKeysAsync(flow.Id, keyed.Where(k => k.Key is not null).Select(k => k.Key!.Value).ToList(), ct).ConfigureAwait(false);

        // Records whose documents refer to records the run has not looked up yet, and the questions they wait on.
        var deferred = new List<PendingRender>();
        var unanswered = new Questions();

        foreach (var (record, key, sourceKey, label, identities) in keyed)
        {
            ct.ThrowIfCancellationRequested();
            if (key is null)
            {
                entries.Add(new PlanEntry
                {
                    Key = null,
                    SourceKey = sourceKey,
                    SourceKeyJson = record.SourceKeyJson,
                    Label = label,
                    Identities = identities,
                    Origin = record.Origin,
                    Action = PlannedAction.Hold,
                    Reason = "dataset key incomplete: every key column must be non-empty",
                });
                continue;
            }

            var state = existing.GetValueOrDefault(key.Value);
            var (source, sourceProblem) = ReadSourceVersion(flow, record);
            var hasPayload = payload is not null || parts is not null;

            // What every entry says about the record and the version the source carries, whatever is decided about it.
            var basis = new PlanEntry
            {
                Key = key,
                SourceKey = sourceKey,
                SourceKeyJson = record.SourceKeyJson,
                Label = label,
                Identities = identities,
                TargetId = state?.TargetId,
                Existing = state,
                Action = PlannedAction.Hold,
                Reason = string.Empty,
                Origin = record.Origin,
                SourceFingerprint = source.Fingerprint,
                SourceModifiedUtc = source.ModifiedUtc,
            };

            // The record's access in OSDU is restricted (osdu/docs/reference/concepts/access-restriction.md): it is left exactly
            // as it is, whatever its row says, since a write would carry the ACL its mapping gives and show it again. Lifting
            // the restriction asks for it to be planned again.
            if (state?.RestrictionId is not null)
            {
                entries.Add(basis with
                {
                    Action = PlannedAction.Blocked,
                    Reason = state.RestrictedUtc is { } restricted
                        ? string.Create(CultureInfo.InvariantCulture, $"the record's access in OSDU is restricted since {restricted:u}; nothing is delivered to it until the restriction is lifted")
                        : "the record's access in OSDU is asked to be restricted; nothing is delivered to it until the restriction is lifted",
                });
                continue;
            }

            // A row the source read but cannot deliver as it stands (a child dataset over its ceiling).
            if (record.Hold is { } refusal)
            {
                entries.Add(basis with { Reason = refusal });
                continue;
            }

            // The source no longer holds the key, as a removal flow found: the ledger keeps it out, and the row is not delivered
            // unless it changed after the moment its removal stands for, which is the key coming back. A row the table does not
            // say when it changed is kept out too: nothing says it came back.
            if (key is { } removedKey && removedKeys.TryGetValue(removedKey, out var removedAt)
                && (record.Origin.UpdatedUtc is not { } changed || changed <= removedAt))
            {
                entries.Add(basis with
                {
                    Action = PlannedAction.Skip,
                    SkipTier = SkipTier.SourceRemoved,
                    Reason = string.Create(CultureInfo.InvariantCulture,
                        $"the source no longer holds this key (removed as of {removedAt:yyyy-MM-ddTHH:mm:ssZ}), and the row is not newer: it is kept out. A newer row delivers it again, and so does 'Deliver again' on the record's page"),
                });
                continue;
            }

            // A soft-deleted record row is not delivered: what OSDU holds is removed deliberately, through a removal
            // that records itself, never as a side effect of a row disappearing from a table. A row loaded again after its
            // mark is back, as SQLFlow's key match and a removal flow both take a mark off a key that comes back
            // (osdu/docs/reference/flow/removal-marks.md): it is decided as any other.
            if (record.DeletedUtc is { } deleted && (record.Origin.UpdatedUtc is not { } loaded || loaded <= deleted))
            {
                entries.Add(basis with
                {
                    Reason = $"the ingestion table marked the record row deleted at {Moment(deleted)}; a deleted row is never delivered. "
                        + "Remove the record from OSDU deliberately, or restore the row in the source.",
                    SourceDeletedUtc = deleted,
                });
                continue;
            }

            // A cache change is tagged against the values this record was built from and nobody has approved it:
            // OSDU keeps the document it has. The gate is a set membership test, not a column on the record, so
            // holding back millions of records costs one small query per run. It sits ahead of the change tiers on
            // purpose: the render context moved with the cache version, so tier 1 would otherwise re-render and
            // send exactly the update being held back.
            if (state?.CacheSetId is { } cacheSet && gatedSets.Contains(cacheSet))
            {
                entries.Add(basis with
                {
                    Action = PlannedAction.Skip,
                    SkipTier = SkipTier.Approval,
                    Reason = "a cache change is tagged against this record and is waiting for approval",
                });
                continue;
            }

            // A record held, failed, deleted or reverted earlier stays where it is until an operator releases it or the source
            // moves past the version it was left at (osdu/docs/reference/concepts/record-lifecycle.md, Record states). One
            // the ledger asked to plan again while it is blocked (a redelivery, a sync that found its row moved, a cache change
            // it was built from) is planned, and so is one held at its render under other rules than these: its error is what
            // the mapping it was rendered under gave, so it is rendered again under the mapping the flow pins now.
            if (state is { Blocked: true, PlanRequestedUtc: null } && ChangeDetector.StaysBlocked(state, source, ordered)
                && !ChangeDetector.HeldUnderOtherRules(state, rules))
            {
                entries.Add(basis with
                {
                    Action = PlannedAction.Blocked,
                    Reason = $"{state.Status.ToString().ToLowerInvariant()} since {state.UpdatedUtc:u}: {state.LastError ?? "no reason recorded"}; "
                        + (ChangeDetector.HeldAtRender(state)
                            ? "release the record, change the source, or change the mapping, template or parameters it renders with to plan it again"
                            : "release the record or change the source to plan it again"),
                });
                continue;
            }

            if (sourceProblem is not null)
            {
                entries.Add(basis with { Reason = sourceProblem });
                continue;
            }

            // An older version than the ledger holds, delivered or queued: a late row, or a row re-landed behind one
            // already sent. Sending it would take OSDU back in time, so it is skipped and the intake records the skip.
            if (source.ModifiedUtc is { } modified && ChangeDetector.NewestSourceModified(state) is { } newest && modified < newest)
            {
                var standing = state!.HasPendingWork && state.PendingSourceModifiedUtc == newest ? "queued" : "delivered";
                entries.Add(basis with
                {
                    Action = PlannedAction.Skip,
                    SkipTier = SkipTier.Stale,
                    Reason = $"the source carries the row as last modified {Moment(modified)}, older than the version last modified {Moment(newest)} already {standing}; OSDU keeps the newer version",
                });
                continue;
            }

            string? payloadHash = null;
            DateTime? payloadModified = null;
            PayloadLocation? payloadLocation = null;
            int? chunkCount = null;
            List<ResolvedPart>? resolvedParts = null;
            string? carriedComposite = null;
            if (parts is not null)
            {
                var resolution = await ResolvePartsAsync(flow, header.Parameters, record.Row, parts, fileWatermark, ct).ConfigureAwait(false);
                if (resolution.Refusal is { } problem)
                {
                    entries.Add(basis with { Reason = problem });
                    continue;
                }

                resolvedParts = resolution.Parts;
                payloadHash = CompositePayload.HashOf(resolution.Parts.Select(r => r.Part));
                payloadModified = resolution.Parts.Select(r => r.Modified).Where(m => m is not null).Max();
            }
            else if (payload is not null && PayloadRow(record, payload) is var (payloadRow, rowProblem) && (rowProblem is not null || payloadRow is null))
            {
                // A payload a step supplies (osdu/docs/reference/flow/enrich-bulk.md) is named by the step's one row: a record with
                // none has no payload, and one with several is held, since it has one set of bulk data.
                if (rowProblem is not null)
                {
                    entries.Add(basis with { Reason = rowProblem });
                    continue;
                }

                hasPayload = false;
            }
            else if (payload is not null)
            {
                var row = PayloadRow(record, payload).Row!;
                var resolution = PayloadLocations.Resolve(flow, header.Parameters, row, payloadName!);
                if (resolution.Refusal is { } problem)
                {
                    entries.Add(basis with { Reason = problem });
                    continue;
                }

                payloadLocation = resolution.Location;
                if (fileWatermark)
                {
                    // The files are the payload's watermark: listing them is the only way to see a rewrite.
                    var files = PayloadFiles.Of(await _payloads.ListAsync(payloadLocation!.Value.Folder, payloadLocation.Value.Pattern, ct).ConfigureAwait(false));
                    if (files.Count == 0)
                    {
                        entries.Add(basis with { Reason = $"no payload files under {payloadLocation}; the payload's watermark is its files, so there is nothing to compare or send" });
                        continue;
                    }

                    chunkCount = files.Count;
                    payloadModified = files.ModifiedUtc;
                    // A declared content hash stays the final check; without one the files' names, sizes and times are the payload's identity.
                    payloadHash = payload.HashColumn is { } hashColumn ? row.GetString(hashColumn) : files.Signature;
                }
                else
                {
                    payloadHash = row.GetString(payload.HashColumn!);
                }

                if (string.IsNullOrWhiteSpace(payloadHash))
                {
                    entries.Add(basis with { Reason = $"payload '{payloadName}' takes its content hash from column '{payload.HashColumn}', which this row leaves empty" });
                    continue;
                }
            }

            // Work already queued for the record counts as what OSDU will hold only when this run can send it: its document
            // is in a work batch where the run reads its work from. One queued on another node (a part of a split delivery
            // that failed or ran again elsewhere, a run that resumed on another node) cannot land from here, so the record is
            // rendered again and the render replaces it, rather than being passed over for work no drain of this run can read.
            var queueReadable = state is not { HasPendingWork: true } || header.Queued is null
                || await header.Queued.ReadableAsync(state, ct).ConfigureAwait(false);

            // The payload is compared under the names the ledger holds it under: with the rules and the source where they were, a
            // render would give the same names, so only its files can have moved.
            var expected = queueReadable ? ChangeDetector.Expected(state) : state;
            var expectedHash = HashUnder(expected?.BulkNames, payloadHash, resolvedParts);
            if (!header.RenderEvery && ChangeDetector.CanSkipWithoutRender(expected, source, expectedHash, context, flow.Change))
            {
                entries.Add(basis with
                {
                    Action = PlannedAction.Skip,
                    SkipTier = SkipTier.Fingerprint,
                    Reason = state!.HasPendingWork
                        ? "source version, payload hash and render context equal the version already queued"
                        : "source version, payload hash and render context unchanged",
                    PayloadHash = expectedHash,
                    PayloadModifiedUtc = payloadModified,
                });
                continue;
            }

            var pending = new PendingRender
            {
                Record = record,
                Basis = basis,
                State = state,
                HasPayload = hasPayload,
                PayloadHash = payloadHash,
                PayloadModifiedUtc = payloadModified,
                PayloadLocation = payloadLocation,
                ChunkCount = chunkCount,
                Parts = resolvedParts,
                CarriedComposite = carriedComposite,
                QueueReadable = queueReadable,
            };

            var questions = await FinishRecordAsync(header, pending, payload, parts, roles, entries, final: false, ct).ConfigureAwait(false);
            if (questions is not null)
            {
                // The document refers to records the run has not looked up yet. What the plan resolved about this
                // record is kept as it stands, and the record finishes once the batch's questions have been asked.
                deferred.Add(pending);
                unanswered.AddRange(questions);
            }
        }

        // The batch's questions are asked in one round, however many records asked them, and the waiting records render
        // again. A record whose next findBy line now needs asking goes round again; every round answers at least one
        // line of every record still waiting, so the rounds are bounded by the longest findBy list, and the last one
        // holds whatever is still unanswered rather than loop. A flow with enrich: steps renders each step once everything
        // before it is answered, so its rounds are its mapping's and every step's, one after another.
        var rounds = resolved.SearchRounds;
        for (var round = 1; deferred.Count > 0; round++)
        {
            await renderer.Search.AnswerAsync(unanswered.Asked, ct).ConfigureAwait(false);
            var final = round >= rounds;
            var waiting = new List<PendingRender>();
            unanswered = new Questions();
            foreach (var pending in deferred)
            {
                ct.ThrowIfCancellationRequested();
                var questions = await FinishRecordAsync(header, pending, payload, parts, roles, entries, final, ct).ConfigureAwait(false);
                if (questions is not null)
                {
                    waiting.Add(pending);
                    unanswered.AddRange(questions);
                }
            }

            deferred = waiting;
        }

        await NameReasonsAsync(header, entries, ct).ConfigureAwait(false);
    }

    /// <summary>The most cache changes a plan reads for one version its records were last rendered against.</summary>
    internal const int MaxCacheChangesRead = 2000;

    /// <summary>
    /// Names what the batch's deliveries were asked and reached by, from the ledger: who asked a record asked to be planned
    /// again (one read of the audit trail for the batch's requested deliveries), and which cache changes reached a record whose
    /// cache moved (read once a plan for each version its records were last rendered against). Only deliveries are named, so a
    /// plan that sends nothing reads nothing more.
    /// </summary>
    private async Task NameReasonsAsync(PlanHeader header, List<PlanEntry> entries, CancellationToken ct)
    {
        if (_ledger is null)
        {
            return;
        }

        var asked = new List<(DeliveryKey Key, DateTime AskedUtc)>();
        var cached = false;
        foreach (var entry in entries)
        {
            if (entry is not { Why: { } why, Key: { } key })
            {
                continue;
            }

            if (why.Triggers.FirstOrDefault(t => t.Kind == ReasonKinds.Requested) is { At: { } at })
            {
                asked.Add((key, at));
            }

            cached |= why.Triggers.Any(t => t is { Kind: ReasonKinds.CacheChanged, From: not null }) && entry.Existing?.CacheSetId is not null;
        }

        if (asked.Count == 0 && !cached)
        {
            return;
        }

        var origins = asked.Count == 0
            ? new Dictionary<DeliveryKey, PlanRequestOrigin>()
            : await _ledger.PlanRequestOriginsAsync(header.Flow.Id, asked, ct).ConfigureAwait(false);
        var scope = header.Mapping.Context.CacheScope;
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i] is not { Why: { } why, Key: { } key } entry)
            {
                continue;
            }

            var named = new List<ReasonTrigger>(why.Triggers.Count);
            foreach (var trigger in why.Triggers)
            {
                if (trigger.Kind == ReasonKinds.Requested && origins.TryGetValue(key, out var origin))
                {
                    named.Add(trigger with { ActivityId = origin.ActivityId, Activity = origin.Kind, Actor = origin.Actor, Detail = null });
                }
                else if (trigger is { Kind: ReasonKinds.CacheChanged, From: { } from } && scope is not null && entry.Existing?.CacheSetId is { } set)
                {
                    var changes = await header.CacheChanges
                        .GetOrAdd(from, v => _ledger.CacheChangesBetweenAsync(scope, v, header.Reasons.CacheVersion, MaxCacheChangesRead, ct))
                        .ConfigureAwait(false);
                    var reaching = changes.Where(c => c.SetIds.Contains(set)).ToList();
                    named.Add(reaching.Count == 0
                        ? trigger
                        : trigger with
                        {
                            Names = [.. reaching.Take(DeliveryReasons.MaxNames).Select(c => $"change {c.TagId.ToString(CultureInfo.InvariantCulture)}: {c.TypeName} '{c.ItemId}', {c.Path} {c.Change}")],
                            More = Math.Max(0, reaching.Count - DeliveryReasons.MaxNames),
                        });
                }
                else
                {
                    named.Add(trigger);
                }
            }

            var told = why with { Triggers = named };
            var said = why.Summary();
            entries[i] = entry with
            {
                Why = told,
                Reason = entry.Reason.EndsWith(said, StringComparison.Ordinal) ? entry.Reason[..^said.Length] + told.Summary() : entry.Reason,
            };
        }
    }

    /// <summary>
    /// How many rounds of questions a batch can need: two per findBy line of the search entry with the most, since a render
    /// asks a search entry's lines one at a time, and a line that finds nothing exactly may ask again regardless of case
    /// where the partition keeps a lowercased copy of text. A $coalesce node asks its searching alternatives one after
    /// another, so it counts the lines of all of them. A mapping that reads its records' parent reads it in one round of its
    /// own, which a $coalesce may reach only after its searching alternatives, and one that links its records' children looks
    /// them up in one more, since a $when on a link may read what an earlier round gave. Each round answers what the one
    /// before it asked.
    /// </summary>
    internal static int SearchRounds(MappingDefinition mapping)
        => (2 * mapping.Entries
            .Select(e => e.ValueNodes.Where(node => node.Source?.Kind == MappingSourceKind.Search).Sum(node => node.FindBy.Count))
            .Where(lines => lines > 0)
            .DefaultIfEmpty(1)
            .Max()) + (mapping.ReadsParent ? 1 : 0) + (mapping.LinksChildren ? 1 : 0);

    /// <summary>The distinct questions a batch's records wait on, in the order they were first asked.</summary>
    private sealed class Questions
    {
        private readonly HashSet<PlatformQuestion> _seen = [];
        private readonly List<PlatformQuestion> _asked = [];

        public IReadOnlyCollection<PlatformQuestion> Asked => _asked;

        public void AddRange(IEnumerable<PlatformQuestion> questions)
        {
            foreach (var question in questions)
            {
                if (_seen.Add(question))
                {
                    _asked.Add(question);
                }
            }
        }
    }

    /// <summary>
    /// Why a record whose render gives another OSDU id than the one it claimed is held: which two ids, and the two ways on.
    /// The record is the same one (its delivery key, made from <c>dataset.system</c> and the key's values, did not move), so
    /// what moved its id is one of the id's other parts: what its unique segment is made from (<c>dataset.idFrom</c>), the
    /// entity type of the kind the mapping renders, or the partition the id is minted in (<c>dataPartition</c>). A changed
    /// system or key never reaches here: it makes another delivery key, and so another record.
    /// </summary>
    internal static string ChangedTargetId(string claimed, string rendered)
        => $"the mapping now gives this record the OSDU id {rendered}, and the record claimed {claimed} when it first queued a document; "
            + "a record keeps the OSDU id it claimed, so nothing is sent. To deliver the flow's records under the ids the mapping gives now, "
            + "remove them from OSDU (the record scope) and either deliver them under a ledger of their own (ledger:, or interfaces.<name>.ledger), "
            + "which keeps their history, or delete them from the ledger with the removal, after which the next run delivers the rows as new records; "
            + "or put back what moved the id: the mapping's dataset.idFrom, the entity type of the kind it renders, or the partition the flow mints ids in (dataPartition)";

    /// <summary>
    /// The record's document, the change it amounts to, and the entry the plan records for it: everything after the
    /// point where the record's payload has been resolved.
    /// </summary>
    /// <remarks>
    /// A mapping that resolves a reference by searching the platform renders a record the run has asked nothing about
    /// yet as unfinished, naming what it needs. That is returned rather than recorded, so the caller can ask the whole
    /// batch's questions in one go and finish the record from here, without resolving its payload again. Called with
    /// <paramref name="final"/>, the questions have been asked and an answer that never came holds the record instead.
    /// </remarks>
    /// <returns>The questions the record needs answered, or null when its entry has been recorded.</returns>
    private async Task<IReadOnlyList<PlatformQuestion>?> FinishRecordAsync(
        PlanHeader header,
        PendingRender pending,
        FlowPayload? payload,
        IReadOnlyList<PayloadPart>? parts,
        IReadOnlyList<string> roles,
        List<PlanEntry> entries,
        bool final,
        CancellationToken ct)
    {
        var record = pending.Record;
        var basis = pending.Basis;
        var state = pending.State;
        var hasPayload = pending.HasPayload;
        var payloadHash = pending.PayloadHash;
        var payloadModified = pending.PayloadModifiedUtc;
        var payloadLocation = pending.PayloadLocation;
        var chunkCount = pending.ChunkCount;
        var resolvedParts = pending.Parts;
        var carriedComposite = pending.CarriedComposite;
        var flow = header.Flow;
        var payloadName = header.PayloadName;

        // The record as it is sent: the flow's mapping and, for a flow with enrich: steps, every step over it, so the document
        // hashed and compared below is the whole record whichever part of its chain changed. A flow whose steps leave work for
        // the delivery reads what the record's last delivery kept of its steps set aside on their holds; and a step set aside
        // whose files cannot be found where its row says is held, the record rendered again without it, once for each step.
        var inputs = header.Mapping.HasStepWork ? new ChainInputs { Kept = KeptSteps.From(state) } : ChainInputs.None;
        RenderResult render;
        while (true)
        {
            render = header.Mapping.Render(record, inputs);

            // What the rules judged once a run found reaches the records it names, among their own findings.
            if (!header.RunRows.IsEmpty)
            {
                render = render with { Assertions = header.RunRows.Apply(record, render.Assertions) };
            }

            if (render.IsIncomplete)
            {
                if (!final)
                {
                    return render.Unanswered;
                }

                // Every question was put to the platform and some came back without an answer, which a search that answers
                // all it is given never does. The references that depend on them are unknown, so the record is held rather
                // than sent without them.
                render = render with
                {
                    Holds = [.. render.Holds, .. render.Unanswered.Select(MappingRenderer.Unanswerable)],
                    Unanswered = [],
                };
            }

            if (!render.IsHeld && EdsRecordRules.Hold(flow.Target.Eds, render.Document) is { } unusable)
            {
                // A record External Data Services could not use is held before anything is sent, whichever route writes it.
                render = render with { Holds = [unusable] };
            }

            // A record an operator gave a new OSDU id, because OSDU lost the one it claimed, is written under that id whatever
            // its mapping makes from its key: the assigned id is the record's own from then on.
            if (state is { TargetIdAssignedUtc: not null, ClaimedTargetId: { } assigned } && !render.IsHeld && render.TargetId is { } made
                && !string.Equals(made, assigned, StringComparison.Ordinal))
            {
                render = render.Under(assigned);
            }

            // A record keeps the OSDU id it claimed when it first queued a document. A render that gives it another one (its
            // mapping's dataset.idFrom or the entity type of its kind changed, or the partition the flow mints ids in) is never
            // sent: the document would land on a second OSDU record while the ledger, and every removal and read back, still
            // names the first. A changed dataset.system or key makes another delivery key, so another record, and never this. An
            // assigned id is not the mapping's to give, so a record that has one is never held for the id its mapping makes.
            if (state is { TargetIdAssignedUtc: null, ClaimedTargetId: { } claimed } && render.TargetId is { } rendered && !string.Equals(claimed, rendered, StringComparison.Ordinal))
            {
                render = render with { Holds = [.. render.Holds, ChangedTargetId(claimed, rendered)] };
            }

            if (render.IsHeld)
            {
                entries.Add(basis with
                {
                    // A record that claimed an id is held under it, whatever this render gives.
                    TargetId = state?.ClaimedTargetId ?? render.TargetId,
                    Reason = string.Join("; ", render.Holds),
                    Render = render,
                    PayloadHash = payloadHash,
                    PayloadModifiedUtc = payloadModified,
                });
                return null;
            }

            if (!header.Mapping.HasStepWork)
            {
                break;
            }

            // The datasets the record's steps register: each one's files, found where its row says, and their content hash,
            // which the record's document hash takes in, so new files plan the record again though the document is the same.
            var (withParts, problem, aside) = EnrichParts.Resolve(flow, header.Parameters, record, render, header.Mapping.Steps, state, hasPayload);
            if (aside is not null && !inputs.Holding.ContainsKey(aside.Step))
            {
                inputs = inputs.Hold(aside.Step, aside.Reason);
                continue;
            }

            problem ??= aside is null ? null : $"enrich.{aside.Step}: {aside.Reason}";
            if (problem is not null)
            {
                entries.Add(basis with
                {
                    TargetId = state?.ClaimedTargetId ?? render.TargetId,
                    Reason = problem,
                    Render = render,
                    PayloadHash = payloadHash,
                    PayloadModifiedUtc = payloadModified,
                });
                return null;
            }

            render = withParts;
            break;
        }

        // A curve a redirect gave another name takes its bulk column with it, so the names are part of what the payload is: its
        // hash covers them, and a changed name alone sends the record and its bulk data together.
        var (renamed, unnameable) = header.NamesBulkByCurve ? BulkNames.Of(render) : default;
        var bulkNames = renamed?.Encode();
        var filesHash = payloadHash;
        if (hasPayload)
        {
            payloadHash = HashUnder(bulkNames, payloadHash, resolvedParts);
            if (bulkNames is not null)
            {
                resolvedParts = resolvedParts?.Select(r => r with { Part = BulkNames.WithBulkHash(r.Part, hash => BulkNames.PayloadHash(hash, bulkNames)!) }).ToList();
            }

            if (unnameable is not null)
            {
                Hold(unnameable);
                return null;
            }
        }

        var decision = ChangeDetector.DecideWithQueue(state, render.MetadataHash, payloadHash, hasPayload, flow.Change, pending.QueueReadable);
        var carriedPayload = false;
        if (decision.DeliverPayload && payloadModified is { } filesModified && ChangeDetector.NewestPayloadModified(state) is { } newestPayload && filesModified < newestPayload)
        {
            var why = $"the payload files are last modified {Moment(filesModified)}, older than the payload last modified {Moment(newestPayload)} already delivered or queued";
            if (state is { HasPendingWork: true, PendingPayload: true } && state.PendingPayloadModifiedUtc == newestPayload)
            {
                // The newer payload is still queued: the new document replaces the queue, but that payload goes with it.
                carriedPayload = true;
                payloadModified = state.PendingPayloadModifiedUtc;
                if (parts is not null)
                {
                    var (kept, keptHash, unreadable) = CarriedParts(state, bulkNames);
                    if (unreadable is not null)
                    {
                        Hold(unreadable);
                        return null;
                    }

                    carriedComposite = kept;
                    payloadHash = keptHash;
                }
                else
                {
                    payloadLocation = state.PendingPayloadLocation is { } stored ? PayloadLocation.Parse(stored) : payloadLocation;
                    payloadHash = BulkNames.CarriedHash(state.PendingPayloadHash, state.PendingBulkNames, bulkNames);
                }

                chunkCount = null;
                decision = decision with { Reason = $"{decision.Reason}; {why}, so the newer payload already queued is kept" };
            }
            else if (decision.DeliverMetadata)
            {
                decision = decision with
                {
                    Action = decision.Action == PlannedAction.Create ? PlannedAction.Create : PlannedAction.UpdateMetadata,
                    DeliverPayload = false,
                    Reason = $"{decision.Reason}; {why}, so only the metadata is sent",
                };
            }
            else
            {
                decision = new ChangeDecision(PlannedAction.Skip, SkipTier.Stale, false, false, decision.Basis) { Reason = $"{why}; OSDU keeps the newer payload" };
            }
        }

        // A record and its bulk data never carry different names: with the bulk data OSDU holds staying as it is, a record whose
        // curves go under other names than that bulk was sent with is held rather than sent on its own.
        if (decision is { DeliverMetadata: true, DeliverPayload: false } && header.NamesBulkByCurve && state?.PayloadHash is not null
            && !string.Equals(state.BulkNames, bulkNames, StringComparison.Ordinal))
        {
            Hold(OtherNames(state.BulkNames, bulkNames, decision.Reason));
            return null;
        }

        // The reason speaks of the files: names alone that changed are the mapping's or the cache's change, which it names.
        var statedHash = !carriedPayload && state?.PayloadHash is { } heldHash && string.Equals(HashUnder(state.BulkNames, filesHash, pending.Parts), heldHash, StringComparison.Ordinal)
            ? heldHash
            : payloadHash;
        var row = new ReasonSource(new SourceVersion(basis.SourceFingerprint, basis.SourceModifiedUtc), basis.Origin.UpdatedUtc, statedHash);
        if (decision.Action == PlannedAction.Skip)
        {
            entries.Add(basis with
            {
                TargetId = render.TargetId,
                Action = PlannedAction.Skip,
                SkipTier = decision.SkipTier,
                Reason = decision.Reason,
                Render = render,
                BulkNames = hasPayload ? bulkNames : null,
                PayloadHash = payloadHash,
                PayloadModifiedUtc = payloadModified,
                Paths = KeptPathsOf(state, decision, render),

                // A render identical to what OSDU holds says what moved to render it, so the record's history shows that a
                // mapping, a cache or a request reached it although nothing was sent. One identical to queued work says nothing.
                Why = decision.SkipTier == SkipTier.ContentHash && decision.Basis.Queue == QueueComparison.None
                    ? header.Reasons.ForUnchanged(state, decision, row)
                    : null,
            });
            return null;
        }

        string? payloadText = payloadLocation?.ToString();
        if (decision.DeliverPayload && parts is not null)
        {
            // Each part's files are counted the way a single payload's are; the parts are listed with the parts the
            // delivery sends whatever their hashes say, and that list is what the ledger keeps as the payload.
            string? problem = null;
            if (carriedComposite is not null)
            {
                payloadText = carriedComposite;
            }
            else
            {
                (chunkCount, problem) = await CountPartsAsync(flow, record.Row, resolvedParts!, ct).ConfigureAwait(false);
                payloadText = problem is null
                    ? new CompositePayload(resolvedParts!.Select(r => r.Part).ToList(), PayloadParts.Forced(state?.PayloadHash, flow.Change, roles)).Encode()
                    : null;
                problem ??= CompositePayload.TooLong(payloadText!);
            }

            if (problem is not null)
            {
                entries.Add(basis with
                {
                    TargetId = render.TargetId,
                    Reason = problem,
                    Render = render,
                    PayloadHash = payloadHash,
                    PayloadModifiedUtc = payloadModified,
                });
                return null;
            }
        }
        else if (decision.DeliverPayload)
        {
            // The record row can declare how many files the payload has, which spares a storage listing per
            // record here (the drain lists them when it streams them anyway); without it they are listed. A
            // payload carried over from the queue was prepared by an earlier read, so its count is listed too.
            chunkCount ??= carriedPayload ? null : DeclaredChunkCount(payload!, PayloadRow(record, payload!).Row ?? record.Row);
            if (chunkCount is null)
            {
                var files = await _payloads.ListAsync(payloadLocation!.Value.Folder, payloadLocation.Value.Pattern, ct).ConfigureAwait(false);
                chunkCount = files.Count;
            }

            if (chunkCount == 0)
            {
                entries.Add(basis with
                {
                    TargetId = render.TargetId,
                    Reason = $"payload hash present but no files under {payloadLocation}",
                    Render = render,
                    PayloadHash = payloadHash,
                    PayloadModifiedUtc = payloadModified,
                });
                return null;
            }
        }

        // Why it is sent, from what the plan already holds: the record's ledger state, the row and the run's rules; and the
        // paths of the document it sends, which name what changed and which the ledger keeps once it lands.
        var paths = decision.DeliverMetadata ? RenderPaths.Of(render.Canonical) : null;
        var reason = header.Reasons.For(state, decision, row, paths);
        entries.Add(basis with
        {
            TargetId = render.TargetId,
            Action = decision.Action,
            SkipTier = decision.SkipTier,
            Reason = $"{decision.Reason}: {reason.Summary()}",
            Render = render,
            BulkNames = hasPayload ? bulkNames : null,
            PayloadHash = payloadHash,
            PayloadModifiedUtc = payloadModified,
            PayloadLocation = decision.DeliverPayload ? payloadText : null,
            ChunkCount = decision.DeliverPayload ? chunkCount : null,
            DeliverMetadata = decision.DeliverMetadata,
            DeliverPayload = decision.DeliverPayload,
            Why = reason,
            Paths = paths,
            ReplacesUnreadable = decision.Basis.Queue == QueueComparison.UnreadableQueued,

            // Only a document that is sent can point at a record that is not there yet; a payload alone changes no reference.
            References = decision.DeliverMetadata ? header.References.Read(render.Document, render.TargetId) : [],
        });

        return null;

        void Hold(string why) => entries.Add(basis with
        {
            TargetId = render.TargetId,
            Reason = why,
            Render = render,
            BulkNames = hasPayload ? bulkNames : null,
            PayloadHash = payloadHash,
            PayloadModifiedUtc = payloadModified,
        });
    }

    /// <summary>
    /// The hash of a record's payload sent under <paramref name="names"/>: of one payload set, or of its parts, whose bulk data
    /// alone the names are of. Without names it is the hash the files gave, as it always was.
    /// </summary>
    private static string? HashUnder(string? names, string? payloadHash, List<ResolvedPart>? parts)
        => names is null ? payloadHash
            : parts is null ? BulkNames.PayloadHash(payloadHash, names)
            : CompositePayload.HashOf(parts.Select(r => BulkNames.WithBulkHash(r.Part, hash => BulkNames.PayloadHash(hash, names)!)));

    /// <summary>
    /// The queued payload in parts that goes with a later document, under the names that document gives the bulk data: as it
    /// was queued when the names did not change, and why it cannot be read otherwise.
    /// </summary>
    private static (string? Location, string? Hash, string? Problem) CarriedParts(RecordState state, string? names)
    {
        if (state.PendingPayloadLocation is not { } stored || string.Equals(state.PendingBulkNames, names, StringComparison.Ordinal))
        {
            return (state.PendingPayloadLocation, state.PendingPayloadHash, null);
        }

        try
        {
            var queued = BulkNames.WithBulkHash(CompositePayload.Decode(stored), hash => BulkNames.CarriedHash(hash, state.PendingBulkNames, names)!);
            var text = queued.Encode();
            return (text, CompositePayload.HashOf(queued.Parts), CompositePayload.TooLong(text));
        }
        catch (DeliveryException ex)
        {
            return (null, null, ex.Message);
        }
    }

    /// <summary>Why a record is held whose curves changed names while its bulk data is not sent again.</summary>
    private static string OtherNames(string? held, string? now, string decided)
    {
        string Said(string? names) => names is null ? "every curve under the name its source files give it" : $"the curve(s) {BulkNames.Describe(names)}";
        return $"the record now names {Said(now)}, and OSDU holds its bulk data with {Said(held)}, which this plan does not send again ({decided}); "
            + "a record and its bulk data never go under different names, so nothing is sent. Bring the payload files up to date, or redeliver the record's payload";
    }

    /// <summary>
    /// The paths of a document a skip found identical to the one OSDU holds, for a record the ledger keeps none of (delivered
    /// before it kept them): OSDU holds this very document, so its paths are the record's from now on, and its next delivery
    /// can name what it changes. Null for every other skip, so a plan computes paths for a record once.
    /// </summary>
    private static RenderPaths? KeptPathsOf(RecordState? state, ChangeDecision decision, RenderResult render)
        => decision.SkipTier == SkipTier.ContentHash && decision.Basis.Queue == QueueComparison.None
            && state is { Status: RecordStatus.Delivered, RenderPaths: null, HasPendingWork: false, MetadataHash: not null }
            && string.Equals(state.MetadataHash, render.MetadataHash, StringComparison.Ordinal)
                ? RenderPaths.Of(render.Canonical)
                : null;

    /// <summary>
    /// The version the record carries: the ingestion fingerprint the source computed, completed with the business
    /// version when the flow declares <c>source.lastModified</c>; or why that column cannot be read.
    /// </summary>
    private static (SourceVersion Version, string? Problem) ReadSourceVersion(FlowDefinition flow, SourceRecord record)
    {
        var fingerprint = record.Version.Fingerprint;
        if (flow.Source.LastModified is not { } column)
        {
            return (SourceVersion.Of(fingerprint), null);
        }

        return LastModifiedColumn.TryRead(record.Row, column, out var modified, out var problem)
            ? (new SourceVersion(fingerprint, modified), null)
            : (default, problem);
    }

    private static string Moment(DateTime utc)
        => Json.CanonicalJson.FormatDateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)));

    /// <summary>One part of a record's payload as the plan resolved it, with the modified time of its files when they were listed.</summary>
    private sealed record ResolvedPart(CompositePayloadPart Part, PayloadPart Declared, DateTime? Modified);

    /// <summary>
    /// What the plan resolved about a record before its document was rendered: the record, what every entry says about
    /// it, and its payload. A record whose references the run must look up first finishes from here, so its payload is
    /// never resolved, or its files listed, twice.
    /// </summary>
    private sealed record PendingRender
    {
        public required SourceRecord Record { get; init; }

        public required PlanEntry Basis { get; init; }

        public required RecordState? State { get; init; }

        public required bool HasPayload { get; init; }

        public string? PayloadHash { get; init; }

        public DateTime? PayloadModifiedUtc { get; init; }

        public PayloadLocation? PayloadLocation { get; init; }

        public int? ChunkCount { get; init; }

        public List<ResolvedPart>? Parts { get; init; }

        public string? CarriedComposite { get; init; }

        /// <summary>Whether the run can read the document of the work already queued for the record; true when none is queued.</summary>
        public bool QueueReadable { get; init; } = true;
    }

    /// <summary>
    /// Each part's location and content hash, from the record's row as a single payload's are: the location column under
    /// the part's root, and the hash column (or, when the flow takes the files' modified times, the files themselves). An
    /// optional part whose row names no folder, or whose folder holds no files, is kept as a part without files; any other
    /// part that cannot say where its files are, or what they hold, holds the record.
    /// </summary>
    private async Task<(List<ResolvedPart> Parts, string? Refusal)> ResolvePartsAsync(
        FlowDefinition flow, IReadOnlyDictionary<string, string> parameters, SourceRow row, IReadOnlyList<PayloadPart> parts, bool fileWatermark, CancellationToken ct)
    {
        var resolved = new List<ResolvedPart>(parts.Count);
        foreach (var part in parts)
        {
            var declared = flow.Source.Payloads[part.Payload];
            if (part.Optional && declared.LocationColumn is { } column && string.IsNullOrWhiteSpace(row.GetString(column)))
            {
                resolved.Add(new ResolvedPart(new CompositePayloadPart(part.Role, part.Payload, null, CompositePayload.NoFiles), part, null));
                continue;
            }

            var resolution = PayloadLocations.Resolve(flow, parameters, row, part.Payload);
            if (resolution.Refusal is { } refusal)
            {
                return (resolved, refusal);
            }

            var location = resolution.Location!.Value;
            string? hash;
            DateTime? modified = null;
            if (fileWatermark)
            {
                var files = PayloadFiles.Of(await _payloads.ListAsync(location.Folder, location.Pattern, ct).ConfigureAwait(false));
                if (files.Count == 0)
                {
                    if (part.Optional)
                    {
                        resolved.Add(new ResolvedPart(new CompositePayloadPart(part.Role, part.Payload, null, CompositePayload.NoFiles), part, null));
                        continue;
                    }

                    return (resolved, $"no payload files under {location} for payload '{part.Payload}'; the payload's watermark is its files, so there is nothing to compare or send");
                }

                modified = files.ModifiedUtc;
                hash = declared.HashColumn is { } hashColumn ? row.GetString(hashColumn) : files.Signature;
            }
            else
            {
                hash = row.GetString(declared.HashColumn!);
            }

            if (string.IsNullOrWhiteSpace(hash))
            {
                return (resolved, $"payload '{part.Payload}' takes its content hash from column '{declared.HashColumn}', which this row leaves empty");
            }

            resolved.Add(new ResolvedPart(new CompositePayloadPart(part.Role, part.Payload, location.ToString(), hash), part, modified));
        }

        return (resolved, null);
    }

    /// <summary>
    /// How many files the parts of a record hold together, each counted from its declared count column or listed, and
    /// why the record is held when a part with a folder holds no file.
    /// </summary>
    private async Task<(int? Count, string? Problem)> CountPartsAsync(FlowDefinition flow, SourceRow row, List<ResolvedPart> parts, CancellationToken ct)
    {
        var total = 0;
        foreach (var resolved in parts)
        {
            if (resolved.Part.Location is not { } text)
            {
                continue;
            }

            var count = DeclaredChunkCount(flow.Source.Payloads[resolved.Part.Payload], row);
            if (count is null)
            {
                var location = PayloadLocation.Parse(text);
                count = (await _payloads.ListAsync(location.Folder, location.Pattern, ct).ConfigureAwait(false)).Count;
            }

            if (count == 0)
            {
                return (null, $"payload '{resolved.Part.Payload}' has a content hash but no files under {text}");
            }

            total += count.Value;
        }

        return (total, null);
    }

    /// <summary>
    /// The row that names <paramref name="payload"/>'s files for <paramref name="record"/>: the record's own, or for a payload a
    /// step supplies (osdu/docs/reference/flow/enrich-bulk.md) the step's one row, none when the record has no row of it; or why
    /// the record is held, for a record with several rows of the step.
    /// </summary>
    private static (SourceRow? Row, string? Problem) PayloadRow(SourceRecord record, FlowPayload payload)
    {
        if (payload.Step is not { } step)
        {
            return (record.Row, null);
        }

        var rows = record.ScopeRows(step);
        return rows.Count switch
        {
            0 => (null, null),
            1 => (rows[0], null),
            _ => (null, string.Create(CultureInfo.InvariantCulture,
                $"enrich.{step}: the step names the record's bulk data by its one row, and its dataset holds {rows.Count} rows for this record; join it on more columns, so each record has one")),
        };
    }

    private static int? DeclaredChunkCount(FlowPayload payload, SourceRow row)
    {
        if (payload.ChunkCountColumn is not { } column)
        {
            return null;
        }

        return row.Get(column) switch
        {
            long l when l >= 0 => (int)Math.Min(l, int.MaxValue),
            // A count is a whole number: a fraction, NaN or Infinity declares no count rather than a truncated one.
            double d when d >= 0 && double.IsFinite(d) && Math.Floor(d) == d => (int)Math.Min(d, int.MaxValue),
            decimal m when m >= 0 && decimal.Truncate(m) == m => (int)Math.Min(m, int.MaxValue),
            string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0 => (int)Math.Min(parsed, int.MaxValue),
            _ => null,
        };
    }
}

public static class PlanFormatting
{
    public static string Describe(PlanEntry e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var action = e.Action switch
        {
            PlannedAction.Skip => e.SkipTier switch
            {
                SkipTier.Fingerprint => "skip (tier 1)",
                SkipTier.Approval => "skip (awaiting approval)",
                SkipTier.Stale => "skip (stale)",
                SkipTier.SourceRemoved => "skip (removed by the source)",
                _ => "skip (tier 2)",
            },
            PlannedAction.Create => "create",
            PlannedAction.UpdateMetadata => "update metadata",
            PlannedAction.UpdatePayload => "update payload",
            PlannedAction.UpdateBoth => "update metadata+payload",
            PlannedAction.Hold => "hold",
            PlannedAction.Blocked => "blocked",
            _ => e.Action.ToString().ToLowerInvariant(),
        };
        var chunks = e.ChunkCount is { } c ? $", {c.ToString(CultureInfo.InvariantCulture)} file(s)" : string.Empty;
        var label = e.Label is null ? string.Empty : $" [{e.Label}]";
        var asserted = e.IsDelivery && e.Render?.Assertions is { Failed: > 0 } findings
            ? "; " + (findings.Holds ? "to be held before it is sent, as " : string.Empty) + findings.Summary()
            : string.Empty;
        return $"{action,-24} {e.SourceKey}{label}  {e.TargetId ?? "-"}  ({e.Reason}{chunks}{asserted})";
    }
}
