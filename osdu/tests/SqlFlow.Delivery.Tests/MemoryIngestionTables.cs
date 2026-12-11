using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using SqlFlow.Core.Runs;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Planning;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Source;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// One record as the in-memory ingestion tables hold it: the record row, the rows of each child dataset, and the system
/// columns SQLFlow's own ingestion would have stamped on them (when the row first arrived and last changed, which file it
/// came from, and whether it is soft-deleted).
/// </summary>
public sealed class MemoryRecord
{
    public required IDictionary<string, object?> Row { get; init; }

    public Dictionary<string, List<IDictionary<string, object?>>> Datasets { get; } = new(StringComparer.OrdinalIgnoreCase);

    public DateTime UpdatedUtc { get; set; }

    /// <summary>When the ingestion flow first inserted the row, which it never moves afterwards; null for a table without the column.</summary>
    public DateTime? InsertedUtc { get; set; }

    public string? FileName { get; set; }

    public long? RowNumber { get; set; }

    public DateTime? DeletedUtc { get; set; }

    /// <summary>The newest change time among a child dataset's rows, which the fingerprint folds in.</summary>
    public Dictionary<string, DateTime> DatasetUpdatedUtc { get; } = new(StringComparer.OrdinalIgnoreCase);

    public MemoryRecord With(string column, object? value)
    {
        Row[column] = value;
        return this;
    }

    public MemoryRecord AddChild(string dataset, IDictionary<string, object?> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!Datasets.TryGetValue(dataset, out var rows))
        {
            rows = [];
            Datasets[dataset] = rows;
        }

        rows.Add(row);
        return this;
    }
}

/// <summary>
/// The ingestion tables a flow reads, in memory: the fast suites' stand-in for SQL Server. It answers exactly what the
/// SQL Server source answers (the window, the scope predicate, key selections, slices of the identity primary key, the
/// order a read pages in, the ingestion fingerprint and each record's origin), so the planner, the intake and the worker
/// run their real code paths on every machine, and the SQL Server contract suite proves the two agree.
/// </summary>
public sealed class MemoryIngestionTables : IIngestionSourceFactory
{
    private readonly TimeProvider _time;

    public MemoryIngestionTables(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The records the tables hold, in key order as the source reads them.</summary>
    public List<MemoryRecord> Records { get; } = [];

    /// <summary>How many reads were opened, which a test uses to prove a run read the source once.</summary>
    public int Opens { get; private set; }

    /// <summary>Every selection a read was opened for, in order.</summary>
    public List<SourceSelection> Selections { get; } = [];

    /// <summary>How many times a run's rules judged once a run read the tables, which a test uses to prove a run judged them once, or not at all.</summary>
    public int RunJudgements { get; private set; }

    /// <summary>What a shape check reports as wrong with the tables, as the SQL Server source reports a missing table; null when nothing is.</summary>
    public string? ShapeProblem { get; set; }

    /// <summary>The SQL Server type each record key column holds, as the SQL Server source introspects it; a column not named holds nvarchar(400).</summary>
    public Dictionary<string, string> KeyTypes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What the flow's <c>source.record.filter</c> keeps, as a predicate, since the memory tables cannot run its SQL: applied
    /// to every read of a flow that declares a filter; null keeps every row. The SQL Server contract suite runs the SQL itself.
    /// </summary>
    public Func<MemoryRecord, bool>? Filter { get; set; }

    /// <summary>Every write that marked rows deleted (true) or took the mark off (false), with the keys it named, in order.</summary>
    public List<(bool Deleted, IReadOnlyList<KeyTuple> Keys)> Marks { get; } = [];

    /// <summary>What the record table says of its key match (<see cref="IIngestionSource.KeyMatchNoteAsync"/>): no note by default.</summary>
    public KeyMatchNoteRead KeyMatchNote { get; set; } = KeyMatchNoteRead.None;

    public MemoryRecord Add(MemoryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        Records.Add(record);
        return record;
    }

    public IIngestionSource Open(FlowDefinition flow, IReadOnlyDictionary<string, string> values, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(values);
        return new MemorySource(this, flow, values, _time);
    }

    internal void Opened(SourceSelection selection)
    {
        Opens++;
        Selections.Add(selection);
    }

    private sealed class MemorySource : IIngestionSource
    {
        private readonly MemoryIngestionTables _tables;
        private readonly FlowDefinition _flow;
        private readonly IReadOnlyDictionary<string, string> _values;
        private readonly TimeProvider _time;

        public MemorySource(MemoryIngestionTables tables, FlowDefinition flow, IReadOnlyDictionary<string, string> values, TimeProvider time)
        {
            _tables = tables;
            _flow = flow;
            _values = values;
            _time = time;
        }

        public Task VerifyAsync(CancellationToken ct = default)
            => _tables.ShapeProblem is { } problem
                ? Task.FromException(new DeliveryException($"Flow '{_flow.Label}': {problem}"))
                : Task.CompletedTask;

        public Task<SourceHeader> OpenAsync(SourceSelection selection, SourceWindow? stored, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(selection);
            _tables.Opened(selection);
            var upper = stored?.UpperUtc ?? _time.GetUtcNow().UtcDateTime;
            var lower = stored is not null ? stored.LowerUtc : selection.Kind == SourceSelectionKind.Incremental ? selection.LowerUtc : null;
            var window = new SourceWindow(lower, upper);

            var inScope = _tables.Records.Where(InScope).ToList();
            IReadOnlyList<KeyTuple> missing = [];
            IReadOnlyList<KeyTuple> outOfScope = [];
            long candidates;
            if (selection.Kind == SourceSelectionKind.Keys)
            {
                var all = _tables.Records.ToDictionary(KeyOf, r => r);
                missing = selection.Keys.Where(k => !all.ContainsKey(k)).ToList();
                outOfScope = selection.Keys.Where(k => all.TryGetValue(k, out var record) && !InScope(record)).ToList();
                candidates = selection.Keys.Count - missing.Count - outOfScope.Count;
            }
            else
            {
                candidates = inScope.Count(r => InWindow(r, window, selection.Kind));
            }

            return Task.FromResult(new SourceHeader
            {
                Selection = selection,
                Window = window,
                Columns = Columns(),
                KeyColumns = _flow.Source.Record.Key.Select(k => new SourceKeyColumn(k, "nvarchar(400)")).ToList(),
                PrimaryKey = PrimaryKey,
                EstimatedCandidates = candidates,
                HasChanges = candidates > 0,
                MissingKeys = missing,
                OutOfScopeKeys = outOfScope,
            });
        }

        private string? PrimaryKey => _flow.Source.Record.PrimaryKey;

        public Task<IReadOnlyList<ScopeParameterValues>> ScopeValuesAsync(int max, CancellationToken ct = default)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
            var listed = _flow.Source.Record.Scope.Select(scope =>
            {
                var values = _tables.Records
                    .Where(r => r.DeletedUtc is null)
                    .Select(r => SourceRow.Stringify(r.Row.TryGetValue(scope.Key, out var value) ? value : null))
                    .OfType<string>()
                    .GroupBy(v => v, StringComparer.Ordinal)
                    .Select(g => new ScopeValue(g.Key, g.LongCount()))
                    .OrderByDescending(v => v.Rows)
                    .ThenBy(v => v.Value, StringComparer.Ordinal)
                    .ToList();
                return new ScopeParameterValues(scope.Value, scope.Key, values.Take(max).ToList(), values.Count > max);
            }).ToList();
            return Task.FromResult<IReadOnlyList<ScopeParameterValues>>(listed);
        }

        public Task<ScopeParameterValues> ColumnValuesAsync(string parameter, string column, string? search, int max, CancellationToken ct = default)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
            var values = _tables.Records
                .Where(r => r.DeletedUtc is null)
                .Select(r => SourceRow.Stringify(r.Row.TryGetValue(column, out var value) ? value : null))
                .OfType<string>()
                .Where(v => string.IsNullOrWhiteSpace(search) || v.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
                .GroupBy(v => v, StringComparer.Ordinal)
                .Select(g => new ScopeValue(g.Key, g.LongCount()))
                .OrderByDescending(v => v.Rows)
                .ThenBy(v => v.Value, StringComparer.Ordinal)
                .ToList();
            return Task.FromResult(new ScopeParameterValues(parameter, column, values.Take(max).ToList(), values.Count > max));
        }

        public Task<SourceDescription> DescribeAsync(CancellationToken ct = default)
        {
            var schema = SourceObjectName.Parse(_flow.Source.Record.Object);
            var record = _tables.Records.SelectMany(r => r.Row.Keys).Concat(_flow.Source.Record.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var layout = new IngestionLayout
            {
                Record = schema,
                Key = _flow.Source.Record.Key.Select(k => new SourceKeyColumn(k, _tables.KeyTypes.TryGetValue(k, out var type) ? type : "nvarchar(400)")).ToList(),
                Updated = _flow.Source.SystemColumns.Updated,
                Deleted = _flow.Source.SystemColumns.Deleted,
                Filter = _flow.Source.Record.Filter,
                Scope = _flow.Source.Record.Scope.Select(s => new IngestionScope(s.Key, s.Value)).ToList(),
                Datasets = _flow.Source.Datasets
                    .OrderBy(d => d.Key, StringComparer.Ordinal)
                    .Select(d => new IngestionDataset(
                        d.Key,
                        SourceObjectName.Parse(d.Value.Object),
                        d.Value.Join.ToList(),
                        d.Value.OrderBy,
                        null,
                        null,
                        d.Value.MaxRowsPerRecord))
                    .ToList(),
            };
            var columns = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) { [SourceDatasets.Record] = record };
            foreach (var dataset in layout.Datasets)
            {
                columns[dataset.Name] = _tables.Records
                    .SelectMany(r => r.Datasets.GetValueOrDefault(dataset.Name) ?? [])
                    .SelectMany(row => row.Keys)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            var scope = _flow.Source.Record.Scope
                .Select(s => new SourceScopeValues(s.Key, s.Value, "nvarchar(400)", RunValueList.Items(_values[s.Value])))
                .ToList();
            return Task.FromResult(new SourceDescription(layout, columns, scope, []));
        }

        public Task<IReadOnlyList<SourceKeyColumn>> KeyColumnsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<SourceKeyColumn>>(_flow.Source.Record.Key
                .Select(k => new SourceKeyColumn(k, _tables.KeyTypes.TryGetValue(k, out var type) ? type : "nvarchar(400)"))
                .ToList());

        public async IAsyncEnumerable<IngestionKey> ReadKeysAsync(int pageSize, SourceKeyRead read, [EnumeratorCancellation] CancellationToken ct = default)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
            await Task.CompletedTask.ConfigureAwait(false);
            Func<MemoryRecord, bool> taken = read == SourceKeyRead.Whole ? InScopeWhole : InScope;
            var ordered = PrimaryKey is null
                ? _tables.Records.Where(taken).OrderBy(r => KeyOf(r).Json, StringComparer.Ordinal)
                : _tables.Records.Where(taken).OrderBy(IdOf);
            foreach (var record in ordered.ToList())
            {
                ct.ThrowIfCancellationRequested();
                yield return new IngestionKey(KeyOf(record), record.UpdatedUtc, record.DeletedUtc);
            }
        }

        public Task<KeyMatchNoteRead> KeyMatchNoteAsync(CancellationToken ct = default) => Task.FromResult(_tables.KeyMatchNote);

        public Task<long> MarkDeletedAsync(IReadOnlyList<KeyTuple> keys, bool deleted, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(keys);
            _tables.Marks.Add((deleted, keys.ToList()));
            var named = keys.ToHashSet();
            var now = _time.GetUtcNow().UtcDateTime;
            long written = 0;
            foreach (var record in _tables.Records.Where(r => InScopeWhole(r) && named.Contains(KeyOf(r)) && (r.DeletedUtc is null) == deleted))
            {
                if (deleted)
                {
                    record.DeletedUtc = now;
                }
                else
                {
                    record.DeletedUtc = null;
                    record.UpdatedUtc = now;
                }

                written++;
            }

            return Task.FromResult(written);
        }

        public Task<StagedPage> ReadStagedAsync(StagedRowsQuery query, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1);
            var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
            bool Matches(MemoryRecord record) => search is null
                || KeyOf(record).Values.Any(Holds)
                || query.Columns.Any(column => Holds(Text(record, column)))
                || Holds(record.FileName);
            bool Holds(string? text) => text?.Contains(search!, StringComparison.OrdinalIgnoreCase) == true;
            static string? Text(MemoryRecord record, string column) => record.Row.TryGetValue(column, out var value) ? value?.ToString() : null;

            var ordered = (PrimaryKey is null
                ? _tables.Records.Where(InScope).OrderBy(r => KeyOf(r).Json, StringComparer.Ordinal)
                : _tables.Records.Where(InScope).OrderBy(IdOf)).Where(Matches).ToList();
            string OrderOf(MemoryRecord record) => PrimaryKey is null ? KeyOf(record).Json : IdOf(record).ToString(CultureInfo.InvariantCulture);
            var from = query.After is { } after
                ? ordered.FindIndex(record => OrderOf(record) == (PrimaryKey is null ? after.Json : after.Values[0])) + 1
                : 0;
            var page = ordered.Skip(from).Take(query.Limit).ToList();
            var rows = page
                .Select(record => new StagedRow(
                    KeyOf(record),
                    query.Columns.Where(record.Row.ContainsKey).ToDictionary(column => column, column => Text(record, column), StringComparer.Ordinal),
                    record.FileName,
                    record.RowNumber,
                    record.UpdatedUtc,
                    record.DeletedUtc,
                    record.Datasets.Where(d => d.Value.Count > 0).ToDictionary(d => d.Key, d => (long)d.Value.Count, StringComparer.Ordinal)))
                .ToList();
            var more = from + query.Limit < ordered.Count;
            KeyTuple? next = !more ? null : PrimaryKey is null ? KeyOf(page[^1]) : new KeyTuple([IdOf(page[^1]).ToString(CultureInfo.InvariantCulture)]);
            return Task.FromResult(new StagedPage(rows, query.After is null ? ordered.Count : null, next));
        }

        public Task<TableRows> ReadTableAsync(TableRowsQuery query, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1);
            if (query.Dataset is { } name && !_flow.Source.Datasets.ContainsKey(name))
            {
                throw new DeliveryException($"Flow '{_flow.Label}' reads no child dataset '{name}'; it reads {(_flow.Source.Datasets.Count == 0 ? "none" : string.Join(", ", _flow.Source.Datasets.Keys))}.");
            }

            var records = (PrimaryKey is null
                ? _tables.Records.Where(InScope).OrderBy(r => KeyOf(r).Json, StringComparer.Ordinal)
                : _tables.Records.Where(InScope).OrderBy(IdOf)).Where(r => r.DeletedUtc is null);
            var all = (query.Dataset is { } dataset
                ? records.SelectMany(r => r.Datasets.GetValueOrDefault(dataset) ?? [])
                : records.Select(r => r.Row)).ToList();
            var hidden = _flow.Source.SystemColumns.Names();
            var columns = all.SelectMany(row => row.Keys).Where(c => !hidden.Contains(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            // A search keeps the rows one of whose values, as the look shows it, contains it ignoring case, as the database finds them.
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var search = query.Search.Trim();
                all = all.Where(row => columns.Any(column => SourceRow.Stringify(row.TryGetValue(column, out var held) ? held : null)?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)).ToList();
            }

            var cut = new bool[columns.Count];
            var rows = all.Take(query.Limit).Select(row => (IReadOnlyList<string?>)columns.Select((column, i) =>
            {
                var value = SourceRow.Stringify(row.TryGetValue(column, out var held) ? held : null);
                if (value is not null && value.Length > query.MaxCharacters)
                {
                    cut[i] = true;
                    return value[..query.MaxCharacters];
                }

                return value;
            }).ToList()).ToList();
            return Task.FromResult(new TableRows(
                query.Dataset is { } child ? _flow.Source.Datasets[child].Object : _flow.Source.Record.Object,
                columns.Select((c, i) => new TableColumn(c, "nvarchar(400)", cut[i])).ToList(),
                rows,
                Math.Min(all.Count, query.CountUpTo),
                all.Count > query.CountUpTo));
        }

        /// <summary>
        /// A proof's statement as the SQL Server source runs it: the scope's rows not marked deleted (and a child dataset's rows of
        /// them), those whose columns are all empty or of which one holds one of its values, compared as text ignoring case as the
        /// tables' collation compares; counted by value, the most frequent first, or listed in the order a read pages in.
        /// </summary>
        public Task<ProofRows> ReadProofAsync(SourceProofQuery query, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1);
            var read = query.Read;
            var records = (PrimaryKey is null
                ? _tables.Records.Where(InScope).OrderBy(r => KeyOf(r).Json, StringComparer.Ordinal)
                : _tables.Records.Where(InScope).OrderBy(IdOf)).Where(r => r.DeletedUtc is null).ToList();
            var rows = read.Child is { } child
                ? records.SelectMany(r => (r.Datasets.GetValueOrDefault(child.Name) ?? []).Select(row => (Record: r, Row: row))).ToList()
                : records.Select(r => (Record: r, Row: r.Row)).ToList();

            static string? Cell(IDictionary<string, object?> row, string column) => SourceRow.Stringify(row.TryGetValue(column, out var value) ? value : null);
            bool Holds((MemoryRecord Record, IDictionary<string, object?> Row) row, int column)
                => Cell(row.Row, read.Columns[column].Name) is { } held && query.Values[column].Contains(held, StringComparer.OrdinalIgnoreCase);
            var kept = read.Empty
                ? rows.Where(row => read.Columns.All(c => string.IsNullOrWhiteSpace(Cell(row.Row, c.Name)))).ToList()
                : rows.Where(row => Enumerable.Range(0, read.Columns.Count).Any(i => Holds(row, i))).ToList();

            if (!query.Records)
            {
                if (read.Empty)
                {
                    return Task.FromResult(new ProofRows(["rows"], [[kept.Count.ToString(CultureInfo.InvariantCulture)]], More: false));
                }

                var counted = Enumerable.Range(0, read.Columns.Count)
                    .SelectMany(i => kept.Where(row => Holds(row, i)).Select(row => (Column: read.Columns[i].Shown, Value: Cell(row.Row, read.Columns[i].Name)!)))
                    .GroupBy(c => c, (c, group) => (c.Column, c.Value, Rows: group.LongCount()))
                    .OrderByDescending(c => c.Rows).ThenBy(c => c.Column, StringComparer.Ordinal).ThenBy(c => c.Value, StringComparer.Ordinal)
                    .Select(c => (IReadOnlyList<string?>)[c.Column, c.Value, c.Rows.ToString(CultureInfo.InvariantCulture)])
                    .ToList();
                return Task.FromResult(new ProofRows(["column", "value", "rows"], counted.Take(query.Limit).ToList(), counted.Count > query.Limit));
            }

            var columns = _flow.Source.Record.Key
                .Concat(read.Columns.Select(c => c.Shown))
                .Concat(read.Child is { } named ? read.ChildOrigin.Select(o => $"{named.Name}.{o}") : [])
                .Concat(read.Origin)
                .ToList();
            var listed = kept.Select(row => (IReadOnlyList<string?>)_flow.Source.Record.Key.Select(k => Cell(row.Record.Row, k))
                    .Concat(read.Columns.Select(c => Cell(row.Row, c.Name)))
                    .Concat(read.Child is null ? [] : read.ChildOrigin.Select(o => Cell(row.Row, o)))
                    .Concat(read.Origin.Select(o => Cell(row.Record.Row, o)))
                    .ToList())
                .ToList();
            return Task.FromResult(new ProofRows(columns, listed.Take(query.Limit).ToList(), listed.Count > query.Limit));
        }

        public Task<IReadOnlyList<RunRowsAnswer>> JudgeRunAsync(IReadOnlyList<DatasetAssertion> rules, int maxListed, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(rules);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxListed, 1);
            _tables.RunJudgements++;
            var scope = _tables.Records.Where(r => InScope(r) && r.DeletedUtc is null).ToList();
            var answers = new List<RunRowsAnswer>(rules.Count);
            foreach (var rule in rules)
            {
                if (rule.Per != DatasetAssertionPer.Run || rule.Kind == DatasetAssertionKind.Value)
                {
                    throw new ArgumentException($"{rule.Location} is judged as each record renders, not once a run.", nameof(rules));
                }

                if (rule.Kind == DatasetAssertionKind.Count)
                {
                    answers.Add(new RunRowsAnswer { Rule = rule, Rows = scope.Count });
                    continue;
                }

                // As the database compares them: a row lacking a value in one of the columns shares none, and values compare exactly.
                var compared = scope
                    .Select(r => (Record: r, Values: rule.Columns.Select(c => SourceRow.Stringify(r.Row.TryGetValue(c, out var held) ? held : null)).ToList()))
                    .Where(r => r.Values.All(v => !string.IsNullOrWhiteSpace(v)))
                    .Select(r => (r.Record, Values: r.Values.Select(v => v!).ToList()))
                    .ToList();
                var sharing = compared
                    .GroupBy(r => string.Join((char)0x1f, r.Values), StringComparer.Ordinal)
                    .Where(g => g.Count() > 1)
                    .SelectMany(g => g.Select(r => new RunSharedRow(KeyOf(r.Record), r.Values, g.Count())))
                    .OrderBy(r => string.Join((char)0x1f, r.Values), StringComparer.Ordinal)
                    .ThenBy(r => r.Key.Json, StringComparer.Ordinal)
                    .ToList();
                answers.Add(new RunRowsAnswer { Rule = rule, Shared = sharing.Take(maxListed).ToList(), SharedRows = sharing.Count });
            }

            return Task.FromResult<IReadOnlyList<RunRowsAnswer>>(answers);
        }

        public Task<IReadOnlyList<KeyRange>> SliceBoundsAsync(SourceHeader header, int slices, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(header);
            ArgumentOutOfRangeException.ThrowIfLessThan(slices, 1);
            var candidates = Candidates(header).ToList();
            if (slices == 1 || candidates.Count <= 1)
            {
                return Task.FromResult<IReadOnlyList<KeyRange>>([new KeyRange(0, null, null, PrimaryKey)]);
            }

            var primaryKey = PrimaryKey
                ?? throw new DeliveryException($"Flow '{_flow.Name}': a read is cut into slices on the record table's identity primary key, and the flow names none under source.record.primaryKey.");
            var ids = candidates.Select(IdOf).Order().ToList();
            var size = (int)Math.Ceiling(ids.Count / (double)slices);
            var ranges = new List<KeyRange>();
            KeyTuple? from = null;
            for (var cut = size - 1; cut < ids.Count - 1; cut += size)
            {
                var to = KeyTuple.Of(ids[cut].ToString(CultureInfo.InvariantCulture));
                ranges.Add(new KeyRange(ranges.Count, from, to, primaryKey));
                from = to;
            }

            ranges.Add(new KeyRange(ranges.Count, from, null, primaryKey));
            return Task.FromResult<IReadOnlyList<KeyRange>>(ranges);
        }

        public async IAsyncEnumerable<SourceRecord> ReadAsync(SourceHeader header, KeyRange? range, [EnumeratorCancellation] CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(header);
            await Task.CompletedTask.ConfigureAwait(false);
            if (range is { } slice && !string.Equals(slice.On, PrimaryKey, StringComparison.OrdinalIgnoreCase))
            {
                throw new DeliveryException($"Flow '{_flow.Name}': slice {slice.Slice} was cut on {slice.On ?? "the record key"}, and the flow reads by {PrimaryKey ?? "the record key"}.");
            }

            var ordered = PrimaryKey is null
                ? Candidates(header).OrderBy(r => KeyOf(r).Json, StringComparer.Ordinal)
                : Candidates(header).OrderBy(IdOf);
            foreach (var record in ordered)
            {
                ct.ThrowIfCancellationRequested();
                var key = KeyOf(record);
                if (range is { } bounds && !Within(record, key, bounds))
                {
                    continue;
                }

                yield return Build(record, key);
            }
        }

        /// <summary>Whether a record falls in a range of the order the read pages in.</summary>
        private bool Within(MemoryRecord record, KeyTuple key, KeyRange bounds)
        {
            if (PrimaryKey is null)
            {
                return (bounds.From is not { } from || string.CompareOrdinal(key.Json, from.Json) > 0)
                    && (bounds.To is not { } to || string.CompareOrdinal(key.Json, to.Json) <= 0);
            }

            var id = IdOf(record);
            return (bounds.From is not { } lower || id > long.Parse(lower.Values[0], CultureInfo.InvariantCulture))
                && (bounds.To is not { } upper || id <= long.Parse(upper.Values[0], CultureInfo.InvariantCulture));
        }

        /// <summary>A record's identity primary key, which every row of a table that names one carries.</summary>
        private long IdOf(MemoryRecord record)
        {
            var column = PrimaryKey ?? throw new InvalidOperationException("The flow names no primary key.");
            return record.Row.TryGetValue(column, out var value) && value is not null
                ? Convert.ToInt64(value, CultureInfo.InvariantCulture)
                : throw new DeliveryException($"A record row of flow '{_flow.Name}' has no value in its primary key column '{column}'.");
        }

        private SourceRecord Build(MemoryRecord record, KeyTuple key)
        {
            var datasets = new Dictionary<string, IReadOnlyList<SourceRow>>(StringComparer.OrdinalIgnoreCase);
            var versions = new Dictionary<string, DatasetVersion>(StringComparer.Ordinal);
            string? hold = null;
            foreach (var (name, dataset) in _flow.Source.Datasets)
            {
                var rows = record.Datasets.TryGetValue(name, out var children) ? children : [];
                if (rows.Count > dataset.MaxRowsPerRecord)
                {
                    hold ??= $"child dataset '{name}' holds more than {dataset.MaxRowsPerRecord.ToString(CultureInfo.InvariantCulture)} rows for this record, "
                        + $"which is source.datasets.{name}.maxRowsPerRecord; raise the ceiling deliberately, or split the record in the source";
                    rows = rows.Take(dataset.MaxRowsPerRecord).ToList();
                }

                datasets[name] = rows.Select(r => new SourceRow(new Dictionary<string, object?>(r, StringComparer.OrdinalIgnoreCase))).ToList();
                versions[name] = new DatasetVersion(rows.Count, record.DatasetUpdatedUtc.TryGetValue(name, out var updated) ? updated : record.UpdatedUtc);
            }

            return new SourceRecord
            {
                Row = new SourceRow(new Dictionary<string, object?>(record.Row, StringComparer.OrdinalIgnoreCase)),
                Scopes = datasets,
                Origin = new SourceOrigin(record.FileName, record.RowNumber, record.UpdatedUtc, record.InsertedUtc),
                Version = SourceVersion.Of(IngestionFingerprint.Of(record.UpdatedUtc, versions)),
                SourceKeyJson = key.Json,
                DeletedUtc = record.DeletedUtc,
                Hold = hold,
            };
        }

        private IEnumerable<MemoryRecord> Candidates(SourceHeader header)
        {
            if (header.Selection.Kind == SourceSelectionKind.Keys)
            {
                var wanted = header.Selection.Keys.ToHashSet();
                return _tables.Records.Where(r => InScope(r) && wanted.Contains(KeyOf(r)));
            }

            return _tables.Records.Where(r => InScope(r) && InWindow(r, header.Window, header.Selection.Kind));
        }

        private bool InWindow(MemoryRecord record, SourceWindow window, SourceSelectionKind kind)
        {
            if (kind != SourceSelectionKind.Incremental)
            {
                return true;
            }

            // The row changed in the window, or was soft-deleted in it: the ingestion flow tags a row deleted without
            // touching its update column. A record whose own row did not change is still a candidate when a row of one of the
            // flow's child datasets changed or was soft-deleted in it, as the SQL Server source reads it (IngestionSql), since
            // the record's document is built from those rows too; DatasetUpdatedUtc is when the newest of them moved.
            return Within(record.UpdatedUtc, window)
                || (record.DeletedUtc is { } deleted && Within(deleted, window))
                || _flow.Source.Datasets.Keys.Any(name => record.DatasetUpdatedUtc.TryGetValue(name, out var changed) && Within(changed, window));
        }

        private static bool Within(DateTime moment, SourceWindow window)
            => moment <= window.UpperUtc && (window.LowerUtc is not { } lower || moment > lower);

        /// <summary>A row a delivery reads: in the scope, and kept by the flow's filter when it declares one.</summary>
        private bool InScope(MemoryRecord record)
            => InScopeWhole(record) && (_flow.Source.Record.Filter is null || _tables.Filter?.Invoke(record) != false);

        /// <summary>A row of the scope, whatever the flow's filter says.</summary>
        private bool InScopeWhole(MemoryRecord record)
        {
            foreach (var (column, parameter) in _flow.Source.Record.Scope)
            {
                var holds = SourceRow.Stringify(record.Row.TryGetValue(column, out var held) ? held : null);
                var inScope = _values.TryGetValue(parameter, out var value)
                    ? RunValueList.Items(value).Contains(holds, StringComparer.Ordinal)
                    : holds is null;
                if (!inScope)
                {
                    return false;
                }
            }

            return true;
        }

        private KeyTuple KeyOf(MemoryRecord record)
            => new(_flow.Source.Record.Key
                .Select(column => SourceRow.Stringify(record.Row.TryGetValue(column, out var value) ? value : null) ?? string.Empty)
                .ToList());

        private IReadOnlyDictionary<string, IReadOnlySet<string>> Columns()
        {
            var columns = new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase)
            {
                [SourceDatasets.Record] = _tables.Records
                    .SelectMany(r => r.Row.Keys)
                    .Concat(_flow.Source.Record.Key)
                    .Concat(_flow.Source.LastModified is { } lastModified ? [lastModified] : Array.Empty<string>())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase),
            };

            foreach (var (name, _) in _flow.Source.Datasets)
            {
                columns[name] = _tables.Records
                    .SelectMany(r => r.Datasets.TryGetValue(name, out var rows) ? rows.SelectMany(row => row.Keys) : [])
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            return columns;
        }
    }
}
