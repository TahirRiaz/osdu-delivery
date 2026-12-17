using System.Globalization;
using Microsoft.Extensions.Logging;
using SqlFlow.Core;
using SqlFlow.Core.Ingestion;
using SqlFlow.Core.Runs;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Snapshots;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Source;

namespace SqlFlow.Delivery.Engine.Removals;

/// <summary>What one removal of a run came to, as the run's result and the flow's page show it.</summary>
public sealed record RemovalEntryOutcome
{
    public required string Entry { get; init; }

    /// <summary>The delivery flow (and interface) whose ledger it compared and wrote to.</summary>
    public required string DeliveryFlow { get; init; }

    /// <summary>The removal run's number in the partition; null when the removal stopped before it opened one.</summary>
    public long? RemovalRunId { get; init; }

    /// <summary>completed, guarded or failed.</summary>
    public required string Status { get; init; }

    public required RemovalTally Tally { get; init; }

    /// <summary>The ledger's deletions still pending once the run was done: what the next run takes.</summary>
    public long Pending { get; init; }

    /// <summary>The ledger's deletions this removal found that wait for an operator's approval.</summary>
    public long AwaitingApproval { get; init; }

    /// <summary>For a plan: whether the guard would hold what the removal found.</summary>
    public bool WouldHold { get; init; }

    /// <summary>What the undo did with what unfinished deliveries of the records left.</summary>
    public UndoSummary? Undone { get; init; }

    /// <summary>What the pipeline's cache after-step did with what the removal took out.</summary>
    public CacheStepOutcome? CacheAfter { get; init; }

    /// <summary>Why the removal stopped, or what its guard held; null for one that completed.</summary>
    public string? Error { get; init; }

    /// <summary>
    /// For a removal that reads the record table's deleted marks and no current keys of its own: the note SQLFlow's key match left
    /// on the table when it withheld its action, whose rows carry no mark the removal could read (<see cref="WithheldMarks"/>);
    /// null when the table carried none.
    /// </summary>
    public MatchKeyNote? KeyMatch { get; init; }

    public string Describe()
    {
        var t = Tally;
        var found = string.Create(CultureInfo.InvariantCulture,
            $"{Entry} ({DeliveryFlow}): {t.SourceKeys} source key(s), {t.ListedKeys} listed removed, {t.Compared} compared, {t.Detected} found removed");
        var done = string.Create(CultureInfo.InvariantCulture,
            $"{t.Removed} removed from OSDU, {t.Settled} settled, {t.KeptOut} kept out, {t.AlreadyGone} already gone, {t.Referenced + t.Shared + t.Busy + t.Failed + t.Refused} left for the next run ({t.Refused} refused by OSDU), {t.Lifted} lifted, {t.CameBack} came back");
        var withheld = KeyMatch is { } note ? "; " + WithheldMarks.Sentence(note) : string.Empty;
        return Status switch
        {
            SourceRemovals.Failure => $"{found}; failed: {Error}{withheld}",
            SourceRemovals.Guarded => $"{found}; {done}; {AwaitingApproval} wait for approval: {Error}{withheld}",
            _ => $"{found}; {done}{withheld}",
        };
    }
}

/// <summary>What a removal flow's run came to: each removal's outcome, in document order.</summary>
public sealed record RemovalRunOutcome
{
    /// <summary>remove or plan.</summary>
    public required string Operation { get; init; }

    public required string Partition { get; init; }

    public required IReadOnlyList<RemovalEntryOutcome> Removals { get; init; }

    /// <summary>The records the run took out of OSDU, across its removals.</summary>
    public long Removed => Removals.Sum(r => r.Tally.Removed);

    public string Describe() => string.Join(Environment.NewLine, Removals.Select(r => r.Describe()));
}

/// <summary>A removal run in which a removal failed, or held what it found for approval: the run ends failed, with its outcome.</summary>
public sealed class RemovalRunFailedException : DeliveryException, IFailureWithOutcome
{
    public RemovalRunFailedException(RemovalRunOutcome outcome)
        : base(Summary(outcome))
    {
        Outcome = outcome;
    }

    public RemovalRunOutcome Outcome { get; }

    object IFailureWithOutcome.Outcome => Outcome;

    private static string Summary(RemovalRunOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var failed = outcome.Removals.Where(r => r.Status == SourceRemovals.Failure).Select(r => r.Entry).ToList();
        var held = outcome.Removals.Where(r => r.Status == SourceRemovals.Guarded).Select(r => r.Entry).ToList();
        var parts = new List<string>();
        if (failed.Count > 0)
        {
            parts.Add($"removal {string.Join(", ", failed)} failed");
        }

        if (held.Count > 0)
        {
            parts.Add($"removal {string.Join(", ", held)} found more removed keys than its guard allows, which wait for an operator's approval on the removal flow's page");
        }

        return string.Join("; ", parts) + ". " + outcome.Describe();
    }
}

/// <summary>
/// Runs a removal flow's removals in one partition (osdu/docs/reference/flow/removal.md, A run): for each, the delivery flow it
/// names is found and opened for its target; the source's current keys are read whole (a full load, every run), its removed keys
/// with them, and the delivery flow's record table in the removal's scope with each row's deleted mark; each is converted and
/// derived to the delivery key the ledger keys the record by, and staged; the staged keys are compared with the ledger's records
/// and its deletions, which gain what the source removed and what the record table marks deleted; the record table's marks are
/// brought in step with the deletions, as SQLFlow's key match keeps them; and then the ledger's pending deletions are taken out
/// of OSDU through the delivery flow's own removal path, a deletion already taken out never asked of OSDU again. A plan does all
/// but write, mark and take out.
/// </summary>
public sealed class RemovalRunner
{
    /// <summary>How many keys of the record table one statement reads.</summary>
    private const int IngestionPage = 5000;

    /// <summary>How many rows' marks one page of the comparison names, to write to the record table.</summary>
    private const int MarkPage = 5000;

    private readonly EngineContext _context;
    private readonly RemovalKeySources _sources;
    private readonly RemovalFlowDefinition _flow;
    private readonly IReadOnlyDictionary<string, string> _values;
    private readonly Guid _runId;
    private readonly string _actor;
    private readonly ILogger _log;

    public RemovalRunner(
        EngineContext context, RemovalKeySources sources, RemovalFlowDefinition flow, IReadOnlyDictionary<string, string> values, Guid runId, string actor, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        ArgumentNullException.ThrowIfNull(log);
        if (flow.Partition is null)
        {
            throw new ArgumentException("A removal flow is bound to the partition a run removes in before it runs.", nameof(flow));
        }

        _context = context;
        _sources = sources;
        _flow = flow;
        _values = values;
        _runId = runId;
        _actor = actor;
        _log = log;
    }

    private string Partition => _flow.Partition!;

    /// <summary>
    /// Runs <paramref name="operation"/> (remove or plan) over the removals <paramref name="names"/> names (every one when none).
    /// A removal that fails is recorded so and the next one runs; a run in which one failed, or (a remove run) one's guard held
    /// what it found, ends failed with the whole outcome. A <paramref name="runGuard"/> stands in for the document's guard on this
    /// run, given by the run's actor (osdu/docs/reference/flow/removal.md, A run's own guard).
    /// </summary>
    /// <exception cref="RemovalRunFailedException">A removal failed, or held what it found for approval.</exception>
    public async Task<RemovalRunOutcome> RunAsync(
        string operation, IReadOnlyCollection<string> names, RemovalApproval? approval, string? confirm, RemovalRunGuard? runGuard, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (operation is not (DeliveryOperations.Remove or DeliveryOperations.Plan))
        {
            throw new DeliveryException($"A removal flow runs the {DeliveryOperations.Remove} and {DeliveryOperations.Plan} operations, not '{operation}'.");
        }

        if (runGuard is { MaxPercent: < 0 or > 100 })
        {
            throw new DeliveryException($"A run's own guard is a share from 0 to 100 of the keys a removal compares, not {runGuard.MaxPercent}.");
        }

        if (runGuard is { MaxRecords: < 0 })
        {
            throw new DeliveryException($"A run's own guard is a count of 0 or more keys, not {runGuard.MaxRecords}.");
        }

        var guard = new RunGuard(_flow.Guard.For(runGuard), runGuard is null ? null : _actor);

        if (_context.Ledger is null)
        {
            throw new DeliveryException(DeliveryServices.NoLedgerMessage);
        }

        var entries = _flow.Select(names);
        if (approval is not null)
        {
            if (entries.Count != 1 || names.Count != 1)
            {
                throw new DeliveryException("An approval names the one removal whose held keys it approves (entries).");
            }

            if (!string.Equals(confirm?.Trim(), Partition, StringComparison.OrdinalIgnoreCase))
            {
                throw new DeliveryException(
                    $"The approval confirms partition '{confirm?.Trim()}', and removal flow '{_flow.Name}' runs in partition '{Partition}' here, so nothing was approved. Name '{Partition}' to approve.");
            }
        }

        var outcomes = new List<RemovalEntryOutcome>(entries.Count);
        var removed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            outcomes.Add(await RunEntryAsync(operation, entry, approval, guard, removed, ct).ConfigureAwait(false));
        }

        var outcome = new RemovalRunOutcome { Operation = operation, Partition = Partition, Removals = outcomes };
        if (outcomes.Any(o => o.Status is SourceRemovals.Failure or SourceRemovals.Guarded))
        {
            throw new RemovalRunFailedException(outcome);
        }

        return outcome;
    }

    /// <summary>
    /// The guard a run is held to, and who gave it when it is the run's own (<see cref="RemovalRunGuard"/>); null when it is the
    /// document's.
    /// </summary>
    private sealed record RunGuard(RemovalGuard Guard, string? GivenBy);

    private async Task<RemovalEntryOutcome> RunEntryAsync(
        string operation, RemovalEntry entry, RemovalApproval? approval, RunGuard guard, HashSet<string> removed, CancellationToken ct)
    {
        FlowDefinition delivery;
        try
        {
            (delivery, _) = await RemovalTargets.ResolveAsync(_context, _flow, entry, Partition, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (Expected(ex, ct))
        {
            _log.LogError("removal '{Entry}': {Error}", entry.Name, RunFailure.Describe(ex));
            return Failed(entry, entry.Flow, null, RemovalTally.Empty, RunFailure.Describe(ex));
        }

        var ledger = _context.Ledger!;
        using var runtime = FlowRuntime.ForTarget(_context, delivery);
        runtime.Actor = _actor;
        runtime.RunId = _runId;
        long? run = null;
        var tally = RemovalTally.Empty;
        try
        {
            if (delivery.Target.Protocol is DeliveryProtocol.Dspdm or DeliveryProtocol.Etp)
            {
                throw new DeliveryException(
                    $"{entry.Path}: '{delivery.Label}' is delivered by the {DeliveryProtocols.Name(delivery.Target.Protocol)} route, which keeps nothing it deletes, so its records have no reversible removal, and a removal flow takes records out reversibly only.");
            }

            var deliveryValues = DeliveryValues(entry, delivery);
            var scope = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (column, parameter) in delivery.Source.Record.Scope)
            {
                scope[parameter] = deliveryValues.TryGetValue(parameter, out var value)
                    ? value
                    : throw new DeliveryException(
                        $"{entry.Path}.values gives delivery flow '{delivery.Label}' no value for '{parameter}', which its record scope binds column '{column}' to; a removal compares the records of one scope, so name it.");
            }

            var mapping = runtime.Mappings.Load(delivery.Render.Mapping);
            var system = mapping.Dataset.System;
            var ingestion = _context.Sources.Open(delivery, deliveryValues, _context.Loggers);
            var recordKey = await ingestion.KeyColumnsAsync(ct).ConfigureAwait(false);
            var markColumn = (await ingestion.DescribeAsync(ct).ConfigureAwait(false)).Layout.Deleted;
            if (entry.Keys is null && entry.Removed is null && markColumn is null)
            {
                throw new DeliveryException(
                    $"{entry.Path} declares neither keys nor removed, so the record table's deleted marks are its only source of removed keys, and {delivery.Source.Record.Object} "
                    + $"carries no soft-delete column ({KeyPaths.Of(delivery).Name("source.systemColumns.deleted")} of '{delivery.Label}'). Declare the keys the source holds now (keys), "
                    + "the keys it lists as removed (removed), or mark the table's rows deleted with SQLFlow's key match (matchKeys in its ingestion flow).");
            }

            // A removal that learns of a removed key from the marks alone (it reads no current keys of its own) cannot see the rows a
            // withheld key match left unmarked. What SQLFlow left on the table says so: the run keeps it, warns, and says it.
            MatchKeyNote? keyMatch = null;
            if (entry.Keys is null && markColumn is not null)
            {
                var read = await ingestion.KeyMatchNoteAsync(ct).ConfigureAwait(false);
                if (read.Problem is { } problem)
                {
                    _log.LogWarning("removal '{Entry}': {Problem}", entry.Name, problem);
                }

                keyMatch = read.Note;
            }

            await runtime.EnsureLedgerAsync(ct).ConfigureAwait(false);
            run = await ledger.StartRemovalRunAsync(delivery.Id, new RemovalRunStart
            {
                FlowName = _flow.Name,
                Entry = entry.Name,
                DeliveryFlow = delivery.Label,
                RunId = _runId,
                Operation = operation,
                Actor = _actor,
                StartedUtc = Now,
                GuardPercent = guard.Guard.MaxPercent,
                GuardRecords = guard.Guard.MaxRecords,
                // Who answers for what the run makes pending beyond the document's guard: the approval's operator, or whoever gave
                // the run its own guard. A plan makes nothing pending.
                ApprovedBy = operation == DeliveryOperations.Remove && (approval is not null || guard.GivenBy is not null) ? _actor : null,
                KeyMatch = keyMatch,
            }, ct).ConfigureAwait(false);
            _log.LogInformation("removal '{Entry}' of {Delivery} in {Partition}: run {Run}", entry.Name, delivery.Label, Partition, run);
            if (keyMatch is not null)
            {
                _log.LogWarning("removal '{Entry}': {Withheld}", entry.Name, WithheldMarks.Sentence(keyMatch));
            }

            if (approval is not null && operation == DeliveryOperations.Remove)
            {
                var approved = await ledger.ApproveRemovalsAsync(delivery.Id, _flow.Name, entry.Name, approval.Expected, _actor, Now, ct).ConfigureAwait(false);
                tally = tally.Add(new RemovalTally { Approved = approved });
                _log.LogInformation("removal '{Entry}': {Approved} removed key(s) waiting for approval approved by {Actor}", entry.Name, approved, _actor);
            }

            DateTime? sourceRead = null;
            if (entry.Keys is { } keys)
            {
                sourceRead = Now;
                await ledger.MarkRemovalSourceReadAsync(delivery.Id, run.Value, sourceRead.Value, ct).ConfigureAwait(false);
                var (rows, staged) = await StageAsync(ledger, delivery, run.Value, keys, SourceRemovals.SourceSide, Resolve(keys, recordKey, delivery), system, ct).ConfigureAwait(false);
                tally = tally.Add(new RemovalTally { RowsRead = rows, SourceKeys = staged });
                _log.LogInformation("removal '{Entry}': the source's keys: {Rows} row(s), {Keys} distinct key(s)", entry.Name, rows, staged);
            }

            if (entry.Removed is { } listed)
            {
                var (rows, staged) = await StageAsync(ledger, delivery, run.Value, listed, SourceRemovals.RemovedSide, Resolve(listed, recordKey, delivery), system, ct).ConfigureAwait(false);
                tally = tally.Add(new RemovalTally { RowsRead = rows, ListedKeys = staged });
                _log.LogInformation("removal '{Entry}': the source's removed keys: {Rows} row(s), {Keys} distinct key(s)", entry.Name, rows, staged);
            }

            var (ingestionKeys, marked) = await StageIngestionAsync(ledger, delivery, run.Value, ingestion, system, ct).ConfigureAwait(false);
            tally = tally.Add(new RemovalTally { IngestionKeys = ingestionKeys });
            if (markColumn is not null)
            {
                _log.LogInformation("removal '{Entry}': the record table: {Keys} key(s), {Marked} marked deleted", entry.Name, ingestionKeys, marked);
            }

            var detection = await ledger.DetectRemovalsAsync(delivery.Id, run.Value, new RemovalComparison
            {
                ReadsSource = entry.Keys is not null,
                ReadsRemoved = entry.Removed is not null,
                SourceReadUtc = sourceRead,
                Scope = scope,
                Write = operation == DeliveryOperations.Remove,
                RemovalFlow = _flow.Name,
                Entry = entry.Name,
                RunId = _runId,
                GuardPercent = guard.Guard.MaxPercent,
                GuardRecords = guard.Guard.MaxRecords,
                GuardGivenBy = guard.GivenBy,
                NowUtc = Now,
            }, ct).ConfigureAwait(false);
            tally = tally.Add(new RemovalTally
            {
                Compared = detection.Compared,
                Detected = detection.Detected,
                AwaitingApproval = detection.Guarded ? detection.Detected : 0,
                Approved = detection.Released,
                CameBack = detection.CameBack,
                Lifted = detection.Lifted,
            });
            _log.LogInformation(
                "removal '{Entry}': {Compared} key(s) compared, {Detected} found removed{Held}, {CameBack} came back, {Lifted} lifted; {Pending} pending",
                entry.Name, detection.Compared, detection.Detected, detection.Guarded ? " (held for approval)" : string.Empty, detection.CameBack, detection.Lifted, detection.Pending);
            if (detection.Released > 0)
            {
                _log.LogInformation(
                    "removal '{Entry}': {Released} removed key(s) earlier runs held for approval {Verb} by {Actor}, within the run's own guard",
                    entry.Name, detection.Released, operation == DeliveryOperations.Plan ? "would be approved" : "approved", guard.GivenBy);
            }

            var held = detection.Guarded ? Held(detection, tally, guard, entry.Keys is not null) : null;
            if (operation == DeliveryOperations.Plan)
            {
                await CloseAsync(ledger, delivery, run.Value, tally, SourceRemovals.Completed, null, null, ct).ConfigureAwait(false);
                return new RemovalEntryOutcome
                {
                    Entry = entry.Name,
                    DeliveryFlow = delivery.Label,
                    RemovalRunId = run,
                    Status = SourceRemovals.Completed,
                    Tally = tally,
                    Pending = detection.Pending,
                    AwaitingApproval = detection.AwaitingApproval,
                    WouldHold = detection.Guarded,
                    Error = held,
                    KeyMatch = keyMatch,
                };
            }

            // The record table's rows are marked as the deletions say before anything is taken out, so a delivery whose filter
            // leaves marked rows out stops reading them first; and rows that came back lose their mark, for it to read them again.
            if (markColumn is not null)
            {
                var (set, cleared) = await MarkAsync(ledger, delivery, run.Value, ingestion, sourceRead, ct).ConfigureAwait(false);
                tally = tally.Add(new RemovalTally { Marked = set, Unmarked = cleared });
                _log.LogInformation(
                    "removal '{Entry}': {Marked} row(s) of {Table} marked deleted, {Unmarked} unmarked as back in the source",
                    entry.Name, set, delivery.Source.Record.Object, cleared);
            }

            // The pending deletions are taken out whatever the guard held: they were found within it, or approved, before.
            var summary = await runtime.RemoveForSourceAsync(new SourceRemovalWork
            {
                Note = new SourceRemovalNote
                {
                    RemovalFlow = _flow.Name,
                    Entry = entry.Name,
                    RemovalRunId = run.Value,
                    RunId = _runId,
                    Reason = SourceRemovals.Absent,
                    RemovedUtc = sourceRead ?? Now,
                },
                KeepReferenced = entry.KeepReferenced,
                Parameters = new
                {
                    removalFlow = _flow.Name,
                    removal = entry.Name,
                    removalRunId = run.Value,
                    approvedBy = approval is null && detection.Released == 0 ? null : _actor,
                    guardPercent = guard.Guard.MaxPercent,
                    guardRecords = guard.Guard.MaxRecords,
                    guardGivenBy = guard.GivenBy,
                },
                RemovedBefore = removed,
            }, ct).ConfigureAwait(false);
            removed.UnionWith(summary.RemovedIds);
            tally = tally.Add(summary.Tally);
            var status = detection.Guarded ? SourceRemovals.Guarded : SourceRemovals.Completed;
            await CloseAsync(ledger, delivery, run.Value, tally, status, held, summary.ActivityId, ct).ConfigureAwait(false);
            var after = await ledger.RemovedKeyCountsAsync(delivery.Id, ct).ConfigureAwait(false);
            return new RemovalEntryOutcome
            {
                Entry = entry.Name,
                DeliveryFlow = delivery.Label,
                RemovalRunId = run,
                Status = status,
                Tally = tally,
                Pending = after.GetValueOrDefault(SourceRemovals.Pending),
                AwaitingApproval = after.GetValueOrDefault(SourceRemovals.AwaitingApproval),
                Undone = summary.Undone,
                CacheAfter = summary.CacheAfter,
                Error = held,
                KeyMatch = keyMatch,
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (run is { } stopped)
            {
                await CloseAsync(ledger, delivery, stopped, tally, SourceRemovals.Failure, "the run was cancelled; what it recorded stands, and the next run takes the rest", null, CancellationToken.None)
                    .ConfigureAwait(false);
            }

            throw;
        }
        catch (Exception ex) when (Expected(ex, ct))
        {
            var error = RunFailure.Describe(ex);
            _log.LogError(RunFailure.IsExpected(ex) ? null : ex, "removal '{Entry}' failed: {Error}", entry.Name, error);
            if (run is { } failed)
            {
                await CloseAsync(ledger, delivery, failed, tally, SourceRemovals.Failure, error, null, CancellationToken.None).ConfigureAwait(false);
            }

            return Failed(entry, delivery.Label, run, tally, error);
        }
    }

    /// <summary>
    /// The values of the delivery flow's parameters the removal compares under: its <c>values</c>, each <c>{name}</c> token filled
    /// from this flow's values and <c>{partition}</c> from the run's partition (in every value of a list), then the delivery
    /// flow's defaults.
    /// </summary>
    private IReadOnlyDictionary<string, string> DeliveryValues(RemovalEntry entry, FlowDefinition delivery)
    {
        var tokens = new Dictionary<string, string>(_values, StringComparer.Ordinal) { [PartitionNames.RunValue] = Partition };
        var supplied = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in entry.Values)
        {
            if (!delivery.Parameters.ContainsKey(name))
            {
                throw new DeliveryException(
                    $"{entry.Path}.values.{name} names no parameter of delivery flow '{delivery.Label}'; it declares {(delivery.Parameters.Count == 0 ? "none" : string.Join(", ", delivery.Parameters.Keys))}.");
            }

            supplied[name] = RunValueList.IsList(value)
                ? RunValueList.Of(RunValueList.Items(value).Select(item => FlowParameters.Substitute(item, tokens)))
                : FlowParameters.Substitute(value, tokens);
        }

        try
        {
            return FlowParameters.Resolve(delivery, supplied);
        }
        catch (FlowValidationException ex)
        {
            throw new DeliveryException($"{entry.Path}.values: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// The key columns a source is read through, in the record key's order: the columns the source names, each filling one record
    /// key column, or each record key column read from a column of the same name.
    /// </summary>
    private static IReadOnlyList<ResolvedKeyColumn> Resolve(RemovalKeySource source, IReadOnlyList<SourceKeyColumn> recordKey, FlowDefinition delivery)
    {
        if (source.Columns.Count == 0)
        {
            return recordKey.Select(k => new ResolvedKeyColumn(k.Name, k.Name, k.SqlType, null)).ToList();
        }

        var keyNames = string.Join(", ", recordKey.Select(k => k.Name));
        var byOutput = new Dictionary<string, RemovalKeyColumn>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in source.Columns)
        {
            if (!recordKey.Any(k => string.Equals(k.Name, column.Output, StringComparison.OrdinalIgnoreCase)))
            {
                throw new DeliveryException(
                    $"{source.Path}.columns fills '{column.Output}', which is not a key column of delivery flow '{delivery.Label}': its record key is {keyNames}.");
            }

            byOutput[column.Output] = column;
        }

        var missing = recordKey.Where(k => !byOutput.ContainsKey(k.Name)).Select(k => k.Name).ToList();
        if (missing.Count > 0)
        {
            throw new DeliveryException(
                $"{source.Path}.columns reads nothing for record key column{(missing.Count == 1 ? string.Empty : "s")} {string.Join(", ", missing)} of delivery flow '{delivery.Label}': a key is read whole ({keyNames}).");
        }

        return recordKey.Select(k =>
        {
            var column = byOutput[k.Name];
            return new ResolvedKeyColumn(column.Name, k.Name, k.SqlType, column.Expr);
        }).ToList();
    }

    /// <summary>
    /// Reads a key source whole, converts and derives each row's key a batch at a time, and stages them. A row whose key is blank,
    /// or does not convert to the record table's types, or (a removed key) whose moment does not, stops the removal before it
    /// compares anything: a key that cannot be read would make its record look removed, or hide a removal.
    /// </summary>
    private async Task<(long Rows, long Keys)> StageAsync(
        ILedgerRemovals ledger, FlowDefinition delivery, long run, RemovalKeySource source, byte side, IReadOnlyList<ResolvedKeyColumn> columns, string system, CancellationToken ct)
    {
        var removedSide = side == SourceRemovals.RemovedSide;
        var conversion = new RemovalKeyConversion
        {
            Columns = columns.Select(c => new RemovalKeyTarget(c.Target, c.SqlType, c.Expression)).ToList(),
            Moment = removedSide ? new RemovalMomentTarget(source.RemovedAt?.Expr) : null,
        };
        var tokens = new Dictionary<string, string>(_values, StringComparer.Ordinal) { [PartitionNames.RunValue] = Partition };
        long rows = 0, keys = 0;
        var batch = new List<RawRemovalKey>(SourceRemovals.StageBatch);
        await foreach (var raw in _sources.ReadAsync(source, columns, removedSide, _flow.SourcePath, tokens, _flow.Name, ct).ConfigureAwait(false))
        {
            batch.Add(raw);
            rows++;
            if (batch.Count == SourceRemovals.StageBatch)
            {
                keys += await FlushAsync(ledger, delivery, run, source, side, columns, conversion, system, batch, ct).ConfigureAwait(false);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            keys += await FlushAsync(ledger, delivery, run, source, side, columns, conversion, system, batch, ct).ConfigureAwait(false);
        }

        return (rows, keys);
    }

    private static async Task<long> FlushAsync(
        ILedgerRemovals ledger, FlowDefinition delivery, long run, RemovalKeySource source, byte side, IReadOnlyList<ResolvedKeyColumn> columns, RemovalKeyConversion conversion,
        string system, IReadOnlyList<RawRemovalKey> batch, CancellationToken ct)
    {
        var converted = await ledger.ConvertRemovalKeysAsync(conversion, batch, ct).ConfigureAwait(false);
        var staged = new List<StagedRemovalKey>(batch.Count);
        var problems = new List<string>();
        var bad = 0;
        for (var i = 0; i < batch.Count; i++)
        {
            var raw = batch[i];
            var values = new string[columns.Count];
            string? problem = null;
            for (var j = 0; j < columns.Count && problem is null; j++)
            {
                var typed = converted[i].Values[j];
                var text = typed is null ? null : SourceRow.Stringify(SourceValues.Normalize(typed));
                if (string.IsNullOrWhiteSpace(raw.Values[j]))
                {
                    problem = $"key column '{columns[j].Target}' (read from '{columns[j].Source}') is blank";
                }
                else if (string.IsNullOrWhiteSpace(text))
                {
                    problem = $"key column '{columns[j].Target}' holds '{Shown(raw.Values[j]!)}', which does not convert to {columns[j].SqlType}";
                }
                else
                {
                    values[j] = text;
                }
            }

            if (problem is null && side == SourceRemovals.RemovedSide && converted[i].Moment is null)
            {
                problem = raw.Moment is null
                    ? $"its removal moment ({source.RemovedAt?.Name ?? RemovalKeySources.FileDateColumn}) is blank"
                    : $"its removal moment '{Shown(raw.Moment)}' does not convert to a moment";
            }

            if (problem is not null)
            {
                bad++;
                if (problems.Count < SourceRemovals.MaxNamedRows)
                {
                    problems.Add($"{Where(raw)}: {problem}");
                }

                continue;
            }

            staged.Add(new StagedRemovalKey
            {
                Key = DeliveryKey.Derive(system, values),
                SourceKeyJson = new KeyTuple(values).Json,
                RemovedUtc = converted[i].Moment,
                FileName = raw.FileName,
                RowNumber = raw.RowNumber,
            });
        }

        if (bad > 0)
        {
            throw new DeliveryException(
                $"{source.Path}: {bad} row(s) of a batch hold a key that cannot be read, so nothing was compared or removed (a key that cannot be read would make its record look removed, or hide a removal). "
                + $"Correct the source, or convert the value with an expr: {string.Join("; ", problems)}{(bad > problems.Count ? "; ..." : string.Empty)}");
        }

        return await ledger.StageRemovalKeysAsync(delivery.Id, run, side, staged, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Stages the delivery flow's record table keys in the removal's scope, every row whatever the flow's filter keeps, derived as
    /// the plan derives a row's delivery key, each with when it last changed and when it was marked deleted: what the comparison
    /// covers besides the ledger's records, so a row of a removed key that no run delivered yet is kept out too, and the marks it
    /// reads as removed keys and keeps in step. Returns the keys staged and how many of them are marked.
    /// </summary>
    private static async Task<(long Keys, long Marked)> StageIngestionAsync(
        ILedgerRemovals ledger, FlowDefinition delivery, long run, IIngestionSource ingestion, string system, CancellationToken ct)
    {
        long keys = 0;
        long marked = 0;
        var batch = new List<StagedRemovalKey>(SourceRemovals.StageBatch);
        await foreach (var row in ingestion.ReadKeysAsync(IngestionPage, SourceKeyRead.Whole, ct).ConfigureAwait(false))
        {
            // A row with a blank key is never delivered: the plan holds it, so there is nothing of it to compare.
            if (row.Key.Values.Any(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (row.DeletedUtc is not null)
            {
                marked++;
            }

            batch.Add(new StagedRemovalKey
            {
                Key = DeliveryKey.Derive(system, row.Key.Values),
                SourceKeyJson = row.Key.Json,
                UpdatedUtc = row.UpdatedUtc,
                RemovedUtc = row.DeletedUtc,
                FileName = row.DeletedUtc is null ? null : delivery.Source.Record.Object,
            });
            if (batch.Count == SourceRemovals.StageBatch)
            {
                keys += await ledger.StageRemovalKeysAsync(delivery.Id, run, SourceRemovals.IngestionSide, batch, ct).ConfigureAwait(false);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            keys += await ledger.StageRemovalKeysAsync(delivery.Id, run, SourceRemovals.IngestionSide, batch, ct).ConfigureAwait(false);
        }

        return (keys, marked);
    }

    /// <summary>
    /// Brings the record table's deleted marks in step with the ledger's deletions after the comparison (osdu/docs/reference/flow/
    /// removal-marks.md), a page of the comparison at a time: a row whose key holds a pending or removed
    /// deletion is marked deleted, and a marked row the ledger holds no deletion of, that is back in the source, has its mark taken
    /// off and its update column stamped, so a delivery's next incremental read meets it. Nothing is written for a row already so.
    /// Returns how many rows were marked and unmarked.
    /// </summary>
    private static async Task<(long Marked, long Unmarked)> MarkAsync(
        ILedgerRemovals ledger, FlowDefinition delivery, long run, IIngestionSource ingestion, DateTime? sourceRead, CancellationToken ct)
    {
        long marked = 0;
        long unmarked = 0;
        DeliveryKey? after = null;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var page = await ledger.RemovalMarksAsync(delivery.Id, run, sourceRead, after, MarkPage, ct).ConfigureAwait(false);
            if (page.Count == 0)
            {
                break;
            }

            after = page[^1].Key;
            var set = page.Where(m => m.Mark).Select(m => KeyTuple.FromJson(m.SourceKeyJson)).ToList();
            var cleared = page.Where(m => !m.Mark).Select(m => KeyTuple.FromJson(m.SourceKeyJson)).ToList();
            marked += await ingestion.MarkDeletedAsync(set, deleted: true, ct).ConfigureAwait(false);
            unmarked += await ingestion.MarkDeletedAsync(cleared, deleted: false, ct).ConfigureAwait(false);
            if (page.Count < MarkPage)
            {
                break;
            }
        }

        return (marked, unmarked);
    }

    private async Task CloseAsync(ILedgerRemovals ledger, FlowDefinition delivery, long run, RemovalTally tally, string status, string? why, long? activity, CancellationToken ct)
    {
        try
        {
            await ledger.AddRemovalTallyAsync(delivery.Id, run, tally, ct).ConfigureAwait(false);
            await ledger.CompleteRemovalRunAsync(delivery.Id, run, status, why, activity, Now, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DeliveryException or System.Data.Common.DbException or InvalidOperationException or TimeoutException)
        {
            // The run's row could not be closed: the next run of the removal closes it as one its process left open.
            _log.LogWarning("removal run {Run} could not be closed in the ledger: {Error}", run, HeaderRedaction.RedactMessage(ex.Message));
        }
    }

    /// <summary>
    /// What a guard that held a removal's finds says: how many, why they wait, and the ways on. A run given a guard of its own
    /// names the keys earlier runs held, which it weighed with its own.
    /// </summary>
    private static string Held(RemovalDetection detection, RemovalTally tally, RunGuard guard, bool readsSource)
    {
        var whose = guard.GivenBy is null ? "the guard" : "the run's own guard";
        var weighed = detection.Detected + detection.HeldBefore;
        var bound = guard.Guard.MaxRecords is { } most
            ? string.Create(CultureInfo.InvariantCulture, $"at most {most} key(s) and {guard.Guard.MaxPercent}% of the {detection.Compared} compared")
            : string.Create(CultureInfo.InvariantCulture, $"at most {guard.Guard.MaxPercent}% of the {detection.Compared} compared");
        var why = readsSource && tally.SourceKeys == 0 && weighed > 0
            ? "the source's keys read none, which is more often a broken read than a source that removed everything"
            : $"{whose} allows {bound}";
        var found = detection.HeldBefore > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{detection.Detected} key(s) found removed, and {detection.HeldBefore} earlier runs held,")
            : string.Create(CultureInfo.InvariantCulture, $"{detection.Detected} key(s) found removed");
        return string.Create(CultureInfo.InvariantCulture,
            $"{found} wait for an operator's approval, since {why}; nothing of them was taken out or kept out. Approve them on the removal flow's page, run the removal with a guard of its own that allows them (the run form's Run settings), or correct the source.");
    }

    private static RemovalEntryOutcome Failed(RemovalEntry entry, string delivery, long? run, RemovalTally tally, string error) => new()
    {
        Entry = entry.Name,
        DeliveryFlow = delivery,
        RemovalRunId = run,
        Status = SourceRemovals.Failure,
        Tally = tally,
        Error = error,
    };

    private static string Where(RawRemovalKey raw)
        => raw.FileName is null
            ? raw.RowNumber is { } row ? string.Create(CultureInfo.InvariantCulture, $"row {row}") : "a row"
            : raw.RowNumber is { } line ? string.Create(CultureInfo.InvariantCulture, $"{raw.FileName}, row {line}") : raw.FileName;

    private static string Shown(string value) => value.Length > 60 ? value[..60] + "..." : value;

    private DateTime Now => _context.Time.GetUtcNow().UtcDateTime;

    /// <summary>A failure of one removal that ends it and lets the next run; a cancellation the run asked for stops the run.</summary>
    private static bool Expected(Exception ex, CancellationToken ct) => !(ex is OperationCanceledException && ct.IsCancellationRequested);
}
