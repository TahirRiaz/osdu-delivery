using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;

namespace SqlFlow.Delivery.Engine.Protocols;

/// <summary>
/// The curves of a record's bulk data that go to OSDU under another name than their columns have in the source files, because
/// the mapping's <c>$alsoSet</c> changed their <c>CurveID</c> (osdu/docs/reference/guides/bulk-data.md, Curves a redirect
/// renames). A DDMS that matches the columns of a bulk by <c>data.Curves[].CurveID</c> refuses a column the record does not
/// name, so the record and its bulk data always take a new name together. The names are part of what the bulk data is: the
/// payload hash covers them, the ledger keeps them with the work, the record and every attempt, and the files are never
/// changed (<see cref="RenamedPayloadSource"/>).
/// </summary>
internal sealed class BulkNames
{
    /// <summary>The property the columns are matched by, as a template names it.</summary>
    private const string CurveId = "osdu.data.Curves[].CurveID";

    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SortedDictionary<string, string> _names;

    private BulkNames(SortedDictionary<string, string> names)
    {
        _names = names;
    }

    /// <summary>Each curve renamed: its name in the source files, and the one it is sent under.</summary>
    public IReadOnlyDictionary<string, string> Names => _names;

    /// <summary>The names as the ledger keeps them: a JSON object from the old name to the new one, in the order of the old ones.</summary>
    public string Encode()
    {
        var names = new JsonObject();
        foreach (var (from, to) in _names)
        {
            names[from] = to;
        }

        return names.ToJsonString(Compact);
    }

    /// <summary>The names <paramref name="stored"/> holds, or null when it is null: every column keeps the name its file gives it.</summary>
    /// <exception cref="DeliveryException">The text is not names this version keeps.</exception>
    public static BulkNames? Decode(string? stored)
    {
        if (stored is null)
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(stored) is JsonObject { Count: > 0 } names)
            {
                var read = new SortedDictionary<string, string>(StringComparer.Ordinal);
                foreach (var (from, to) in names)
                {
                    read[from] = to is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0
                        ? text
                        : throw new DeliveryException($"the names of the record's bulk columns give '{from}' no name; redeliver the record to plan it again");
                }

                return new BulkNames(read);
            }
        }
        catch (JsonException ex)
        {
            throw new DeliveryException($"the names of the record's bulk columns are not valid JSON ({ex.Message}); redeliver the record to plan it again", ex);
        }

        throw new DeliveryException("the names of the record's bulk columns are not a JSON object of names; redeliver the record to plan it again");
    }

    /// <summary>
    /// What a render renames in the record's bulk data, or why the names cannot be sent. Nothing when no redirect changed a
    /// curve's name. Two curves that end under one name, and one source name given two, are refused, naming the curves: which
    /// column holds which curve could no longer be told.
    /// </summary>
    public static (BulkNames? Names, string? Problem) Of(RenderResult render)
    {
        ArgumentNullException.ThrowIfNull(render);

        // A curve whose own node gave no name has no column to rename: the rule on the record's columns decides what it is.
        var changed = render.Redirects
            .Where(change => string.Equals(change.Target, CurveId, StringComparison.OrdinalIgnoreCase))
            .Select(change => (From: Text(change.From), To: Text(change.To)))
            .Where(change => change is { From.Length: > 0, To.Length: > 0 })
            .Select(change => (From: change.From!, To: change.To!))
            .ToList();
        if (changed.Count == 0)
        {
            return (null, null);
        }

        // The curves that keep their name are those of the record no redirect gave its name.
        var kept = CurvesOf(render.Document);
        foreach (var (_, to) in changed)
        {
            kept.Remove(to);
        }

        foreach (var one in changed.GroupBy(change => change.To, StringComparer.Ordinal))
        {
            var sources = one.Select(change => $"'{change.From}'").Concat(kept.Where(name => name == one.Key).Select(name => $"'{name}', which keeps its name")).ToList();
            if (sources.Count > 1)
            {
                return (null, $"the curves {string.Join(" and ", sources)} would all be sent as '{one.Key}', and a record's curves each need a CurveID of their own; the redirect entries give one of them another RedirectCurveID, or none");
            }
        }

        foreach (var one in changed.GroupBy(change => change.From, StringComparer.Ordinal))
        {
            var names = one.Select(change => $"'{change.To}'").Concat(kept.Where(name => name == one.Key).Select(_ => "its own name")).ToList();
            if (names.Count > 1)
            {
                return (null, $"the record describes the curve '{one.Key}' {names.Count} times, to be sent as {string.Join(" and ", names)}, and the bulk data has one column of that name, so which curve it holds cannot be told");
            }
        }

        return (new BulkNames(new SortedDictionary<string, string>(changed.ToDictionary(c => c.From, c => c.To, StringComparer.Ordinal), StringComparer.Ordinal)), null);
    }

    /// <summary>The name a column goes under: its curve's new one, with the column's place in an array curve kept.</summary>
    public string Column(string label)
    {
        var (curve, place) = WellboreDdmsRules.CurveOf(label);
        return _names.TryGetValue(curve, out var name) ? name + place : label;
    }

    /// <summary>
    /// Why the columns of a record's bulk data cannot take these names, or null when they can: judged over the columns of all
    /// its chunks together, as the DDMS judges the bulk they make up. A curve to rename that no column holds would leave its
    /// data under a name the record does not have, and a new name another column of the files already has, described by the
    /// record or not, would put two curves under one name.
    /// </summary>
    /// <param name="columns">Every column of every chunk, a stored row index left out.</param>
    /// <param name="index">The columns the files store their row labels in, which are never renamed.</param>
    public string? Problem(IReadOnlyCollection<string> columns, IReadOnlyCollection<string> index)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(index);
        var curves = WellboreDdmsRules.CurveColumns(columns).Keys.ToHashSet(StringComparer.Ordinal);
        var missing = _names.Where(name => !curves.Contains(name.Key)).ToList();
        if (missing.Count > 0)
        {
            var labels = missing.Where(name => index.Contains(name.Key)).Select(name => name.Key).ToList();
            return $"the record renames the curve(s) {Listed(missing)}, and no column of the bulk data has the name(s) {string.Join(", ", missing.Select(name => name.Key))}"
                + (labels.Count > 0 ? $" ({string.Join(", ", labels)} is the files' row index, which is never renamed)" : string.Empty)
                + $". The columns are {Shown(curves)}";
        }

        var taken = _names.Where(name => (curves.Contains(name.Value) && !_names.ContainsKey(name.Value)) || index.Contains(name.Value)).ToList();
        return taken.Count == 0
            ? null
            : $"the record renames the curve(s) {Listed(taken)}, and the bulk data already has a column of the name(s) {string.Join(", ", taken.Select(name => name.Value))}, so two curves would go under one name";
    }

    /// <summary>
    /// The hash of a payload whose files hash to <paramref name="files"/>, sent under <paramref name="names"/>: the files' own
    /// where no curve is renamed, so a payload without names is what it always was, and one over both otherwise, so another
    /// name sends the bulk data again though no file changed.
    /// </summary>
    public static string? PayloadHash(string? files, string? names)
        => files is null || names is null ? files : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{files}\ncurves {names}")));

    /// <summary>
    /// The hash of a queued payload that goes with a later document (its files are newer than the ones the document's row
    /// names), under the names that document gives. The queue keeps the hash of its files and names together, so other names
    /// make a hash no plan of the files alone gives: the next plan that reads their row sends them once more.
    /// </summary>
    public static string? CarriedHash(string? queued, string? before, string? now)
        => string.Equals(before, now, StringComparison.Ordinal) ? queued : PayloadHash(queued, now ?? "{}");

    /// <summary><paramref name="payload"/> with the hash of its bulk part made by <paramref name="hash"/>: the files a record registers beside it keep their names.</summary>
    public static CompositePayload WithBulkHash(CompositePayload payload, Func<string, string> hash)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return payload with { Parts = payload.Parts.Select(part => WithBulkHash(part, hash)).ToList() };
    }

    /// <summary>One part of a payload sent in parts, with its hash made by <paramref name="hash"/> when it is the bulk data and the record has some.</summary>
    public static CompositePayloadPart WithBulkHash(CompositePayloadPart part, Func<string, string> hash)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(hash);
        return part is { Role: PayloadParts.Bulk, Location: not null } ? part with { Hash = hash(part.Hash) } : part;
    }

    /// <summary>The names as a sentence lists them: <c>AMP to CBL, TT to TTRA</c>.</summary>
    public static string Describe(string names)
        => Decode(names) is { } read ? Listed(read._names) : string.Empty;

    private static string Listed(IEnumerable<KeyValuePair<string, string>> names)
        => string.Join(", ", names.Select(name => $"{name.Key} to {name.Value}"));

    private static string Shown(IReadOnlyCollection<string> names)
        => names.Count == 0 ? "none" : string.Join(", ", names.Order(StringComparer.Ordinal).Take(20)) + (names.Count > 20 ? $" and {names.Count - 20} more" : string.Empty);

    private static List<string> CurvesOf(JsonObject document)
        => ((document["data"] as JsonObject)?["Curves"] as JsonArray ?? []).OfType<JsonObject>().Select(curve => Text(curve["CurveID"])).OfType<string>().ToList();

    private static string? Text(JsonNode? node)
        => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
