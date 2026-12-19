using SqlFlow.Delivery.Model;

namespace SqlFlow.Delivery.Snapshots;

/// <summary>
/// Follows <c>$redirect</c> lines (osdu/docs/reference/flow/mapping-lookups-redirect.md) from a record found to the record to
/// use in its place: a line applies to a record holding a value at every field of its own it reads, the record of the same
/// type holding those values at the line's fields replaces it, found as a findBy line finds one, and so on from that record
/// until one names no other. The walk is the same wherever records are redirected (a mapping's cache node, a dimension's
/// lookup in a record's own dataset), and each caller says in its own words what the walk found or why it stopped
/// (<see cref="RedirectProblem"/>).
/// </summary>
public static class ReferenceRedirects
{
    /// <summary>
    /// The record <paramref name="lines"/> lead to from <paramref name="found"/>: the found record itself when no line applies
    /// to it, else the last record redirected to; or, with no record, why the walk stopped.
    /// </summary>
    /// <param name="type">The type the records are of, which every record redirected to is found in.</param>
    /// <param name="found">The record a lookup found.</param>
    /// <param name="lines">The redirect lines, tried in order on every record reached.</param>
    /// <param name="ignoreSeparators">Whether the record to use is matched with punctuation and spacing folded away, as the lookup's lines are.</param>
    /// <param name="caseSensitive">Whether it is matched as written only, as the lookup's lines are.</param>
    /// <param name="read">Told of every field of a record a line read and what it held there (null for nothing), in the order read.</param>
    /// <param name="byId">
    /// For a line of one comparison, the record a value names by itself, as an OSDU id names its record on a findBy line:
    /// whether the value is one, and the record it names (null when the type does not hold it). Null where no value names a
    /// record by itself (a lookup table, a record's own dataset).
    /// </param>
    /// <param name="met">Told of every record a line's values found, with the values, as the record to use next.</param>
    public static RedirectOutcome Follow(
        ReferenceType type, ReferenceItem found, IReadOnlyList<RedirectBy> lines, bool ignoreSeparators, bool caseSensitive,
        Action<ReferenceItem, string, ReferenceValue?>? read = null,
        Func<string, (bool Names, ReferenceItem? Item)>? byId = null,
        Action<ReferenceItem, IReadOnlyList<(string Field, string Value)>>? met = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(lines);
        var visited = new List<ReferenceItem> { found };
        if (lines.Count == 0)
        {
            return new RedirectOutcome(found, visited, null);
        }

        var current = found;
        while (true)
        {
            RedirectBy? applies = null;
            var asked = new List<(string Field, string Value)>();
            foreach (var line in lines)
            {
                asked.Clear();
                foreach (var comparison in line.Comparisons)
                {
                    if (type.Value(current, comparison.From) is not { Terms.Count: > 0 } held)
                    {
                        read?.Invoke(current, comparison.From, null);
                        break;
                    }

                    read?.Invoke(current, comparison.From, held);
                    if (held.Terms.Count > 1)
                    {
                        return Stopped(new RedirectProblem(RedirectProblemKind.SeveralValues, current, line) { From = comparison.From, Held = held });
                    }

                    asked.Add((comparison.Field, held.Terms[0]));
                }

                if (asked.Count == line.Comparisons.Count)
                {
                    applies = line;
                    break;
                }
            }

            if (applies is null)
            {
                return new RedirectOutcome(current, visited, null);
            }

            if (asked.Count > 1 && type.Unpaired(asked.Select(a => a.Field).ToList()) is { } apart)
            {
                return Stopped(new RedirectProblem(RedirectProblemKind.Unpaired, current, applies) { Asked = asked, Apart = apart });
            }

            ReferenceItem? next;
            if (asked.Count == 1 && byId?.Invoke(asked[0].Value) is { Names: true } named)
            {
                next = named.Item;
            }
            else
            {
                var match = type.Find(asked, ignoreSeparators, caseSensitive);
                if (match.IsCaseAmbiguous)
                {
                    return Stopped(new RedirectProblem(RedirectProblemKind.Several, current, applies) { Asked = asked, Match = match });
                }

                next = match.Item;
                if (next is not null)
                {
                    met?.Invoke(next, asked);
                }
            }

            if (next is null)
            {
                return Stopped(new RedirectProblem(RedirectProblemKind.None, current, applies) { Asked = asked });
            }

            if (visited.Any(item => string.Equals(item.Id, next.Id, StringComparison.Ordinal)))
            {
                visited.Add(next);
                return Stopped(new RedirectProblem(RedirectProblemKind.Circle, current, applies) { Asked = asked });
            }

            visited.Add(next);
            current = next;
        }

        RedirectOutcome Stopped(RedirectProblem problem) => new(null, visited, problem);
    }
}

/// <summary>Where a walk of redirects ended: the record to use, every record reached in order (the found one first), or why it stopped.</summary>
/// <param name="Final">The record to use; null when the walk stopped on a <see cref="Problem"/>.</param>
/// <param name="Visited">Every record the walk reached, the record found first; for a circle, the record it came back to last.</param>
/// <param name="Problem">Why no record is the one to use; null when one is.</param>
public sealed record RedirectOutcome(ReferenceItem? Final, IReadOnlyList<ReferenceItem> Visited, RedirectProblem? Problem)
{
    /// <summary>Whether a line applied to the record found, so the record to use is another.</summary>
    public bool Redirected => Visited.Count > 1;
}

/// <summary>Why a walk of redirects names no record to use.</summary>
public enum RedirectProblemKind
{
    /// <summary>The record holds several values at a field a line reads, and the line names one record by it.</summary>
    SeveralValues,

    /// <summary>The line compares fields of one repeated array that the type keeps apart (<see cref="UnpairedFields"/>).</summary>
    Unpaired,

    /// <summary>Several records answer to the values the record names.</summary>
    Several,

    /// <summary>No record answers to them.</summary>
    None,

    /// <summary>The records reached name one another in a circle.</summary>
    Circle,
}

/// <summary>Why a walk stopped, with what a message needs to say so.</summary>
/// <param name="Kind">What stopped it.</param>
/// <param name="At">The record whose redirect could not be followed.</param>
/// <param name="Line">The line that applied to it.</param>
public sealed record RedirectProblem(RedirectProblemKind Kind, ReferenceItem At, RedirectBy Line)
{
    /// <summary>For <see cref="RedirectProblemKind.SeveralValues"/>, the field read.</summary>
    public string? From { get; init; }

    /// <summary>For <see cref="RedirectProblemKind.SeveralValues"/>, what the record holds there.</summary>
    public ReferenceValue? Held { get; init; }

    /// <summary>The values the record names the record to use by, each with the field it is compared at.</summary>
    public IReadOnlyList<(string Field, string Value)> Asked { get; init; } = [];

    /// <summary>For <see cref="RedirectProblemKind.Unpaired"/>, the fields kept apart.</summary>
    public UnpairedFields? Apart { get; init; }

    /// <summary>For <see cref="RedirectProblemKind.Several"/>, the records that answered.</summary>
    public ReferenceMatch? Match { get; init; }

    /// <summary>The values the record names, as a message says them: <c>Code 'Acme-GR'</c>, joined by and.</summary>
    public string To => string.Join(" and ", Asked.Select(a => $"{ReferenceField.Normalize(a.Field)} '{a.Value}'"));
}
