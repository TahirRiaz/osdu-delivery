using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using SqlFlow.Delivery.Engine.Search;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Search;

namespace SqlFlow.Delivery.Engine.Dimensions;

/// <summary>What a build read of its dimension's elements, the objects staged: how many, the values cut and left out, and the pages and ranges it read.</summary>
internal sealed record ElementRead(long Elements, int Cut, int TooLong, int Pages, int Ranges)
{
    /// <summary>For a dimension that reads its records whole, the records storage did not return, read as the search index holds them.</summary>
    public long Unfetched { get; init; }

    /// <summary>For each element field read out of a dataset, how many elements its lookup found no item for.</summary>
    public IReadOnlyDictionary<string, long> NotFound { get; init; } = new Dictionary<string, long>(StringComparer.Ordinal);

    /// <summary>
    /// What the read has to say, a line each, once the build knows how many of its <paramref name="keys"/> keys the objects
    /// staged belong to (<paramref name="holding"/>).
    /// </summary>
    public IReadOnlyList<string> Notes(string path, long holding, long keys)
    {
        var notes = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture,
                $"{Elements} object(s) at {path} read for {holding} of {keys} key(s); a key whose records hold none is one row with no element."),
        };
        if (Cut > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{Cut} element value(s) were longer than the {DimensionSpec.MaxElementValueLength} characters a dimension keeps of a field and were cut."));
        }

        if (TooLong > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{TooLong} element value(s) kept as a key or an id were longer than the {DimensionSpec.MaxElementValueLength} characters a dimension keeps of a field, and are left out rather than cut, since a key cut joins to nothing."));
        }

        foreach (var (field, count) in NotFound.Where(n => n.Value > 0).OrderBy(n => n.Key, StringComparer.Ordinal))
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{count} element(s) have no {field}, since its lookup found no item to read; each row says why."));
        }

        if (Unfetched > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{Unfetched} record(s) the search found were not returned by storage (deleted since they were indexed, or not readable with the flow's credentials), so their elements were read as the search index holds them, and their lookups found nothing the index leaves out."));
        }

        return notes;
    }
}

/// <summary>
/// Reads the objects of a dimension's nested array (<see cref="DimensionElementsSpec"/>): one pass over the dimension's
/// records through the search cursor, each record's key and objects read together, every field of an object kept as the
/// field keeps it, and a page's records staged together (<see cref="DimensionStage"/>), a key's objects as one row. The pass
/// is cut into ranges of the dimension's keys read side by side, as a collected attribute's pass is
/// (<see cref="DimensionScope.Ranges"/>). A dimension reading elements is keyed by its records' ids, so a key's objects are
/// one record's; the build's write numbers them from 1 in the order the record holds them, so the same record gives the same
/// numbers build after build.
/// </summary>
internal sealed class DimensionElementReader(OsduSearch search, ILogger log, int concurrency, StorageRecords? storage = null)
{
    /// <summary>
    /// Reads the elements of the keys of every scope, held at <paramref name="keyField"/>, into <paramref name="stage"/>: each
    /// scope's records found by its own query and cut into its ranges, every range of every scope read side by side.
    /// </summary>
    /// <exception cref="DeliveryException">The records hold more objects than a build reads.</exception>
    public async Task<ElementRead> ReadAsync(DimensionSpec dimension, IReadOnlyList<DimensionScope> scopes, OsduField keyField, DimensionStage stage, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dimension);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(keyField);
        ArgumentNullException.ThrowIfNull(stage);
        var elements = dimension.Elements ?? throw new ArgumentException($"Dimension {dimension.Name} reads no elements.", nameof(dimension));
        var order = DimensionValueText.Order(keyField.Index);
        var work = scopes.SelectMany(scope => scope.Ranges.Select(range => (Scope: scope, Range: range))).ToList();
        var returned = new List<string> { "id", keyField.Path };
        returned.AddRange(elements.ReturnedFields());
        returned = returned.Distinct(StringComparer.Ordinal).ToList();
        var path = elements.Parsed;
        var fieldReaders = elements.Fields.Select(FieldReader.Of).ToList();
        var lookups = elements.Lookups.Select(ElementLookup.Of).ToList();

        long total = 0;
        var cut = 0;
        var tooLong = 0;
        var pages = 0;
        long unfetched = 0;
        var notFound = new System.Collections.Concurrent.ConcurrentDictionary<string, long>(StringComparer.Ordinal);
        await Parallel.ForEachAsync(
            work,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, concurrency), CancellationToken = ct },
            async (item, token) =>
            {
                var (scope, range) = item;
                var own = string.IsNullOrWhiteSpace(scope.Query) || scope.Query.Trim() == "*" ? null : scope.Query.Trim();
                var request = new OsduSearchQuery
                {
                    Kind = dimension.Kind,
                    Query = range.IsWhole ? own : OsduSearch.Within(own, OsduQuery.Range(keyField, range.From, range.To).Text),
                    ReturnedFields = returned,
                };

                await foreach (var page in search.PagesAsync(request, OsduSearch.MaxPage, token).ConfigureAwait(false))
                {
                    var read = new List<StagedElements>();
                    var pageObjects = 0L;
                    var pageCut = 0;
                    var pageTooLong = 0;
                    var whole = storage is null ? null : await WholeAsync(storage, page.Hits, token).ConfigureAwait(false);
                    foreach (var hit in page.Hits)
                    {
                        if (!hit.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.String || idElement.GetString() is not { Length: > 0 })
                        {
                            continue;
                        }

                        var held = DimensionCollector.TextsOf(hit, keyField).Where(key => scope.Holds(key) && range.Contains(key, order)).ToList();
                        if (held.Count == 0)
                        {
                            continue;
                        }

                        // A record read whole is the one the elements are read in; one storage did not return is read as the index holds it.
                        var record = JsonObject.Create(hit)!;
                        if (whole is not null)
                        {
                            if (whole.TryGetValue(idElement.GetString()!, out var fetched))
                            {
                                record = fetched;
                            }
                            else
                            {
                                Interlocked.Increment(ref unfetched);
                            }
                        }

                        var objects = new List<(JsonNode Element, IReadOnlyList<JsonObject> Ancestors)>();
                        Walk(record, path, 0, [], objects, elements.KeepNulls);
                        var fields = new List<IReadOnlyList<KeyValuePair<string, string>>>(objects.Count);
                        var hows = lookups.Count == 0 ? null : new List<IReadOnlyDictionary<string, string>>(objects.Count);
                        foreach (var (element, ancestors) in objects)
                        {
                            // Each lookup an element's fields read is made once for the element, in the record's dataset.
                            var found = new Dictionary<string, DimensionLookupOutcome>(StringComparer.Ordinal);
                            var how = new Dictionary<string, string>(StringComparer.Ordinal);
                            var values = new List<KeyValuePair<string, string>>(fieldReaders.Count);
                            foreach (var field in fieldReaders)
                            {
                                string? kept;
                                bool wasCut;
                                bool over;
                                if (field.Lookup is { } lookupRead)
                                {
                                    if (!found.TryGetValue(lookupRead.Lookup.Name, out var outcome))
                                    {
                                        outcome = lookups.First(l => l.Spec == lookupRead.Lookup).Find(record, element);
                                        found[lookupRead.Lookup.Name] = outcome;
                                    }

                                    (kept, wasCut, over) = field.ReadFound(outcome);
                                    how[field.Name] = kept is null && outcome.Found
                                        ? $"{outcome.How}, and the item holds nothing at {lookupRead.Read}"
                                        : outcome.How;
                                    if (kept is null)
                                    {
                                        notFound.AddOrUpdate(field.Name, 1, (_, n) => n + 1);
                                    }
                                }
                                else
                                {
                                    (kept, wasCut, over) = field.Read(element, ancestors);
                                }

                                pageCut += wasCut ? 1 : 0;
                                pageTooLong += over ? 1 : 0;
                                if (kept is not null)
                                {
                                    values.Add(new KeyValuePair<string, string>(field.Name, kept));
                                }
                            }

                            fields.Add(values);
                            hows?.Add(how);
                        }

                        if (fields.Count > 0)
                        {
                            read.AddRange(held.Select(key => new StagedElements(key, fields) { Hows = hows }));
                            pageObjects += (long)fields.Count * held.Count;
                        }
                    }

                    // The read stops past the most objects a build reads, before it stages them.
                    if (Interlocked.Add(ref total, pageObjects) > DimensionElementsSpec.MaxElements)
                    {
                        throw new DeliveryException(string.Create(CultureInfo.InvariantCulture,
                            $"Dimension {dimension.Name} reads more than {DimensionElementsSpec.MaxElements:N0} objects at {elements.Path}, the most a build reads. Narrow its query, or split it over dimensions with narrower queries."));
                    }

                    Interlocked.Increment(ref pages);
                    Interlocked.Add(ref cut, pageCut);
                    Interlocked.Add(ref tooLong, pageTooLong);
                    await stage.AddElementsAsync(read, token).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);

        log.LogInformation(
            "dimension {Dimension}: {Elements} object(s) at {Path}, read in one pass of {Pages} page(s) over {Ranges} range(s) of keys",
            dimension.Name, total, elements.Path, pages, work.Count);
        return new ElementRead(total, cut, tooLong, pages, work.Count)
        {
            Unfetched = unfetched,
            NotFound = notFound.ToDictionary(n => n.Key, n => n.Value, StringComparer.Ordinal),
        };
    }

    /// <summary>
    /// The records of a page read whole from storage, by id, a hundred a request: what the index leaves out (a dataset in
    /// <c>data.ExtensionProperties</c>) is in them. A record storage leaves unanswered after being asked twice fails the read,
    /// so no element is read short; one it does not hold is missing from the answer, and is read as the index holds it.
    /// </summary>
    private static async Task<Dictionary<string, JsonObject>> WholeAsync(StorageRecords storage, IReadOnlyList<JsonElement> hits, CancellationToken ct)
    {
        var ids = hits.Select(OsduSearch.IdOf).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var whole = new Dictionary<string, JsonObject>(ids.Count, StringComparer.Ordinal);
        foreach (var chunk in ids.Chunk(StorageRecords.Batch))
        {
            var read = await storage.ReadAsync(chunk, attributes: null, ct).ConfigureAwait(false);
            if (read.Unanswered.Count > 0)
            {
                throw new DeliveryException(string.Create(CultureInfo.InvariantCulture,
                    $"Storage did not say whether it holds {read.Unanswered.Count} record(s) whose elements are read whole, asked twice (retryRecords: {string.Join(", ", read.Unanswered.Take(5))}), so their elements could not be read. Build again."));
            }

            foreach (var record in read.Records)
            {
                if (OsduSearch.IdOf(record) is { } id && JsonNode.Parse(record.GetRawText()) is JsonObject parsed)
                {
                    whole[id] = parsed;
                }
            }
        }

        return whole;
    }

    /// <summary>One lookup of the elements, ready to make: the dataset's path and each path its lines compare, parsed.</summary>
    private sealed class ElementLookup
    {
        private readonly DimensionPath _dataset;
        private readonly Dictionary<string, DimensionPath> _values;

        private ElementLookup(DimensionLookupSpec spec)
        {
            Spec = spec;
            _dataset = DimensionPath.Parse(spec.Dataset).Path ?? throw new InvalidOperationException($"'{spec.Dataset}' is not a dataset path.");
            _values = spec.FindBy.SelectMany(l => l.Comparisons).Where(c => c.Path is not null)
                .Select(c => c.Path!).Distinct(StringComparer.Ordinal)
                .ToDictionary(p => p, p => DimensionPath.Parse(p).Path ?? throw new InvalidOperationException($"'{p}' is not a path a lookup compares."), StringComparer.Ordinal);
        }

        public DimensionLookupSpec Spec { get; }

        public static ElementLookup Of(DimensionLookupSpec spec) => new(spec);

        /// <summary>The item of <paramref name="record"/>'s dataset the lookup finds for <paramref name="element"/>.</summary>
        public DimensionLookupOutcome Find(JsonObject record, JsonNode element)
            => DimensionLookups.Find(Spec, _dataset.Nodes(record), c => c.Path is null ? [] : _values[c.Path].Read(c.FromRecord ? record : element));
    }


    /// <summary>
    /// Every element the path reaches, in the order the record holds them, with the objects passed on the way to it (the
    /// record first, the object holding the element's array last): an array on the way stepped into, a filter keeping the
    /// objects it matches, and what the path ends at taken element by element, an object or a plain value. A null where an
    /// element is is no element, unless <paramref name="keepNulls"/> makes it one holding nothing, so every field it reads
    /// in the element is null and those read up the path are not.
    /// </summary>
    internal static void Walk(
        JsonNode? node, DimensionPath path, int at, IReadOnlyList<JsonObject> passed, List<(JsonNode Element, IReadOnlyList<JsonObject> Ancestors)> into,
        bool keepNulls = false)
    {
        switch (node)
        {
            case null:
                if (keepNulls && at == path.Segments.Count && passed.Count > 0)
                {
                    into.Add((new JsonObject(), passed));
                }

                return;
            case JsonArray array:
                foreach (var item in array)
                {
                    Walk(item, path, at, passed, into, keepNulls);
                }

                return;
            case not null when at == path.Segments.Count:
                into.Add((node, passed));
                return;
            case JsonObject obj:
                var segment = path.Segments[at];
                if (!obj.TryGetPropertyValue(segment.Name, out var child) || child is null)
                {
                    return;
                }

                IReadOnlyList<JsonObject> through = [.. passed, obj];
                if (segment.FilterProperty is null)
                {
                    Walk(child, path, at + 1, through, into, keepNulls);
                    return;
                }

                foreach (var item in child is JsonArray items ? items.Select(i => i) : [child])
                {
                    if (segment.Keeps(item))
                    {
                        Walk(item, path, at + 1, through, into, keepNulls);
                    }
                }

                return;
            default:
                return;
        }
    }

    /// <summary>One field of the elements, ready to read: its name, its path parsed, where it is read from, and how it is kept.</summary>
    internal sealed class FieldReader
    {
        private readonly DimensionElementField _field;
        private readonly DimensionPath? _path;

        private FieldReader(DimensionElementField field, DimensionPath? path)
        {
            _field = field;
            _path = path;
        }

        public string Name => _field.Name;

        /// <summary>The lookup the field reads, or null for a field read at a path of the element.</summary>
        public DimensionLookupRead? Lookup => _field.Lookup;

        /// <summary>
        /// The field's value in the item its lookup found (<paramref name="outcome"/>), read at its path there and kept as the
        /// field says; none when the lookup found no item, or the item holds nothing there.
        /// </summary>
        public (string? Value, bool Cut, bool TooLong) ReadFound(DimensionLookupOutcome outcome)
        {
            if (outcome.Item is not { } item || _path is null)
            {
                return (null, false, false);
            }

            var (kept, _, cut, tooLong) = DimensionKeeping.KeepMany(
                DimensionLookups.Read(item, _path), _field.Keep, _field.Many, _field.Decode, DimensionSpec.MaxElementValueLength, _field.Trim);
            return (kept, cut, tooLong);
        }

        /// <summary>The reader of <paramref name="field"/>; the document mapper refuses a path that does not parse.</summary>
        public static FieldReader Of(DimensionElementField field)
            => new(field, field.Path == DimensionElementsSpec.Self
                ? null
                : DimensionPath.Parse(field.Path).Path ?? throw new InvalidOperationException($"'{field.Path}' is not a field path."));

        /// <summary>
        /// The field's value in <paramref name="element"/>, or in the object <see cref="DimensionElementField.Up"/> objects up
        /// its path: the first value it reaches, every one joined, or the greatest, decoded and kept as the field says;
        /// whether it was cut, and whether it was left out for its length.
        /// </summary>
        public (string? Value, bool Cut, bool TooLong) Read(JsonNode element, IReadOnlyList<JsonObject> ancestors)
        {
            var from = _field.Up == 0 ? element : _field.Up <= ancestors.Count ? ancestors[^_field.Up] : null;
            List<string> texts = _path is null
                ? element is JsonValue value && Scalar(value) is { } self ? [self] : []
                : from is null ? [] : _path.Read(from);
            var (kept, _, cut, tooLong) = DimensionKeeping.KeepMany(
                texts, _field.Keep, _field.Many, _field.Decode, DimensionSpec.MaxElementValueLength, _field.Trim);
            return (kept, cut, tooLong);
        }

        private static string? Scalar(JsonValue value)
            => value.TryGetValue<string>(out var text) ? text : value.GetValueKind() is JsonValueKind.Null ? null : value.ToJsonString();
    }
}
