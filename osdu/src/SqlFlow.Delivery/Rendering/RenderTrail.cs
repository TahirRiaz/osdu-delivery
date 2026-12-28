using System.Text.Json.Nodes;
using SqlFlow.Delivery.Model;

namespace SqlFlow.Delivery.Rendering;

/// <summary>
/// What one render met on its way: the questions it asked of the platform that the run could not answer yet, the answers
/// it used, the parent it read, the children it looked for, which alternative each <c>$coalesce</c> node took its value
/// from, and what each node looked for and did not find. It belongs to one render, never to the renderer, which the plan's
/// parallel workers share.
/// </summary>
internal sealed class RenderTrail
{
    private List<PlatformQuestion>? _unanswered;
    private List<SearchUsage>? _used;
    private List<ChildUsage>? _children;
    private Dictionary<(string Target, int Alternative), CoalesceChoice>? _chosen;
    private List<RenderMiss>? _misses;
    private List<string>? _missing;
    private List<RedirectedValue>? _redirected;

    /// <summary>
    /// Where what the mapping's assertions find of this record is collected (osdu/docs/reference/flow/mapping-assertions.md),
    /// or null when the mapping states none or the evaluation is a second look that records nothing (why a node is empty).
    /// </summary>
    public Validation.AssertionLog? Assertions { get; init; }

    /// <summary>
    /// For a fragment's render (osdu/docs/reference/flow/enrich.md): the record it adds to, as the flow's own mapping and the
    /// steps of <c>enrich:</c> before it left it, which its <c>$base</c> nodes read. Null for the render of a whole record.
    /// </summary>
    public JsonObject? Base { get; init; }

    /// <summary>
    /// The ids the record's <c>$link</c> nodes write (osdu/docs/reference/flow/enrich-records.md): those of the datasets its
    /// mapping's enrichments register for it. Null for a render with no enrichments to link, whose <c>$link</c> nodes give
    /// nothing.
    /// </summary>
    public EnrichLinks? Links { get; init; }

    /// <summary>The id of the record being rendered, once its key made one: what the ids <see cref="Links"/> gives are made from.</summary>
    public string? OwnerId { get; set; }

    /// <summary>
    /// Which row of its child dataset the node being evaluated reads, counting from zero, while the items of a repeated array
    /// are evaluated; null for the dataset's own row. An incoming assertion names the row it judged by it.
    /// </summary>
    public int? Item { get; set; }

    /// <summary>The questions to ask before the row is rendered again, each once, in the order the render met them.</summary>
    public IReadOnlyList<PlatformQuestion> Unanswered => _unanswered ?? (IReadOnlyList<PlatformQuestion>)[];

    /// <summary>The record's parent as the render read it (osdu/docs/reference/flow/mapping-parent.md); null when it read none.</summary>
    public ParentUsage? Parent { get; private set; }

    /// <summary>The record's children as the render looked for them (osdu/docs/reference/flow/mapping-child.md), each once, in the order it met them.</summary>
    public IReadOnlyList<ChildUsage> Children => _children ?? (IReadOnlyList<ChildUsage>)[];

    /// <summary>The answers the render consulted, each once, in the order it consulted them.</summary>
    public IReadOnlyList<SearchUsage> Used => _used ?? (IReadOnlyList<SearchUsage>)[];

    /// <summary>
    /// The alternative each <c>$coalesce</c> node took its value from, once per node and alternative, in the order the
    /// render met them, with how many values it gave: an item of a repeated array counts once each.
    /// </summary>
    public IReadOnlyList<CoalesceChoice> Chosen => _chosen is null ? [] : [.. _chosen.Values];

    /// <summary>
    /// Whether the render notes what each node looked for and did not find (<see cref="Misses"/>): an inspection does, which a
    /// check explains its findings from. A delivery's render does not, so a value it leaves out costs it nothing more.
    /// </summary>
    public bool NotesMisses { get; init; }

    /// <summary>
    /// What each node looked for and did not find, in the order the render met them, whether the node then held the record or
    /// left its variable out: what an inspection says a variable came to nothing for. Empty unless <see cref="NotesMisses"/>.
    /// </summary>
    public IReadOnlyList<RenderMiss> Misses => _misses ?? (IReadOnlyList<RenderMiss>)[];

    /// <summary>
    /// The values the record goes without that nodes marked <c>$restrictWhenMissing</c> should give
    /// (osdu/docs/reference/flow/mapping-restricted-access.md), each said once as a hold would say it without its required clause
    /// (<c>osdu.tags['dra.securityClassification']: dataset.Lra_securityClassification is empty</c>), in the order the render met
    /// them: the record goes out under its mapping's restricted access while any is missing. Empty for a record that has them all.
    /// </summary>
    public IReadOnlyList<string> Missing => _missing ?? (IReadOnlyList<string>)[];

    /// <summary>
    /// How many times a node marked <c>$restrictWhenMissing</c> gave no value, however many said the same reason: what tells an
    /// inspection that the entry it just evaluated restricted the record, item by item.
    /// </summary>
    public int Restrictions { get; private set; }

    /// <summary>Notes a value a node marked <c>$restrictWhenMissing</c> should give and does not; the same reason is said once.</summary>
    public void Restrict(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Restrictions++;
        _missing ??= [];
        if (!_missing.Contains(reason, StringComparer.Ordinal))
        {
            _missing.Add(reason);
        }
    }

    /// <summary>
    /// How many values <c>$alsoSet</c> nodes gave the item in hand and the item has not taken yet: what a <c>$coalesce</c> node
    /// goes back to when an alternative that followed an entry gives no value itself.
    /// </summary>
    public int Redirected => _redirected?.Count ?? 0;

    /// <summary>Notes what a node's <c>$alsoSet</c> gives another property of the item in hand.</summary>
    public void Set(RedirectedValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        (_redirected ??= []).Add(value);
    }

    /// <summary>Drops what was given since <see cref="Redirected"/> was <paramref name="count"/>: the alternative that gave it is not the one the node took.</summary>
    public void ForgetRedirected(int count)
    {
        if (_redirected is { } given && given.Count > count)
        {
            given.RemoveRange(count, given.Count - count);
        }
    }

    /// <summary>What <c>$alsoSet</c> nodes gave the item in hand, handed over once: the next item starts with nothing.</summary>
    public IReadOnlyList<RedirectedValue> TakeRedirected()
    {
        if (_redirected is not { Count: > 0 } given)
        {
            return [];
        }

        _redirected = null;
        return given;
    }

    /// <summary>Notes that a node looked for something and did not find it, when the render notes misses.</summary>
    public void Miss(RenderMiss miss)
    {
        ArgumentNullException.ThrowIfNull(miss);
        if (!NotesMisses)
        {
            return;
        }

        _misses ??= [];
        _misses.Add(miss);
    }

    public void Ask(PlatformQuestion question)
    {
        _unanswered ??= [];
        if (!_unanswered.Contains(question))
        {
            _unanswered.Add(question);
        }
    }

    public void Use(SearchQuestion question, SearchAnswer answer)
    {
        var usage = new SearchUsage(question.Kind, question.Field, question.Value, question.Query, answer.Outcome, answer.Id);
        _used ??= [];
        if (!_used.Contains(usage))
        {
            _used.Add(usage);
        }
    }

    /// <summary>Notes the parent <paramref name="question"/> asked for as <paramref name="answer"/> gives it.</summary>
    public void Read(ParentQuestion question, ParentAnswer answer)
        => Parent ??= new ParentUsage(question.Id, question.Kind, answer.Found, answer.Version);

    /// <summary>Notes the child <paramref name="question"/> looked for as <paramref name="answer"/> gives it.</summary>
    public void Link(ChildQuestion question, ChildAnswer answer)
    {
        var usage = new ChildUsage(question.Id, question.Kind, answer.Found, answer.Version);
        _children ??= [];
        if (!_children.Contains(usage))
        {
            _children.Add(usage);
        }
    }

    /// <summary>Notes that the node filling <paramref name="target"/> took its value from its alternative number <paramref name="alternative"/>.</summary>
    public void Choose(string target, int alternative, int of, string origin, bool unverified)
    {
        _chosen ??= [];
        var key = (target, alternative);
        _chosen[key] = _chosen.TryGetValue(key, out var seen)
            ? seen with { Values = seen.Values + 1, Unverified = seen.Unverified || unverified }
            : new CoalesceChoice(target, alternative, of, origin, 1, unverified);
    }
}
