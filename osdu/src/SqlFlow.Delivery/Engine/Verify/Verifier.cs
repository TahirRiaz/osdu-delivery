using Microsoft.Extensions.Logging;
using SqlFlow.Core;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;

namespace SqlFlow.Delivery.Engine.Verify;

/// <summary>
/// What a verify pass found: of the delivered records, how many OSDU holds as the ledger does, drifted or missing; of the
/// records removed from OSDU, how many are gone from it and how many it still holds; and how many could not be read. A pass
/// that read content back (osdu/docs/reference/concepts/content-verification.md) also counts the records whose content it
/// compared, those of them whose content differs from what was sent (counted among the drifted), and those it could not
/// compare.
/// </summary>
public sealed record VerifySummary(
    int Checked, int Matched, int Drifted, int Missing, int Errors, int Gone = 0, int Served = 0, int ContentCompared = 0, int ContentDiffers = 0, int ContentNotCompared = 0)
{
    /// <summary>Whether the pass changed nothing: it found no record to check.</summary>
    public bool Idle => Checked == 0;

    public override string ToString()
        => $"{Checked} checked: {Matched} match, {Drifted} drifted, {Missing} missing, {Errors} errors"
            + (Gone + Served == 0 ? string.Empty : $"; of those removed from OSDU, {Gone} gone and {Served} still in OSDU")
            + (ContentCompared + ContentNotCompared == 0 ? string.Empty
                : $"; content read back of {ContentCompared}: {ContentDiffers} differ from what was sent, and {ContentNotCompared} could not be compared");
}

/// <summary>
/// The drift pass (osdu/docs/reference/flow/delivery.md, verify): compares OSDU's current version of each delivered
/// record with the ledger's <c>targetVersion</c>, and checks each record the ledger marks removed from OSDU to be gone from
/// it (<see cref="VerifyOutcome.Gone"/>, or <see cref="VerifyOutcome.Served"/> when OSDU still holds it). A mismatch is
/// either drift to correct or a signal that this system is not the authority for the record. With <c>reconcile</c> each drifted or missing record is marked for redelivery as a
/// redelivery marks it (<see cref="ILedgerRecords.RecordVerifyAsync"/>), named under the pass's activity, so the flow's
/// next deliver run sends it again whatever its incremental window reads. Every drifted record and the pass itself go
/// through the completion callback.
/// </summary>
public sealed class Verifier
{
    private readonly ILedgerRecords _ledger;
    private readonly IDeliveryProtocol _protocol;
    private readonly FlowDefinition _flow;
    private readonly TimeProvider _time;
    private readonly IDeliveryListener _listener;
    private readonly ILogger<Verifier> _logger;

    /// <summary>The trace of the run the pass is part of, which paces its progress lines; null outside a run.</summary>
    public RunTrace? Trace { get; init; }

    public Verifier(ILedgerRecords ledger, IDeliveryProtocol protocol, FlowDefinition flow, TimeProvider time, IDeliveryListener listener, ILogger<Verifier> logger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(protocol);
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(listener);
        ArgumentNullException.ThrowIfNull(logger);
        _ledger = ledger;
        _protocol = protocol;
        _flow = flow;
        _time = time;
        _listener = listener;
        _logger = logger;
    }

    /// <summary>
    /// The target state a verify of <paramref name="record"/> takes: all of it for a protocol that finds records by it, and
    /// otherwise only what a hash of the owned content needs, which spares parsing it for every record of a large pass.
    /// </summary>
    private IReadOnlyDictionary<string, string>? StateFor(RecordState record, bool content)
        => content || _protocol.VerifiesWithTargetState ? JsonMerge.ToValues(record.TargetStateJson) : Protocols.OwnedContent.StateOf(record.TargetStateJson);

    /// <summary>
    /// Verifies up to <paramref name="max"/> delivered or removed records (those not verified within
    /// <paramref name="notVerifiedWithin"/>, or the named <paramref name="keys"/>); with <paramref name="reconcile"/> each
    /// delivered one found drifted or missing is marked for redelivery and named under <paramref name="activityId"/>, the
    /// activity that records the pass, when given. A removed record is only checked: one OSDU still holds is reported, never
    /// written to. With <paramref name="content"/>, each delivered record OSDU holds at the version the ledger knows has its
    /// content read back and compared with what was sent (<see cref="IDeliveryProtocol.CheckContentAsync"/>): one whose
    /// content differs is drifted, and the ledger keeps what was compared and what differs as the record's verify detail.
    /// </summary>
    public async Task<VerifySummary> RunAsync(
        int max, TimeSpan? notVerifiedWithin, bool reconcile, IReadOnlyList<DeliveryKey>? keys = null, long? activityId = null, bool content = false,
        CancellationToken ct = default)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var before = notVerifiedWithin is { } window ? now - window : (DateTime?)null;
        var records = await _ledger.ListForVerifyAsync(_flow.Id, before, max, ct).ConfigureAwait(false);
        if (keys is { Count: > 0 })
        {
            // A scoped verify (one record from its detail page, a handful from a listing) reads exactly those.
            var scoped = await _ledger.GetRecordsAsync(_flow.Id, keys, ct).ConfigureAwait(false);
            records = scoped.Values.Where(r => r.Status is RecordStatus.Delivered or RecordStatus.Deleted && r.TargetId is not null).ToList();
        }

        var matched = 0;
        var drifted = 0;
        var missing = 0;
        var errors = 0;
        var gone = 0;
        var served = 0;
        var contentCompared = 0;
        var contentDiffers = 0;
        var contentNotCompared = 0;
        var removedCount = records.Count(r => r.Status == RecordStatus.Deleted);
        var settled = 0;
        var progressGate = new Lock();
        var lastProgress = _time.GetUtcNow();

        using var gate = new SemaphoreSlim(Math.Max(1, _flow.Parallelism.RecordsAtOnce));

        // The protocol says how many records one read of the target covers; a storage target answers a hundred at a
        // time, so a pass over a large estate costs a handful of requests rather than one per record. A protocol
        // that cannot batch reports one and this chunks to one, which is the same walk as before.
        var chunks = records.Chunk(Math.Max(1, _protocol.MaxVerifyBatch)).ToList();
        _logger.LogInformation(
            "Verifying {Count} record(s) against OSDU, {Removed} of them removed from it, in {Reads} read(s) of up to {Batch}, {Concurrency} at a time{Reconcile}{Content}.",
            records.Count, removedCount, chunks.Count, Math.Max(1, _protocol.MaxVerifyBatch), Math.Max(1, _flow.Parallelism.RecordsAtOnce),
            reconcile ? ", reconciling what drifted" : string.Empty,
            content ? ", reading back the content of each record OSDU holds at the version the ledger knows" : string.Empty);
        var tasks = chunks.Select(async chunk =>
        {
            // The gate covers the read and the ledger writes that follow it, so concurrency bounds what this pass
            // asks of both the target and the catalog, exactly as it did when the read was per record.
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                IReadOnlyList<VerifyResult> results;
                try
                {
                    results = await _protocol.VerifyBatchAsync(
                        chunk.Select(r => new VerifyRequest(r.TargetId!, r.TargetVersion, StateFor(r, content))).ToList(), ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is SqlFlowException or HttpRequestException)
                {
                    _logger.LogWarning(
                        "Verify of {Count} record(s) failed, the first being {SourceKey}: {Message}",
                        chunk.Length, chunk[0].SourceKey, HeaderRedaction.RedactMessage(ex.Message));
                    var failure = new VerifyResult(VerifyOutcome.Error, null, ex.Message);
                    results = Enumerable.Repeat(failure, chunk.Length).ToList();
                }

                for (var i = 0; i < chunk.Length; i++)
                {
                    var (result, detail) = content && chunk[i].Status == RecordStatus.Delivered && results[i].Outcome == VerifyOutcome.Match
                        ? await ReadContentAsync(chunk[i], results[i]).ConfigureAwait(false)
                        : (results[i], results[i].Detail);
                    await SettleAsync(chunk[i], result, reconcile, detail).ConfigureAwait(false);
                }

                ReportProgress(Interlocked.Add(ref settled, chunk.Length));
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks).ConfigureAwait(false);

        var summary = new VerifySummary(records.Count, matched, drifted, missing, errors, gone, served, contentCompared, contentDiffers, contentNotCompared);
        _logger.LogInformation("Verify: {Summary}.", summary);
        await _listener.OnEventAsync(new DeliveryEvent
        {
            AtUtc = _time.GetUtcNow().UtcDateTime,
            FlowId = _flow.Id,
            FlowName = _flow.Label,
            Interface = _flow.Interface,
            Kind = "verify.completed",
            Worker = "verify",
            Detail = summary.ToString() + (reconcile ? " (reconcile on)" : string.Empty),
        }, CancellationToken.None).ConfigureAwait(false);
        return summary;

        // How far the pass has got, at the pace of the run's trace (every progress interval outside a run), so a long
        // pass shows it is at work.
        void ReportProgress(int done)
        {
            var at = _time.GetUtcNow();
            if (Trace is { } trace)
            {
                if (!trace.ProgressDue("verify", at))
                {
                    return;
                }
            }
            else
            {
                lock (progressGate)
                {
                    if (at - lastProgress < RunTrace.ProgressInterval)
                    {
                        return;
                    }

                    lastProgress = at;
                }
            }

            _logger.LogInformation(
                RunTrace.Bounded,
                "Verify progress: {Done} of {Count} record(s) checked: {Matched} match, {Drifted} drifted, {Missing} missing, {Errors} could not be read.",
                done, records.Count, Volatile.Read(ref matched), Volatile.Read(ref drifted), Volatile.Read(ref missing), Volatile.Read(ref errors));
        }

        // The content of a record OSDU holds at the version the ledger knows, read back and compared with what was sent: the
        // record is drifted when it differs, and the check's line is its detail either way. A read that fails leaves the
        // version's match standing and says the content could not be compared, never that it matched.
        async Task<(VerifyResult Result, string? Detail)> ReadContentAsync(RecordState record, VerifyResult matched)
        {
            ContentCheck check;
            try
            {
                var delivered = record.RenderPaths is { } text ? SqlFlow.Delivery.Planning.RenderPaths.DecodeText(text, out _) : null;
                check = await _protocol.CheckContentAsync(
                    new ContentCheckRequest(record.TargetId!, record.TargetVersion, StateFor(record, content: true), delivered), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SqlFlowException or HttpRequestException or IOException or InvalidDataException)
            {
                var message = HeaderRedaction.RedactMessage(ex.Message);
                _logger.LogWarning("The content of {SourceKey} ({TargetId}) could not be read back: {Message}", record.SourceKey, record.TargetId, message);
                check = ContentCheck.NotCheckedBecause($"it could not be read back ({message})");
            }

            switch (check.Outcome)
            {
                case ContentCheckOutcome.Differs:
                    Interlocked.Increment(ref contentCompared);
                    Interlocked.Increment(ref contentDiffers);
                    // Logged as the drift it is, with the line, when the record settles.
                    var line = check.Describe();
                    return (matched with { Outcome = VerifyOutcome.Drifted, Detail = line }, line);
                case ContentCheckOutcome.Same:
                    Interlocked.Increment(ref contentCompared);
                    return (matched, check.Describe());
                default:
                    Interlocked.Increment(ref contentNotCompared);
                    return (matched, check.Describe());
            }
        }

        // What one record's result means for the counters, the ledger and the listener. A removed record is expected to be
        // gone: OSDU holding nothing at its id is the removal standing, and OSDU holding a record there is the drift; it is
        // never reconciled, which would write to OSDU what the ledger says is out of it.
        async Task SettleAsync(RecordState record, VerifyResult answer, bool reconciling, string? detail)
        {
            var removed = record.Status == RecordStatus.Deleted;
            var result = !removed ? answer : answer.Outcome switch
            {
                VerifyOutcome.Missing => answer with { Outcome = VerifyOutcome.Gone },
                VerifyOutcome.Match or VerifyOutcome.Drifted => answer with { Outcome = VerifyOutcome.Served },
                _ => answer,
            };
            reconciling = reconciling && !removed;
            switch (result.Outcome)
            {
                case VerifyOutcome.Gone:
                    Interlocked.Increment(ref gone);
                    break;
                case VerifyOutcome.Served:
                    Interlocked.Increment(ref served);
                    _logger.LogWarning(
                        "Still in OSDU after its removal: {SourceKey} ({TargetId}), version {Version}",
                        record.SourceKey, record.TargetId, result.ObservedVersion?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown");
                    break;
                case VerifyOutcome.Match:
                    Interlocked.Increment(ref matched);
                    break;
                case VerifyOutcome.Drifted:
                    Interlocked.Increment(ref drifted);
                    _logger.LogWarning("Drift on {SourceKey} ({TargetId}): {Detail}", record.SourceKey, record.TargetId, result.Detail);
                    break;
                case VerifyOutcome.Missing:
                    Interlocked.Increment(ref missing);
                    _logger.LogWarning("Missing in OSDU: {SourceKey} ({TargetId})", record.SourceKey, record.TargetId);
                    break;
                default:
                    Interlocked.Increment(ref errors);
                    break;
            }

            if (result.Outcome != VerifyOutcome.Error)
            {
                await _ledger.RecordVerifyAsync(
                    _flow.Id, record.DeliveryKey, result.Outcome, result.ObservedVersion, _time.GetUtcNow().UtcDateTime, reconciling, activityId, detail, CancellationToken.None)
                    .ConfigureAwait(false);
            }

            if (result.Outcome is VerifyOutcome.Drifted or VerifyOutcome.Missing or VerifyOutcome.Served)
            {
                await _listener.OnEventAsync(new DeliveryEvent
                {
                    AtUtc = _time.GetUtcNow().UtcDateTime,
                    FlowId = _flow.Id,
                    FlowName = _flow.Label,
                    Interface = _flow.Interface,
                    Kind = "verify.drifted",
                    SubmissionId = record.LastSubmissionId,
                    DeliveryKey = record.DeliveryKey,
                    SourceKey = record.SourceKey,
                    Label = record.Label,
                    TargetId = record.TargetId,
                    TargetVersion = result.ObservedVersion,
                    Worker = "verify",
                    Detail = result.Outcome switch
                    {
                        VerifyOutcome.Missing => "missing in OSDU",
                        VerifyOutcome.Served => "still in OSDU after its removal",
                        _ => result.Detail,
                    } + (reconciling ? "; redelivery requested for the next deliver run" : string.Empty),
                }, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
