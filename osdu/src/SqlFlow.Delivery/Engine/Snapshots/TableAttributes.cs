using Microsoft.Extensions.Logging;
using SqlFlow.Delivery.Snapshots;

namespace SqlFlow.Delivery.Engine.Snapshots;

/// <summary>
/// The cached types a table type's attributes read (osdu/docs/reference/flow/cache-table-attributes.md, Where the values come
/// from): a type the same capture holds, as it holds it, so a flow declaring the type and the table together attaches what it
/// has just captured; and otherwise the type as the partition's newest version holds it.
/// </summary>
internal sealed class CachedTypes
{
    private readonly IReadOnlyList<ReferenceType> _captured;
    private readonly ReferenceSnapshot? _version;
    private readonly string _scope;

    /// <param name="captured">The types the capture holds so far.</param>
    /// <param name="version">The partition's newest version, or null when it holds none.</param>
    /// <param name="scope">The partition, as a message names its cache.</param>
    public CachedTypes(IReadOnlyList<ReferenceType> captured, ReferenceSnapshot? version, string scope)
    {
        ArgumentNullException.ThrowIfNull(captured);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        _captured = captured;
        _version = version;
        _scope = scope;
    }

    /// <summary>Nothing captured and no version read: for a table type that reads no attribute.</summary>
    public static CachedTypes None(string scope) => new([], null, scope);

    /// <summary>The cache a message names: the partition's cache, at the version read when one was.</summary>
    public string Cache => _version is null ? $"the cache of partition '{_scope}'" : $"version {_version.Version} of the cache of partition '{_scope}'";

    /// <summary>The type named <paramref name="name"/>, and where it was read, or null when neither the capture nor the version holds it.</summary>
    public (ReferenceType Type, string Where)? Find(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_captured.LastOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) is { } captured)
        {
            return (captured, "this capture");
        }

        return _version?.Type(name) is { } held ? (held, Cache) : null;
    }

    /// <summary>
    /// The partition's newest version, read only when one of <paramref name="tables"/> reads an attribute of a type
    /// <paramref name="captured"/> does not hold, so a capture that needs none reads none.
    /// </summary>
    public static async Task<ReferenceSnapshot?> VersionNeededAsync(
        ICacheStore store, string scope, IEnumerable<ReferenceTypeSpec> tables, IReadOnlyList<ReferenceType> captured, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(captured);
        var read = tables.SelectMany(TableAttributes.TypesRead).Distinct(StringComparer.OrdinalIgnoreCase);
        if (!read.Any(name => !captured.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))))
        {
            return null;
        }

        return await store.CurrentVersionAsync(scope, ct).ConfigureAwait(false) is { } version
            ? await store.LoadAsync(scope, version, ct).ConfigureAwait(false)
            : null;
    }
}

/// <summary>
/// Gives each row of a table type the values its attributes read (osdu/docs/reference/flow/cache-table-attributes.md): for
/// each attribute, the record of the type it names that the row's own values find, by its findBy lines tried in order as a
/// mapping's are, and of that record the field it reads, kept on the row under the attribute's name. A row whose lines find
/// no record, or several, keeps no value under it, and is kept: a render reads nothing there, as it reads an empty column.
/// </summary>
internal static class TableAttributes
{
    /// <summary>How many of the rows a capture names in a note about the rows that found no record or several.</summary>
    private const int NamedRows = 5;

    /// <summary>The cached types <paramref name="table"/>'s attributes read, each once.</summary>
    public static IEnumerable<string> TypesRead(ReferenceTypeSpec table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return table.Fields.Where(f => f.IsTableAttribute).Select(f => f.TableAttribute!.Type).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <paramref name="table"/> with each row given the values <paramref name="spec"/>'s attributes read; the table itself when
    /// it reads none. Attributes reading one type by the same lines find each row's record once.
    /// </summary>
    /// <exception cref="DeliveryException">
    /// A type an attribute reads is held by neither the capture nor the partition's cache, or holds records none of which holds a
    /// field the attribute compares or reads: the whole type is refused, as a column the table lacks refuses it, since every row
    /// would go without the value.
    /// </exception>
    public static ReferenceType Attach(string flowName, ReferenceTypeSpec spec, ReferenceType table, CachedTypes cache, ILogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(flowName);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(logger);
        var attributes = spec.Fields.Where(f => f.IsTableAttribute).ToList();
        if (attributes.Count == 0)
        {
            return table;
        }

        var given = table.Items.ToDictionary(row => row.Id, _ => new List<KeyValuePair<string, ReferenceValue>>(), StringComparer.Ordinal);
        foreach (var group in attributes.GroupBy(a => (a.TableAttribute!.Type.ToUpperInvariant(), string.Join(" or ", a.TableAttribute.FindBy.Select(TableAttributeSpec.Line)))))
        {
            var read = group.First().TableAttribute!;
            var names = string.Join(", ", group.Select(a => a.Name));
            if (cache.Find(read.Type) is not { } held)
            {
                throw new DeliveryException(
                    $"Cache flow '{flowName}': type {spec.Name} reads {names} from {read.Type}, which neither this capture nor {cache.Cache} holds, so nothing of {spec.Name} was captured. "
                    + $"Run the cache flow that fills {read.Type} first, or declare {spec.Name} in that flow, beside it, so every refresh of {read.Type} gives the rows their values.");
            }

            var (source, where) = held;
            Check(flowName, spec, source, where, group.ToList(), read);
            var missing = new List<string>();
            var several = new List<string>();
            int missed = 0, shared = 0, found = 0;
            foreach (var row in table.Items)
            {
                switch (Find(source, row, read))
                {
                    case { Item: { } record }:
                        found++;
                        foreach (var attribute in group)
                        {
                            if (Read(source, record, attribute.TableAttribute!.Field) is { } value)
                            {
                                given[row.Id].Add(new KeyValuePair<string, ReferenceValue>(attribute.Name, value));
                            }
                        }

                        break;
                    case { IsCaseAmbiguous: true } match:
                        if (shared++ < NamedRows)
                        {
                            several.Add($"'{row.Id}' ({string.Join(", ", match.CaseVariants.Select(c => c.Id))})");
                        }

                        break;
                    default:
                        if (missed++ < NamedRows)
                        {
                            missing.Add($"'{row.Id}'");
                        }

                        break;
                }
            }

            logger.LogInformation(
                "{Type}: {Found} of {Rows} row(s) found their {Source} record by {Lines} in {Where} and took {Names} of it.",
                spec.Name, found, table.Items.Count, read.Type, read.Lines, where, names);
            if (missed > 0)
            {
                // Expected while a record the master data names is not in the partition yet: the row is kept without the values,
                // and the capture after the record arrives gives them, which tags what was built without them.
                logger.LogInformation(
                    "{Type}: {Missed} row(s) found no {Source} record by {Lines} in {Where}, so they hold no {Names}; the first: {Rows}.",
                    spec.Name, missed, read.Type, read.Lines, where, names, string.Join(", ", missing));
            }

            if (shared > 0)
            {
                logger.LogWarning(
                    "{Type}: {Shared} row(s) found several {Source} records by {Lines} in {Where}, so they hold no {Names}, rather than the values of a record nobody chose; the first: {Rows}. Compare a field that tells the records apart.",
                    spec.Name, shared, read.Type, read.Lines, where, names, string.Join("; ", several));
            }
        }

        var rows = table.Items.Select(row => given[row.Id].Count == 0
            ? row
            : new ReferenceItem(row.Id, ReferenceFields.Of(row.Fields.Concat(given[row.Id]))));
        return new ReferenceType(table.Name, table.EntityType, rows, table.Key);
    }

    /// <summary>
    /// Refuses a type that holds records none of which holds a field an attribute compares or reads, unless it holds no record
    /// at all: a misspelt field would leave every row without the value, which a refresh says rather than keeps.
    /// </summary>
    private static void Check(string flowName, ReferenceTypeSpec spec, ReferenceType source, string where, IReadOnlyList<ReferenceFieldSpec> attributes, TableAttributeSpec read)
    {
        if (source.Items.Count == 0)
        {
            return;
        }

        bool Holds(string field) => source.MeansRecordId(field) || source.HasField(field);
        var compared = read.FindBy.SelectMany(line => line).Select(c => c.Field).Where(f => !Holds(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var unread = attributes.Where(a => !Holds(a.TableAttribute!.Field)).Select(a => $"{a.Name} ({a.TableAttribute!.Field})").ToList();
        if (compared.Count == 0 && unread.Count == 0)
        {
            return;
        }

        var what = string.Join(
            "; ",
            new[]
            {
                compared.Count == 0 ? null : $"{string.Join(", ", compared)}, which {read.Lines} compares",
                unread.Count == 0 ? null : $"the fields {string.Join(", ", unread)} read",
            }.OfType<string>());
        throw new DeliveryException(
            $"Cache flow '{flowName}': no {source.Name} record of {where} holds {what}, so nothing of {spec.Name} was captured; check the names against what {source.Name} caches: {string.Join(", ", source.FieldNames.Prepend("id"))}.");
    }

    /// <summary>
    /// The record of <paramref name="source"/> <paramref name="row"/>'s values find, by the lines tried in order as a mapping's
    /// findBy lines are: a line whose row value is empty is skipped, the first finding exactly one record wins, and several
    /// answering a line that no later line settles are given back as the match that could not choose.
    /// </summary>
    private static ReferenceMatch Find(ReferenceType source, ReferenceItem row, TableAttributeSpec read)
    {
        ReferenceMatch? several = null;
        foreach (var line in read.FindBy)
        {
            var asked = new List<(string Field, string Value)>(line.Count);
            foreach (var comparison in line)
            {
                if (Text(row, comparison.Column) is not { } value)
                {
                    break;
                }

                asked.Add((comparison.Field, value));
            }

            if (asked.Count < line.Count)
            {
                continue;
            }

            var match = source.Find(asked);
            if (match.Item is not null)
            {
                return match;
            }

            if (match.IsCaseAmbiguous)
            {
                several ??= match;
            }
        }

        return several ?? ReferenceMatch.None;
    }

    /// <summary>What a row holds under a column, trimmed, or null when it holds nothing there.</summary>
    private static string? Text(ReferenceItem row, string column)
        => row.Fields.TryGetValue(column, out var value) && value.Terms is [var only, ..] ? only : null;

    /// <summary>What an attribute reads of the record found: its id, or what it holds at the field; null when it holds nothing there.</summary>
    private static ReferenceValue? Read(ReferenceType source, ReferenceItem record, string field)
    {
        if (source.MeansRecordId(field))
        {
            return ReferenceValue.Of(record.Id);
        }

        return source.Value(record, field) is { Terms.Count: > 0 } value ? value : null;
    }
}
