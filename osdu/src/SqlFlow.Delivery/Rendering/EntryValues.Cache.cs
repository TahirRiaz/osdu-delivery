using System.Text.Json.Nodes;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Snapshots;

namespace SqlFlow.Delivery.Rendering;

// A cache source (osdu/docs/reference/flow/mapping-lookups.md, $cache and $findBy): the record its findBy lines find in
// the version of the partition's cache the render reads, and what the node writes of it, a cached field or the
// reference a relationship takes, each recorded among the render's dependencies.
internal static partial class EntryValues
{
    /// <summary>
    /// Resolves a cache source: each findBy line in turn compares its cached field with its value, and the first line that
    /// finds exactly one record wins. The value an entry matched by and the value it read are both recorded as
    /// dependencies of the render, so a later cache version can tell which records it changes.
    /// </summary>
    private static object? Cached(MappingEntry entry, SourceRow root, SourceRow? item, MappingRenderer renderer, List<string> holds, List<CacheUsage> usages, RenderTrail searched)
    {
        var path = entry.Target.Text;
        var typeName = entry.Source!.CacheType!;
        var type = renderer.References.Type(typeName);
        if (type is null)
        {
            var reason = $"{path}: the cache holds no type '{typeName}' in {CacheLabel(renderer.Context)}";
            searched.Miss(new RenderMiss { Kind = RenderMissKind.NoType, Reason = reason, Types = [typeName], Columns = FindColumns(entry) });
            holds.Add(reason);
            return null;
        }

        var located = Locate(entry, type, root, item, renderer, holds, usages, searched);
        if (located.Item is not { } hit)
        {
            return located.Written;
        }

        SetAlso(entry, type, located.Followed, renderer, holds, usages, searched);
        return Select(entry, type, hit, renderer, holds, usages, searched);
    }

    /// <summary>
    /// What a node's <c>$alsoSet</c> gives the other properties of its item (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md,
    /// Changing what belongs with the value): for each, what the last entry its <c>$redirect</c> followed holds at the field,
    /// converted to the property's own type, noted on the trail for the item to write once all its nodes have given their
    /// values. Nothing where no entry was followed, or it holds nothing at the field, so the property keeps its own node's
    /// value. An entry holding several values where the property takes one, and a value the property cannot take, hold the
    /// record: what the entry says to write is then unknown.
    /// </summary>
    private static void SetAlso(
        MappingEntry entry, ReferenceType type, FollowedEntry? followed, MappingRenderer renderer, List<string> holds, List<CacheUsage> usages, RenderTrail searched)
    {
        if (followed is null || entry.AlsoSet.Count == 0)
        {
            return;
        }

        var list = entry.Redirect[0].Entry!.List;
        foreach (var set in entry.AlsoSet)
        {
            if (followed.Entry.Select(set.Field) is not { Terms.Count: > 0 } held)
            {
                continue;
            }

            var path = set.Target.Text;
            if (held.Terms.Count > 1)
            {
                holds.Add(
                    $"{path}: the {list} entry of {type.Name} '{followed.Record.Id}' in {CacheLabel(renderer.Context)} holds {held.Terms.Count} values at '{set.Field}' ({Clip(held.Text)}), and {entry.Target.Text} sets the property from it with $alsoSet; the entry names one");
                continue;
            }

            // The property is written as its own node would write a cached value: a relationship as a reference the cache
            // knows, anything else as the type the template gives it.
            var property = entry with { Target = set.Target };
            var raw = TakesReference(renderer, property)
                ? References(property, type, followed.Record, $"{list}.{set.Field}", held, renderer, holds, usages, searched)
                : held.Terms[0];
            if (raw is not null && Convert(raw, renderer.Schema.Resolve(set.Target.SchemaPath), path, holds) is { } value)
            {
                searched.Set(new RedirectedValue(set.Target, value, entry.Target.Text, type.Name, followed.Record.Id, set.Field));
            }
        }
    }

    /// <summary>
    /// What a cache node's findBy lines find: the one record the first line that finds one names, or an id the cache does
    /// not hold that the node writes as it is (<see cref="Located.Written"/>), or nothing, with the reason held or left out
    /// as the node's required flag says. Several records answering to a value hold the record whatever the flag says. A line
    /// of several comparisons (<c>Well = well_name and Mnemonic = curve_mnemonic</c>) finds the record that meets every one
    /// of them, by the tiers a single value is matched by, and is skipped when any of its values is empty, as a line of one
    /// is when its value is.
    /// </summary>
    private static Located Locate(
        MappingEntry entry, ReferenceType type, SourceRow root, SourceRow? item, MappingRenderer renderer, List<string> holds, List<CacheUsage> usages, RenderTrail searched)
    {
        var path = entry.Target.Text;
        var source = entry.Source!;
        var typeName = type.Name;
        var version = CacheLabel(renderer.Context);
        var tried = new List<IReadOnlyList<(FindBy Find, string Value)>>();
        var emptied = new List<EmptiedValue>();
        var ambiguous = new List<(IReadOnlyList<(FindBy Find, string Value)> Line, ReferenceMatch Found)>();
        foreach (var line in entry.FindBy)
        {
            if (!TryLineValues(entry, line, type, root, item, renderer, holds, usages, searched, emptied, out var values))
            {
                return Located.Nothing;
            }

            if (values is null)
            {
                // A value the line compares is empty, so the line cannot decide; a later line may.
                continue;
            }

            tried.Add(values);
            if (values.Count > 1)
            {
                // Fields whose paths share a leading path the cache keeps apart cannot be met in one item of it by any record:
                // a record holding one value in one item and the other in another would be found. The record is held, whatever
                // the required flag says, until the cache keeps the shared value whole.
                if (type.Unpaired(values.Select(v => v.Find.Field).ToList()) is { } apart)
                {
                    holds.Add($"{path}: {apart.Reason(typeName, version)}");
                    return Located.Nothing;
                }

                var met = type.Find(values.Select(v => (v.Find.Field, v.Value)).ToList(), entry.IgnoreSeparators, entry.CaseSensitive);
                if (met.Item is { } row)
                {
                    NoteEarlierLines();
                    NoteFound(entry, type, row, FieldsAndValues(values), usages);
                    return Redirected(entry, type, row, FieldsAndValues(values), version, holds, usages);
                }

                if (met.IsCaseAmbiguous)
                {
                    ambiguous.Add((values, met));
                }

                continue;
            }

            var (one, oneValue) = values[0];

            // A value that already is an OSDU id names its record without a lookup, found by its record id whatever the type
            // caches under a field called ID. A lookup table holds no OSDU records, so there a value of that shape is matched
            // like any other.
            if (!type.IsLookup && OsduId().IsMatch(oneValue))
            {
                if (RecordIds(oneValue).Select(type.ById).FirstOrDefault(found => found is not null) is { } byId)
                {
                    usages.Add(new CacheUsage(typeName, byId.Id, "id", oneValue, CacheUsageKind.Match));
                    return Redirected(entry, type, byId, [("id", oneValue)], version, holds, usages);
                }

                if (source.ReadsRecordId)
                {
                    return new Located(null, AsReference(oneValue));
                }

                // The id the record was built without is noted, so a version that brings the record in reaches it: a held record
                // is planned again (osdu/docs/reference/concepts/partition-cache.md, A record held for a reference waits for
                // it), and one delivered without the property is tagged.
                usages.Add(new CacheUsage(typeName, RecordIds(oneValue).First(), "id", oneValue, CacheUsageKind.Missing));

                Missing(
                    entry,
                    new RenderMiss
                    {
                        Kind = RenderMissKind.IdNotHeld,
                        Reason = $"{path}: '{oneValue}' is already an OSDU id that {version} does not hold, so '{source.CacheField}' cannot be read from the cache",
                        Columns = one.Column is { } idColumn ? [idColumn] : [],
                        Types = [typeName],
                        EntityType = CachedReferences.Parse(oneValue)?.EntityType,
                        Tries = [new RenderMissTry("id", one.Column, oneValue)],
                    },
                    holds,
                    searched);
                return Located.Nothing;
            }

            var found = type.Find(one.Field, oneValue, entry.IgnoreSeparators, entry.CaseSensitive);
            if (found.Item is { } hit)
            {
                NoteEarlierLines();
                usages.Add(new CacheUsage(typeName, hit.Id, ReferenceField.Normalize(one.Field), oneValue, MatchKind(entry)));
                return Redirected(entry, type, hit, [(one.Field, oneValue)], version, holds, usages);
            }

            if (found.IsCaseAmbiguous)
            {
                ambiguous.Add((values, found));
            }
        }

        if (ambiguous.Count > 0)
        {
            // Several records answer to the value. Taking the first would deliver the wrong reference without a trace, so
            // the record is held whatever the required flag says, and the reason names every candidate.
            var choice = ambiguous[0];
            var candidates = string.Join(", ", choice.Found.CaseVariants.Select(c => c.Id));
            var count = choice.Found.CaseVariants.Count;
            var several = choice.Line.Count == 1
                ? $"{path}: '{choice.Line[0].Value}' matches {count} {typeName} records by {ReferenceField.Normalize(choice.Line[0].Find.Field)} {choice.Found.Loosening} ({candidates}) in {version}; make the incoming value exact with a replace modifier, or compare another field that tells them apart"
                : $"{path}: {Compared(choice.Line)} match {count} {typeName} records {choice.Found.Loosening} ({candidates}) in {version}; make the incoming values exact with a replace modifier, or compare another field that tells them apart";
            searched.Miss(new RenderMiss
            {
                Kind = RenderMissKind.Ambiguous,
                Reason = several,
                Columns = choice.Line.Select(t => t.Find.Column).OfType<DatasetColumn>().Distinct().ToList(),
                Types = [typeName],
                EntityType = type.IsLookup ? null : type.EntityType,
                Tries = MissTries(choice.Line).ToList(),
                Candidates = choice.Found.CaseVariants.Select(c => c.Id).ToList(),
                IgnoreSeparators = entry.IgnoreSeparators,
                CaseSensitive = entry.CaseSensitive,
            });
            holds.Add(several);
            return Located.Nothing;
        }

        if (tried.Count == 0)
        {
            if (entry.Required || searched.NotesMisses)
            {
                var nothing = $"{path}: {EmptiedText(emptied, entry)}, so there is nothing to find in the cache";
                var blank = emptied.Where(e => e.Held is null).Select(e => e.Column).Distinct().ToList();
                if (blank.Count > 0)
                {
                    searched.Miss(new RenderMiss { Kind = RenderMissKind.Empty, Reason = nothing, Columns = blank, Types = [typeName] });
                }

                if (entry.Required)
                {
                    holds.Add(nothing + RequiredClauseOf(entry));
                }
            }

            return Located.Nothing;
        }

        NoteMisses(tried);

        var fold = entry.IgnoreSeparators ? ", even with punctuation and spacing ignored" : entry.CaseSensitive ? ", case included," : string.Empty;
        var described = tried.All(values => values.Count == 1) && tried.Select(values => values[0].Value).Distinct(StringComparer.Ordinal).Count() == 1
            ? $"'{tried[0][0].Value}' by {string.Join("/", tried.Select(values => ReferenceField.Normalize(values[0].Find.Field)))}"
            : string.Join(" or ", tried.Select(Compared));

        // A field the records hold nothing at, where they hold one whose name differs only by an ID suffix, is the likelier
        // reason than the value: the line names a property the records do not have.
        var near = string.Concat(tried.SelectMany(values => values).Select(t => ReferenceField.Normalize(t.Find.Field)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(field => type.NearField(field) is { } held ? $"; no {typeName} record holds {field}, and they hold {held}, which differs from it only by an ID suffix" : string.Empty));
        Missing(
            entry,
            new RenderMiss
            {
                Kind = RenderMissKind.NoMatch,
                Reason = $"{path}: no {typeName} matches {described}{fold} in {version}{near}",
                Columns = tried.SelectMany(values => values).Select(t => t.Find.Column).OfType<DatasetColumn>().Distinct().ToList(),
                Types = [typeName],
                EntityType = type.IsLookup ? null : type.EntityType,
                Tries = tried.SelectMany(MissTries).ToList(),
                IgnoreSeparators = entry.IgnoreSeparators,
                CaseSensitive = entry.CaseSensitive,
            },
            holds,
            searched);
        return Located.Nothing;

        // The lines tried before the one that found the record decide nothing now, and would in a version where they find one:
        // the first line that finds exactly one record wins. So each is noted as a render that found nothing notes it, and a
        // line several records answered to notes each of them, so a version leaving it one record reaches this one.
        void NoteEarlierLines()
        {
            foreach (var (line, found) in ambiguous)
            {
                foreach (var candidate in found.CaseVariants)
                {
                    NoteFound(entry, type, candidate, FieldsAndValues(line), usages);
                }
            }

            NoteMisses(tried.Take(tried.Count - 1).Where(line => !ambiguous.Any(a => ReferenceEquals(a.Line, line))));
        }

        void NoteMisses(IEnumerable<IReadOnlyList<(FindBy Find, string Value)>> lines)
        {
            foreach (var values in lines)
            {
                if (values.Count > 1)
                {
                    // The values no row met together are noted together, of a lookup table as of a type of OSDU records, so a
                    // later version holding a row that meets them all reaches the record, and one holding a row that shares
                    // only some of them does not.
                    if (CacheUsage.CompositeMiss(typeName, values.Select(v => (v.Find.Field, v.Value)).ToList(), entry.IgnoreSeparators, entry.CaseSensitive) is { } miss)
                    {
                        usages.Add(miss);
                    }
                }
                else if (entry.IgnoreSeparators || entry.CaseSensitive)
                {
                    // A value the node folds punctuation and spacing away for may be found by a record holding it written
                    // another way (WB_A_12 for WB A-12), which no key of the value tells; and one the node keeps case for is
                    // found only by a record holding it as written, which the value's key, folded without case, does not
                    // tell either. Either is noted as a composite miss, which every version of the type is asked again as
                    // the node asked it, of a lookup table as of a type of OSDU records.
                    if (CacheUsage.CompositeMiss(typeName, [(values[0].Find.Field, values[0].Value)], entry.IgnoreSeparators, entry.CaseSensitive) is { } noted)
                    {
                        usages.Add(noted);
                    }
                }
                else if (!type.IsLookup)
                {
                    // Each value no record answered to is recorded, so a later version holding a record it finds (a wellbore
                    // loaded after the logs that name it) reaches the records built without one.
                    var (find, value) = values[0];
                    usages.Add(new CacheUsage(typeName, CacheUsage.ListingKey(value), ReferenceField.Normalize(find.Field), value, CacheUsageKind.Unlisted));
                }
            }
        }
    }

    /// <summary>
    /// Notes the values a findBy line found <paramref name="row"/> by, each being what the record still has to hold: a later
    /// version in which it no longer holds one of them stops it being the record the line finds. Values the record holds
    /// together, in one item of a value it caches whole (<see cref="ReferenceType.HeldTogether"/>), are noted together
    /// (<see cref="CacheUsage.Together"/>), so a
    /// version that keeps each of them but no longer in one item reaches the record too; every other value is noted on its own.
    /// </summary>
    private static void NoteFound(MappingEntry entry, ReferenceType type, ReferenceItem row, IReadOnlyList<(string Field, string Value)> values, List<CacheUsage> usages)
    {
        var alone = Enumerable.Range(0, values.Count).ToHashSet();
        if (values.Count > 1)
        {
            foreach (var group in type.HeldTogether(row, values.Select(v => v.Field).ToList()))
            {
                if (CacheUsage.Together(type.Name, row.Id, group.Select(i => values[i]).ToList(), MatchKind(entry)) is { } together)
                {
                    usages.Add(together);
                    alone.ExceptWith(group);
                }
            }
        }

        foreach (var i in alone.Order())
        {
            usages.Add(new CacheUsage(type.Name, row.Id, ReferenceField.Normalize(values[i].Field), values[i].Value, MatchKind(entry)));
        }
    }

    /// <summary>The fields a findBy line compared, each with the value it compared.</summary>
    private static List<(string Field, string Value)> FieldsAndValues(IReadOnlyList<(FindBy Find, string Value)> values)
        => values.Select(v => (v.Find.Field, v.Value)).ToList();

    /// <summary>
    /// The record a node reads once its <c>$redirect</c> lines have had their say (osdu/docs/reference/flow/mapping-lookups-redirect.md):
    /// <paramref name="found"/>, unless a line applies to it, when the record of the type holding what the found record holds
    /// at the line's own fields replaces it, and so on from that record, so a record redirected to one redirected again
    /// leads to the last. A line applies to a record holding a value at every field of its own it reads; the lines are tried
    /// in order, and the first that applies decides. A redirect read from an entry of a list
    /// (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md) chooses the entry by the alias <paramref name="foundBy"/>
    /// compared, and the record holding the alias the entry names replaces the one found, and so on.
    /// </summary>
    /// <remarks>
    /// Every field a line read of a record is recorded among the render's cache usages, what it held or that it held nothing,
    /// and so is the record each step found, as a findBy line records the record it finds; for a redirect read from an entry,
    /// the alias each record's entries were asked for with what the entries meeting it name, none included
    /// (<see cref="CacheUsageKind.Entry"/>). So a later version that adds a redirect to the record found, changes or removes
    /// one, or moves the record redirected to, tags exactly the records built from it, and one changing an entry for another
    /// alias tags none. The record is held, whatever the node's required flag says, when the record named is not in the
    /// version, when several answer to it, when a record holds several values at a field a line reads, when it holds several
    /// entries for the alias, and when the redirects lead in a circle: each would deliver a record the business said not to
    /// use, or one nobody chose.
    /// </remarks>
    internal static Located Redirected(
        MappingEntry entry, ReferenceType type, ReferenceItem found, IReadOnlyList<(string Field, string Value)> foundBy, string version, List<string> holds, List<CacheUsage> usages)
    {
        if (entry.Redirect.Count == 0)
        {
            return new Located(found, null);
        }

        var path = entry.Target.Text;
        var walk = ReferenceRedirects.Follow(
            type, found, entry.Redirect, entry.IgnoreSeparators, entry.CaseSensitive,
            read: (record, from, held) =>
                // A field that held nothing is noted as such, so a version giving the record a redirect there reaches it.
                usages.Add(new CacheUsage(type.Name, record.Id, ReferenceField.Normalize(from), held?.Text ?? string.Empty, CacheUsageKind.Value)),
            byId: type.IsLookup ? null : value =>
            {
                // A value that already is an OSDU id names its record by that id, as it does on a findBy line.
                if (!OsduId().IsMatch(value))
                {
                    return (false, null);
                }

                var named = RecordIds(value).Select(type.ById).FirstOrDefault(item => item is not null);
                usages.Add(named is null
                    ? new CacheUsage(type.Name, RecordIds(value).First(), "id", value, CacheUsageKind.Missing)
                    : new CacheUsage(type.Name, named.Id, "id", value, CacheUsageKind.Match));
                return (true, named);
            },
            met: (next, asked) => NoteFound(entry, type, next, asked, usages),
            foundBy: foundBy,
            taken: entry.AlsoSet.Select(set => set.Field).ToList(),
            chose: (record, question, match) =>
            {
                // What the record's entries name for the alias, none included, so a version giving it an entry for the alias,
                // changing what the entry names or removing it reaches this record, and one changing an entry for any other
                // alias does not. A question too long to be asked again records the whole list instead, which every change
                // to it reaches.
                if (question.Usage(type.Name, record.Id, match) is { } asked)
                {
                    usages.Add(asked);
                }
                else
                {
                    var list = type.Value(record, question.List);
                    usages.Add(new CacheUsage(type.Name, record.Id, question.List, list?.Text ?? string.Empty, list is null ? CacheUsageKind.Empty : CacheUsageKind.Value));
                }
            });
        if (walk.Final is { } final)
        {
            return new Located(final, null) { Followed = walk.Followed };
        }

        var problem = walk.Problem!;
        holds.Add(problem.Line.Entry is { } listed ? EntryProblem(path, type, version, walk, problem, listed) : LineProblem(path, type, version, walk, problem));
        return Located.Nothing;
    }

    /// <summary>Why a redirect read from fields of the record leads to no record a render can use, as a hold says it.</summary>
    private static string LineProblem(string path, ReferenceType type, string version, RedirectOutcome walk, RedirectProblem problem)
    {
        var at = problem.At;
        return problem.Kind switch
        {
            RedirectProblemKind.SeveralValues =>
                $"{path}: {type.Name} '{at.Id}' holds {problem.Held!.Terms.Count} values at '{problem.From}' in {version} ({Clip(problem.Held.Text)}), and $redirect '{problem.Line}' names one record by it; the record redirected from names one",
            RedirectProblemKind.Unpaired =>
                $"{path}: {type.Name} '{at.Id}' redirects by '{problem.Line}': {problem.Apart!.Reason(type.Name, version)}",
            RedirectProblemKind.Several =>
                $"{path}: {type.Name} '{at.Id}' redirects by '{problem.Line}' to {problem.To}, which matches {problem.Match!.Value.CaseVariants.Count} {type.Name} records {problem.Match.Value.Loosening} ({string.Join(", ", problem.Match.Value.CaseVariants.Select(c => c.Id))}) in {version}; the record redirected from names one",
            RedirectProblemKind.None =>
                $"{path}: {type.Name} '{at.Id}' redirects by '{problem.Line}' to {problem.To}, and {version} holds no such {type.Name} record, so the record to use instead cannot be read",
            RedirectProblemKind.Circle =>
                $"{path}: the {type.Name} redirects in {version} lead in a circle ({string.Join(" to ", walk.Visited.Select(item => $"'{item.Id}'"))}), so no record of them is the one to use; one of them names no other",
            _ => throw new InvalidOperationException($"A redirect read from fields of the record stopped on {problem.Kind}, which only a redirect read from an entry stops on."),
        };
    }

    /// <summary>Why a redirect read from an entry of a list leads to no record a render can use, as a hold says it.</summary>
    private static string EntryProblem(string path, ReferenceType type, string version, RedirectOutcome walk, RedirectProblem problem, RedirectEntry listed)
    {
        var at = $"{type.Name} '{problem.At.Id}'";
        var by = $"its {listed.List} entry for {problem.AliasText}";
        return problem.Kind switch
        {
            RedirectProblemKind.SeveralEntries =>
                $"{path}: {at} holds {problem.Entries!.Value.Meeting.Count} {listed.List} entries for {problem.AliasText}, met {problem.Entries.Value.Loosening}, in {version} "
                + $"({Clip(string.Join(", ", problem.Entries.Value.Meeting.Select(e => e.Text)))}), and $redirect reads the alias to use from one; the record keeps one entry per alias",
            RedirectProblemKind.SeveralValues =>
                $"{path}: {by}, held by {at} in {version}, holds {problem.Held!.Terms.Count} values at '{problem.From}' ({Clip(problem.Held.Text)}), and $redirect names one alias to use by it; the entry names one",
            RedirectProblemKind.Unpaired =>
                $"{path}: {at} redirects by {by}: {problem.Apart!.Reason(type.Name, version)}",
            RedirectProblemKind.Several =>
                $"{path}: {at} redirects by {by} to {problem.To}, which {problem.Match!.Value.CaseVariants.Count} {type.Name} records hold {problem.Match.Value.Loosening} ({string.Join(", ", problem.Match.Value.CaseVariants.Select(c => c.Id))}) in {version}; the alias redirected to is one record's",
            RedirectProblemKind.None =>
                $"{path}: {at} redirects by {by} to {problem.To}, and {version} holds no {type.Name} record holding it, so the record to use instead cannot be read",
            RedirectProblemKind.Circle =>
                $"{path}: the {listed.List} entries of {type.Name} in {version} lead in a circle "
                + $"({string.Join(" to ", walk.Visited.Zip(walk.Aliases, (item, alias) => $"{RedirectProblem.Said(alias)} of '{item.Id}'"))}), so no alias of them is the one to use; one of them names no other",
            _ => throw new InvalidOperationException($"A redirect read from an entry stopped on {problem.Kind}, which it never stops on."),
        };
    }

    /// <summary>
    /// How a record a node's findBy line found is noted: as the value it was matched against, or, for a node that keeps case
    /// (<c>$caseSensitive: true</c>), as the value it was matched against as written, which a later version changing its
    /// case alone no longer answers.
    /// </summary>
    private static CacheUsageKind MatchKind(MappingEntry entry) => entry.CaseSensitive ? CacheUsageKind.ExactMatch : CacheUsageKind.Match;

    /// <summary>The values one findBy line compared, as a miss keeps them: each comparison after the first marked as joining it.</summary>
    private static IEnumerable<RenderMissTry> MissTries(IReadOnlyList<(FindBy Find, string Value)> values)
        => values.Select((t, i) => new RenderMissTry(ReferenceField.Normalize(t.Find.Field), t.Find.Column, t.Value, And: i > 0));

    /// <summary>The values one findBy line compared, as a reason states them: <c>Well 'A-12' and Mnemonic 'GR'</c>.</summary>
    private static string Compared(IReadOnlyList<(FindBy Find, string Value)> values)
        => string.Join(" and ", values.Select(t => $"{ReferenceField.Normalize(t.Find.Field)} '{t.Value}'"));

    /// <summary>
    /// What a cache node's lines found: the record they name, or an id the node writes without a record the cache holds,
    /// or neither.
    /// </summary>
    internal readonly record struct Located(ReferenceItem? Item, object? Written)
    {
        public static Located Nothing => default;

        /// <summary>The last entry the node's <c>$redirect</c> followed to the record, or null when it followed none.</summary>
        public FollowedEntry? Followed { get; init; }
    }

    /// <summary>The cache version a render read, as a hold reason names it: "version 20260910T165153Z of the cache of partition 'dev'".</summary>
    private static string CacheLabel(RenderContext context)
        => context.CacheScope is null ? $"cache version {context.CacheVersion}" : $"version {context.CacheVersion} of the cache of partition '{context.CacheScope}'";

    private static object? Select(MappingEntry entry, ReferenceType type, ReferenceItem hit, MappingRenderer renderer, List<string> holds, List<CacheUsage> usages, RenderTrail searched)
    {
        var source = entry.Source!;
        if (source.ReadsRecordId && type.IsLookup)
        {
            // A lookup row's id is its key, not an OSDU record id, and writing it as a reference would point at nothing. The
            // gate refuses this mapping; a render that meets it anyway holds, whatever the entry's required flag says.
            holds.Add(
                $"{entry.Target.Text}: {type.Name} is a lookup table in {CacheLabel(renderer.Context)}, whose rows are not OSDU records, so it has no id to write; read one of its fields ({string.Join(", ", type.FieldNames)})");
            return null;
        }

        if (source.ReadsRecordId)
        {
            usages.Add(new CacheUsage(type.Name, hit.Id, "id", hit.Id, CacheUsageKind.Value));
            return WithVersionSeparator(hit.Id);
        }

        var field = source.CacheField!;
        if (type.Value(hit, field) is not { Terms.Count: > 0 } cached)
        {
            // The document is built without the value, so a later version giving the record one changes it. Blank text, an
            // empty list or an object of empty values is no value either, as it is to every other reader of the cache.
            usages.Add(new CacheUsage(type.Name, hit.Id, ReferenceField.Normalize(field), string.Empty, CacheUsageKind.Empty));
            return Missing(
                entry,
                new RenderMiss
                {
                    Kind = RenderMissKind.FieldEmpty,
                    Reason = $"{entry.Target.Text}: {type.Name} '{hit.Id}' caches nothing at '{field}' in {CacheLabel(renderer.Context)}. Cached: {string.Join(", ", type.FieldNames.Prepend("id"))}",
                    Types = [type.Name],
                    Tries = [new RenderMissTry(ReferenceField.Normalize(field), null, string.Empty)],
                    Candidates = [hit.Id],
                },
                holds,
                searched);
        }

        usages.Add(new CacheUsage(type.Name, hit.Id, ReferenceField.Normalize(field), cached.Text, CacheUsageKind.Value));
        if (TakesReference(renderer, entry))
        {
            return References(entry, type, hit, field, cached, renderer, holds, usages, searched);
        }

        return cached.Node.DeepClone();
    }

    /// <summary>Whether the entry's variable is a relationship, or a list of them: what it takes is an OSDU record id.</summary>
    private static bool TakesReference(MappingRenderer renderer, MappingEntry entry)
        => renderer.Schema.Resolve(entry.Target.SchemaPath) is { } property
            && (property.IsRelationship || property.Items?["x-osdu-relationship"] is JsonArray);

    /// <summary>
    /// A cached field written to a relationship: OSDU's own translations cache the id of the record a value stands for
    /// (<c>ExternalUnitOfMeasure.UnitOfMeasureID</c>), and the mapping writes it as the reference, with the colon that
    /// separates a version added where the cached id leaves it out. Where the cache holds records of the entity type an
    /// id names, the record it names is one of them, and it is recorded among the render's dependencies, so a version
    /// that drops it reaches this record.
    /// </summary>
    /// <remarks>
    /// A value that is not an OSDU record id, or one naming a record the cache holds that type of and not that record,
    /// holds the record whatever the entry's required flag says: writing it would put a reference to nothing into OSDU.
    /// The gate refuses a mapping whose cached field holds such values; this holds a render that meets one anyway.
    /// </remarks>
    private static object? References(
        MappingEntry entry, ReferenceType type, ReferenceItem hit, string field, ReferenceValue cached, MappingRenderer renderer, List<string> holds, List<CacheUsage> usages, RenderTrail searched)
    {
        var path = entry.Target.Text;
        var version = CacheLabel(renderer.Context);
        var written = new List<JsonNode?>();
        foreach (var node in cached.Node is JsonArray set ? set.ToList() : [cached.Node])
        {
            var text = node is JsonValue value && value.TryGetValue<string>(out var held) ? held.Trim() : null;
            if (CachedReferences.Parse(text) is not { } reference)
            {
                holds.Add(
                    $"{path}: {type.Name} '{hit.Id}' holds {Clip(node?.ToJsonString() ?? "null")} at '{field}' in {version}, which is not an OSDU record id, and {path} takes a reference to a record");
                return null;
            }

            var holding = CachedReferences.Holding(renderer.References, reference.EntityType);
            if (holding.Count > 0)
            {
                if (CachedReferences.Find(holding, reference) is not { } found)
                {
                    // The record is held. The render notes the id it looked for in every type that would hold the record, so a
                    // version that brings the record in plans the held record again, as it does for an id a modifier built.
                    foreach (var holder in holding)
                    {
                        usages.Add(new CacheUsage(holder.Name, reference.Id, "id", CachedReferences.Written(text!), CacheUsageKind.Missing));
                    }

                    var unheld =
                        $"{path}: {type.Name} '{hit.Id}' names {reference.Id} at '{field}', and {version} holds no such {reference.EntityType} record in {string.Join(", ", holding.Select(t => t.Name))}, so the reference would point at nothing";
                    searched.Miss(new RenderMiss
                    {
                        Kind = RenderMissKind.IdNotHeld,
                        Reason = unheld,
                        Types = holding.Select(t => t.Name).ToList(),
                        EntityType = reference.EntityType,
                        Tries = [new RenderMissTry("id", null, reference.Id)],
                        Candidates = [hit.Id],
                    });
                    holds.Add(unheld);
                    return null;
                }

                usages.Add(new CacheUsage(found.Type.Name, found.Item.Id, "id", found.Item.Id, CacheUsageKind.Match));
            }

            written.Add(JsonValue.Create(CachedReferences.Written(text!)));
        }

        return cached.Node is JsonArray ? new JsonArray(written.ToArray()) : written[0];
    }

    /// <summary>
    /// The record ids an OSDU id written in a value may name, in the order they are tried: as a relationship parses it (a
    /// version after the code dropped), as a code holding colons of its own reads it
    /// (<c>dev:reference-data--CoordinateReferenceSystem:Projected:EPSG::23031:</c>), and as written, without the separator a
    /// reference to the latest version ends in. Never empty for a value <see cref="OsduId"/> matches.
    /// </summary>
    private static IEnumerable<string> RecordIds(string id)
    {
        var trimmed = id.Trim();
        return new[] { CachedReferences.Parse(trimmed)?.Id, CachedReferences.Named(trimmed)?.Id, trimmed.TrimEnd(':') }
            .OfType<string>()
            .Where(candidate => candidate.Length > 0)
            .Distinct(StringComparer.Ordinal);
    }
}
