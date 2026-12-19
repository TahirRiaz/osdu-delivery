using System.Text.Json.Nodes;

namespace SqlFlow.Delivery.Snapshots;

/// <summary>
/// One attribute of a table type (<c>types[].attributes</c> on a table, osdu/docs/reference/flow/cache-table-attributes.md): a
/// value of the record another type of the partition's cache holds, found by the row's own values and kept on the row under
/// the attribute's name, so a mapping reads it as it reads a column of the row. <c>LogCurveTypeID: { cache: LogCurveType.id,
/// findBy: Code = key }</c> keeps on each alias row the id of the LogCurveType record whose Code is the row's <c>key</c>.
/// </summary>
/// <param name="Type">The cached type the record is found in.</param>
/// <param name="Field">What is read of the record: <c>id</c>, its record id, or a field the type caches, or a path into one.</param>
/// <param name="FindBy">The findBy lines, tried in order, each the comparisons a record meets together.</param>
public sealed record TableAttributeSpec(string Type, string Field, IReadOnlyList<IReadOnlyList<TableAttributeComparison>> FindBy)
{
    /// <summary>What a definition text starts with, which no column name and no path of a record does.</summary>
    internal const string Open = "{ cache: ";

    /// <summary>
    /// The attribute as one line, every setting in the order a document writes them, so two declarations reading alike give one
    /// text: <c>{ cache: LogCurveType.id, findBy: Code = key }</c>, or with several lines <c>findBy: [Code = key, id = key]</c>.
    /// </summary>
    public string Definition => FindBy.Count == 1
        ? $"{Open}{Type}.{Field}, findBy: {Line(FindBy[0])} }}"
        : $"{Open}{Type}.{Field}, findBy: [{string.Join(", ", FindBy.Select(Line))}] }}";

    /// <summary>The findBy lines as a message names them: <c>Code = key</c>, several joined by <c>or</c>.</summary>
    public string Lines => string.Join(" or ", FindBy.Select(Line));

    /// <summary>Every column of the row the lines compare, each once, in the order the lines name them.</summary>
    public IReadOnlyList<string> Columns => FindBy.SelectMany(line => line).Select(c => c.Column).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>One line as a document writes it: its comparisons joined by <c>and</c>.</summary>
    public static string Line(IReadOnlyList<TableAttributeComparison> line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return string.Join(" and ", line);
    }

    /// <summary>The attribute as the catalog keeps it, under <c>tableAttribute</c> of its field: the type, the field and the lines.</summary>
    public JsonObject ToJson() => new()
    {
        ["type"] = Type,
        ["field"] = Field,
        ["findBy"] = new JsonArray(FindBy
            .Select(line => (JsonNode?)new JsonArray(line.Select(c => (JsonNode?)new JsonObject { ["field"] = c.Field, ["column"] = c.Column }).ToArray()))
            .ToArray()),
    };

    /// <summary>An attribute as <see cref="ToJson"/> writes it; <paramref name="name"/> names it in a message.</summary>
    /// <exception cref="FormatException">The text holds no type, no field, or a line without comparisons.</exception>
    public static TableAttributeSpec FromJson(JsonObject json, string name)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var type = Text(json["type"]) ?? throw new FormatException($"Attribute {name} names no type to read.");
        var field = Text(json["field"]) ?? throw new FormatException($"Attribute {name} names no field of {type} to read.");
        var lines = new List<IReadOnlyList<TableAttributeComparison>>();
        foreach (var line in json["findBy"] as JsonArray ?? [])
        {
            var comparisons = (line as JsonArray ?? [])
                .Select(c => c is JsonObject comparison && Text(comparison["field"]) is { } compared && Text(comparison["column"]) is { } column
                    ? new TableAttributeComparison(compared, column)
                    : throw new FormatException($"Attribute {name} holds a findBy comparison without a field and a column."))
                .ToList();
            lines.Add(comparisons.Count > 0 ? comparisons : throw new FormatException($"Attribute {name} holds a findBy line that compares nothing."));
        }

        return lines.Count > 0 ? new TableAttributeSpec(type, field, lines) : throw new FormatException($"Attribute {name} holds no findBy line.");
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}

/// <summary>One comparison of a table attribute's findBy line: a field of the record to find, and the row's column whose value it holds.</summary>
/// <param name="Field">The field of the cached type compared, as a mapping's findBy line names it (<c>Code</c>, <c>id</c>).</param>
/// <param name="Column">The row's own value compared with it: the type's key, or a column it keeps, by the name it keeps it under.</param>
public sealed record TableAttributeComparison(string Field, string Column)
{
    public override string ToString() => $"{Field} = {Column}";
}
