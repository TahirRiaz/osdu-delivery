using Microsoft.EntityFrameworkCore;
using SqlFlow.Delivery.Validation;

namespace SqlFlow.Delivery.Ledger;

/// <summary>
/// The ledger's findings (osdu/docs/reference/concepts/record-lifecycle.md, Findings): what the last check of each record's
/// document found wrong with it, whether or not that held the record, grouped by the issue each finding names
/// (<see cref="VerdictFindings"/>) and counted from the findings' index; the records restricted until complete, grouped by
/// what is missing; and the reading of the findings of the records checked before the ledger kept findings.
/// </summary>
public sealed partial class OsduLedger
{
    /// <summary>The most issues one listing of findings names; the rest are counted, not named.</summary>
    public const int MaxFindings = 500;

    /// <summary>The most samples one issue of findings names.</summary>
    public const int MaxFindingSamples = 20;

    /// <summary>The most groups of records restricted until complete one listing names.</summary>
    public const int MaxRestrictedGroups = 100;

    /// <summary>How far apart a check's own time and the time its attempt's result says may be and still be the same check: the result writes it to the tick.</summary>
    private static readonly TimeSpan SameCheck = TimeSpan.FromMilliseconds(1);

    public async Task<FindingListing> ListFindingsAsync(Guid flowId, int max, CancellationToken ct = default)
    {
        if (await PartitionOfAsync(flowId, ct).ConfigureAwait(false) is not { } partition)
        {
            return new FindingListing([], 0, 0, 0, [], 0);
        }

        var take = Math.Clamp(max, 1, MaxFindings);
        var read = await ReadAsync(
            async db =>
            {
                var counts = await SqlServerLedgerBulk.FindingsAsync(db, partition, flowId, null, take, ct).ConfigureAwait(false);
                var ends = await SqlServerLedgerBulk.FindingExamplesAsync(db, partition, flowId, counts.Select(c => c.Finding).ToList(), ct).ConfigureAwait(false);
                var records = counts.Count == 0 ? 0 : await SqlServerLedgerBulk.FindingRecordsAsync(db, partition, flowId, ct).ConfigureAwait(false);
                var unsorted = await SqlServerLedgerBulk.UnsortedFindingsCountAsync(db, partition, flowId, ct).ConfigureAwait(false);
                var restricted = await SqlServerLedgerBulk.RestrictedGroupsAsync(db, partition, flowId, MaxRestrictedGroups, ct).ConfigureAwait(false);
                var keys = ends.Select(e => e.Newest).Concat(restricted.Select(g => g.Example)).Distinct().ToArray();
                var rows = await RecordsAsync(db, partition, flowId, keys, ct).ConfigureAwait(false);
                return (counts, ends, records, unsorted, restricted, rows);
            },
            ct).ConfigureAwait(false);

        var name = await PartitionNameAsync(partition, ct).ConfigureAwait(false);
        var ends = read.ends.ToDictionary(e => e.Finding);
        var findings = read.counts
            .Select(c => FindingGroupOf(c, ends.GetValueOrDefault(c.Finding), read.rows, name))
            .OfType<FindingGroup>()
            .ToList();
        var restricted = read.restricted
            .Where(g => read.rows.ContainsKey(g.Example))
            .Select(g => new RestrictedGroup(g.Missing, g.Records, read.rows[g.Example] with { Partition = name }))
            .ToList();
        return new FindingListing(
            findings,
            read.counts.Count > 0 ? read.counts[0].Findings : 0,
            read.records,
            read.unsorted,
            restricted,
            read.restricted.Count > 0 ? read.restricted[0].Total : 0);
    }

    public async Task<FindingGroup?> GetFindingAsync(Guid flowId, long finding, CancellationToken ct = default)
    {
        if (await PartitionOfAsync(flowId, ct).ConfigureAwait(false) is not { } partition)
        {
            return null;
        }

        var (counts, ends, rows) = await ReadAsync(
            async db =>
            {
                var counts = await SqlServerLedgerBulk.FindingsAsync(db, partition, flowId, finding, 1, ct).ConfigureAwait(false);
                var ends = await SqlServerLedgerBulk.FindingExamplesAsync(db, partition, flowId, counts.Select(c => c.Finding).ToList(), ct).ConfigureAwait(false);
                var rows = await RecordsAsync(db, partition, flowId, ends.Select(e => e.Newest).ToArray(), ct).ConfigureAwait(false);
                return (counts, ends, rows);
            },
            ct).ConfigureAwait(false);
        if (counts.Count == 0)
        {
            return null;
        }

        return FindingGroupOf(counts[0], ends.FirstOrDefault(e => e.Finding == finding), rows, await PartitionNameAsync(partition, ct).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<FindingSample>> ListFindingSamplesAsync(Guid flowId, long finding, int count, CancellationToken ct = default)
    {
        if (await PartitionOfAsync(flowId, ct).ConfigureAwait(false) is not { } partition)
        {
            return [];
        }

        var take = Math.Clamp(count, 1, MaxFindingSamples);
        var (keys, rows) = await ReadAsync(
            async db =>
            {
                var counts = await SqlServerLedgerBulk.FindingsAsync(db, partition, flowId, finding, 1, ct).ConfigureAwait(false);
                if (counts.Count == 0)
                {
                    return ((IReadOnlyList<(Guid DeliveryKey, string Message)>)[], (IReadOnlyDictionary<Guid, RecordState>)new Dictionary<Guid, RecordState>());
                }

                var keys = await SqlServerLedgerBulk.FindingSamplesAsync(db, partition, flowId, finding, Positions(counts[0].Records, take), ct).ConfigureAwait(false);
                var rows = await RecordsAsync(db, partition, flowId, keys.Select(k => k.DeliveryKey).ToArray(), ct).ConfigureAwait(false);
                return (keys, rows);
            },
            ct).ConfigureAwait(false);

        // In the order the positions name them, the most recently found first; a record gone meanwhile is left out.
        var name = await PartitionNameAsync(partition, ct).ConfigureAwait(false);
        return keys
            .Where(k => rows.ContainsKey(k.DeliveryKey))
            .Select(k => new FindingSample(rows[k.DeliveryKey] with { Partition = name }, k.Message))
            .ToList();
    }

    /// <summary>
    /// Reads the findings of the next records checked before the ledger kept findings, across every ledger: first the records
    /// whose check found nothing are marked as having none, up to <paramref name="max"/>; then up to <paramref name="max"/> of
    /// the others are read, each from the attempt whose result carries the check the record last kept (the newest that
    /// carries one when none matches it to the tick), and written only while the record is still unsorted and kept that
    /// check. A record none of whose attempts carries a check keeps no finding. Returns how many records it read and how many
    /// it settled; a pass reads until a page is empty, or until a page settles nothing, which only records changing under it
    /// can cause and the next pass settles.
    /// </summary>
    public async Task<(int Read, int Sorted)> SortFindingsAsync(int max, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
        var take = Math.Clamp(max, 1, 1000);
        await using var db = Open();
        var none = await RetryDeadlockAsync(() => SqlServerLedgerBulk.MarkFindingsNoneAsync(db, take, ct), ct).ConfigureAwait(false);
        var page = await RetryDeadlockAsync(() => SqlServerLedgerBulk.UnsortedFindingsPageAsync(db, take, ct), ct).ConfigureAwait(false);
        if (page.Count == 0)
        {
            return (none, none);
        }

        var sorted = page.Select(r => new SqlServerLedgerBulk.SortedFindings(r, FindingsOf(r))).ToList();
        var written = await RetryDeadlockAsync(() => SqlServerLedgerBulk.SortFindingsAsync(db, sorted, Now, ct), ct).ConfigureAwait(false);
        return (none + page.Count, none + written);
    }

    /// <summary>
    /// The findings of a record of the backlog, read from the check its attempts' results carry: the one made when the record
    /// says its last check was made, else the newest; none when no result carries a check.
    /// </summary>
    internal static IReadOnlyList<VerdictFinding> FindingsOf(SqlServerLedgerBulk.UnsortedFindingRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var verdicts = record.Results
            .Select(AttemptResult.Validation)
            .OfType<ValidationVerdict>()
            .Where(v => v.Outcome != ValidationOutcome.NotValidated)
            .ToList();
        var kept = record.ValidatedUtc is { } at
            ? verdicts.FirstOrDefault(v => (v.CheckedUtc - at).Duration() < SameCheck) ?? verdicts.FirstOrDefault()
            : verdicts.FirstOrDefault();
        return kept is null ? [] : VerdictFindings.Of(kept);
    }

    /// <summary>The records named, read whole, by key.</summary>
    private static async Task<IReadOnlyDictionary<Guid, RecordState>> RecordsAsync(Data.OsduDbContext db, short partition, Guid flowId, Guid[] keys, CancellationToken ct)
    {
        if (keys.Length == 0)
        {
            return new Dictionary<Guid, RecordState>();
        }

        return (await db.DeliveryRecords.AsNoTracking()
            .Where(r => r.PartitionId == partition && r.FlowId == flowId && keys.Contains(r.DeliveryKey))
            .ToListAsync(ct)
            .ConfigureAwait(false))
            .ToDictionary(r => r.DeliveryKey, ToState);
    }

    /// <summary>
    /// An issue as a listing names it: its counts, what it is, its pattern read from its newest record's message, its example,
    /// and its shape and what its records share as its newest and oldest records say. An issue whose records all moved on
    /// between the count and the read of its ends has no example, and is left out.
    /// </summary>
    private static FindingGroup? FindingGroupOf(
        SqlServerLedgerBulk.FindingCount count, SqlServerLedgerBulk.FindingEnds? ends, IReadOnlyDictionary<Guid, RecordState> rows, string? partition)
    {
        if (ends is null || !rows.TryGetValue(ends.Newest, out var example))
        {
            return null;
        }

        var pattern = ProblemSignature.Pattern(ends.NewestMessage);
        string?[] messages = [ends.NewestMessage, ends.OldestMessage];
        return new FindingGroup
        {
            Finding = count.Finding,
            Kind = ends.Kind,
            Property = ends.Property,
            Rule = ends.Rule,
            Pattern = pattern,
            Records = count.Records,
            FirstFoundUtc = count.FirstUtc,
            LastFoundUtc = count.LastUtc,
            Example = example with { Partition = partition },
            ExampleMessage = ends.NewestMessage,
            Shape = ProblemSignature.ShapeOf(messages),
            Values = ProblemSignature.Values(ends.NewestMessage),
            Shared = ProblemSignature.Shared(pattern, messages),
        };
    }
}
