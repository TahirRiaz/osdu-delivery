using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SqlFlow.Delivery.Snapshots;

/// <summary>
/// What a <c>$redirect</c> read from an entry (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md) asks of one record:
/// which entries of its list meet an alias, compared at the fields an entry is chosen by as
/// <see cref="ReferenceType.FindEntry"/> compares them, and what they name at the fields the alias to use is read from. A
/// render records the question with its answer as an <see cref="CacheUsageKind.Entry"/> usage of the record, and a later
/// version is asked the same question of it, so a version that gives the record an entry for the alias, changes what the
/// entry names or removes it reaches the records built from it, and one changing an entry for another alias does not.
/// </summary>
/// <param name="List">The list, as the cache keeps it (<c>NameAliasRedirect</c>).</param>
/// <param name="Key">The fields an entry is chosen by, each a path inside an entry (<c>AliasName</c>), in the order written.</param>
/// <param name="To">
/// The fields read of an entry, each a path inside it: those it names the alias to use at (<c>RedirectAliasName</c>), then any
/// other the node takes from it (<c>$alsoSet</c>'s <c>RedirectCurveID</c>).
/// </param>
/// <param name="Values">The alias asked for: the value each field of <see cref="Key"/> is compared with, in its order.</param>
/// <param name="IgnoreSeparators">Whether the node folds punctuation and spacing away, as a last tier.</param>
/// <param name="CaseSensitive">Whether the node matches as written only.</param>
public sealed partial record EntryQuestion(
    string List, IReadOnlyList<string> Key, IReadOnlyList<string> To, IReadOnlyList<string> Values, bool IgnoreSeparators, bool CaseSensitive)
{
    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>What separates the fields of a list in <see cref="Path"/>: field names hold no space, so it splits back exactly.</summary>
    private const string FieldSeparator = " and ";

    /// <summary>
    /// The path an <see cref="CacheUsageKind.Entry"/> usage is kept under: the list, the fields an entry is chosen by in
    /// brackets, and the fields read of it, <c>NameAliasRedirect[AliasName and AliasNameType] to RedirectAliasName and
    /// RedirectAliasNameType</c>.
    /// </summary>
    public string Path => $"{List}[{string.Join(FieldSeparator, Key)}] to {string.Join(FieldSeparator, To)}";

    /// <summary>
    /// The question itself, without its answer: the path, the alias asked for and how it was compared, as one text two
    /// usages asking the same of one record share whatever their entries answered when each was built.
    /// </summary>
    public string Asked => $"{Path}\n{(CaseSensitive ? "exact" : IgnoreSeparators ? "separators" : string.Empty)}\n{JsonSerializer.Serialize(Values, Relaxed)}";

    /// <summary>The entries of <paramref name="item"/>'s list meeting the alias, as a render chose among them.</summary>
    public EntryMatch Ask(ReferenceType type, ReferenceItem item)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(item);
        return type.FindEntry(item, List, Key.Zip(Values).ToList(), IgnoreSeparators, CaseSensitive);
    }

    /// <summary>
    /// The value an <see cref="CacheUsageKind.Entry"/> usage holds: the alias asked for, how it was compared when the node
    /// compares otherwise than exactly then ignoring case, and what each entry meeting it names at <see cref="To"/>, in the
    /// order the record holds them, a field holding nothing as null: <c>{"for":["GR1","Image_GR_Interpreted"],"names":[["GR","Composite_Interpreted"]]}</c>,
    /// <c>"names":[]</c> when no entry meets it.
    /// </summary>
    public string ValueText(EntryMatch match)
    {
        var json = new JsonObject { ["for"] = new JsonArray(Values.Select(v => (JsonNode?)JsonValue.Create(v.Trim())).ToArray()) };
        if (CaseSensitive || IgnoreSeparators)
        {
            json["match"] = CaseSensitive ? "exact" : "separators";
        }

        json["names"] = new JsonArray(match.Meeting
            .Select(entry => (JsonNode?)new JsonArray(To.Select(field => (JsonNode?)(entry.Select(field) is { Terms.Count: > 0 } named ? JsonValue.Create(named.Text) : null)).ToArray()))
            .ToArray());
        return json.ToJsonString(Relaxed);
    }

    /// <summary>
    /// The usage recording the question asked of the record <paramref name="itemId"/> of <paramref name="typeName"/> with
    /// <paramref name="match"/> as its answer; null when the path or the value would not fit the ledger's columns whole, so
    /// the question could not be asked again: the caller then records the whole list as read instead, which every change to
    /// it reaches.
    /// </summary>
    public CacheUsage? Usage(string typeName, string itemId, EntryMatch match)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        var path = Path;
        var value = ValueText(match);
        return path.Length > CacheUsage.MaxPathLength || value.Length > CacheUsage.MaxValueLength
            ? null
            : new CacheUsage(typeName, itemId, path, value, CacheUsageKind.Entry);
    }

    /// <summary>
    /// The question a stored <see cref="CacheUsageKind.Entry"/> usage asked, read back from its path and value; null for a
    /// path or a value that is not one (<see cref="Path"/>, <see cref="ValueText"/>).
    /// </summary>
    public static EntryQuestion? Parse(string path, string? valueText)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrEmpty(valueText) || PathPattern().Match(path) is not { Success: true } shape)
        {
            return null;
        }

        var key = shape.Groups["key"].Value.Split(FieldSeparator);
        var to = shape.Groups["to"].Value.Split(FieldSeparator);
        if (key.Concat(to).Any(string.IsNullOrWhiteSpace))
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(valueText) is not JsonObject json || json["for"] is not JsonArray asked || asked.Count != key.Length)
            {
                return null;
            }

            var values = new List<string>(asked.Count);
            foreach (var value in asked)
            {
                if (value is not JsonValue text || !text.TryGetValue<string>(out var held))
                {
                    return null;
                }

                values.Add(held);
            }

            var match = json["match"] is JsonValue how && how.TryGetValue<string>(out var said) ? said : null;
            return new EntryQuestion(shape.Groups["list"].Value, key, to, values, match == "separators", match == "exact");
        }
        catch (JsonException)
        {
            // A value cut at the ledger's column is no question; Usage never records one that would be.
            return null;
        }
    }

    /// <summary>
    /// How a tag of a change to an <see cref="CacheUsageKind.Entry"/> usage says it, after the record: <c>what its
    /// NameAliasRedirect entries name for AliasName 'GR1' and AliasNameType 'Image_GR_Interpreted' changed from nothing to
    /// RedirectAliasName 'GR' and RedirectAliasNameType 'Composite_Interpreted'</c>. Null for a path and values that are no
    /// entry question's.
    /// </summary>
    public static string? Describe(string path, string? oldValue, string? newValue)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((Parse(path, newValue) ?? Parse(path, oldValue)) is not { } question)
        {
            return null;
        }

        var asked = string.Join(FieldSeparator, question.Key.Zip(question.Values, (field, value) => $"{field} '{value}'"));
        return $"what its {question.List} entries name for {asked} changed from {question.Named(oldValue)} to {question.Named(newValue)}";
    }

    /// <summary>
    /// How a tag of a change to an <see cref="CacheUsageKind.Entry"/> usage says it without a cached value, for a caller that
    /// reads metadata only: <c>what its NameAliasRedirect entries name for an alias changed</c>. Null for a path that is no
    /// entry question's.
    /// </summary>
    public static string? DescribeWithoutValues(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return PathPattern().Match(path) is { Success: true } shape ? $"what its {shape.Groups["list"].Value} entries name for an alias changed" : null;
    }

    /// <summary>What a stored answer says the entries named, as a description reads it: nothing, or each entry's alias.</summary>
    private string Named(string? valueText)
    {
        if (string.IsNullOrEmpty(valueText))
        {
            return "nothing";
        }

        try
        {
            if (JsonNode.Parse(valueText)?["names"] is not JsonArray names)
            {
                return "nothing";
            }

            return names.Count == 0
                ? "nothing"
                : string.Join("; ", names.Select(entry => entry is JsonArray named
                    ? string.Join(FieldSeparator, To.Zip(named, (field, value) => $"{field} {value switch
                    {
                        null => "nothing",
                        JsonValue text when text.TryGetValue<string>(out var held) => $"'{held}'",
                        _ => $"'{value.ToJsonString(Relaxed)}'",
                    }}"))
                    : "an entry"));
        }
        catch (JsonException)
        {
            // A value cut at the ledger's column is told as what it held, never as a parse failure.
            return $"'{valueText}'";
        }
    }

    [GeneratedRegex(@"^(?<list>[^\[\]\s]+)\[(?<key>[^\[\]]+)\] to (?<to>[^\[\]]+)$")]
    private static partial Regex PathPattern();
}
