using System.Text.Encodings.Web;
using System.Text.Json;

namespace SqlFlow.Delivery.Snapshots;

/// <summary>How a render depended on one cached value.</summary>
public enum CacheUsageKind
{
    /// <summary>The value the source was matched against: if it disappears, the record stops resolving.</summary>
    Match,

    /// <summary>A value read out of the cached record and written into the document: if it changes, the document changes.</summary>
    Value,

    /// <summary>
    /// A path read out of the cached record that held no value, so the document was built without one: a dictionary entry
    /// replacing a spelling with no value, say. Its value is empty. If the path gains a value, the document changes.
    /// </summary>
    Empty,

    /// <summary>
    /// A key looked up in a lookup table that listed no row under it, so the document was built without what a row would
    /// have given: a spelling a dictionary does not list yet. The item is the key as <see cref="CacheUsage.ListingKey"/>
    /// folds it, the path the field a row would have given, and the value the key as it was looked up. If the table
    /// comes to list the key, the document changes.
    /// </summary>
    Unlisted,

    /// <summary>
    /// An id a node built and wrote although the cache held records of its entity type and not this one, because the node
    /// lets an unverified reference go out (<c>$unverified</c>). The item is the record id, the path <c>id</c> and the value
    /// the id as written. If a later version holds the record, the reference is verified, and the record is built again.
    /// </summary>
    Unverified,

    /// <summary>
    /// The rows a <c>$findAll</c> found by one key: every record of the type whose field holds the key, whatever case either
    /// is written in. The item is the key as <see cref="CacheUsage.ListingKey"/> folds it, the path the field compared, and
    /// the value the ids of the rows found, in ordinal order and joined by <see cref="CacheUsage.ListedSeparator"/>, empty
    /// when none was. It is recorded whether or not a row was found, so a later version that lists another row under the
    /// key, drops one, or lists the first, reaches every record built without it.
    /// </summary>
    Listed,

    /// <summary>
    /// An id a node built, a cached field gave, or a value already was, naming a record the cache did not hold although it
    /// held records of its entity type: the record was held, or built without the property where the node is optional
    /// (osdu/docs/reference/concepts/partition-cache.md, A record held for a reference waits for it). The item is the record
    /// id, the path <c>id</c> and the value the id as given. When a later version holds the record, by a refresh or a
    /// pipeline's cache step, a held record is planned again and built against it, and a delivered one is tagged.
    /// </summary>
    Missing,

    /// <summary>
    /// The value the source was matched against by a node that keeps case (<c>$caseSensitive: true</c>,
    /// osdu/docs/reference/flow/mapping-lookups.md, How a value is matched): a <see cref="Match"/> that holds only while the
    /// record holds the value as written, so a later version that changes no more than its case stops the record being the
    /// one the node finds, as a version removing the value does.
    /// </summary>
    ExactMatch,

    /// <summary>
    /// What the entries of a list a record holds name for one alias, as a <c>$redirect</c> read from an entry chose among them
    /// (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md): the item is the record, the path the list, the fields an
    /// entry is chosen by and the fields it names the alias to use at (<see cref="EntryQuestion.Path"/>), and the value the
    /// alias asked for with what the entries meeting it name, none when no entry does (<see cref="EntryQuestion.ValueText"/>).
    /// If a later version gives the record an entry for the alias, changes what it names, or removes it, the record is built
    /// again; an entry for any other alias changes nothing.
    /// </summary>
    Entry,
}

/// <summary>
/// One dependency of a rendered record on the cache: which cached record it used, which path it read, and what
/// that path held at the time. Recorded per delivered record so a later cache version can say exactly which
/// records its changes touch, without re-rendering the estate and without guessing
/// (osdu/docs/reference/concepts/partition-cache.md, From a cache change to OSDU).
/// </summary>
public sealed record CacheUsage(string TypeName, string ItemId, string Path, string Value, CacheUsageKind Kind)
{
    /// <summary>The value truncated for a ledger column and for display; the hash covers the whole of it.</summary>
    public const int MaxValueLength = 400;

    public string Display => Value.Length <= MaxValueLength ? Value : Value[..MaxValueLength];

    public string ValueHash => Hashing.ContentHash.Of(Value);

    /// <summary>
    /// A key as an <see cref="CacheUsageKind.Unlisted"/> usage holds it: without case, since a table matches a key without
    /// case when only one row answers, so a row added under any spelling of it may be the one a later render finds.
    /// </summary>
    public static string ListingKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.Trim().ToUpperInvariant();
    }

    /// <summary>What separates the ids a <see cref="CacheUsageKind.Listed"/> usage holds.</summary>
    public const string ListedSeparator = ", ";

    /// <summary>
    /// The usage a <c>$findAll</c> records for one key: the rows it found under <paramref name="field"/>, by id in ordinal
    /// order, however many (none included).
    /// </summary>
    public static CacheUsage Listing(string typeName, string field, string key, IEnumerable<string> ids)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(ids);
        return new CacheUsage(typeName, ListingKey(key), field, ListedIds(ids), CacheUsageKind.Listed);
    }

    /// <summary>The ids a listing holds, as <see cref="Listing"/> writes them: distinct, in ordinal order, joined.</summary>
    public static string ListedIds(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return string.Join(ListedSeparator, ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    /// <summary>The longest item id the ledger keeps whole (<c>osdu.CacheSetValue.ItemId</c>).</summary>
    public const int MaxItemIdLength = 512;

    /// <summary>The longest path the ledger keeps whole (<c>osdu.CacheSetValue.Path</c>).</summary>
    public const int MaxPathLength = 400;

    /// <summary>
    /// What the item id of a composite miss starts with. A listing key is trimmed and an OSDU record id holds no space, so
    /// no other item id starts with one, and the ledger finds a type's composite misses by this prefix alone.
    /// </summary>
    public const string CompositeMarker = " ";

    /// <summary>Follows <see cref="CompositeMarker"/> in the key of a miss whose node also folded punctuation and spacing away.</summary>
    private const string FoldedMarker = "~";

    /// <summary>
    /// Follows <see cref="CompositeMarker"/> in the key of a miss whose node kept case (<c>$caseSensitive: true</c>), so a
    /// later version is asked for the values as they were written. A node never both folds and keeps case.
    /// </summary>
    private const string ExactMarker = "=";

    /// <summary>What joins the fields of a composite miss in its path: field names hold no space, so the path splits back exactly.</summary>
    public const string CompositeFieldSeparator = " and ";

    private static readonly JsonSerializerOptions CompositeJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The usage a findBy line of several comparisons (<c>Well = well_name and Mnemonic = curve_mnemonic</c>) records when no
    /// row met them all: an <see cref="CacheUsageKind.Unlisted"/> usage whose item is <see cref="CompositeKey"/> of the values,
    /// whose path is the fields joined by <see cref="CompositeFieldSeparator"/>, and whose value is the values as they were
    /// looked up, as a JSON array. A later version of the type is asked for the same values together, so only a row meeting
    /// every comparison reaches the record, whichever of its values another row shares. Null when the key or the path would
    /// not fit the ledger's columns whole: a miss that could not be asked for again is not noted, as a key longer than any a
    /// table can hold is not.
    /// <para>
    /// A line of one comparison is noted so too when its node folds punctuation and spacing away
    /// (<paramref name="ignoreSeparators"/>): what a record finds by the folded value cannot be told from the value's own
    /// key, so every such miss of a type is asked again whenever the type changes, as a composite miss is. And when its node
    /// keeps case (<paramref name="caseSensitive"/>): the value's key folds case away, and a record holding the value in
    /// another case is no answer to it, so it is asked again as it was written rather than by its key.
    /// </para>
    /// </summary>
    public static CacheUsage? CompositeMiss(string typeName, IReadOnlyList<(string Field, string Value)> comparisons, bool ignoreSeparators, bool caseSensitive = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
        ArgumentNullException.ThrowIfNull(comparisons);
        if (ignoreSeparators && caseSensitive)
        {
            throw new ArgumentException("A node that folds punctuation and spacing away folds case away with them, so it never keeps case.", nameof(caseSensitive));
        }

        if (comparisons.Count == 0 || (comparisons.Count == 1 && !ignoreSeparators && !caseSensitive))
        {
            throw new ArgumentException(
                "A composite miss compares at least two fields, or one its node folds separators away for or keeps case for; one compared otherwise is noted as the field and value it compared.",
                nameof(comparisons));
        }

        var key = CompositeKey(comparisons.Select(c => c.Value).ToList(), ignoreSeparators, caseSensitive);
        var path = string.Join(CompositeFieldSeparator, comparisons.Select(c => ReferenceField.Normalize(c.Field)));
        if (key.Length > MaxItemIdLength || path.Length > MaxPathLength)
        {
            return null;
        }

        return new CacheUsage(typeName, key, path, JsonSerializer.Serialize(comparisons.Select(c => c.Value.Trim()).ToArray(), CompositeJson), CacheUsageKind.Unlisted);
    }

    /// <summary>
    /// The usage a findBy line records for values the record it found holds together, in one item of a value it caches whole
    /// (<c>NameAlias.AliasName = 'GR' and NameAlias.AliasNameTypeID = 'LFP_STAT_LFP_Interpreted'</c>, osdu/docs/reference/flow/mapping-lookups-composite.md):
    /// a <paramref name="kind"/> usage (<see cref="CacheUsageKind.Match"/>, or <see cref="CacheUsageKind.ExactMatch"/> for a node
    /// that keeps case) of the record, whose path is the fields joined by <see cref="CompositeFieldSeparator"/> and whose value
    /// is the values as a JSON array. A later version is asked whether the record still holds them together
    /// (<see cref="ReferenceType.HoldsTogether"/>), so one that keeps every value apart from the others stops it being the
    /// record the line finds, as one dropping a value does. Null when the path or the values would not fit the ledger's
    /// columns whole: the caller then notes each value on its own, which a version dropping one still reaches.
    /// </summary>
    public static CacheUsage? Together(string typeName, string itemId, IReadOnlyList<(string Field, string Value)> comparisons, CacheUsageKind kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        ArgumentNullException.ThrowIfNull(comparisons);
        if (kind is not (CacheUsageKind.Match or CacheUsageKind.ExactMatch))
        {
            throw new ArgumentException("Values found together are noted as the match that found the record.", nameof(kind));
        }

        if (comparisons.Count < 2)
        {
            throw new ArgumentException("Values found together are at least two; one is noted as the field and value it matched.", nameof(comparisons));
        }

        var path = string.Join(CompositeFieldSeparator, comparisons.Select(c => ReferenceField.Normalize(c.Field)));
        var value = JsonSerializer.Serialize(comparisons.Select(c => c.Value.Trim()).ToArray(), CompositeJson);
        return path.Length > MaxPathLength || value.Length > MaxValueLength ? null : new CacheUsage(typeName, itemId, path, value, kind);
    }

    /// <summary>
    /// What a usage of values found together (<see cref="Together"/>) compared, each field with its value, or null for a
    /// usage of one field, or one whose parts no longer agree.
    /// </summary>
    public static IReadOnlyList<(string Field, string Value)>? FoundTogether(string path, string? valueText)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.Contains(CompositeFieldSeparator, StringComparison.Ordinal))
        {
            return null;
        }

        var fields = path.Split(CompositeFieldSeparator);
        return fields.All(f => !string.IsNullOrWhiteSpace(f)) && Values(valueText, fields.Length) is { } values
            ? fields.Zip(values, (field, value) => (field, value)).ToList()
            : null;
    }

    /// <summary>
    /// The item a composite miss is kept under: <see cref="CompositeMarker"/>, <c>~</c> when the node folded punctuation and
    /// spacing away or <c>=</c> when it kept case, and the values as <see cref="ListingKey"/> folds them, as a JSON array, so
    /// two lines looking up the same values in any case are one dependency. What a node that kept case looked up is told
    /// apart by the values themselves, which the usage keeps as written.
    /// </summary>
    public static string CompositeKey(IReadOnlyList<string> values, bool ignoreSeparators, bool caseSensitive = false)
    {
        ArgumentNullException.ThrowIfNull(values);
        var marker = caseSensitive ? ExactMarker : ignoreSeparators ? FoldedMarker : string.Empty;
        return CompositeMarker + marker + JsonSerializer.Serialize(values.Select(ListingKey).ToArray(), CompositeJson);
    }

    /// <summary>True when <paramref name="itemId"/> is the item of a composite miss (<see cref="CompositeMiss"/>).</summary>
    public static bool IsComposite(string itemId)
    {
        ArgumentNullException.ThrowIfNull(itemId);
        return itemId.StartsWith(CompositeMarker, StringComparison.Ordinal);
    }

    /// <summary>
    /// What a stored composite miss compared: each field with the value looked up, and whether the node folded punctuation
    /// and spacing away or kept case. The values are read from <paramref name="valueText"/> when the ledger kept it whole,
    /// else from the key, folded as it keeps them, which a version is asked for ignoring case just the same: a node that kept
    /// case is then asked ignoring it, which finds every record it could have found and more, never fewer. Null for an item
    /// that is not a composite miss, or one whose parts no longer agree (a key cut short).
    /// </summary>
    public static CompositeLookup? Composite(string itemId, string path, string valueText)
    {
        ArgumentNullException.ThrowIfNull(itemId);
        ArgumentNullException.ThrowIfNull(path);
        if (!IsComposite(itemId))
        {
            return null;
        }

        var keyed = itemId[CompositeMarker.Length..];
        var folds = keyed.StartsWith(FoldedMarker, StringComparison.Ordinal);
        var exact = keyed.StartsWith(ExactMarker, StringComparison.Ordinal);
        var fields = path.Split(CompositeFieldSeparator);
        if (fields.Any(string.IsNullOrWhiteSpace))
        {
            return null;
        }

        if (Values(valueText, fields.Length) is { } written)
        {
            return new CompositeLookup(fields.Zip(written, (field, value) => (field, value)).ToList(), folds, exact);
        }

        return Values(keyed[(folds ? FoldedMarker.Length : exact ? ExactMarker.Length : 0)..], fields.Length) is { } folded
            ? new CompositeLookup(fields.Zip(folded, (field, value) => (field, value)).ToList(), folds)
            : null;
    }

    /// <summary>
    /// A composite miss as a sentence part, each field with the value looked up (<c>Well = 'A-12' and Mnemonic = 'GR'</c>),
    /// or null when <paramref name="path"/> and <paramref name="valueText"/> are not one.
    /// </summary>
    public static string? CompositeText(string path, string? valueText)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.Contains(CompositeFieldSeparator, StringComparison.Ordinal) || valueText is null)
        {
            return null;
        }

        var fields = path.Split(CompositeFieldSeparator);
        return Values(valueText, fields.Length) is { } values
            ? string.Join(CompositeFieldSeparator, fields.Zip(values, (field, value) => $"{field} = '{value}'"))
            : null;
    }

    /// <summary>
    /// The items a composite miss of the fields <paramref name="path"/> joins and the values <paramref name="valueText"/>
    /// holds is kept under, by a node that folds separators, by one that keeps case and by one that does neither: what a
    /// change listing those values answers. A miss of one field is one only a node that folds separators or keeps case notes,
    /// and its values are a JSON list of one. None when the two are not a composite miss's.
    /// </summary>
    public static IReadOnlyList<string> CompositeKeys(string path, string? valueText)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Values(valueText, path.Split(CompositeFieldSeparator).Length) is not { } values)
        {
            return [];
        }

        return
        [
            CompositeKey(values, ignoreSeparators: false),
            CompositeKey(values, ignoreSeparators: true),
            CompositeKey(values, ignoreSeparators: false, caseSensitive: true),
        ];
    }

    /// <summary>The values a JSON array of <paramref name="count"/> texts holds, or null when the text is not one.</summary>
    private static IReadOnlyList<string>? Values(string? json, int count)
    {
        if (string.IsNullOrEmpty(json) || json[0] != '[')
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json, CompositeJson) is { } values && values.Length == count && values.All(v => !string.IsNullOrWhiteSpace(v))
                ? values
                : null;
        }
        catch (JsonException)
        {
            // A value the ledger cut short at its column's length: the caller reads the values from the key instead.
            return null;
        }
    }
}

/// <summary>
/// What a composite miss compared (<see cref="CacheUsage.Composite"/>): each field with its value, whether it folded
/// separators, and whether it kept case.
/// </summary>
public sealed record CompositeLookup(IReadOnlyList<(string Field, string Value)> Comparisons, bool IgnoreSeparators, bool CaseSensitive = false);
