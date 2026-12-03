using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Delivery.Data;

namespace SqlFlow.Delivery.Ledger;

/// <summary>
/// The statements behind findings (osdu/docs/reference/concepts/record-lifecycle.md, Findings): the reads that count a
/// ledger's findings by issue, name an issue's ends and samples and group the records restricted until complete, each from
/// an index that holds what it is about; and the backfill that reads the findings of the records checked before the ledger
/// kept them from the attempt that made the check.
/// </summary>
internal static partial class SqlServerLedgerBulk
{
    // A ledger's findings by issue, counted from the issue index alone: per issue, its records and when it was first and
    // last found; and before the page is cut, how many issues there are. The largest first, ties broken by the hash so
    // pages are stable.
    private const string FindingsSql = $$"""
        SELECT TOP (@max) f.[FindingHash],
            COUNT_BIG(*) AS [Records],
            MIN(f.[FoundUtc]) AS [First],
            MAX(f.[FoundUtc]) AS [Last],
            COUNT_BIG(*) OVER () AS [Findings]
        FROM [osdu].[RecordFinding] AS f WITH (INDEX ([{{DeliveryModel.RecordFindingIssueIndex}}]))
        WHERE f.[PartitionId] = @partitionId AND f.[FlowId] = @flowId
        GROUP BY f.[FindingHash]
        ORDER BY [Records] DESC, f.[FindingHash];
        """;

    // One issue, counted as the listing counts it: a seek of the issue's range of the index.
    private const string FindingSql = $$"""
        SELECT f.[FindingHash],
            COUNT_BIG(*) AS [Records],
            MIN(f.[FoundUtc]) AS [First],
            MAX(f.[FoundUtc]) AS [Last],
            CAST(1 AS bigint) AS [Findings]
        FROM [osdu].[RecordFinding] AS f WITH (FORCESEEK ([{{DeliveryModel.RecordFindingIssueIndex}}] ([PartitionId], [FlowId], [FindingHash])))
        WHERE f.[PartitionId] = @partitionId AND f.[FlowId] = @flowId AND f.[FindingHash] = @finding
        GROUP BY f.[FindingHash];
        """;

    // How many records the ledger's findings were found on, each record once: one ordered pass over the ledger's range of the
    // record index, which keeps a record's findings together.
    private const string FindingRecordsSql = $$"""
        SELECT COUNT_BIG(*)
        FROM (
            SELECT DISTINCT f.[DeliveryKey]
            FROM [osdu].[RecordFinding] AS f WITH (INDEX ([{{DeliveryModel.RecordFindingKey}}]))
            WHERE f.[PartitionId] = @partitionId AND f.[FlowId] = @flowId) AS k;
        """;

    // The most recently found record of each issue named, with what the issue is and what it says there, and the one found
    // longest ago with what it says: a seek of each end of each issue's range, and of each record's own row of it.
    private const string FindingExamplesSql = $$"""
        SELECT p.[FindingHash], n.[DeliveryKey], n.[Kind], n.[Property], n.[Rule], n.[Message], o.[DeliveryKey], o.[Message]
        FROM (SELECT DISTINCT CAST(j.[value] AS bigint) AS [FindingHash] FROM OPENJSON(@findings) AS j) AS p
        CROSS APPLY (
            SELECT TOP (1) e.[DeliveryKey], f.[Kind], f.[Property], f.[Rule], f.[Message]
            FROM [osdu].[RecordFinding] AS e WITH (FORCESEEK ([{{DeliveryModel.RecordFindingIssueIndex}}] ([PartitionId], [FlowId], [FindingHash])))
            INNER JOIN [osdu].[RecordFinding] AS f WITH (FORCESEEK ([{{DeliveryModel.RecordFindingKey}}] ([PartitionId], [FlowId], [DeliveryKey], [FindingHash])))
                ON f.[PartitionId] = e.[PartitionId] AND f.[FlowId] = e.[FlowId] AND f.[DeliveryKey] = e.[DeliveryKey] AND f.[FindingHash] = e.[FindingHash]
            WHERE e.[PartitionId] = @partitionId AND e.[FlowId] = @flowId AND e.[FindingHash] = p.[FindingHash]
            ORDER BY e.[FoundUtc] DESC, e.[DeliveryKey] DESC) AS n
        CROSS APPLY (
            SELECT TOP (1) e.[DeliveryKey], f.[Message]
            FROM [osdu].[RecordFinding] AS e WITH (FORCESEEK ([{{DeliveryModel.RecordFindingIssueIndex}}] ([PartitionId], [FlowId], [FindingHash])))
            INNER JOIN [osdu].[RecordFinding] AS f WITH (FORCESEEK ([{{DeliveryModel.RecordFindingKey}}] ([PartitionId], [FlowId], [DeliveryKey], [FindingHash])))
                ON f.[PartitionId] = e.[PartitionId] AND f.[FlowId] = e.[FlowId] AND f.[DeliveryKey] = e.[DeliveryKey] AND f.[FindingHash] = e.[FindingHash]
            WHERE e.[PartitionId] = @partitionId AND e.[FlowId] = @flowId AND e.[FindingHash] = p.[FindingHash]
            ORDER BY e.[FoundUtc], e.[DeliveryKey]) AS o;
        """;

    // The records of one issue at the positions named, the most recently found first, numbered in the issue index's own
    // order: one pass over the issue's range, as far as the last position, then a seek of each sample's own row of it.
    private const string FindingSamplesSql = $$"""
        SELECT x.[DeliveryKey], f.[Message]
        FROM (
            SELECT e.[DeliveryKey], ROW_NUMBER() OVER (ORDER BY e.[FoundUtc] DESC, e.[DeliveryKey] DESC) AS [Position]
            FROM [osdu].[RecordFinding] AS e WITH (FORCESEEK ([{{DeliveryModel.RecordFindingIssueIndex}}] ([PartitionId], [FlowId], [FindingHash])))
            WHERE e.[PartitionId] = @partitionId AND e.[FlowId] = @flowId AND e.[FindingHash] = @finding) AS x
        INNER JOIN [osdu].[RecordFinding] AS f WITH (FORCESEEK ([{{DeliveryModel.RecordFindingKey}}] ([PartitionId], [FlowId], [DeliveryKey], [FindingHash])))
            ON f.[PartitionId] = @partitionId AND f.[FlowId] = @flowId AND f.[DeliveryKey] = x.[DeliveryKey] AND f.[FindingHash] = @finding
        WHERE x.[Position] IN (SELECT CAST(j.[value] AS bigint) FROM OPENJSON(@positions) AS j)
        ORDER BY x.[Position];
        """;

    // The ledger's records checked before it kept findings whose check found something, from the index that holds that
    // backlog alone; the statement repeats the index's filter, which is what lets the server use a filtered index it is told to.
    private const string UnsortedFindingsCountSql = $$"""
        SELECT COUNT_BIG(*)
        FROM [osdu].[Record] AS r WITH (INDEX ([{{DeliveryModel.UnsortedFindingsIndex}}]))
        WHERE r.[PartitionId] = @partitionId AND r.[FlowId] = @flowId
          AND r.[FindingCount] IS NULL AND r.[ValidationOutcome] IS NOT NULL
          AND (r.[ValidationOutcome] = N'invalid' OR r.[AssertionFailures] > 0);
        """;

    // The ledger's records restricted until complete, grouped by what is missing, the most records first, with one record of
    // each group and before the page is cut how many records there are in all: from the index that holds them alone.
    private const string RestrictedGroupsSql = $$"""
        SELECT TOP (@max) g.[IncompleteHash], g.[Records], g.[Total], x.[DeliveryKey]
        FROM (
            SELECT r.[IncompleteHash], COUNT_BIG(*) AS [Records], SUM(COUNT_BIG(*)) OVER () AS [Total]
            FROM [osdu].[Record] AS r WITH (INDEX ([{{DeliveryModel.IncompleteIndex}}]))
            WHERE r.[PartitionId] = @partitionId AND r.[FlowId] = @flowId AND r.[IncompleteRestrictionId] IS NOT NULL AND r.[IncompleteHash] IS NOT NULL
            GROUP BY r.[IncompleteHash]) AS g
        CROSS APPLY (
            SELECT TOP (1) r.[DeliveryKey]
            FROM [osdu].[Record] AS r WITH (INDEX ([{{DeliveryModel.IncompleteIndex}}]))
            WHERE r.[PartitionId] = @partitionId AND r.[FlowId] = @flowId AND r.[IncompleteRestrictionId] IS NOT NULL AND r.[IncompleteHash] = g.[IncompleteHash]) AS x
        ORDER BY g.[Records] DESC, g.[IncompleteHash];
        """;

    // The backfill's first step: the records checked before the ledger kept findings whose check found nothing (valid or
    // unverified, and no assertion failed) have none to read, so they are marked so a slice at a time, from the index that
    // holds the backlog alone, without reading their attempts.
    private const string MarkFindingsNoneSql = $$"""
        UPDATE TOP (@max) r SET r.[FindingCount] = 0
        FROM [osdu].[Record] AS r WITH (INDEX ([{{DeliveryModel.UnsortedFindingsIndex}}]))
        WHERE r.[FindingCount] IS NULL AND r.[ValidationOutcome] IS NOT NULL
          AND r.[ValidationOutcome] <> N'invalid' AND (r.[AssertionFailures] IS NULL OR r.[AssertionFailures] = 0);
        """;

    // The backfill's next page: records checked before the ledger kept findings, across every ledger, in the index's order,
    // each with the results of its newest attempts that carry a check, newest first. A record sorted leaves the index, so the
    // next page starts where this one ended without a cursor.
    private const string UnsortedFindingsPageSql = $$"""
        SELECT p.[PartitionId], p.[FlowId], p.[DeliveryKey], p.[ValidatedUtc], a.[ResultJson]
        FROM (
            SELECT TOP (@max) r.[PartitionId], r.[FlowId], r.[DeliveryKey], r.[ValidatedUtc]
            FROM [osdu].[Record] AS r WITH (INDEX ([{{DeliveryModel.UnsortedFindingsIndex}}]))
            WHERE r.[FindingCount] IS NULL AND r.[ValidationOutcome] IS NOT NULL
            ORDER BY r.[PartitionId], r.[FlowId], r.[DeliveryKey]) AS p
        OUTER APPLY (
            SELECT TOP (@attempts) a.[ResultJson], a.[StartedUtc], a.[AttemptId]
            FROM [osdu].[Attempt] AS a
            WHERE a.[PartitionId] = p.[PartitionId] AND a.[FlowId] = p.[FlowId] AND a.[DeliveryKey] = p.[DeliveryKey]
              AND a.[ResultJson] LIKE N'%"validation"%'
            ORDER BY a.[StartedUtc] DESC, a.[AttemptId] DESC) AS a
        ORDER BY p.[PartitionId], p.[FlowId], p.[DeliveryKey], a.[StartedUtc] DESC, a.[AttemptId] DESC;
        """;

    // Writes the findings read for a page of the backlog, each record found by the table's key and only while it is still
    // the record they were read for: unsorted, and last checked when the check they were read from was made. One changed
    // meanwhile was settled by the completion that changed it.
    private const string SortFindingsSql = $$"""
        SET NOCOUNT ON;
        CREATE TABLE #Sorted ([PartitionId] smallint NOT NULL, [FlowId] uniqueidentifier NOT NULL, [DeliveryKey] uniqueidentifier NOT NULL,
            PRIMARY KEY ([PartitionId], [FlowId], [DeliveryKey]));
        UPDATE r SET r.[FindingCount] = s.[Count]
        OUTPUT inserted.[PartitionId], inserted.[FlowId], inserted.[DeliveryKey] INTO #Sorted ([PartitionId], [FlowId], [DeliveryKey])
        FROM OPENJSON(@records) WITH (
            [PartitionId] smallint '$.p', [FlowId] uniqueidentifier '$.f', [DeliveryKey] uniqueidentifier '$.k',
            [ValidatedUtc] datetime2 '$.v', [Count] int '$.c') AS s
        INNER JOIN [osdu].[Record] AS r WITH (FORCESEEK ({{RecordKey}} ([PartitionId], [FlowId], [DeliveryKey])))
            ON r.[PartitionId] = s.[PartitionId] AND r.[FlowId] = s.[FlowId] AND r.[DeliveryKey] = s.[DeliveryKey]
        WHERE r.[FindingCount] IS NULL
          AND (r.[ValidatedUtc] = s.[ValidatedUtc] OR (r.[ValidatedUtc] IS NULL AND s.[ValidatedUtc] IS NULL));

        DELETE f
        FROM #Sorted AS s
        INNER JOIN [osdu].[RecordFinding] AS f WITH (FORCESEEK ({{FindingKey}} ([PartitionId], [FlowId], [DeliveryKey])))
            ON f.[PartitionId] = s.[PartitionId] AND f.[FlowId] = s.[FlowId] AND f.[DeliveryKey] = s.[DeliveryKey];

        INSERT INTO [osdu].[RecordFinding] ([PartitionId], [FlowId], [DeliveryKey], [FindingHash], [Kind], [Property], [Rule], [Message], [FoundUtc])
        SELECT j.[PartitionId], j.[FlowId], j.[DeliveryKey], j.[FindingHash], j.[Kind], j.[Property], j.[Rule], j.[Message], j.[FoundUtc]
        FROM OPENJSON(@findings) WITH (
            [PartitionId] smallint '$.p', [FlowId] uniqueidentifier '$.f', [DeliveryKey] uniqueidentifier '$.k', [FindingHash] bigint '$.hash',
            [Kind] nvarchar(16) '$.kind', [Property] nvarchar(1000) '$.property', [Rule] nvarchar(200) '$.rule', [Message] nvarchar(2000) '$.message',
            [FoundUtc] datetime2 '$.found') AS j
        INNER JOIN #Sorted AS s ON s.[PartitionId] = j.[PartitionId] AND s.[FlowId] = j.[FlowId] AND s.[DeliveryKey] = j.[DeliveryKey];

        SELECT COUNT(*) FROM #Sorted;
        DROP TABLE #Sorted;
        """;

    /// <summary>How many attempts of a record the backfill reads for the check its findings are read from, newest first.</summary>
    private const int BackfillAttempts = 3;

    /// <summary>One issue of a ledger's findings, as the issue index counts it.</summary>
    /// <param name="Finding">The issue's hash.</param>
    /// <param name="Records">The records it was found on.</param>
    /// <param name="FirstUtc">When the check that found it on the record it was found on longest ago was made.</param>
    /// <param name="LastUtc">When the check that found it on its most recently found record was made.</param>
    /// <param name="Findings">How many issues the ledger has in all.</param>
    public sealed record FindingCount(long Finding, long Records, DateTime FirstUtc, DateTime LastUtc, long Findings);

    /// <summary>An issue's most recently found record and the one found longest ago, with what the issue is and what each says.</summary>
    public sealed record FindingEnds(long Finding, Guid Newest, string Kind, string Property, string Rule, string NewestMessage, Guid Oldest, string OldestMessage);

    /// <summary>A group of records restricted until complete for the same missing values, and one of them.</summary>
    public sealed record RestrictedCount(long Missing, long Records, long Total, Guid Example);

    /// <summary>A record checked before the ledger kept findings, with the results of its newest attempts that carry a check, newest first.</summary>
    public sealed record UnsortedFindingRecord(short PartitionId, Guid FlowId, Guid DeliveryKey, DateTime? ValidatedUtc, IReadOnlyList<string> Results);

    /// <summary>The findings read for a record of the backlog, and when the check they were read from was made.</summary>
    public sealed record SortedFindings(UnsortedFindingRecord Record, IReadOnlyList<VerdictFinding> Findings);

    /// <summary>The ledger's issues, the largest first, at most <paramref name="max"/>; or with <paramref name="finding"/>, that one alone.</summary>
    public static Task<IReadOnlyList<FindingCount>> FindingsAsync(OsduDbContext db, short partitionId, Guid flowId, long? finding, int max, CancellationToken ct)
        => QueryAsync(db, finding is null ? FindingsSql : FindingSql, parameters =>
        {
            Flow(parameters, partitionId, flowId);
            if (finding is { } hash)
            {
                parameters.Add(new SqlParameter("@finding", SqlDbType.BigInt) { Value = hash });
            }
            else
            {
                parameters.Add(new SqlParameter("@max", SqlDbType.Int) { Value = max });
            }
        }, async command =>
        {
            var counts = new List<FindingCount>();
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                counts.Add(new FindingCount(
                    reader.GetInt64(0), reader.GetInt64(1), Utc(reader.GetDateTime(2)), Utc(reader.GetDateTime(3)), reader.GetInt64(4)));
            }

            return (IReadOnlyList<FindingCount>)counts;
        }, ct);

    /// <summary>How many records the ledger's findings were found on, each record once.</summary>
    public static Task<long> FindingRecordsAsync(OsduDbContext db, short partitionId, Guid flowId, CancellationToken ct)
        => QueryAsync(db, FindingRecordsSql, parameters => Flow(parameters, partitionId, flowId), async command =>
            Convert.ToInt64(await command.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture), ct);

    /// <summary>The newest and the oldest record of each issue named.</summary>
    public static async Task<IReadOnlyList<FindingEnds>> FindingExamplesAsync(OsduDbContext db, short partitionId, Guid flowId, IReadOnlyCollection<long> findings, CancellationToken ct)
    {
        if (findings.Count == 0)
        {
            return [];
        }

        return await QueryAsync(db, FindingExamplesSql, parameters =>
        {
            Flow(parameters, partitionId, flowId);
            parameters.Add(new SqlParameter("@findings", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(findings) });
        }, async command =>
        {
            var ends = new List<FindingEnds>();
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                ends.Add(new FindingEnds(
                    reader.GetInt64(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5),
                    reader.GetGuid(6), reader.GetString(7)));
            }

            return (IReadOnlyList<FindingEnds>)ends;
        }, ct).ConfigureAwait(false);
    }

    /// <summary>The keys of one issue's records at <paramref name="positions"/> (1 the most recently found), each with what it says there.</summary>
    public static async Task<IReadOnlyList<(Guid DeliveryKey, string Message)>> FindingSamplesAsync(
        OsduDbContext db, short partitionId, Guid flowId, long finding, IReadOnlyCollection<long> positions, CancellationToken ct)
    {
        if (positions.Count == 0)
        {
            return [];
        }

        return await QueryAsync(db, FindingSamplesSql, parameters =>
        {
            Flow(parameters, partitionId, flowId);
            parameters.Add(new SqlParameter("@finding", SqlDbType.BigInt) { Value = finding });
            parameters.Add(new SqlParameter("@positions", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(positions) });
        }, async command =>
        {
            var samples = new List<(Guid, string)>();
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                samples.Add((reader.GetGuid(0), reader.GetString(1)));
            }

            return (IReadOnlyList<(Guid, string)>)samples;
        }, ct).ConfigureAwait(false);
    }

    /// <summary>How many of the ledger's records were checked before it kept findings, and found something, and are not read yet.</summary>
    public static Task<long> UnsortedFindingsCountAsync(OsduDbContext db, short partitionId, Guid flowId, CancellationToken ct)
        => QueryAsync(db, UnsortedFindingsCountSql, parameters => Flow(parameters, partitionId, flowId), async command =>
            Convert.ToInt64(await command.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture), ct);

    /// <summary>The ledger's records restricted until complete, grouped by what is missing, the most records first, at most <paramref name="max"/> groups.</summary>
    public static Task<IReadOnlyList<RestrictedCount>> RestrictedGroupsAsync(OsduDbContext db, short partitionId, Guid flowId, int max, CancellationToken ct)
        => QueryAsync(db, RestrictedGroupsSql, parameters =>
        {
            Flow(parameters, partitionId, flowId);
            parameters.Add(new SqlParameter("@max", SqlDbType.Int) { Value = max });
        }, async command =>
        {
            var groups = new List<RestrictedCount>();
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                groups.Add(new RestrictedCount(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetGuid(3)));
            }

            return (IReadOnlyList<RestrictedCount>)groups;
        }, ct);

    /// <summary>Marks up to <paramref name="max"/> records of the backlog whose check found nothing as having no finding; returns how many.</summary>
    public static Task<int> MarkFindingsNoneAsync(OsduDbContext db, int max, CancellationToken ct)
        => QueryAsync(db, MarkFindingsNoneSql, parameters => parameters.Add(new SqlParameter("@max", SqlDbType.Int) { Value = max }),
            command => command.ExecuteNonQueryAsync(ct), ct);

    /// <summary>The next <paramref name="max"/> records of the backlog, across every ledger, each with the results its findings are read from.</summary>
    public static Task<IReadOnlyList<UnsortedFindingRecord>> UnsortedFindingsPageAsync(OsduDbContext db, int max, CancellationToken ct)
        => QueryAsync(db, UnsortedFindingsPageSql, parameters =>
        {
            parameters.Add(new SqlParameter("@max", SqlDbType.Int) { Value = max });
            parameters.Add(new SqlParameter("@attempts", SqlDbType.Int) { Value = BackfillAttempts });
        }, async command =>
        {
            var page = new List<UnsortedFindingRecord>();
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            UnsortedFindingRecord? current = null;
            List<string>? results = null;
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                var partition = reader.GetInt16(0);
                var flow = reader.GetGuid(1);
                var key = reader.GetGuid(2);
                if (current is null || current.PartitionId != partition || current.FlowId != flow || current.DeliveryKey != key)
                {
                    results = [];
                    current = new UnsortedFindingRecord(partition, flow, key, reader.IsDBNull(3) ? null : Utc(reader.GetDateTime(3)), results);
                    page.Add(current);
                }

                if (!reader.IsDBNull(4))
                {
                    results!.Add(reader.GetString(4));
                }
            }

            return (IReadOnlyList<UnsortedFindingRecord>)page;
        }, ct);

    /// <summary>Writes the findings read for records of the backlog, in one transaction; returns how many records it settled.</summary>
    public static Task<int> SortFindingsAsync(OsduDbContext db, IReadOnlyList<SortedFindings> sorted, DateTime now, CancellationToken ct)
    {
        if (sorted.Count == 0)
        {
            return Task.FromResult(0);
        }

        // A record whose check was never read (no attempt carries it) keeps no finding. Each record is compared by its own
        // check's time; a finding is found when that check was made, or now for a record that says no time.
        var records = JsonSerializer.Serialize(sorted.Select(s => new
        {
            p = s.Record.PartitionId,
            f = s.Record.FlowId,
            k = s.Record.DeliveryKey,
            v = s.Record.ValidatedUtc,
            c = s.Findings.Count,
        }));
        var findings = JsonSerializer.Serialize(sorted.SelectMany(s => s.Findings.Select(f => new
        {
            p = s.Record.PartitionId,
            f = s.Record.FlowId,
            k = s.Record.DeliveryKey,
            hash = f.Hash,
            kind = f.Kind,
            property = f.Property,
            rule = f.Rule,
            message = f.Message,
            found = s.Record.ValidatedUtc ?? now,
        })));
        return InTransactionAsync(db, async (connection, transaction) =>
        {
            await using var command = Command(connection, transaction, SortFindingsSql, slice: null);
            command.Parameters.Add(new SqlParameter("@records", SqlDbType.NVarChar, -1) { Value = records });
            command.Parameters.Add(new SqlParameter("@findings", SqlDbType.NVarChar, -1) { Value = findings });
            return Convert.ToInt32(await command.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture);
        }, ct);
    }

    private static void Flow(SqlParameterCollection parameters, short partitionId, Guid flowId)
    {
        parameters.Add(new SqlParameter("@partitionId", SqlDbType.SmallInt) { Value = partitionId });
        parameters.Add(new SqlParameter("@flowId", SqlDbType.UniqueIdentifier) { Value = flowId });
    }

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>Runs one statement on the context's connection, opened for it and closed after.</summary>
    private static async Task<T> QueryAsync<T>(
        OsduDbContext db, string sql, Action<SqlParameterCollection> parameters, Func<SqlCommand, Task<T>> run, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var connection = (SqlConnection)db.Database.GetDbConnection();
            await using var command = Command(connection, null, sql, slice: null);
            parameters(command.Parameters);
            return await run(command).ConfigureAwait(false);
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }
}
