using System.Text.Json.Nodes;

namespace SqlFlow.Delivery.Snapshots;

// The entries of a list a cached record holds (a curve type's NameAliasRedirect, cached whole), and the one entry a
// $redirect read from an entry chooses among them (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md).
public sealed partial class ReferenceType
{
    /// <summary>
    /// The entries of the list <paramref name="item"/> holds at <paramref name="list"/>: each item of the array it holds
    /// there, or the one value it holds when that is no array. None when it holds nothing there. Each entry is a value of its
    /// own, read as a cached value is (<see cref="ReferenceValue.Select"/>, <see cref="ReferenceValue.Terms"/>).
    /// </summary>
    public IReadOnlyList<ReferenceValue> Entries(ReferenceItem item, string list)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentException.ThrowIfNullOrWhiteSpace(list);
        if (Value(item, list) is not { } held)
        {
            return [];
        }

        var node = held.Node;
        return node is JsonArray array
            ? array.OfType<JsonNode>().Select(ReferenceValue.From).ToList()
            : [ReferenceValue.From(node)];
    }

    /// <summary>
    /// The entries of the list <paramref name="item"/> holds at <paramref name="list"/> that meet every comparison together,
    /// in one entry: each field, a path inside an entry (<c>AliasName</c>), holding its value, as a findBy line meets a
    /// record. The tiers are a findBy line's: the entries meeting every value exactly, then, only when none does, ignoring
    /// case, then, only with <paramref name="ignoreSeparators"/> and only when that finds none either, with punctuation and
    /// spacing folded away; with <paramref name="caseSensitive"/> the exact tier alone. Only when no entry meets the values
    /// as written at any of those tiers are they compared again, by the same tiers, with every OSDU reference on either side
    /// also read as its id and code, encoded or decoded (<see cref="ReferenceTerms"/>), so an entry naming an alias set by its
    /// code (<c>Cased Hole_Interpreted</c>) meets a value holding the set's reference
    /// (<c>dev:reference-data--AliasNameType:Cased%20Hole_Interpreted:</c>), and the other way round. The entries the first
    /// tier that finds any finds are the answer: one is the entry to read, several are entries the record holds for one
    /// alias, which none of them may be chosen from.
    /// </summary>
    public EntryMatch FindEntry(
        ReferenceItem item, string list, IReadOnlyList<(string Field, string Value)> comparisons, bool ignoreSeparators = false, bool caseSensitive = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentException.ThrowIfNullOrWhiteSpace(list);
        ArgumentNullException.ThrowIfNull(comparisons);
        if (comparisons.Count == 0)
        {
            throw new ArgumentException("An entry is chosen by at least one field.", nameof(comparisons));
        }

        CheckRules(ignoreSeparators, caseSensitive);
        if (comparisons.Any(c => string.IsNullOrWhiteSpace(c.Value)))
        {
            return EntryMatch.None;
        }

        var entries = Entries(item, list);
        if (entries.Count == 0)
        {
            return EntryMatch.None;
        }

        var asked = comparisons.Select(c => (c.Field, Value: c.Value.Trim())).ToList();
        ReferenceMatchKind[] tiers = caseSensitive ? [ReferenceMatchKind.Exact]
            : ignoreSeparators ? [ReferenceMatchKind.Exact, ReferenceMatchKind.IgnoringCase, ReferenceMatchKind.IgnoringSeparators]
            : [ReferenceMatchKind.Exact, ReferenceMatchKind.IgnoringCase];
        foreach (var byCode in new[] { false, true })
        {
            foreach (var tier in tiers)
            {
                var meeting = entries.Where(entry => asked.All(c => EntryHolds(entry, c.Field, c.Value, tier, byCode))).ToList();
                if (meeting.Count > 0)
                {
                    return new EntryMatch(meeting, tier);
                }
            }
        }

        return EntryMatch.None;
    }

    /// <summary>
    /// Whether <paramref name="entry"/> holds <paramref name="value"/> at the path <paramref name="field"/> inside it, as
    /// <paramref name="tier"/> compares: one of the terms it holds there, or, with <paramref name="byCode"/>, one of the ids
    /// and codes of the OSDU references among those terms and the value.
    /// </summary>
    private static bool EntryHolds(ReferenceValue entry, string field, string value, ReferenceMatchKind tier, bool byCode)
    {
        if (entry.Select(field) is not { Terms.Count: > 0 } held)
        {
            return false;
        }

        if (!byCode)
        {
            return held.Terms.Any(term => Same(term, value, tier));
        }

        var values = WithCodes([value]);
        return WithCodes(held.Terms).Any(term => values.Any(form => Same(term, form, tier)));
    }
}

/// <summary>
/// What choosing an entry of a list by an alias found (<see cref="ReferenceType.FindEntry"/>): the entries the first tier
/// that found any found, in the order the record holds them; none when no entry meets the values.
/// </summary>
/// <param name="Meeting">The entries meeting the values at <see cref="Kind"/>.</param>
/// <param name="Kind">The tier that found them.</param>
public readonly record struct EntryMatch(IReadOnlyList<ReferenceValue> Meeting, ReferenceMatchKind Kind)
{
    public static EntryMatch None => new([], ReferenceMatchKind.None);

    /// <summary>The one entry meeting the values; null when none does, and when several do.</summary>
    public ReferenceValue? Entry => Meeting.Count == 1 ? Meeting[0] : null;

    /// <summary>Several entries meet the values, so none of them is the one to read.</summary>
    public bool IsAmbiguous => Meeting.Count > 1;

    /// <summary>How the tier that found several was comparing, for a refusal that says what it tried.</summary>
    public string Loosening => Kind switch
    {
        ReferenceMatchKind.Exact => "exactly",
        ReferenceMatchKind.IgnoringSeparators => "once case, punctuation and spacing are ignored",
        _ => "once case is ignored",
    };
}
