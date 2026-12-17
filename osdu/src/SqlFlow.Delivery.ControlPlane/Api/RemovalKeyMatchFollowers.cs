using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Catalog;
using SqlFlow.ControlPlane.Api;
using SqlFlow.Core;
using SqlFlow.Core.Runs;
using SqlFlow.Delivery.Data;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Source;

namespace SqlFlow.Delivery.ControlPlane.Api;

/// <summary>
/// The removals an approval of a withheld key match runs after the ingestion flow (osdu/docs/reference/flow/removal-marks.md,
/// Approving the rows a key match held): every active removal flow of the repository with a removal that reads only the record
/// table's marks (no <c>keys</c>, no <c>removed</c>) of a delivery flow whose record table is the table the key match marks. Each runs
/// once, in its partition, with a guard of exactly the rows the person approves plus the deletions its earlier runs hold for
/// approval, so the one approval lets the removal through its own guard and nothing more: what the key match marks beyond that,
/// or anything else the removal finds, is held again. When the key match already marked the rows (the subject's
/// <see cref="KeyMatchApprovalSubject.MarkedUtc"/>), a removal follows only while it has not read those marks since: a remove
/// run that started after they were written and compared (it took out what it found, or held it for approval) has nothing of
/// them left, and what it held is approved on its own. A key match that deletes rows leaves no mark a removal reads, so it has no
/// followers. A removal flow that removes in several partitions is refused loudly, naming it, since an approval runs each flow
/// once.
/// </summary>
internal sealed class RemovalKeyMatchFollowers(CatalogDbContext db, OsduDbContext osdu, DeliveryDocumentLoader documents, ILedgerRemovals ledger)
    : IKeyMatchApprovalFollowers
{
    /// <summary>How many of a removal's newest runs are read to find the last remove run that compared.</summary>
    private const int RunsRead = 20;

    public async Task<IReadOnlyList<KeyMatchApprovalFollower>> FollowersAsync(KeyMatchApprovalSubject subject, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subject);
        if (!string.Equals(subject.Action, "tag", StringComparison.Ordinal))
        {
            return [];
        }

        var removals = await db.Pipelines.AsNoTracking()
            .Where(p => p.RepoId == subject.RepoId && p.Kind == RemovalFlowDefinition.FlowTypeName && p.Active)
            .OrderBy(p => p.Name)
            .ToListAsync(ct).ConfigureAwait(false);
        var tables = new Dictionary<(string Flow, string? Interface), SourceObjectName?>();
        var followers = new List<KeyMatchApprovalFollower>();
        foreach (var pipeline in removals)
        {
            RemovalFlowDefinition flow;
            try
            {
                flow = documents.ParseRemoval(pipeline.Yaml, pipeline.RelativePath);
            }
            catch (FlowValidationException)
            {
                // A removal whose document does not load runs nothing: its own page says why.
                continue;
            }

            var reading = new List<RemovalEntry>();
            foreach (var entry in flow.Entries.Where(e => e.Keys is null && e.Removed is null))
            {
                if (await RecordTableAsync(subject.RepoId, entry, tables, ct).ConfigureAwait(false) is { } table && Same(table, subject))
                {
                    reading.Add(entry);
                }
            }

            if (reading.Count == 0)
            {
                continue;
            }

            var (partition, refused) = await DeliveryRemovalEndpoints.PartitionAsync(osdu, flow, null, ct).ConfigureAwait(false);
            if (partition is null)
            {
                throw new SqlFlowException(
                    $"Removal flow '{flow.Name}' reads the marks of {subject.Target.QualifiedName}, and its partition cannot be settled for an approval: "
                    + $"{refused?.ProblemDetails.Detail} Let its removals through on the Removals page, partition by partition.");
            }

            var held = new List<(RemovalEntry Entry, long Awaiting)>(reading.Count);
            foreach (var entry in reading)
            {
                var target = await DeliveryRemovalEndpoints.LedgerOfAsync(db, osdu, pipeline.RepoId, entry, partition, ct).ConfigureAwait(false);
                if (target.LedgerFlowId is not { } ledgerFlowId)
                {
                    continue;
                }

                // Marks a removal already read are done with here: it took them out, or holds them for an approval of its own.
                if (subject.MarkedUtc is { } markedUtc && await ReadMarksSinceAsync(partition, flow.Name, entry.Name, markedUtc, ct).ConfigureAwait(false))
                {
                    continue;
                }

                held.Add((entry, await ledger.CountAwaitingApprovalAsync(ledgerFlowId, flow.Name, entry.Name, ct).ConfigureAwait(false)));
            }

            // A delivery flow that keeps no ledger in the partition delivered nothing there, and a removal that read the marks already
            // has nothing of them to follow with.
            if (held.Count == 0)
            {
                continue;
            }

            var waiting = held.Max(h => h.Awaiting);
            var bound = checked(subject.Rows + waiting);
            var parameters = new RunParameters
            {
                Operation = DeliveryOperations.Remove,
                Values = new Dictionary<string, string>(StringComparer.Ordinal) { [PartitionNames.RunValue] = partition },
                Payload = new DeliveryRunPayload { Entries = held.Select(h => h.Entry.Name).ToList(), GuardPercent = 100, GuardRecords = bound }.ToJson(),
            };
            followers.Add(new KeyMatchApprovalFollower(
                pipeline.Name, pipeline.Kind, parameters, Does(partition, held, subject.Rows, bound, subject.MarkedUtc is not null), bound, partition));
        }

        return followers;
    }

    /// <summary>
    /// Whether a removal read the record table's marks since <paramref name="markedUtc"/>: its last remove run that compared
    /// (completed, or guarded when its guard held what it found) started at or after then. A plan reads but holds nothing, and a
    /// run that failed may have stopped before it compared, so neither counts.
    /// </summary>
    private async Task<bool> ReadMarksSinceAsync(string partition, string removalFlow, string entry, DateTime markedUtc, CancellationToken ct)
    {
        var runs = await ledger.ListRemovalRunsAsync(partition, removalFlow, entry, RunsRead, ct).ConfigureAwait(false);
        var compared = runs.FirstOrDefault(r =>
            string.Equals(r.Operation, DeliveryOperations.Remove, StringComparison.Ordinal)
            && (string.Equals(r.Status, SourceRemovals.Completed, StringComparison.Ordinal) || string.Equals(r.Status, SourceRemovals.Guarded, StringComparison.Ordinal)));
        return compared is not null && compared.StartedUtc >= markedUtc;
    }

    /// <summary>
    /// The record table the delivery flow an entry names reads, for the entry's interface, parsed from the catalog's copy; null when the
    /// catalog holds no such delivery flow or its copy does not load. Each delivery flow is read once per approval.
    /// </summary>
    private async Task<SourceObjectName?> RecordTableAsync(
        Guid repoId, RemovalEntry entry, Dictionary<(string Flow, string? Interface), SourceObjectName?> tables, CancellationToken ct)
    {
        var key = (entry.Flow, entry.Interface);
        if (tables.TryGetValue(key, out var known))
        {
            return known;
        }

        var delivery = await db.Pipelines.AsNoTracking()
            .Where(p => p.RepoId == repoId && p.Name == entry.Flow && p.Kind == FlowDefinition.FlowTypeName)
            .Select(p => new { p.Yaml, p.RelativePath })
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        SourceObjectName? table = null;
        if (delivery is not null)
        {
            try
            {
                var flow = documents.ParseFlow(delivery.Yaml, delivery.RelativePath, entry.Interface);
                table = SourceObjectName.TryParse(flow.Source.Record.Object, out var name, out _) ? name : null;
            }
            catch (FlowValidationException)
            {
                table = null;
            }
        }

        tables[key] = table;
        return table;
    }

    /// <summary>True when a record table is the table the key match marks: the same database, schema and name, as SQL Server compares them.</summary>
    private static bool Same(SourceObjectName table, KeyMatchApprovalSubject subject)
        => string.Equals(table.Database, subject.Target.Database, StringComparison.OrdinalIgnoreCase)
           && string.Equals(table.Schema, subject.Target.Schema, StringComparison.OrdinalIgnoreCase)
           && string.Equals(table.Name, subject.Target.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>What the removal run does, in a sentence for the person approving.</summary>
    private static string Does(string partition, IReadOnlyList<(RemovalEntry Entry, long Awaiting)> held, long rows, long bound, bool marked)
    {
        var names = string.Join(", ", held.Select(h => h.Entry.Name));
        var waiting = held.Sum(h => h.Awaiting);
        var earlier = waiting > 0
            ? string.Create(CultureInfo.InvariantCulture, $", with the {waiting} key(s) its earlier runs hold for approval")
            : string.Empty;
        var referenced = held.Any(h => h.Entry.KeepReferenced)
            ? " A record other records still name stays until they are gone."
            : string.Empty;
        var what = marked
            ? string.Create(CultureInfo.InvariantCulture, $"Takes the records of the {rows} row(s) the key match marked out of OSDU")
            : "Takes the records of the rows marked out of OSDU";
        return string.Create(CultureInfo.InvariantCulture,
            $"{what} in partition {partition} (removal {names}){earlier}, with a soft delete OSDU can undo: at most {bound} key(s) under your name. If it finds more than the {rows} row(s) you approve, it holds them all for approval again; a record OSDU refuses this flow (it is no owner of it) stays, for you to leave in OSDU.{referenced}");
    }
}
