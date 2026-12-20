using System.Globalization;
using System.Text.Json.Nodes;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Snapshots;

namespace SqlFlow.Delivery.Engine.Dimensions;

/// <summary>
/// What a lookup found in one record's dataset (osdu/docs/reference/flow/dimension-lookups.md): the item to read, and how it was
/// found or why none was, as the dimension keeps it beside every value read from it so a person can check it.
/// </summary>
/// <param name="Item">The item to read, after any redirect; null when the lookup gives none.</param>
/// <param name="How">
/// How it was found (<c>item 3 of data.ExtensionProperties.CurveTypes, by line 1 (AliasName 'GR' and Set 'Composite'),
/// exactly</c>), or why there is none, cut to <see cref="DimensionLookupSpec.MaxHowLength"/>.
/// </param>
/// <param name="Reason">
/// For none, why in words that hold none of the record's values, so a build's notes count the keys alike
/// (<c>no item of data.ExtensionProperties.CurveTypes meets a line</c>); null when an item is found.
/// </param>
public sealed record DimensionLookupOutcome(JsonObject? Item, string How, string? Reason = null)
{
    /// <summary>Whether the lookup gives an item to read.</summary>
    public bool Found => Item is not null;
}

/// <summary>
/// Finds the item of a record's dataset a <see cref="DimensionLookupSpec"/> names. The dataset's objects are matched as a
/// mapping's findBy lines match a cached type's records, by the same matcher (<see cref="ReferenceType.Find(IReadOnlyList{ValueTuple{string, string}}, bool, bool)"/>):
/// each object an item, numbered from 1 in the order the record holds them, each of its properties a field, so a path into a
/// nested object (<c>Set.Code</c>) reads inside it and fields of one nested array are met in one entry of it. An item found
/// that names another in its own fields is followed by the same walk a cache node's <c>$redirect</c> takes
/// (<see cref="ReferenceRedirects"/>), within the dataset.
/// </summary>
public static class DimensionLookups
{
    /// <summary>The name an item's number is kept under, which no property of an OSDU record starts with.</summary>
    private const string ItemKey = "@item";

    /// <summary>How long a value is quoted in an explanation before it is cut.</summary>
    private const int Quoted = 60;

    /// <summary>
    /// The item of <paramref name="dataset"/> the lookup finds, reading each line's values with <paramref name="valueOf"/>: a
    /// value read where the lookup is made (the record holding the dataset, or the element and its record), every non-empty
    /// text the comparison's path reaches.
    /// </summary>
    public static DimensionLookupOutcome Find(
        DimensionLookupSpec lookup, IReadOnlyList<JsonNode> dataset, Func<DimensionLookupComparison, IReadOnlyList<string>> valueOf)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentNullException.ThrowIfNull(valueOf);
        var at = lookup.Dataset;
        if (dataset.Count == 0)
        {
            return None($"the record holds nothing at {at}", $"the record holds nothing at {at}");
        }

        // The objects the dataset's path reaches, an array stepped into, numbered from 1 in the order the record holds them.
        var objects = dataset.OfType<JsonObject>().Select((item, i) => (Number: i + 1, Item: item)).ToList();
        if (objects.Count == 0)
        {
            return None($"{at} holds no object to look up in", $"{at} holds no object to look up in");
        }

        if (objects.Count > DimensionLookupSpec.MaxItems)
        {
            var many = string.Create(CultureInfo.InvariantCulture, $"{at} holds more than the {DimensionLookupSpec.MaxItems} objects a lookup reads in one record");
            return None(string.Create(CultureInfo.InvariantCulture, $"{at} holds {objects.Count} objects, more than the {DimensionLookupSpec.MaxItems} a lookup reads in one record"), many);
        }

        var type = new ReferenceType(
            lookup.Name, ReferenceType.LookupEntityType(lookup.Name),
            objects.Select(o => new ReferenceItem(o.Number.ToString(CultureInfo.InvariantCulture), FieldsOf(o.Item))),
            ItemKey);
        var byNumber = objects.ToDictionary(o => o.Number.ToString(CultureInfo.InvariantCulture), o => o.Item, StringComparer.Ordinal);
        var tried = new List<string>();
        for (var number = 1; number <= lookup.FindBy.Count; number++)
        {
            var line = lookup.FindBy[number - 1];
            var asked = new List<(string Field, string Value)>(line.Comparisons.Count);
            string? skipped = null;
            foreach (var comparison in line.Comparisons)
            {
                if (comparison.Literal is { } literal)
                {
                    asked.Add((comparison.Field, literal));
                    continue;
                }

                var values = valueOf(comparison).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.Ordinal).ToList();
                if (values.Count != 1)
                {
                    // A line compares one value at each field, as a mapping's line compares one column's: none leaves the line
                    // undecided, and several would pick one nobody chose.
                    skipped = values.Count == 0
                        ? $"line {number} is not tried, since nothing is at {Written(comparison)}"
                        : string.Create(CultureInfo.InvariantCulture, $"line {number} is not tried, since {values.Count} values are at {Written(comparison)} ({Clip(string.Join(", ", values))})");
                    break;
                }

                asked.Add((comparison.Field, values[0]));
            }

            if (skipped is not null)
            {
                tried.Add(skipped);
                continue;
            }

            var match = type.Find(asked, lookup.IgnoreSeparators, lookup.CaseSensitive);
            if (match.IsCaseAmbiguous)
            {
                return None(
                    Earlier(tried) + $"items {Numbers(match.CaseVariants)} of {at} meet line {number} ({Compared(asked)}) {match.Loosening}, and a value several items answer to is none of them",
                    $"several items of {at} meet a line");
            }

            if (match.Item is not { } found)
            {
                tried.Add($"no item meets line {number} ({Compared(asked)})");
                continue;
            }

            var how = Earlier(tried) + $"item {found.Id} of {at}, by line {number} ({Compared(asked)}), {match.Loosening}";
            var walk = ReferenceRedirects.Follow(type, found, lookup.Redirect, lookup.IgnoreSeparators, lookup.CaseSensitive);
            if (walk.Final is { } final)
            {
                return new DimensionLookupOutcome(
                    byNumber[final.Id],
                    Cut(walk.Redirected ? $"{how}, redirected to item {string.Join(" and then item ", walk.Visited.Skip(1).Select(v => v.Id))}" : how));
            }

            var problem = walk.Problem!;
            return None(how + ", and " + RedirectText(problem, walk, lookup), $"an item of {at} found redirects to no item to use");
        }

        return tried.Count == 0
            ? None($"no line of the lookup was tried in {at}", $"no line of the lookup was tried in {at}")
            : None($"no item of {at} is found: {string.Join("; ", tried)}", $"no item of {at} meets a line");
    }

    /// <summary>Why a redirect from an item found leads to no item to use, in the words an explanation gives it.</summary>
    private static string RedirectText(RedirectProblem problem, RedirectOutcome walk, DimensionLookupSpec lookup)
    {
        var at = lookup.Dataset;
        return problem.Kind switch
        {
            RedirectProblemKind.SeveralValues =>
                $"item {problem.At.Id} holds {problem.Held!.Terms.Count} values at {problem.From} ({Clip(problem.Held.Text)}), where its redirect '{problem.Line}' names one item",
            RedirectProblemKind.Several =>
                $"item {problem.At.Id} redirects by '{problem.Line}' to {problem.To}, which items {Numbers(problem.Match!.Value.CaseVariants)} meet {problem.Match.Value.Loosening}, so none of them is the one to use",
            RedirectProblemKind.None =>
                $"item {problem.At.Id} redirects by '{problem.Line}' to {problem.To}, which no item of {at} meets",
            RedirectProblemKind.Circle =>
                $"the redirects lead in a circle (item {string.Join(" to item ", walk.Visited.Select(v => v.Id))}), so none of them is the one to use",
            RedirectProblemKind.Unpaired => $"item {problem.At.Id} redirects by '{problem.Line}': {problem.Apart!.Reason(lookup.Name, "the dataset")}",
            _ => throw new InvalidOperationException($"A dimension lookup's redirect stopped on {problem.Kind}, which only a mapping's redirect read from an entry stops on."),
        };
    }

    /// <summary>The values <paramref name="read"/> reaches in the item a lookup found: every text, an object reached whole as its JSON.</summary>
    public static List<string> Read(JsonObject item, DimensionPath read)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(read);
        return read.ReadWhole(item);
    }

    /// <summary>An item's properties as a cached record's fields, each whatever JSON it holds, a property holding null none.</summary>
    private static Dictionary<string, ReferenceValue> FieldsOf(JsonObject item)
    {
        var fields = new Dictionary<string, ReferenceValue>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in item)
        {
            if (value is not null)
            {
                fields.TryAdd(name, ReferenceValue.From(value));
            }
        }

        return fields;
    }

    private static DimensionLookupOutcome None(string why, string reason) => new(null, Cut(why), reason);

    /// <summary>The lines tried before, as an explanation of a later one leads with them.</summary>
    private static string Earlier(List<string> tried) => tried.Count == 0 ? string.Empty : string.Join("; ", tried) + "; ";

    private static string Written(DimensionLookupComparison comparison)
        => (comparison.FromRecord ? DimensionLookupComparison.RecordPrefix : string.Empty) + comparison.Path;

    private static string Compared(IEnumerable<(string Field, string Value)> asked)
        => string.Join(" and ", asked.Select(a => $"{a.Field} '{Clip(a.Value)}'"));

    private static string Numbers(IReadOnlyList<ReferenceItem> items)
        => items.Count <= 2 ? string.Join(" and ", items.Select(i => i.Id)) : string.Join(", ", items.Take(items.Count - 1).Select(i => i.Id)) + " and " + items[^1].Id;

    private static string Clip(string text) => text.Length <= Quoted ? text : text[..Quoted] + "...";

    private static string Cut(string text) => text.Length <= DimensionLookupSpec.MaxHowLength ? text : text[..(DimensionLookupSpec.MaxHowLength - 3)] + "...";
}
