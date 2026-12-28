using SqlFlow.Core;
using SqlFlow.Delivery.Json;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Templates;

namespace SqlFlow.Delivery.Documents;

// $alsoSet (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md, Changing what belongs with the value): the other
// properties of an item a node's $redirect: { $entry, $to } changes, each from a field of the entry it follows.
internal static partial class MappingMapper
{
    /// <summary>
    /// <c>$alsoSet: { &lt;property&gt;: &lt;field&gt; }</c>: when the node's <c>$redirect</c> follows an entry, the property of the
    /// same item is given what the entry holds at the field, in place of what its own node gives.
    /// </summary>
    internal const string AlsoSetKey = "$alsoSet";

    private const string AlsoSetExample = AlsoSetKey + ": { CurveID: RedirectCurveID }";

    /// <summary>Why neither a lookup nor a node reading one takes <c>$alsoSet</c>.</summary>
    private const string LookupTakesNoAlsoSet =
        AlsoSetKey + " sets properties of a repeated item from the entry the item's own row is redirected by, and a lookup is found once, by the record's row; "
        + "write the item's node as a " + CacheKey + " node with its own " + FindByKey + ", " + RedirectKey + " and " + AlsoSetKey + ".";

    /// <summary>
    /// A cache node's <c>$alsoSet</c>: each property it sets, by its path inside the item the node is in, with the field of
    /// the entry it takes, a path inside one entry of the list its <c>$redirect</c> reads. The field may be written with the
    /// list before it, as the <c>$redirect</c> writes the entry's fields (<c>NameAliasRedirect.RedirectCurveID</c>). Whether
    /// the item writes the property is checked once the item is laid out (<see cref="CheckAlsoSet"/>), since a property may
    /// follow the node in the document. Empty when the node writes none.
    /// </summary>
    private static List<AlsoSet> AlsoSets(
        IDictionary<object, object> map, IReadOnlyList<TemplatePathSegment> path, IReadOnlyList<RedirectBy> redirect, IReadOnlyList<FindBy> findBy, TreeScope scope, string at)
    {
        if (!Has(map, AlsoSetKey))
        {
            return [];
        }

        if (redirect is not [{ Entry: { } entry } line])
        {
            throw new FlowValidationException(
                $"{at}: {AlsoSetKey} sets other properties of the item from the entry a {RedirectKey}: {{ {RedirectEntryKey}, {RedirectToKey} }} follows, and this node's {RedirectKey} names the record to use by fields of the record itself, not by an entry of a list; remove {AlsoSetKey}.");
        }

        if (scope.Child is null)
        {
            throw new FlowValidationException(
                $"{at}: {AlsoSetKey} sets properties of the item its node is in, and this node is in no item of a {ForEachKey}; write it on a node under {ItemKey}, or remove it.");
        }

        if (Get(map, AlsoSetKey) is not IDictionary<object, object> { Count: > 0 } sets)
        {
            throw new FlowValidationException($"{at}: {AlsoSetKey} names each property of the item to set, with the field of the entry it takes, such as {AlsoSetExample}.");
        }

        var item = path.TakeWhile(segment => !segment.IntoArray).Count() + 1;
        var result = new List<AlsoSet>(sets.Count);
        foreach (var (key, value) in sets)
        {
            var property = KeyText(key);
            if (RecordPathNotation.Names(property) is not { Count: > 0 } names || property.StartsWith(Marker, StringComparison.Ordinal))
            {
                throw new FlowValidationException($"{at}: {AlsoSetKey} sets '{property}', and it names a property of the item by its name in the item, such as {AlsoSetExample}.");
            }

            var target = Target([.. path.Take(item), .. names.Select(name => new TemplatePathSegment(name, false))], $"{at}.{AlsoSetKey}");
            if (result.Any(set => set.Target.Equals(target)))
            {
                throw new FlowValidationException($"{at}: {AlsoSetKey} sets {property} twice; a property takes one field of the entry.");
            }

            result.Add(new AlsoSet(target, EntryField(value, property, entry, line, findBy, at)));
        }

        return result;
    }

    /// <summary>The field of the entry a line of <c>$alsoSet</c> takes, as a path inside one entry of the list.</summary>
    private static string EntryField(object? value, string property, RedirectEntry entry, RedirectBy line, IReadOnlyList<FindBy> findBy, string at)
    {
        if (value is not string text || text.Trim() is not { Length: > 0 } written
            || Quoted(written) is not null
            || written.Split('.').Any(part => part.Length == 0 || !FieldPattern().IsMatch(part) || part.Contains(Marker, StringComparison.Ordinal)))
        {
            throw new FlowValidationException(
                $"{at}: {AlsoSetKey}.{property} names the field of the {entry.List} entry the property takes, such as {AlsoSetExample}; it is never a text, a column or a node.");
        }

        var field = ReferenceField.Normalize(written);
        if (field.StartsWith(entry.List + ".", StringComparison.OrdinalIgnoreCase))
        {
            return entry.Inside(field);
        }

        // A path into another field the node reads of the record is no path into an entry, and a field is never the list itself.
        // A name alone may be a field of either, so whether the entries hold it is the preflight's to say, from the cache.
        var records = line.Comparisons.Select(c => c.Field).Concat(findBy.SelectMany(f => f.Comparisons).Select(c => ReferenceField.Normalize(c.Field)));
        var outside = field.Equals(entry.List, StringComparison.OrdinalIgnoreCase)
            || records.Any(record => record.Contains('.', StringComparison.Ordinal) && field.Contains('.', StringComparison.Ordinal)
                && string.Equals(record[..record.IndexOf('.', StringComparison.Ordinal)], field[..field.IndexOf('.', StringComparison.Ordinal)], StringComparison.OrdinalIgnoreCase));
        return outside
            ? throw new FlowValidationException(
                $"{at}: {AlsoSetKey}.{property} takes '{written}', which is not a field of an entry of {entry.List}, the list the {RedirectKey} reads; {AlsoSetKey} takes what the entry followed holds, such as {AlsoSetExample}.")
            : field;
    }

    /// <summary>
    /// Checks the <c>$alsoSet</c> lines of one laid out item against its properties: each names a property the item writes with
    /// a node of its own, never the one its own node fills, and no two nodes set the same property, since which of them decided
    /// would then hang on the order they are written in.
    /// </summary>
    private static void CheckAlsoSet(IReadOnlyList<MappingEntry> item, string location, string source)
    {
        var setBy = new Dictionary<TemplatePath, MappingEntry>();
        foreach (var node in item)
        {
            foreach (var target in node.ValueNodes.SelectMany(value => value.AlsoSet).Select(set => set.Target).Distinct())
            {
                var name = string.Join('.', target.WithinItem.Select(RecordPathNotation.Name));
                var at = $"{source}: {node.Where}";
                if (target.Equals(node.Target))
                {
                    throw new FlowValidationException($"{at}: {AlsoSetKey} sets {name}, the property the node itself fills; it sets other properties of the item.");
                }

                if (!item.Any(property => property.Target.Equals(target)))
                {
                    throw new FlowValidationException(
                        $"{at}: {AlsoSetKey} sets {name}, which {location} does not write; the property keeps the value of its own node where no entry is followed, so give it one. "
                        + $"The item writes {string.Join(", ", item.Where(property => property != node).Select(property => string.Join('.', property.Target.WithinItem.Select(RecordPathNotation.Name))))}.");
                }

                if (!setBy.TryAdd(target, node))
                {
                    throw new FlowValidationException($"{at}: {AlsoSetKey} sets {name}, which the {AlsoSetKey} of {setBy[target].Where} sets too; one node sets a property.");
                }
            }
        }
    }
}
