using System.Globalization;
using SqlFlow.Core;
using SqlFlow.Delivery.Model;

namespace SqlFlow.Delivery.Documents;

// A dimension's lookups in a dataset its records hold (osdu/docs/reference/flow/dimension-lookups.md): how they are written,
// and the attributes and element fields that read them.
internal static partial class DimensionMapper
{
    /// <summary>What a lookup is written with.</summary>
    private static readonly string[] LookupSettings = ["in", "findBy", "redirect", "ignoreSeparators", "caseSensitive"];

    /// <summary>What an attribute or an element field reading a lookup is written with.</summary>
    private static readonly string[] LookupReadSettings = ["lookup", "read", "keep", "many", "decode", "trim"];

    private const string LookupExample = "lookups: { code: { in: data.ExtensionProperties.Codes, findBy: System = 'SourceA' } }";

    private const string LineExample = "AliasName = Mnemonic and Set = 'Composite'";

    private const string RedirectExample = "Code = ReplacedBy";

    /// <summary>
    /// The lookups a dimension's attributes (<paramref name="element"/> false) or its elements' fields read, each by its name:
    /// <c>in</c>, where the dataset is; <c>findBy</c>, one line or a list, each comparing fields of an item, joined by and, with
    /// a value or fixed text; <c>redirect</c>, the lines an item found is followed through to the item to use; and
    /// <c>ignoreSeparators</c> or <c>caseSensitive</c>, as a mapping's cache node takes them.
    /// </summary>
    private static IReadOnlyList<DimensionLookupSpec> MapLookups(Dictionary<string, object?>? declared, bool element, string where, string source)
    {
        if (declared is null || declared.Count == 0)
        {
            return [];
        }

        var at = element ? "elements.lookups" : "lookups";
        var lookups = new List<DimensionLookupSpec>(declared.Count);
        foreach (var (name, value) in declared)
        {
            var trimmed = name.Trim();
            var here = $"{at}.{trimmed}";
            if (!DimensionAttributeSpec.IsName(trimmed))
            {
                throw new FlowValidationException(
                    $"{source}: {where}: {at}.{name} is not a lookup name: a letter, then letters, digits and underscores, at most {DimensionAttributeSpec.MaxNameLength}.");
            }

            if (lookups.Any(l => string.Equals(l.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                throw new FlowValidationException($"{source}: {where}: {here} is named twice, ignoring case.");
            }

            if (value is not IDictionary<object, object?> settings)
            {
                throw new FlowValidationException(
                    $"{source}: {where}: {here} is settings naming the dataset and the lines its items are found by ({LookupExample}).");
            }

            var unknown = settings.Keys.Select(k => k?.ToString()).Where(k => !LookupSettings.Contains(k, StringComparer.Ordinal)).ToList();
            if (unknown.Count > 0)
            {
                throw new FlowValidationException(
                    $"{source}: {where}: {here} names {string.Join(", ", unknown)}; a lookup takes {string.Join(", ", LookupSettings)}.");
            }

            var dataset = LookupIn(settings.TryGetValue("in", out var declaredIn) ? declaredIn : null, element, here, where, source);
            var lines = LookupLines(settings.TryGetValue("findBy", out var declaredLines) ? declaredLines : null, element, here, where, source);
            var redirect = LookupRedirect(settings.TryGetValue("redirect", out var declaredRedirect) ? declaredRedirect : null, here, where, source);
            var ignoreSeparators = LookupFlag(settings, "ignoreSeparators", here, where, source);
            var caseSensitive = LookupFlag(settings, "caseSensitive", here, where, source);
            if (ignoreSeparators && caseSensitive)
            {
                throw new FlowValidationException(
                    $"{source}: {where}: {here} names ignoreSeparators and caseSensitive; folding punctuation and spacing away folds case away with them, so a lookup takes one of the two.");
            }

            lookups.Add(new DimensionLookupSpec(trimmed, dataset, lines, redirect, ignoreSeparators, caseSensitive));
        }

        return lookups;
    }

    /// <summary>
    /// Where a lookup's dataset is: for a key's lookup, steps as a label's (the last the dataset, each before it reading the
    /// reference to the next record); for an element's, one path of the element's record. Either way the dataset's path reads
    /// through no reference: what it reaches is looked up in whole.
    /// </summary>
    private static IReadOnlyList<string> LookupIn(object? declared, bool element, string here, string where, string source)
    {
        IReadOnlyList<string> steps;
        if (element)
        {
            if (declared is not string one || string.IsNullOrWhiteSpace(one))
            {
                throw new FlowValidationException(
                    $"{source}: {where}: {here}.in is one path of the element's record, the array of objects looked up in, such as data.ExtensionProperties.CurveTypes.");
            }

            steps = MapSteps(one, $"{here}.in", where, source);
        }
        else
        {
            steps = MapSteps(declared, $"{here}.in", where, source);
            if (steps.Count == 0)
            {
                throw new FlowValidationException(
                    $"{source}: {where}: {here}.in names no dataset; give the path of the array of objects in the record the key names, such as data.ExtensionProperties.Codes.");
            }
        }

        if (DimensionPath.Parse(steps[^1]).Path!.HasLookups)
        {
            throw new FlowValidationException(
                $"{source}: {where}: {here}.in '{steps[^1]}' filters through a reference ({DimensionPath.Through}); the dataset is read whole in the record holding it, so its path filters on the objects' own properties.");
        }

        return steps;
    }

    /// <summary>
    /// A lookup's <c>findBy</c>: one line or a list, at most <see cref="DimensionLookupSpec.MaxLines"/>, each one comparison or
    /// several joined by <c>and</c>, as a mapping's findBy line is written. On the left a field of an item, a path inside it; on
    /// the right fixed text (<c>'Composite'</c>) or a path whose value is compared: in a key's lookup a path of the record
    /// holding the dataset, in an element's a path of the element, or of its record written <c>$record.</c>.
    /// </summary>
    private static List<DimensionLookupLine> LookupLines(object? declared, bool element, string here, string where, string source)
    {
        var texts = LineTexts(declared, $"{here}.findBy", LineExample, where, source);
        if (texts.Count > DimensionLookupSpec.MaxLines)
        {
            throw new FlowValidationException(string.Create(CultureInfo.InvariantCulture,
                $"{source}: {where}: {here}.findBy has {texts.Count} lines; a lookup tries at most {DimensionLookupSpec.MaxLines}."));
        }

        var lines = new List<DimensionLookupLine>(texts.Count);
        foreach (var line in texts)
        {
            var comparisons = new List<DimensionLookupComparison>();
            foreach (var part in LineParts(line, $"{here}.findBy", LineExample, where, source))
            {
                var match = MappingMapper.FindByPattern().Match(part);
                if (!match.Success)
                {
                    throw new FlowValidationException(
                        $"{source}: {where}: {here}.findBy '{part}' must read <field of an item> = <path>, or <field of an item> = 'text', such as {LineExample}.");
                }

                var field = ItemField(match.Groups["field"].Value, $"{here}.findBy '{part}'", where, source);
                var operand = match.Groups["operand"].Value.Trim();
                if (MappingMapper.Quoted(operand) is { } literal)
                {
                    if (literal.Length == 0)
                    {
                        throw new FlowValidationException($"{source}: {where}: {here}.findBy '{part}' compares with empty text.");
                    }

                    comparisons.Add(new DimensionLookupComparison(field, null, literal));
                    continue;
                }

                var fromRecord = operand.StartsWith(DimensionLookupComparison.RecordPrefix, StringComparison.Ordinal);
                var valuePath = fromRecord ? operand[DimensionLookupComparison.RecordPrefix.Length..] : operand;
                var (parsed, problem) = DimensionPath.Parse(valuePath);
                if (parsed is null || parsed.HasLookups)
                {
                    var whose = element ? "a path of the element (Mnemonic), or of its record ($record.data.ExtensionProperties.Set)" : "a path of the record holding the dataset (data.ExtensionProperties.Set)";
                    throw new FlowValidationException(
                        $"{source}: {where}: {here}.findBy '{part}' compares with '{operand}', which is not {whose}{(problem is null ? ", reading through no reference" : $": {problem}")}; a fixed text is quoted ('Composite').");
                }

                comparisons.Add(new DimensionLookupComparison(field, valuePath, null, fromRecord));
            }

            if (comparisons.GroupBy(c => c.Field, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            {
                throw new FlowValidationException($"{source}: {where}: {here}.findBy '{line}' compares {twice.Key} twice; a line compares each field once.");
            }

            lines.Add(new DimensionLookupLine(comparisons));
        }

        return lines;
    }

    /// <summary>
    /// A lookup's <c>redirect</c>: one line or a list, each comparing a field of the item to use (on the left) with a field of
    /// the item found (on the right), whose value names it, as a mapping's <c>$redirect</c> does. An item is redirected by what
    /// it holds itself, so neither side is fixed text or a path of the record. None when the lookup writes none.
    /// </summary>
    private static List<RedirectBy> LookupRedirect(object? declared, string here, string where, string source)
    {
        if (declared is null)
        {
            return [];
        }

        var lines = new List<RedirectBy>();
        foreach (var line in LineTexts(declared, $"{here}.redirect", RedirectExample, where, source))
        {
            var comparisons = new List<RedirectComparison>();
            foreach (var part in LineParts(line, $"{here}.redirect", RedirectExample, where, source))
            {
                var match = MappingMapper.FindByPattern().Match(part);
                if (!match.Success || MappingMapper.Quoted(match.Groups["operand"].Value.Trim()) is not null)
                {
                    throw new FlowValidationException(
                        $"{source}: {where}: {here}.redirect '{part}' must read <field of the item to use> = <field of the item found>, such as {RedirectExample}; an item is redirected by what it holds itself.");
                }

                var at = $"{here}.redirect '{part}'";
                comparisons.Add(new RedirectComparison(ItemField(match.Groups["field"].Value, at, where, source), ItemField(match.Groups["operand"].Value.Trim(), at, where, source)));
            }

            if (comparisons.GroupBy(c => c.Field, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            {
                throw new FlowValidationException($"{source}: {where}: {here}.redirect '{line}' compares {twice.Key} twice; a line compares each field once.");
            }

            lines.Add(new RedirectBy(comparisons));
        }

        return lines;
    }

    /// <summary>The lines a lookup's <c>findBy</c> or <c>redirect</c> writes: one text, or a list of texts, none empty.</summary>
    private static List<string> LineTexts(object? declared, string what, string example, string where, string source)
    {
        List<string> texts = declared switch
        {
            string one => [one],
            IEnumerable<object?> many when many.Any() => many.Select(line => line as string
                ?? throw new FlowValidationException($"{source}: {where}: each line of {what} is text, such as {example}.")).ToList(),
            _ => throw new FlowValidationException($"{source}: {where}: {what} is one line or a list of lines, such as {example}."),
        };

        if (texts.FirstOrDefault(string.IsNullOrWhiteSpace) is not null)
        {
            throw new FlowValidationException($"{source}: {where}: {what} has an empty line; write each as {example}.");
        }

        return texts;
    }

    /// <summary>The comparisons of one line, split at each <c>and</c> outside quotes, as a mapping's findBy line is.</summary>
    private static List<string> LineParts(string line, string what, string example, string where, string source)
    {
        var parts = MappingMapper.AndParts(line);
        if (parts.Any(p => p.Length == 0) || MappingMapper.DanglingAndPattern().IsMatch(line.Trim()))
        {
            throw new FlowValidationException($"{source}: {where}: {what} '{line}' has nothing on one side of an and; each side compares one field, such as {example}.");
        }

        return parts;
    }

    /// <summary>A field of a dataset's item, as a line names it: a path inside the item, of property names joined by dots.</summary>
    private static string ItemField(string text, string at, string where, string source)
    {
        var field = text.Trim();
        if (field.Length == 0 || field.Split('.').Any(p => p.Length == 0 || !p.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')))
        {
            throw new FlowValidationException(
                $"{source}: {where}: {at} names '{field}' as a field of an item; a field is a path inside the item, property names of letters, digits and underscores joined by dots (AliasName, Set.Code).");
        }

        return field;
    }

    private static bool LookupFlag(IDictionary<object, object?> settings, string name, string here, string where, string source)
    {
        if (!settings.TryGetValue(name, out var declared))
        {
            return false;
        }

        return declared switch
        {
            bool flag => flag,
            string text when bool.TryParse(text.Trim(), out var parsed) => parsed,
            _ => throw new FlowValidationException($"{source}: {where}: {here}.{name} is '{declared}'; it is true or false."),
        };
    }

    /// <summary>
    /// An attribute or an element field that reads a lookup, <c>{ lookup: code, read: Code }</c>: the lookup by its name among
    /// <paramref name="lookups"/>, the path inside the item it finds that is read (filters allowed, through no reference), and
    /// how the value is kept, as a value read at a path is.
    /// </summary>
    private static (DimensionLookupRead Read, DimensionValueKeep Keep, DimensionValueMany Many, DimensionValueDecode Decode, bool Trim) MapLookupRead(
        IDictionary<object, object?> settings, IReadOnlyList<DimensionLookupSpec> lookups, string lookupsAt, string declaresNone, string at, string where, string source)
    {
        var unknown = settings.Keys.Select(k => k?.ToString()).Where(k => !LookupReadSettings.Contains(k, StringComparer.Ordinal)).ToList();
        if (unknown.Count > 0)
        {
            throw new FlowValidationException(
                $"{source}: {where}: {at} reads a lookup, and names {string.Join(", ", unknown)}; it takes {string.Join(", ", LookupReadSettings)} ({{ lookup: code, read: Code }}).");
        }

        if (settings["lookup"] is not string name || string.IsNullOrWhiteSpace(name))
        {
            throw new FlowValidationException($"{source}: {where}: {at}.lookup is the name of a lookup under {lookupsAt} ({{ lookup: code, read: Code }}).");
        }

        var lookup = lookups.FirstOrDefault(l => string.Equals(l.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new FlowValidationException(lookups.Count == 0
                ? $"{source}: {where}: {at}.lookup names '{name.Trim()}', and {declaresNone}."
                : $"{source}: {where}: {at}.lookup names '{name.Trim()}', which is not declared under {lookupsAt}; it declares {string.Join(", ", lookups.Select(l => l.Name))}.");
        if (!settings.TryGetValue("read", out var declaredRead) || declaredRead is not string read || string.IsNullOrWhiteSpace(read))
        {
            throw new FlowValidationException(
                $"{source}: {where}: {at}.read is the path inside the item {lookup.Name} finds that is read, such as Code or Family.Name.");
        }

        var (parsed, problem) = DimensionPath.Parse(read.Trim());
        if (parsed is null || parsed.HasLookups)
        {
            throw new FlowValidationException(
                $"{source}: {where}: {at}.read '{read.Trim()}' is not a path inside the item{(problem is null ? ", reading through no reference" : $": {problem}")}; write it as a label's path is (Code, Family.Name, Names[Kind=Short].Value).");
        }

        var keep = MapKeep(settings, at, where, source);
        return (new DimensionLookupRead(lookup, read.Trim()), keep, MapMany(settings, at, where, source), MapDecode(settings, keep, at, where, source), MapTrim(settings, keep, at, where, source));
    }

    /// <summary>
    /// Refuses a lookup nothing reads: a dataset looked up in for no column is work and a declaration that says nothing, and
    /// the likelier truth is a column naming another lookup.
    /// </summary>
    private static void CheckLookupsRead(IReadOnlyList<DimensionLookupSpec> lookups, IEnumerable<DimensionLookupRead?> reads, string at, string columns, string where, string source)
    {
        var read = reads.OfType<DimensionLookupRead>().Select(r => r.Lookup.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (lookups.FirstOrDefault(l => !read.Contains(l.Name)) is { } unread)
        {
            throw new FlowValidationException(
                $"{source}: {where}: {at}.{unread.Name} is read by none of the {columns}; read it with {{ lookup: {unread.Name}, read: <path inside the item> }}, or take it out.");
        }
    }
}
