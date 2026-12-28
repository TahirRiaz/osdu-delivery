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
    /// to it, else the last record redirected to; or, with no record, why the walk stopped. A redirect read from an entry of
    /// a list (<see cref="RedirectBy.Entry"/>, always the only line) is followed by <see cref="FollowEntry"/>.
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
    /// <param name="foundBy">
    /// The fields the lookup compared to find <paramref name="found"/>, each with the value it compared, which a redirect read
    /// from an entry chooses the entry by. None where the record was found otherwise.
    /// </param>
    /// <param name="chose">Told, for a redirect read from an entry, of every record whose entries were asked for an alias, with the question and the entries meeting it.</param>
    /// <param name="taken">
    /// For a redirect read from an entry, the fields the caller takes from the entry followed beside those naming the alias to
    /// use, each a path inside an entry (<c>$alsoSet</c>'s): the question asked of each record then covers them, so a change to
    /// what an entry holds there is one a later version is asked about.
    /// </param>
    public static RedirectOutcome Follow(
        ReferenceType type, ReferenceItem found, IReadOnlyList<RedirectBy> lines, bool ignoreSeparators, bool caseSensitive,
        Action<ReferenceItem, string, ReferenceValue?>? read = null,
        Func<string, (bool Names, ReferenceItem? Item)>? byId = null,
        Action<ReferenceItem, IReadOnlyList<(string Field, string Value)>>? met = null,
        IReadOnlyList<(string Field, string Value)>? foundBy = null,
        Action<ReferenceItem, EntryQuestion, EntryMatch>? chose = null,
        IReadOnlyList<string>? taken = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(lines);
        var visited = new List<ReferenceItem> { found };
        if (lines.Count == 0)
        {
            return new RedirectOutcome(found, visited, null);
        }

        if (lines.FirstOrDefault(line => line.Entry is not null) is { } entryLine)
        {
            return lines.Count == 1
                ? FollowEntry(type, found, entryLine, foundBy ?? [], ignoreSeparators, caseSensitive, byId, met, chose, taken ?? [])
                : throw new ArgumentException("A redirect read from an entry of a list is the only redirect of its node.", nameof(lines));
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

            var (next, problem) = Next(type, current, applies, asked, ignoreSeparators, caseSensitive, byId, met);
            if (problem is not null)
            {
                return Stopped(problem);
            }

            if (visited.Any(item => string.Equals(item.Id, next!.Id, StringComparison.Ordinal)))
            {
                visited.Add(next!);
                return Stopped(new RedirectProblem(RedirectProblemKind.Circle, current, applies) { Asked = asked });
            }

            visited.Add(next!);
            current = next!;
        }

        RedirectOutcome Stopped(RedirectProblem problem) => new(null, visited, problem);
    }

    /// <summary>
    /// Follows a redirect read from an entry of a list (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md). The alias
    /// the record was found by is what <paramref name="foundBy"/> compared at the fields the <c>$to</c> line names the record
    /// to use by; one of them the lookup did not compare (a record found by the name alone) chooses no entry, and the record is
    /// read as found. Among the entries of the record's list, the one holding that alias at the fields <c>$entry</c> reads,
    /// all in one entry, matched as a findBy line matches (<see cref="ReferenceType.FindEntry"/>), names the alias to use at
    /// the fields <c>$to</c> reads of it; the record holding that alias, met in one item as a findBy line meets it, is the
    /// next, which may be the same record under another alias, and the alias just named is looked up among its own entries in
    /// turn, until an entry names none. No entry for the alias, or one naming it at only some of those fields, leaves the
    /// record as reached; several entries for it, several values at a field it is read from, an alias no record holds or
    /// several hold, and a walk coming back to a record and alias it reached stop the walk on a problem.
    /// </summary>
    private static RedirectOutcome FollowEntry(
        ReferenceType type, ReferenceItem found, RedirectBy line, IReadOnlyList<(string Field, string Value)> foundBy, bool ignoreSeparators, bool caseSensitive,
        Func<string, (bool Names, ReferenceItem? Item)>? byId,
        Action<ReferenceItem, IReadOnlyList<(string Field, string Value)>>? met,
        Action<ReferenceItem, EntryQuestion, EntryMatch>? chose,
        IReadOnlyList<string> taken)
    {
        var entry = line.Entry!;
        var visited = new List<ReferenceItem> { found };
        var alias = new List<(string Field, string Value)>(line.Comparisons.Count);
        foreach (var to in line.Comparisons)
        {
            var compared = foundBy.Where(f => string.Equals(ReferenceField.Normalize(f.Field), to.Field, StringComparison.OrdinalIgnoreCase)).Select(f => f.Value).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(compared))
            {
                return new RedirectOutcome(found, visited, null);
            }

            alias.Add((to.Field, compared.Trim()));
        }

        var aliases = new List<IReadOnlyList<(string Field, string Value)>> { alias };
        var reached = new HashSet<string>(StringComparer.Ordinal) { Step(found, alias) };
        var keyInside = entry.Key.Select(k => entry.Inside(k.Field)).ToList();
        var toInside = line.Comparisons.Select(c => entry.Inside(c.From)).ToList();
        var asks = toInside.Concat(taken).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        FollowedEntry? followed = null;
        var current = found;
        while (true)
        {
            var values = entry.Key.Select(k => alias.First(a => string.Equals(a.Field, k.From, StringComparison.OrdinalIgnoreCase)).Value).ToList();
            var question = new EntryQuestion(entry.List, keyInside, asks, values, ignoreSeparators, caseSensitive);
            var match = question.Ask(type, current);
            chose?.Invoke(current, question, match);
            if (match.Meeting.Count == 0)
            {
                return Done();
            }

            if (match.IsAmbiguous)
            {
                return Stopped(new RedirectProblem(RedirectProblemKind.SeveralEntries, current, line) { Alias = alias, Entries = match });
            }

            var asked = new List<(string Field, string Value)>(toInside.Count);
            for (var i = 0; i < toInside.Count; i++)
            {
                if (match.Entry!.Select(toInside[i]) is not { Terms.Count: > 0 } held)
                {
                    // An entry naming the alias to use at only some of its fields names none: the record is read as reached.
                    return Done();
                }

                if (held.Terms.Count > 1)
                {
                    return Stopped(new RedirectProblem(RedirectProblemKind.SeveralValues, current, line) { From = line.Comparisons[i].From, Held = held, Alias = alias });
                }

                asked.Add((line.Comparisons[i].Field, held.Terms[0]));
            }

            var (next, problem) = Next(type, current, line, asked, ignoreSeparators, caseSensitive, byId, met);
            if (problem is not null)
            {
                return Stopped(problem with { Alias = alias });
            }

            visited.Add(next!);
            aliases.Add(asked);
            if (!reached.Add(Step(next!, asked)))
            {
                return Stopped(new RedirectProblem(RedirectProblemKind.Circle, current, line) { Asked = asked, Alias = alias });
            }

            followed = new FollowedEntry(current, match.Entry!);
            current = next!;
            alias = asked;
        }

        RedirectOutcome Done() => new(current, visited, null) { Aliases = aliases, Followed = followed };

        RedirectOutcome Stopped(RedirectProblem problem) => new(null, visited, problem) { Aliases = aliases };
    }

    /// <summary>
    /// A record reached under an alias, as a walk of entries tells it was there before: the record's id and the alias's values,
    /// each an OSDU reference read as the code it ends with and decoded, without case, so an alias named by its set's code and
    /// one named by the set's reference are one.
    /// </summary>
    private static string Step(ReferenceItem item, IReadOnlyList<(string Field, string Value)> alias)
        => item.Id + "\n" + string.Join('\n', alias.Select(a => (ReferenceType.ReferenceTerms(a.Value).LastOrDefault() ?? a.Value).ToUpperInvariant()));

    /// <summary>
    /// The record a redirect's values name, or why none can be used: fields of one repeated array the type keeps apart, several
    /// records answering, or none. A value of a line of one comparison that is an OSDU id names its record by that id
    /// (<paramref name="byId"/>); a record found by the values is told to <paramref name="met"/>.
    /// </summary>
    private static (ReferenceItem? Item, RedirectProblem? Problem) Next(
        ReferenceType type, ReferenceItem current, RedirectBy line, List<(string Field, string Value)> asked, bool ignoreSeparators, bool caseSensitive,
        Func<string, (bool Names, ReferenceItem? Item)>? byId,
        Action<ReferenceItem, IReadOnlyList<(string Field, string Value)>>? met)
    {
        if (asked.Count > 1 && type.Unpaired(asked.Select(a => a.Field).ToList()) is { } apart)
        {
            return (null, new RedirectProblem(RedirectProblemKind.Unpaired, current, line) { Asked = asked, Apart = apart });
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
                return (null, new RedirectProblem(RedirectProblemKind.Several, current, line) { Asked = asked, Match = match });
            }

            next = match.Item;
            if (next is not null)
            {
                met?.Invoke(next, asked);
            }
        }

        return next is null ? (null, new RedirectProblem(RedirectProblemKind.None, current, line) { Asked = asked }) : (next, null);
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

    /// <summary>
    /// For a redirect read from an entry, the alias each record of <see cref="Visited"/> was reached under, in the same order:
    /// the one the record found was found by, then each an entry named. Empty for a redirect read from fields of the record.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<(string Field, string Value)>> Aliases { get; init; } = [];

    /// <summary>
    /// For a redirect read from an entry, the last entry followed: the one that named the record to use, which a chain ends
    /// with. Null when no entry was followed, an entry naming the alias to use at only some of its fields among them.
    /// </summary>
    public FollowedEntry? Followed { get; init; }
}

/// <summary>One entry a redirect followed.</summary>
/// <param name="Record">The record whose list holds the entry.</param>
/// <param name="Entry">The entry, whose fields are read with <see cref="ReferenceValue.Select"/>.</param>
public sealed record FollowedEntry(ReferenceItem Record, ReferenceValue Entry);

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

    /// <summary>The record holds several entries of the list for the alias, and one names the alias to use.</summary>
    SeveralEntries,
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
    public string To => Said(Asked);

    /// <summary>For a redirect read from an entry, the alias the entry was chosen by at <see cref="At"/>.</summary>
    public IReadOnlyList<(string Field, string Value)> Alias { get; init; } = [];

    /// <summary>For <see cref="RedirectProblemKind.SeveralEntries"/>, the entries meeting the alias.</summary>
    public EntryMatch? Entries { get; init; }

    /// <summary><see cref="Alias"/> as a message says it: <c>NameAlias.AliasName 'GR1' and NameAlias.AliasNameTypeID 'Image'</c>.</summary>
    public string AliasText => Said(Alias);

    /// <summary>Fields with their values, as a message says them, joined by and.</summary>
    public static string Said(IReadOnlyList<(string Field, string Value)> values)
        => string.Join(" and ", values.Select(a => $"{ReferenceField.Normalize(a.Field)} '{a.Value}'"));
}
