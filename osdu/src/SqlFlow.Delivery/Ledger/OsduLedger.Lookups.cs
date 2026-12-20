using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Delivery.Data;

namespace SqlFlow.Delivery.Ledger;

// The lookup across flows, of the Records page and of a flow's Records tab over every interface (osdu/docs/reference/concepts/ledger.md,
// Finding records): the records a term finds through the identity indexes, or the most recently updated, narrowed to the
// ledgers of a flow or an interface, a status, a partition or what keeps them (drift, a step set aside, restricted
// access), and counted up to a bound. A contains search has no
// index, so it runs only where the rest of the lookup leaves few records.
public sealed partial class OsduLedger
{
    public async Task<IReadOnlyList<RecordState>> LookupAsync(
        string term, int max, RecordStatus? status = null, IReadOnlyCollection<Guid>? flowIds = null, string? partition = null, SearchMode mode = SearchMode.Prefix,
        LookupNarrowing narrowTo = default, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(term);
        var ranges = await LookupRangesAsync(flowIds, partition, ct).ConfigureAwait(false);
        if (ranges.Count == 0)
        {
            return [];
        }

        var states = await ReadAsync(
            async db =>
            {
                // Ties broken by key and then by ledger: every flow reading one source row holds it under the same key.
                var found = await LookupMatchingAsync(db, term, RecordListing.LookupCandidateLimit, status, ranges, mode, narrowTo, ct).ConfigureAwait(false);
                var page = found
                    .OrderByDescending(r => r.UpdatedUtc)
                    .ThenByDescending(r => r.DeliveryKey)
                    .ThenBy(r => r.FlowId)
                    .Take(Math.Clamp(max, 1, RecordListing.LookupCandidateLimit));
                return await ReadLeasedAsync(db, page, ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false);
        return await NamedAsync(states, ct).ConfigureAwait(false);
    }

    public async Task<BoundedCount> CountLookupAsync(
        string term, int limit, RecordStatus? status = null, IReadOnlyCollection<Guid>? flowIds = null, string? partition = null, SearchMode mode = SearchMode.Prefix,
        LookupNarrowing narrowTo = default, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(term);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var ranges = await LookupRangesAsync(flowIds, partition, ct).ConfigureAwait(false);
        if (ranges.Count == 0)
        {
            return new BoundedCount(0, Exact: true);
        }

        return await ReadAsync(
            async db =>
            {
                var found = await LookupMatchingAsync(db, term, limit, status, ranges, mode, narrowTo, ct).ConfigureAwait(false);
                var count = await found.Select(r => r.DeliveryKey).Take(limit).CountAsync(ct).ConfigureAwait(false);
                if (count >= limit)
                {
                    return new BoundedCount(count, Exact: false);
                }

                // Below the limit the count is exact, unless an index had more matches than it gave as candidates: the
                // records left out are ones the filters may have kept.
                var truncated = IsPrefix(term, mode)
                    && await Candidates(db, term, ranges, matches => matches.Skip(limit).Take(1)).AnyAsync(ct).ConfigureAwait(false);
                return new BoundedCount(count, Exact: !truncated);
            },
            ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RecordState>> ListRecentAsync(
        int max, RecordStatus? status = null, IReadOnlyCollection<Guid>? flowIds = null, string? partition = null, LookupNarrowing narrowTo = default, CancellationToken ct = default)
    {
        var take = Math.Clamp(max, 1, RecordListing.LookupCandidateLimit);
        var ranges = await LookupRangesAsync(flowIds, partition, ct).ConfigureAwait(false);
        if (ranges.Count == 0)
        {
            return [];
        }

        var newest = await ReadAsync(db => ReadLeasedAsync(db, Newest(db, status, ranges, narrowTo, take), ct), ct).ConfigureAwait(false);
        return await NamedAsync(newest, ct).ConfigureAwait(false);
    }

    public async Task<BoundedCount> CountRecentAsync(
        int limit, RecordStatus? status = null, IReadOnlyCollection<Guid>? flowIds = null, string? partition = null, LookupNarrowing narrowTo = default, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var ranges = await LookupRangesAsync(flowIds, partition, ct).ConfigureAwait(false);
        if (ranges.Count == 0)
        {
            return new BoundedCount(0, Exact: true);
        }

        var count = await ReadAsync(
            db => ranges
                .Select(range => RecentFilter(db, status, range, narrowTo).Select(r => r.DeliveryKey).Take(limit))
                .Aggregate((a, b) => a.Concat(b))
                .Take(limit)
                .CountAsync(ct),
            ct).ConfigureAwait(false);
        return new BoundedCount(count, Exact: count < limit);
    }

    /// <summary>One range of the ledger a read across flows covers: a partition, or one ledger identity's records in it.</summary>
    private readonly record struct LookupRange(short PartitionId, Guid? FlowId);

    /// <summary>
    /// The ranges a read across flows covers: each ledger <paramref name="flowIds"/> names, in the partition it is kept
    /// under, or with none named every partition (<see cref="ReadPartitionsAsync"/>). Each is read to the same depth through
    /// its own range of an index, so a flow or a partition holding many matches never uses up what another was to give.
    /// </summary>
    private async Task<IReadOnlyList<LookupRange>> LookupRangesAsync(IReadOnlyCollection<Guid>? flowIds, string? partition, CancellationToken ct)
    {
        var ranges = new List<LookupRange>();
        foreach (var flowId in flowIds is null ? [null] : flowIds.Distinct().Select(id => (Guid?)id))
        {
            ranges.AddRange((await ReadPartitionsAsync(flowId, partition, ct).ConfigureAwait(false)).Select(p => new LookupRange(p, flowId)));
        }

        return ranges;
    }

    /// <summary>The records of <paramref name="ranges"/>, all of them.</summary>
    private static IQueryable<DeliveryRecord> Within(OsduDbContext db, IReadOnlyList<LookupRange> ranges)
    {
        var partitions = ranges.Select(r => r.PartitionId).Distinct().ToList();
        var rows = db.DeliveryRecords.AsNoTracking().Where(r => partitions.Contains(r.PartitionId));
        if (ranges.All(r => r.FlowId is null))
        {
            return rows;
        }

        var flows = ranges.Select(r => r.FlowId).OfType<Guid>().ToList();
        return rows.Where(r => flows.Contains(r.FlowId));
    }

    /// <summary>Records read across ledgers, each naming its partition.</summary>
    private async Task<IReadOnlyList<RecordState>> NamedAsync(IReadOnlyList<Leased> rows, CancellationToken ct)
    {
        var names = await PartitionNamesAsync(rows.Select(r => r.Record.PartitionId), ct).ConfigureAwait(false);
        return rows.Select(r => ToState(r.Record) with { LeaseExpiresUtc = r.LeaseExpiresUtc, Partition = names[r.Record.PartitionId] }).ToList();
    }

    /// <summary>
    /// The newest <paramref name="take"/> records of <paramref name="ranges"/>, newest first and ties broken by key. Each
    /// range's newest records are the end of its own recency range, and the newest of them all are among those, so every
    /// range gives the keys of its own newest, read from the index alone, and the records are read for the few that stay.
    /// </summary>
    private static IQueryable<DeliveryRecord> Newest(
        OsduDbContext db, RecordStatus? status, IReadOnlyList<LookupRange> ranges, LookupNarrowing narrowing, int take)
    {
        if (ranges is [var only])
        {
            return RecentFilter(db, status, only, narrowing)
                .OrderByDescending(r => r.UpdatedUtc)
                .ThenByDescending(r => r.DeliveryKey)
                .Take(take);
        }

        return ranges
            .Select(range => RecentFilter(db, status, range, narrowing)
                .OrderByDescending(r => r.UpdatedUtc)
                .ThenByDescending(r => r.DeliveryKey)
                .Take(take)
                .Select(r => new RecordRecencyRow { PartitionId = r.PartitionId, FlowId = r.FlowId, DeliveryKey = r.DeliveryKey, UpdatedUtc = r.UpdatedUtc }))
            .Aggregate((a, b) => a.Concat(b))
            .OrderByDescending(k => k.UpdatedUtc)
            .ThenByDescending(k => k.DeliveryKey)
            .ThenBy(k => k.FlowId)
            .Take(take)
            .Join(
                db.DeliveryRecords.AsNoTracking(),
                k => new { k.PartitionId, k.FlowId, k.DeliveryKey },
                r => new { r.PartitionId, r.FlowId, r.DeliveryKey },
                (_, r) => r)
            .OrderByDescending(r => r.UpdatedUtc)
            .ThenByDescending(r => r.DeliveryKey)
            .ThenBy(r => r.FlowId);
    }

    /// <summary>
    /// The records of one range the recency listing orders: every record of a partition, those in one custody state, those of
    /// one ledger identity, or those of one identity in one state. Each reads an index that starts with the partition and
    /// ends with the update time ([PartitionId, UpdatedUtc], [PartitionId, Status, UpdatedUtc], [PartitionId, FlowId,
    /// UpdatedUtc] or [PartitionId, FlowId, Status, UpdatedUtc]), so the newest rows are the end of a range the server walks
    /// backwards, and the listing costs what it shows rather than what the ledger holds. A narrowing takes the records it
    /// names through the indexes that hold them (<see cref="NarrowedByKeys"/>), since the range is read whole.
    /// </summary>
    private static IQueryable<DeliveryRecord> RecentFilter(OsduDbContext db, RecordStatus? status, LookupRange range, LookupNarrowing narrowing)
    {
        var scope = InRange(db, range);
        return NarrowedByKeys(Kept(scope, status, default), scope, narrowing);
    }

    /// <summary>The records of one range: a partition's, or one ledger identity's in it.</summary>
    private static IQueryable<DeliveryRecord> InRange(OsduDbContext db, LookupRange range)
    {
        var partition = range.PartitionId;
        var rows = db.DeliveryRecords.AsNoTracking().Where(r => r.PartitionId == partition);
        return range.FlowId is { } flow ? rows.Where(r => r.FlowId == flow) : rows;
    }

    /// <summary>
    /// The records among <paramref name="rows"/> in one custody state, when asked, and of those the ones
    /// <paramref name="narrowing"/> keeps: what every read across flows narrows by besides its term and its ranges.
    /// </summary>
    private static IQueryable<DeliveryRecord> Kept(IQueryable<DeliveryRecord> rows, RecordStatus? status, LookupNarrowing narrowing)
    {
        if (status is { } wanted)
        {
            var text = StatusText.Of(wanted);
            rows = rows.Where(r => r.Status == text);
        }

        return Narrowed(rows, narrowing);
    }

    /// <summary>
    /// The records among <paramref name="rows"/> a narrowing keeps: those whose last verify found drift, a missing record or
    /// a removed one OSDU still holds, and those an enrichment was set aside on. A flow's listing narrows by the same two (<see cref="Narrow"/>).
    /// </summary>
    private static IQueryable<DeliveryRecord> Narrowed(IQueryable<DeliveryRecord> rows, LookupNarrowing narrowing)
    {
        if (narrowing.Drifted)
        {
            rows = rows.Where(r => r.LastVerifyOutcome == "drifted" || r.LastVerifyOutcome == "missing" || r.LastVerifyOutcome == "served");
        }

        if (narrowing.StepHeld)
        {
            // The held-steps index holds the records a step was set aside on, and no others.
            rows = rows.Where(r => r.HeldSteps != null);
        }

        if (narrowing.Restricted)
        {
            // The restricted records' index holds the records whose access is restricted, and no others.
            rows = rows.Where(r => r.RestrictionId != null);
        }

        if (narrowing.Incomplete)
        {
            // The index of the records restricted until complete holds them, and no others.
            rows = rows.Where(r => r.IncompleteRestrictionId != null);
        }

        if (narrowing.Missing is { } missing)
        {
            // The same index holds them by what they go without; naming its filter lets the server read it.
            rows = rows.Where(r => r.IncompleteRestrictionId != null && r.IncompleteHash == missing);
        }

        if (narrowing.AccessRestricted)
        {
            rows = rows.Where(r => r.RestrictionId != null || r.IncompleteRestrictionId != null);
        }

        return rows;
    }

    /// <summary>
    /// <paramref name="rows"/> narrowed as <see cref="Narrowed"/> narrows them, for a read over a whole range of the ledger
    /// (a flow's listing, the newest records across flows) rather than a bounded set of candidates. A filter with a filtered
    /// index of its own (a step held, an operator's restriction, restricted until complete and its missing values) holds a
    /// few records of a range that may hold millions; written beside the listing's order, the server reads the whole range
    /// for it instead of the index (measured on a copy of the table, a flow of 300,000 records: 36,540 pages against 166).
    /// So each takes the records whose keys its index holds, read from <paramref name="scope"/> through the index's own
    /// filter, and the records restricted either way are the keys of both indexes.
    /// </summary>
    private static IQueryable<DeliveryRecord> NarrowedByKeys(IQueryable<DeliveryRecord> rows, IQueryable<DeliveryRecord> scope, LookupNarrowing narrowing)
    {
        rows = Narrowed(rows, new LookupNarrowing(Drifted: narrowing.Drifted));
        if (narrowing.StepHeld)
        {
            rows = HeldIn(rows, scope.Where(r => r.HeldSteps != null));
        }

        if (narrowing.Restricted)
        {
            rows = HeldIn(rows, scope.Where(r => r.RestrictionId != null));
        }

        if (narrowing.Incomplete)
        {
            rows = HeldIn(rows, scope.Where(r => r.IncompleteRestrictionId != null));
        }

        if (narrowing.Missing is { } missing)
        {
            rows = HeldIn(rows, scope.Where(r => r.IncompleteRestrictionId != null && r.IncompleteHash == missing));
        }

        if (narrowing.AccessRestricted)
        {
            rows = HeldIn(rows, scope.Where(r => r.RestrictionId != null), scope.Where(r => r.IncompleteRestrictionId != null));
        }

        return rows;
    }

    /// <summary>The records among <paramref name="rows"/> whose key one of <paramref name="holders"/> holds, by the whole key.</summary>
    private static IQueryable<DeliveryRecord> HeldIn(IQueryable<DeliveryRecord> rows, params IQueryable<DeliveryRecord>[] holders)
    {
        var keys = holders
            .Select(holder => holder.Select(r => new RecordIdentityRow { PartitionId = r.PartitionId, FlowId = r.FlowId, DeliveryKey = r.DeliveryKey }))
            .Aggregate((a, b) => a.Concat(b));
        return rows.Where(r => keys.Any(k => k.PartitionId == r.PartitionId && k.FlowId == r.FlowId && k.DeliveryKey == r.DeliveryKey));
    }

    /// <summary>
    /// The records a lookup across flows matches, unordered. A delivery key and a prefix are found through the indexes
    /// (<see cref="LookupFilter"/>). A contains term has no index, so it is matched as a flow's listing matches one:
    /// over the records the rest of the lookup leaves (its ranges, status and narrowing), counted first and refused when
    /// they are more than the scan limit (<see cref="RefuseBroadContainsAsync"/>).
    /// </summary>
    private async Task<IQueryable<DeliveryRecord>> LookupMatchingAsync(
        OsduDbContext db, string term, int candidates, RecordStatus? status, IReadOnlyList<LookupRange> ranges, SearchMode mode,
        LookupNarrowing narrowing, CancellationToken ct)
    {
        var t = term.Trim();
        if (mode != SearchMode.Contains || Guid.TryParse(t, out _))
        {
            return LookupFilter(db, t, candidates, status, ranges, narrowing);
        }

        var rows = Kept(Within(db, ranges), status, narrowing);
        var narrowBy = ranges.All(r => r.FlowId is null) ? "narrow by flow or status" : ranges.Count > 1 ? "narrow by interface or status" : "narrow by status";
        await RefuseBroadContainsAsync(rows, narrowBy, ct).ConfigureAwait(false);
        return Containing(rows, t);
    }

    /// <summary>Whether a term is matched by the start of a value: not a delivery key, and not matched anywhere.</summary>
    private static bool IsPrefix(string term, SearchMode mode) => mode != SearchMode.Contains && !Guid.TryParse(term.Trim(), out _);

    /// <summary>
    /// Refuses a contains search over <paramref name="rows"/> when they are more than the scan limit: a contains term has
    /// no index, so it reads every one of them. The count stops one past the limit, so the check costs at most that read.
    /// <paramref name="narrowBy"/> says which filters bring the records under it.
    /// </summary>
    private async Task RefuseBroadContainsAsync(IQueryable<DeliveryRecord> rows, string narrowBy, CancellationToken ct)
    {
        var scanned = await rows.Select(r => r.DeliveryKey).Take(ContainsScanLimit + 1).CountAsync(ct).ConfigureAwait(false);
        if (scanned > ContainsScanLimit)
        {
            throw new RecordQueryTooBroadException(string.Create(
                CultureInfo.InvariantCulture,
                $"A contains search reads every record the rest of the filter leaves, and this filter leaves more than {ContainsScanLimit}. Use a prefix search, which is indexed, or {narrowBy} first."));
        }
    }

    /// <summary>
    /// The records among <paramref name="rows"/> whose source key, label, OSDU id or ingestion file (the one the version
    /// OSDU holds came from, or the queued version's) holds <paramref name="term"/> anywhere: what a contains search
    /// matches, in a flow's listing and across flows alike.
    /// </summary>
    private static IQueryable<DeliveryRecord> Containing(IQueryable<DeliveryRecord> rows, string term)
        => rows.Where(r => r.SourceKey.Contains(term)
            || (r.Label != null && r.Label.Contains(term))
            || (r.TargetId != null && r.TargetId.Contains(term))
            || (r.SourceFileName != null && r.SourceFileName.Contains(term))
            || (r.PendingSourceFileName != null && r.PendingSourceFileName.Contains(term)));

    /// <summary>
    /// A UUID is a delivery key, which every flow reading the row holds a record under (a seek of the partition's key
    /// index); anything else is a prefix (<see cref="Candidates"/>). A candidate is a record, partition, flow and key
    /// together, so a match in one flow never brings in another flow's record of the same row, and the records are read by
    /// joining from the few candidates to the primary key, so the read stays the size of the candidates however many records
    /// the ledger holds. A status and a narrowing keep candidates after they are found, so they cost nothing more than
    /// reading them: the indexes are what bound the read.
    /// </summary>
    private static IQueryable<DeliveryRecord> LookupFilter(
        OsduDbContext db, string term, int candidates, RecordStatus? status, IReadOnlyList<LookupRange> ranges, LookupNarrowing narrowing)
    {
        var t = term.Trim();
        var found = Guid.TryParse(t, out var key)
            ? Within(db, ranges).Where(r => r.DeliveryKey == key)
            : Candidates(db, t, ranges, matches => matches.Take(candidates))
                .Distinct()
                .Join(db.DeliveryRecords.AsNoTracking(), m => new { m.PartitionId, m.FlowId, m.DeliveryKey }, r => new { r.PartitionId, r.FlowId, r.DeliveryKey }, (_, r) => r);
        return Kept(found, status, narrowing);
    }

    /// <summary>
    /// The records of <paramref name="ranges"/> a prefix names, as <paramref name="page"/> takes them from each index of each
    /// range in the index's own order: the identity index, which holds every value a record is findable by (the mapping's
    /// declared identities, the key values, the words of the label, the OSDU id and its trailing part, the ingestion file
    /// name), folded to upper case; and the label's, which finds a label written out as a row shows it, across its words
    /// (<c>Wellbore B-1 / COMP</c>). A range is a partition or one ledger of it, each with indexes that lead with it, so
    /// what <paramref name="page"/> takes is spent on each ledger's own records rather than on whichever matches first. A
    /// record several of whose values match is given once for each.
    /// </summary>
    private static IQueryable<RecordIdentityRow> Candidates(
        OsduDbContext db, string term, IReadOnlyList<LookupRange> ranges, Func<IQueryable<RecordIdentityRow>, IQueryable<RecordIdentityRow>> page)
    {
        var t = term.Trim();
        return ranges
            .SelectMany(range => new[]
            {
                page(TokenMatches(db, t, range.FlowId, range.PartitionId)),
                page(InRange(db, range)
                    .Where(r => r.Label != null && r.Label.StartsWith(t))
                    .OrderBy(r => r.Label)
                    .Select(r => new RecordIdentityRow { PartitionId = r.PartitionId, FlowId = r.FlowId, DeliveryKey = r.DeliveryKey })),
            })
            .Aggregate((a, b) => a.Concat(b));
    }

    /// <summary>
    /// The records of one partition, or of the one ledger identity <paramref name="flowId"/> names in it, one of whose
    /// identity tokens starts with <paramref name="term"/>: a seek of the identity index in token order (the primary key,
    /// [PartitionId, Token, ...], or [PartitionId, FlowId, Token] for one flow), once per token that matches.
    /// </summary>
    private static IQueryable<RecordIdentityRow> TokenMatches(OsduDbContext db, string term, Guid? flowId, short partition)
    {
        var folded = RecordIdentities.Fold(term);
        var tokens = db.DeliveryRecordIdentities.AsNoTracking().Where(i => i.PartitionId == partition);
        if (flowId is { } flow)
        {
            tokens = tokens.Where(i => i.FlowId == flow);
        }

        return tokens
            .Where(i => i.Token.StartsWith(folded))
            .OrderBy(i => i.Token)
            .Select(i => new RecordIdentityRow { PartitionId = i.PartitionId, FlowId = i.FlowId, DeliveryKey = i.DeliveryKey });
    }

    /// <summary>A record named by an identity token: the key the lookup joins back to the record on.</summary>
    private sealed class RecordIdentityRow
    {
        public short PartitionId { get; init; }

        public Guid FlowId { get; init; }

        public Guid DeliveryKey { get; init; }
    }

    /// <summary>A record's key with when it was last updated: what the newest records of several ranges are picked by.</summary>
    private sealed class RecordRecencyRow
    {
        public short PartitionId { get; init; }

        public Guid FlowId { get; init; }

        public Guid DeliveryKey { get; init; }

        public DateTime UpdatedUtc { get; init; }
    }
}
