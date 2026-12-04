using SqlFlow.Delivery.Planning;

namespace SqlFlow.Delivery.Protocols;

/// <summary>What a content check made of one record (osdu/docs/reference/concepts/content-verification.md).</summary>
public enum ContentCheckOutcome
{
    /// <summary>The target holds what the record's last delivery sent: its document and the content beside it.</summary>
    Same,

    /// <summary>The target holds the record at the version the ledger knows, but not what was sent.</summary>
    Differs,

    /// <summary>The content was not compared, for the reason the check gives.</summary>
    NotChecked,
}

/// <summary>
/// One record a content check reads back: the id and version the target holds it under, the record's target state (the
/// digests its delivery recorded of the content it sent, and the ids the target gave), and the paths of the document the
/// ledger keeps of its last delivery, each with a hash of its value and never the value.
/// </summary>
public sealed record ContentCheckRequest(
    string TargetId,
    long? ExpectedVersion,
    IReadOnlyDictionary<string, string>? TargetState,
    RenderPaths? Delivered);

/// <summary>
/// What a content check found: <see cref="ContentCheckOutcome.Same"/>, the differences (each a path of the document or a
/// part of the content, never a value), or why nothing was compared. <see cref="Checked"/> names what was compared, so a
/// match says what it covers.
/// </summary>
public sealed record ContentCheck(ContentCheckOutcome Outcome, IReadOnlyList<string> Differences, IReadOnlyList<string> Checked, string? Reason)
{
    /// <summary>The most differences a check keeps; the rest are counted.</summary>
    public const int MaxDifferences = 20;

    /// <summary>Everything compared, and what held as sent: <paramref name="checkedParts"/> names each part.</summary>
    public static ContentCheck Same(IReadOnlyList<string> checkedParts)
    {
        ArgumentNullException.ThrowIfNull(checkedParts);
        return new ContentCheck(ContentCheckOutcome.Same, [], checkedParts, null);
    }

    /// <summary>
    /// What the target holds differs from what was sent, as <paramref name="differences"/> says. A part that could not be
    /// compared (<paramref name="notCompared"/>) is kept as a reason beside the differences found elsewhere.
    /// </summary>
    public static ContentCheck Differs(IReadOnlyList<string> differences, IReadOnlyList<string> checkedParts, string? notCompared = null)
    {
        ArgumentNullException.ThrowIfNull(differences);
        ArgumentNullException.ThrowIfNull(checkedParts);
        if (differences.Count == 0)
        {
            throw new ArgumentException("A content check that differs names at least one difference.", nameof(differences));
        }

        var kept = differences.Count <= MaxDifferences
            ? differences
            : [.. differences.Take(MaxDifferences), $"and {differences.Count - MaxDifferences} more difference(s)"];
        return new ContentCheck(ContentCheckOutcome.Differs, kept, checkedParts, notCompared);
    }

    /// <summary>Nothing was compared, for <paramref name="reason"/>.</summary>
    public static ContentCheck NotCheckedBecause(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new ContentCheck(ContentCheckOutcome.NotChecked, [], [], reason);
    }

    /// <summary>
    /// The result of parts checked one by one: the differences of every part that was compared, the parts compared, and the
    /// reasons a part was not; <see cref="ContentCheckOutcome.NotChecked"/> only when no part was compared.
    /// </summary>
    public static ContentCheck Of(IEnumerable<ContentPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var all = parts.ToList();
        var compared = all.Where(p => p.Reason is null).ToList();
        var reasons = all.Where(p => p.Reason is not null).Select(p => $"{p.Name}: {p.Reason}").ToList();
        var reason = reasons.Count == 0 ? null : string.Join("; ", reasons);
        if (compared.Count == 0)
        {
            return NotCheckedBecause(reason ?? "the record has nothing the route reads back");
        }

        var names = compared.Select(p => p.Name).ToList();
        var differences = compared.SelectMany(p => p.Differences.Select(d => $"{p.Name}: {d}")).ToList();
        return differences.Count == 0
            ? new ContentCheck(ContentCheckOutcome.Same, [], names, reason)
            : Differs(differences, names, reason);
    }

    /// <summary>This check, with <paramref name="part"/> named as not compared, for <paramref name="reason"/>: what a composed route adds for the part it does not read back.</summary>
    public ContentCheck WithNotCompared(string part, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(part);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var line = $"{part}: {reason}";
        return this with { Reason = Reason is null ? line : $"{Reason}; {line}" };
    }

    /// <summary>One line for the ledger and a log: what differs, or what was compared, and what was not and why.</summary>
    public string Describe()
    {
        var line = Outcome switch
        {
            ContentCheckOutcome.Same => $"content as sent ({string.Join(", ", Checked)})",
            ContentCheckOutcome.Differs => $"content differs from what was sent: {string.Join("; ", Differences)}",
            _ => $"content not checked: {Reason}",
        };
        return Outcome != ContentCheckOutcome.NotChecked && Reason is not null ? $"{line}; not compared: {Reason}" : line;
    }
}

/// <summary>
/// One part of a record a content check compares (its document, its bulk data, an object, a table): the differences found,
/// or why it was not compared.
/// </summary>
public sealed record ContentPart(string Name, IReadOnlyList<string> Differences, string? Reason)
{
    /// <summary>A part compared, with what differs (nothing when it holds as sent).</summary>
    public static ContentPart Compared(string name, IReadOnlyList<string> differences) => new(name, differences, null);

    /// <summary>A part not compared, for <paramref name="reason"/>.</summary>
    public static ContentPart NotCompared(string name, string reason) => new(name, [], reason);
}
