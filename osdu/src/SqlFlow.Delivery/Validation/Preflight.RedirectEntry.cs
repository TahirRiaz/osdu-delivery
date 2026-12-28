using System.Text.Json.Nodes;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;

namespace SqlFlow.Delivery.Validation;

// 7e, for a $redirect read from an entry of a list the record found holds (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md).
public static partial class Preflight
{
    /// <summary>
    /// A <c>$redirect</c> read from an entry: the record to use is named by fields the cache holds, the list is cached whole,
    /// and the fields of an entry it reads are held by some entry; then every entry of every record of the version is read
    /// as a render would read it, from its record found by the entry's own alias. A field of the record to use the type does
    /// not cache, and a list the cache keeps as fields of their own (which loses which values one entry holds together), are
    /// refused: no record could be redirected. So is a field the node's <c>$alsoSet</c> takes that no entry holds: the property
    /// would never change, and nothing would say so. A list no record holds, and a field no entry holds, are warnings, since the
    /// name may be mistyped and a version may bring the first entry. Entries whose redirects lead nowhere a render can use (an
    /// alias no record holds or several hold, several entries for one alias, several values where one alias is named, a
    /// circle), entries for an alias their own record does not hold, which no lookup reads, entries holding only part of the
    /// alias they are for, and entries naming the alias to use at only some of its fields are each counted in a warning naming
    /// the first.
    /// </summary>
    private static void CheckEntryRedirect(MappingEntry entry, RedirectBy line, RedirectEntry listed, ReferenceType cached, ReferenceSnapshot references, List<ValidationIssue> issues, string name)
    {
        var cachedFields = string.Join(", ", cached.FieldNames.Prepend("id"));
        var version = $"cache version '{references.Version}'";
        var aliasFields = string.Join(" and ", line.Comparisons.Select(c => c.Field));
        var usable = true;
        foreach (var to in line.Comparisons.Where(to => !cached.HasField(to.Field) && !cached.MeansRecordId(to.Field)))
        {
            usable = false;
            issues.Add(ValidationIssue.Error(
                $"{name} redirects by its {listed.List} entries to the {cached.Name} record whose {to.Field} holds what the entry holds at {listed.Inside(to.From)}, and {version} does not cache '{to.Field}', "
                + $"so no record could be redirected to.{NearHint(cached, to.Field)} Cached: {cachedFields}."));
        }

        var holding = cached.Items.Where(item => cached.Value(item, listed.List) is not null).ToList();
        if (holding.Count == 0)
        {
            var apart = cached.FieldNames.Where(field => field.StartsWith(listed.List + ".", StringComparison.OrdinalIgnoreCase)).ToList();
            issues.Add(apart.Count > 0
                ? ValidationIssue.Error(
                    $"{name} reads entries of {listed.List}, and {version} keeps {string.Join(", ", apart)} as fields of their own, so which values one entry holds together is lost; "
                    + $"capture the list whole, as {listed.List}, in the cache flow that fills {cached.Name}. Cached: {cachedFields}.")
                : ValidationIssue.Warning(
                    $"{name} reads entries of {listed.List}, and no {cached.Name} record of {version} holds '{listed.List}', so no record found is redirected; "
                    + $"capture the list whole, as {listed.List}, in the cache flow that fills {cached.Name}, or check the name. Cached: {cachedFields}."));
            return;
        }

        var entries = holding.SelectMany(item => cached.Entries(item, listed.List).Select(held => (Item: item, Entry: held))).ToList();
        var read = listed.Key.Select(k => k.Field).Concat(line.Comparisons.Select(c => c.From)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var shown = entries.SelectMany(e => e.Entry.Node is JsonObject fields ? fields.Select(f => f.Key) : []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        foreach (var field in read.Where(field => entries.All(e => e.Entry.Select(listed.Inside(field)) is not { Terms.Count: > 0 })))
        {
            issues.Add(ValidationIssue.Warning(
                $"{name} reads '{listed.Inside(field)}' of each {listed.List} entry, and no entry of {version} holds it, so no entry {(listed.Key.Any(k => string.Equals(k.Field, field, StringComparison.OrdinalIgnoreCase)) ? "is chosen" : "names an alias to use")}; "
                + $"check the name. The entries hold: {(shown.Count == 0 ? "nothing" : string.Join(", ", shown))}."));
        }

        foreach (var set in entry.AlsoSet.Where(set => entries.All(e => !Holds(e.Entry.Node, set.Field))))
        {
            issues.Add(ValidationIssue.Error(
                $"{name} gives {string.Join('.', set.Target.WithinItem)} the '{set.Field}' of the {listed.List} entry followed ({MappingMapper.AlsoSetKey}), and no entry of {version} holds it, so it would never change; "
                + $"check the name, or capture the field in the cache flow that fills {cached.Name}. The entries hold: {(shown.Count == 0 ? "nothing" : string.Join(", ", shown))}."));
        }

        if (!usable)
        {
            return;
        }

        var label = $"{version} of {cached.Name}";
        var broken = new Tally();
        var stranger = new Tally();
        var partial = new Tally();
        var halfway = new Tally();
        foreach (var (item, listedEntry) in entries)
        {
            var alias = new List<(string Field, string Value)>(listed.Key.Count);
            var missing = new List<string>();
            foreach (var key in listed.Key)
            {
                if (listedEntry.Select(listed.Inside(key.Field)) is { Terms.Count: > 0 } value)
                {
                    alias.Add((key.From, value.Terms[0]));
                }
                else
                {
                    missing.Add(listed.Inside(key.Field));
                }
            }

            var at = $"{cached.Name} '{item.Id}' holds {SchemaWalk.Clip(listedEntry.Node)}";
            if (missing.Count > 0)
            {
                partial.Add($"{at}, with nothing at {string.Join(" and ", missing)}");
                continue;
            }

            if (!cached.HoldsTogether(item, alias))
            {
                stranger.Add($"{at}, for {RedirectProblem.Said(alias)}, which {cached.Name} '{item.Id}' does not hold together");
                continue;
            }

            var named = line.Comparisons.Count(to => listedEntry.Select(listed.Inside(to.From)) is { Terms.Count: > 0 });
            if (named < line.Comparisons.Count)
            {
                halfway.Add($"{at}, naming {(named == 0 ? "nothing" : "some of " + string.Join(" and ", line.Comparisons.Select(to => listed.Inside(to.From))))}");
            }

            // The entry read as a render reads it: from its record, found by the alias the entry is for.
            var holds = new List<string>();
            _ = EntryValues.Redirected(entry, cached, item, alias, version, holds, []);
            if (holds.Count > 0)
            {
                broken.Add(holds[0].StartsWith(entry.Target.Text + ": ", StringComparison.Ordinal) ? holds[0][(entry.Target.Text.Length + 2)..] : holds[0]);
            }
        }

        if (broken.Count > 0)
        {
            issues.Add(ValidationIssue.Warning(
                $"{name}: {broken.Count} {listed.List} entr(ies) of {label} redirect to no record a render can use, and a row finding the record by the alias is held; the first: {broken.First}."));
        }

        if (stranger.Count > 0)
        {
            issues.Add(ValidationIssue.Warning(
                $"{name}: {stranger.Count} {listed.List} entr(ies) of {label} are for an alias their own record does not hold at {aliasFields}, so no lookup reads them; the first: {stranger.First}. "
                + "An entry is for one of its record's own aliases: correct the alias it is for, or move it to the record holding the alias."));
        }

        if (partial.Count > 0)
        {
            issues.Add(ValidationIssue.Warning(
                $"{name}: {partial.Count} {listed.List} entr(ies) of {label} hold only part of the alias they are for, so no lookup chooses them; the first: {partial.First}."));
        }

        if (halfway.Count > 0)
        {
            issues.Add(ValidationIssue.Warning(
                $"{name}: {halfway.Count} {listed.List} entr(ies) of {label} name the alias to use at only some of {string.Join(" and ", line.Comparisons.Select(to => listed.Inside(to.From)))}, so they name none, and a record found by the alias they are for is read as found; "
                + $"the first: {halfway.First}. An entry names the alias to use by all of those fields together: fill the rest, or remove the entry."));
        }
    }

    /// <summary>Whether an entry carries <paramref name="field"/>, a value or none, whatever its case.</summary>
    private static bool Holds(JsonNode? entry, string field)
    {
        var at = entry;
        foreach (var name in field.Split('.'))
        {
            if (at is not JsonObject fields || fields.FirstOrDefault(f => string.Equals(f.Key, name, StringComparison.OrdinalIgnoreCase)) is not { Key: not null } held)
            {
                return false;
            }

            at = held.Value;
        }

        return true;
    }

    /// <summary>How many of a kind of finding there are, and the first, as a warning names it.</summary>
    private sealed class Tally
    {
        public int Count { get; private set; }

        public string? First { get; private set; }

        public void Add(string finding)
        {
            Count++;
            First ??= finding;
        }
    }
}
