using System.Text.Json.Nodes;
using SqlFlow.Core;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Json;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Templates;
using ContentHash = SqlFlow.Delivery.Hashing.ContentHash;

namespace SqlFlow.Delivery.Rendering;

/// <summary>
/// Renders one record of the incoming dataset into an OSDU record (osdu/docs/reference/flow/mapping.md). The engine
/// writes <c>id</c> from the dataset key and <c>kind</c> from the template, then writes each entry's value at its
/// template variable, taking the type from the template. The output is a pure function of the source record and the
/// <see cref="RenderContext"/>.
/// </summary>
public sealed class MappingRenderer
{
    private readonly MappingDefinition _mapping;
    private readonly SchemaSnapshot _schema;
    private readonly ReferenceSnapshot _references;
    private readonly RenderContext _context;
    private readonly IReadOnlyList<string> _requiredData;
    private readonly ListValues _lists;
    private readonly bool _writesLists;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _listTargets = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<MappingEntry> _recordEntries;
    private readonly IReadOnlyList<(MappingEntry Repeater, IReadOnlyList<MappingEntry> Items)> _repeaters;
    private readonly IReadOnlyList<string>? _owned;
    private readonly ResolvedSearches _searches;
    private readonly IRecordSearch _search;
    private readonly IReadOnlyDictionary<(string Target, string? EntityType), (IdTemplate? Template, string? Problem)> _referenceTemplates;
    private readonly IReadOnlyList<(MappingEntry Entry, NodeAssertion Assertion)> _assertions;

    /// <summary>The paths the mapping reads in its records' parent, as a <see cref="ParentQuestion"/> carries them.</summary>
    private readonly string _parentSections;

    /// <param name="mapping">The mapping rendered.</param>
    /// <param name="schema">The template the mapping pins.</param>
    /// <param name="references">The version of the partition's cache a <c>cache.</c> source reads.</param>
    /// <param name="context">What the render is pinned to, and the mapping's parameters.</param>
    /// <param name="searches">
    /// The mapping's searches resolved against the schemas they pin, which say how each property a <c>search.</c> source
    /// compares is indexed. A mapping that searches nothing needs none; a search source whose property is not resolved
    /// here holds its record rather than guess at a query.
    /// </param>
    /// <param name="search">
    /// Where a <c>search.</c> source is answered. A mapping with no search never consults it, so a render of one may be
    /// given none; a mapping that searches and is given none finds nothing and holds.
    /// </param>
    /// <param name="routeFilled">
    /// The record paths the flow's route fills when it sends a record (<see cref="Validation.RouteFilledPaths"/>): a
    /// property the template requires there is not held as rendered empty, since the route fills it (a dataset's
    /// <c>DatasetProperties</c> on the dataset route). Null when the render is not for a flow's route, which holds a record
    /// to every property the template requires.
    /// </param>
    public MappingRenderer(
        MappingDefinition mapping,
        SchemaSnapshot schema,
        ReferenceSnapshot references,
        RenderContext context,
        ResolvedSearches? searches = null,
        IRecordSearch? search = null,
        IReadOnlySet<string>? routeFilled = null)
        : this(mapping, schema, references, context, requireParameters: true, searches, search, routeFilled)
    {
    }

    private MappingRenderer(
        MappingDefinition mapping,
        SchemaSnapshot schema,
        ReferenceSnapshot references,
        RenderContext context,
        bool requireParameters,
        ResolvedSearches? searches = null,
        IRecordSearch? search = null,
        IReadOnlySet<string>? routeFilled = null)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(context);
        if (!string.Equals(schema.Kind, mapping.Template.Kind, StringComparison.Ordinal) || !string.Equals(schema.Version, mapping.Template.Version, StringComparison.Ordinal))
        {
            throw new FlowValidationException(
                $"{Where(mapping)}: the mapping fills template {mapping.Template}, but it was given template {schema.Kind} version {schema.Version}.");
        }

        _mapping = mapping;
        _searches = searches ?? ResolvedSearches.None;
        _search = search ?? NoRecordSearch.Instance;
        _parentSections = ParentQuestion.SectionsOf(mapping.ParentPaths());
        _schema = schema;
        _references = references;
        _context = context;

        if (requireParameters
            && FlowParameters.ExplainMapping(mapping, context.Parameters).FirstOrDefault(v => v.Origin == Core.Runs.RunValueOrigin.Missing) is { } missing)
        {
            throw new FlowValidationException($"{Where(mapping)}: parameter '{missing.Name}' is required but the flow supplies no value under render.parameters.");
        }

        // A fragment adds paths to a record the flow's own mapping renders whole (osdu/docs/reference/flow/enrich.md): what the
        // schema requires, and the lists a record carries empty, are that record's, so a fragment writes neither. What the
        // flow's route fills when it sends the record is not the render's to give, as the preflight does not ask it of the
        // mapping (MappingCoverage.RequiredIssues).
        _requiredData = mapping.Fragment
            ? []
            : schema.RequiredAt("data").Where(r => routeFilled is null || !routeFilled.Contains(RecordPathNotation.Append("data", r))).ToList();
        // A DSPDM business object row is a row of single values that never reaches Storage: it is given no empty list.
        _writesLists = !DspdmKinds.Is(mapping.Kind) && !mapping.Fragment;
        _lists = new ListValues(schema, recordLists: _writesLists);
        _recordEntries = mapping.Entries.Where(e => !e.IsRepeater && !e.Target.IsRepeated).ToList();
        _assertions = mapping.Assertions().ToList();
        _repeaters = mapping.Entries.Where(e => e.IsRepeater).Select(r => (r, (IReadOnlyList<MappingEntry>)mapping.ItemEntries(r).ToList())).ToList();
        // A ref resolves by the variable its node fills and the entity type it names: every alternative of a $coalesce node
        // that writes one shares the node's variable and is told apart by what it names, and a property of an item of a
        // list of objects fills the variable inside the list's items, whichever item it is in.
        _referenceTemplates = mapping.Entries
            .SelectMany(e => e.ValueNodes)
            .Select(node => (Node: node, Ref: node.Modifiers.LastOrDefault(m => m.Kind == ModifierKind.Ref)))
            .Where(r => r.Ref is not null)
            .DistinctBy(r => (r.Node.Target.Text, r.Ref!.EntityType))
            .ToDictionary(r => (r.Node.Target.Text, r.Ref!.EntityType), r => ResolveReference(r.Node, r.Ref!, schema));

        // A DSPDM business object row lists the attributes its mapping fills, which are the ones a save may clear.
        _owned = DspdmKinds.Is(mapping.Kind)
            ? mapping.Entries
                .Where(e => e.Target.Segments.Count >= 2 && e.Target.Segments[0].Name == "data")
                .Select(e => e.Target.Segments[1].Name.ToUpperInvariant())
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList()
            : null;
    }

    public MappingDefinition Mapping => _mapping;

    /// <summary>
    /// A renderer that puts single values through the mapping's nodes, as a search does with a value a person typed
    /// (osdu/docs/reference/concepts/search-terms.md): no cache, no search, and only the parameters given, so a node
    /// reading a parameter it is not given holds rather than writes.
    /// </summary>
    internal static MappingRenderer ForValues(MappingDefinition mapping, SchemaSnapshot schema, IReadOnlyDictionary<string, string> parameters)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(parameters);
        var context = new RenderContext
        {
            MappingReference = mapping.Reference,
            CacheVersion = ReferenceSnapshot.Empty.Version,
            SchemaSnapshotVersion = schema.Version,
            Parameters = parameters,
        };
        return new MappingRenderer(mapping, schema, ReferenceSnapshot.Empty, context, requireParameters: false);
    }

    public RenderContext Context => _context;

    /// <summary>
    /// The shape of the records <paramref name="mapping"/> renders, drawn without a source record or a cache: the record
    /// <see cref="Render(SourceRecord)"/> assembles, with every value read from a row or the cache replaced by a placeholder naming the
    /// type the template gives it and where it comes from, static values as they render, and one item in each repeated
    /// array. The notes say what the placeholders cannot: how many items an array takes, parameters without a value, and
    /// what a render would hold for whatever the row.
    /// </summary>
    public static MappingShape Shape(MappingDefinition mapping, SchemaSnapshot schema, IReadOnlyDictionary<string, string> parameters)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(parameters);
        var context = new RenderContext
        {
            MappingReference = mapping.Reference,
            CacheVersion = ReferenceSnapshot.Empty.Version,
            SchemaSnapshotVersion = schema.Version,
            Parameters = parameters,
        };
        var renderer = new MappingRenderer(mapping, schema, ReferenceSnapshot.Empty, context, requireParameters: false);
        var notes = new List<string>();

        foreach (var name in mapping.Parameters.Keys)
        {
            if (string.IsNullOrWhiteSpace(renderer.ParameterValue(name)))
            {
                notes.Add($"parameter '{name}' has no value, so the shape shows {{$param.{name}}} where the mapping uses it");
            }
        }

        var partition = renderer.ParameterValue(RenderContext.DataPartitionParameter);
        if (string.IsNullOrWhiteSpace(partition))
        {
            partition = "{$param." + RenderContext.DataPartitionParameter + "}";
        }
        else
        {
            try
            {
                partition = context.DataPartition;
            }
            catch (FlowValidationException ex)
            {
                // The id is still drawn with the value given, so the note and the id it would refuse read side by side.
                notes.Add(ex.Message);
            }
        }

        var columns = mapping.Dataset.Key.Select(column => $"{DatasetColumn.Prefix}.{column}").ToList();

        // A fragment's shape is the paths it adds: the id and kind are those of the record the flow's own mapping renders.
        var document = mapping.Fragment
            ? new JsonObject { ["data"] = new JsonObject() }
            : new JsonObject
            {
                ["id"] = mapping.Dataset.IdFrom == MappingIdSource.Key
                    ? $"{partition}:{mapping.EntityType}:<{string.Join(":", columns)}, percent-encoded>"
                    : $"{partition}:{mapping.EntityType}:<delivery key from {mapping.Dataset.System}, {string.Join(", ", columns)}>",
                ["kind"] = mapping.Kind,
                ["data"] = new JsonObject(),
            };
        if (mapping.Fragment)
        {
            notes.Add($"{mapping.Reference} is an enrichment mapping: what an enrichment of another mapping renders for each of its records, the paths it adds or the records it adds, after the enrichments it comes after");
        }
        renderer.Assemble(document, new ShapeValues(renderer, notes), notes);
        foreach (var node in mapping.Entries.SelectMany(entry => entry.ValueNodes))
        {
            foreach (var set in node.AlsoSet)
            {
                notes.Add($"{set.Target.Text}: takes {set.Field} of the {node.Redirect[0].Entry!.List} entry that redirects {node.Target.Text}, where one is followed and holds it; its own value otherwise");
            }
        }

        foreach (var (entry, assertion) in renderer.Assertions)
        {
            notes.Add(AssertionNote(entry, assertion));
        }

        // The envelope reads before the data it guards, as OSDU's own examples lay a record out.
        var shaped = new JsonObject();
        foreach (var (name, node) in document.Where(p => p.Key != "data"))
        {
            shaped[name] = node?.DeepClone();
        }

        shaped["data"] = document["data"]!.DeepClone();
        return new MappingShape(shaped, notes);
    }

    /// <summary>
    /// The display label for a row from the mapping's <c>dataset.label</c>. Display only: it is stored on the ledger record
    /// for search and never enters the record or its hash.
    /// </summary>
    public string? Label(SourceRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return _mapping.Dataset.LabelOf(row.GetString);
    }

    /// <summary>
    /// The values of the mapping's <c>dataset.identity</c> columns for a row: what an operator holds when they come
    /// looking for the record. Search only, like the label: the values are indexed by the ledger and never enter the
    /// record or its hash. Empty values are left out, since nothing is found by them.
    /// </summary>
    public IReadOnlyList<string> Identities(SourceRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_mapping.Dataset.Identity.Count == 0)
        {
            return [];
        }

        var values = new List<string>(_mapping.Dataset.Identity.Count);
        foreach (var column in _mapping.Dataset.Identity)
        {
            if (row.GetString(column) is { } value && value.Trim() is { Length: > 0 } trimmed)
            {
                values.Add(trimmed.Length <= RecordIdentityLimits.MaxTokenLength ? trimmed : trimmed[..RecordIdentityLimits.MaxTokenLength]);
            }
        }

        return values;
    }

    /// <summary>Derives the delivery key from a row without rendering anything else.</summary>
    public DeliveryKey? DeriveKey(SourceRow row, out IReadOnlyList<string?> values)
    {
        ArgumentNullException.ThrowIfNull(row);
        var list = new List<string?>(_mapping.Dataset.Key.Count);
        foreach (var column in _mapping.Dataset.Key)
        {
            list.Add(row.GetString(column));
        }

        values = list;
        return list.Any(string.IsNullOrWhiteSpace) ? null : DeliveryKey.Derive(_mapping.Dataset.System, list);
    }

    public RenderResult Render(SourceRecord record) => Render(record, null);

    /// <summary>
    /// Renders one record, its <c>$link</c> nodes writing the ids <paramref name="links"/> gives for the enrichments of the
    /// mapping (osdu/docs/reference/flow/enrich-records.md); with none, they give nothing.
    /// </summary>
    public RenderResult Render(SourceRecord record, EnrichLinks? links)
    {
        ArgumentNullException.ThrowIfNull(record);
        RefuseFragment(nameof(Render));
        var holds = new List<string>();
        var usages = new List<CacheUsage>();

        // What this render asks of the platform, the alternatives it takes and what its assertions find are its own: the plan
        // renders on several threads over one renderer.
        var searched = new RenderTrail { Assertions = AssertionsLog(), Links = links };

        var (document, key, sourceKey, targetId) = Start(record, holds);
        searched.OwnerId = targetId;
        JudgeRows(record, searched.Assertions);
        var redirects = Assemble(document, new RowValues(this, record, holds, usages, searched), holds);
        var asserted = Assert(document, searched.Assertions);
        var missing = searched.Missing.ToList();
        var restriction = Restrict(document, missing, holds);

        var normalized = (JsonObject)CanonicalJson.Normalize(document)!;
        string canonical;
        try
        {
            canonical = CanonicalJson.ToString(normalized);
        }
        catch (InvalidOperationException ex)
        {
            // Every value a row, the cache or a static entry gives is checked before it reaches the document, so this is an
            // engine defect; the failure names the record so it can be found from the log line alone.
            throw new DeliveryException($"{sourceKey}: the rendered record{(targetId is null ? string.Empty : " " + targetId)} cannot be written as canonical JSON ({ex.Message})", ex);
        }
        // The hash is of the document alone (osdu/docs/reference/concepts/change-detection.md, The versions and hashes
        // compared). The render context decides when a record is rendered again, since a moved mapping version or cache
        // version re-renders it; the document decides whether it is sent.
        var metadataHash = ContentHash.Of(canonical);

        return new RenderResult
        {
            Key = key,
            SourceKey = sourceKey,
            TargetId = targetId,
            Document = normalized,
            Canonical = canonical,
            MetadataHash = metadataHash,
            Holds = holds,
            CacheUsages = Distinct(usages),
            SearchUsages = searched.Used,
            Parent = searched.Parent,
            Children = searched.Children,
            Unanswered = searched.Unanswered,
            Choices = searched.Chosen,
            Redirects = redirects,
            Assertions = asserted,
            Missing = missing,
            Restriction = restriction,
        };
    }

    /// <summary>
    /// Puts a record whose <c>$restrictWhenMissing</c> nodes left a value out under its mapping's restricted access
    /// (osdu/docs/reference/flow/mapping-restricted-access.md): its <c>acl</c> becomes the restriction's groups, whole, so none
    /// of the groups its mapping gives (the flow's, a field's, a country's) reads it while the value is missing. The rest of the
    /// record, its legal block among it, is the mapping's. A render given no restriction to put the record under holds it
    /// instead: the access it would go out under is not known, and a record is never sent open for want of it. Null for a
    /// record that has every such value.
    /// </summary>
    private RenderRestriction? Restrict(JsonObject document, IReadOnlyList<string> missing, List<string> holds)
    {
        if (missing.Count == 0)
        {
            return null;
        }

        if (_context.RestrictedAccess is not { } restriction)
        {
            holds.Add(
                $"{missing[0]}, and the record goes out under restricted access ('{_mapping.RestrictedAccess}') while it is missing, which this render was given no groups for, so it is held rather than sent with the access its mapping gives");
            return null;
        }

        document["acl"] = restriction.Acl();
        return restriction;
    }

    /// <summary>
    /// Renders the paths a fragment adds (osdu/docs/reference/flow/enrich.md) for one record: its entries over the step's row
    /// or rows in <paramref name="record"/>, its <c>$base</c> nodes over <paramref name="baseRecord"/>, the record as the
    /// flow's own mapping and the steps before this one left it. The result is the fragment alone, which the record's chain
    /// adds to the record; nothing here is hashed, since what is sent is the record with every step's fragment in it.
    /// </summary>
    /// <param name="record">The step's rows: its one row as the fragment's own, or its rows as the child dataset named after the step.</param>
    /// <param name="baseRecord">The record the fragment adds to. It is read, never changed.</param>
    public FragmentRender RenderFragment(SourceRecord record, JsonObject baseRecord)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(baseRecord);
        if (!_mapping.Fragment)
        {
            throw new InvalidOperationException($"{_mapping.Reference} renders a whole record, and only an enrichment mapping renders what an enrichment adds; render it with Render.");
        }

        var holds = new List<string>();
        var usages = new List<CacheUsage>();
        var searched = new RenderTrail { Assertions = AssertionsLog(), Base = baseRecord };
        var document = new JsonObject();
        var redirects = Assemble(document, new RowValues(this, record, holds, usages, searched), holds);
        var asserted = Assert(document, searched.Assertions);
        return new FragmentRender
        {
            Document = (JsonObject)CanonicalJson.Normalize(document)!,
            Holds = holds,
            CacheUsages = Distinct(usages),
            SearchUsages = searched.Used,
            Unanswered = searched.Unanswered,
            Choices = searched.Chosen,
            Redirects = redirects,
            Assertions = asserted,
        };
    }

    /// <summary>
    /// A fragment keys no record, so it has no id, no kind and nothing to hash on its own: rendering one as a whole record is
    /// an engine defect, and stops here rather than deliver a record keyed by nothing.
    /// </summary>
    private void RefuseFragment(string operation)
    {
        if (_mapping.Fragment)
        {
            throw new InvalidOperationException(
                $"{_mapping.Reference} is an enrichment mapping, what an enrichment adds to a record, and {operation} renders a whole record; render it with {nameof(RenderFragment)} over the record its keying mapping renders.");
        }
    }

    /// <summary>
    /// What one assertion does, as a record's shape notes it: the property, what it asserts of which value, and what a record
    /// that fails it does.
    /// </summary>
    internal static string AssertionNote(MappingEntry entry, NodeAssertion assertion)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(assertion);
        var value = assertion.Stage == AssertionStage.Incoming ? "the value the row gives, before its modifiers" : "the value the record carries";
        var named = assertion.Named ? $" ({assertion.Label})" : string.Empty;
        var outcome = assertion.OnFail switch
        {
            AssertionAction.Report => "a record that fails it is sent, and the failure recorded",
            AssertionAction.Omit => "a value that fails it is left out, and the failure recorded",
            _ => "a record that fails it is held, its document kept until a release accepts it",
        };
        return $"{entry.Target.Text}: asserts {assertion.Expected} of {value}{named}; {outcome}";
    }

    /// <summary>The assertions the mapping states, each with the node that states it, in document order.</summary>
    public IReadOnlyList<(MappingEntry Entry, NodeAssertion Assertion)> Assertions => _assertions;

    /// <summary>A log for what one record's assertions find, or null when the mapping states none its render judges.</summary>
    private Validation.AssertionLog? AssertionsLog()
        => _assertions.Count == 0 && !_mapping.Dataset.Assertions.Any(r => r.Per == DatasetAssertionPer.Record)
            ? null
            : new Validation.AssertionLog(_mapping.Reference);

    /// <summary>
    /// Judges the mapping's rules on the rows a record renders from, each record's own (<c>dataset.assert</c>,
    /// osdu/docs/reference/flow/mapping-dataset-assertions.md): before anything is written, since they read the rows alone.
    /// </summary>
    private void JudgeRows(SourceRecord record, Validation.AssertionLog? log)
    {
        if (log is not null && _mapping.Dataset.Assertions.Count > 0)
        {
            Validation.DatasetAssertionJudge.Judge(record, _mapping.Dataset.Assertions, log);
        }
    }

    /// <summary>
    /// Judges the mapping's record-stage assertions on the record as it was assembled and leaves out what those that failed
    /// with <c>onFail: omit</c> name (osdu/docs/reference/flow/mapping-assertions.md); the incoming stage was judged as the
    /// values were read. Null when the mapping states no assertion.
    /// </summary>
    private Validation.AssertionFindings? Assert(JsonObject document, Validation.AssertionLog? log)
    {
        if (log is null)
        {
            return null;
        }

        Validation.MappingAssertionJudge.Omit(document, Validation.MappingAssertionJudge.JudgeRecord(document, _assertions, log));
        return log.Findings();
    }

    /// <summary>
    /// Renders one record the way <see cref="Render(SourceRecord)"/> does, entry by entry, and says what each entry of
    /// <paramref name="selection"/> gave: the value it wrote, that it left the variable out and why, that its <c>$when</c>
    /// does not hold, or the reasons it holds the record. The entries not selected are not evaluated at all, so a check of
    /// one variable reads only what that variable needs. The record is assembled by the one pass a delivery assembles it
    /// by; with every entry selected its document and holds are the ones <see cref="Render(SourceRecord)"/> writes and holds for.
    /// </summary>
    /// <remarks>
    /// An entry waiting on a search the platform has not been asked yet is reported as waiting, with the question; the
    /// caller asks <see cref="RecordInspection.Unanswered"/> and inspects the record again, as a plan renders it again.
    /// </remarks>
    public RecordInspection Inspect(SourceRecord record, EntrySelection selection)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(selection);
        RefuseFragment(nameof(Inspect));
        var holds = new List<string>();
        var searched = new RenderTrail { Assertions = AssertionsLog(), NotesMisses = true };
        var trail = new InspectionTrail(selection);
        var (document, key, sourceKey, _) = Start(record, holds);

        // The rules on the rows are the record's as a whole, so an inspection of every entry judges them as a render does.
        if (selection.IsAll)
        {
            JudgeRows(record, searched.Assertions);
        }

        Assemble(document, new RowValues(this, record, holds, [], searched), holds, trail);

        // The record-stage assertions of the entries evaluated are judged on what they wrote; nothing is left out, so each
        // value is reported as it was written beside what its assertions found of it.
        if (searched.Assertions is { } log)
        {
            var judged = _assertions
                .Where(a => a.Entry.IsRepeater ? selection.Covers(a.Entry.Target.Text) : selection.Includes(a.Entry.Target.Text))
                .ToList();
            _ = Validation.MappingAssertionJudge.JudgeRecord(document, judged, log);
        }

        return new RecordInspection
        {
            Key = key,
            SourceKey = sourceKey,
            Document = document,
            Outcomes = trail.Outcomes,
            Holds = holds,
            Unanswered = searched.Unanswered,
            Assertions = searched.Assertions?.Findings(),
        };
    }

    /// <summary>
    /// Why a record whose search, or whose parent's read, never got an answer is held: the platform was asked and said
    /// nothing, so the values that depend on the answer are unknown. A plan holds the record with it, and a check reports the
    /// entry that asked.
    /// </summary>
    public static string Unanswerable(PlatformQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return question switch
        {
            SearchQuestion search => $"searching {search.Kind} for {search.Field} '{search.Value}' got no answer from the platform",
            ParentQuestion parent => $"reading the parent record {parent.Id} ({parent.Kind}) got no answer from the platform",
            ChildQuestion child => $"looking for the child record {child.Id} ({child.Kind}) got no answer from the platform",
            _ => throw new ArgumentException($"A question of {question.GetType().Name} is not one a render asks.", nameof(question)),
        };
    }

    /// <summary>
    /// The question that reads the parent of the record <paramref name="row"/> renders (osdu/docs/reference/flow/mapping-parent.md):
    /// the record of the kind the template is linked to whose id is the record's own with the parent's entity type, made
    /// from the same key the same way, with the sections the mapping reads of it. Null when the template names no parent,
    /// or the row's key is not complete (the record is held for that already), or its id cannot be made.
    /// </summary>
    internal ParentQuestion? ParentOf(SourceRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_schema.Parent is not { } parent || DeriveKey(row, out var keyValues) is not { } key)
        {
            return null;
        }

        var id = _mapping.Dataset.IdFrom == MappingIdSource.DeliveryKey
            ? TargetId.Compose(_context.DataPartition, parent.EntityType, key)
            : TargetId.ComposeFromKey(_context.DataPartition, parent.EntityType, keyValues, out _);
        return id is null ? null : new ParentQuestion(id, parent.Kind, _parentSections);
    }

    /// <summary>
    /// The question that looks for the record's child of <paramref name="kind"/>, the record <paramref name="row"/> renders
    /// (osdu/docs/reference/flow/mapping-child.md): the record whose id is the record's own with the child's entity type, made
    /// from the same key the same way, as the child's own render makes its parent's. Null when the row's key is not complete
    /// (the record is held for that already), or its id cannot be made.
    /// </summary>
    internal ChildQuestion? ChildOf(SourceRow row, string kind)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (DeriveKey(row, out var keyValues) is not { } key)
        {
            return null;
        }

        var entityType = TargetId.EntityTypeFromKind(kind);
        var id = _mapping.Dataset.IdFrom == MappingIdSource.DeliveryKey
            ? TargetId.Compose(_context.DataPartition, entityType, key)
            : TargetId.ComposeFromKey(_context.DataPartition, entityType, keyValues, out _);
        return id is null ? null : new ChildQuestion(id, kind);
    }

    /// <summary>
    /// What every render of a record starts from: the delivery key (a hold when a key part is empty), the display key, and
    /// the document with its kind, an empty data block and, when the key is complete, its id (<see cref="RecordId"/>).
    /// </summary>
    private (JsonObject Document, DeliveryKey? Key, string SourceKey, string? TargetId) Start(SourceRecord record, List<string> holds)
    {
        var key = DeriveKey(record.Row, out var keyValues);
        var sourceKey = SourceKey.Display(_mapping.Dataset.System, keyValues);
        if (key is null)
        {
            holds.Add($"dataset key incomplete ({sourceKey}): every key column must be non-empty");
        }

        var document = new JsonObject
        {
            ["kind"] = _mapping.Kind,
            ["data"] = new JsonObject(),
        };

        string? targetId = null;
        if (key is { } dk)
        {
            targetId = RecordId(dk, keyValues, sourceKey, holds);
            if (targetId is not null)
            {
                document["id"] = targetId;
            }
        }

        return (document, key, sourceKey, targetId);
    }

    /// <summary>
    /// The record's OSDU id. Made from the delivery key, as every mapping's is unless it says otherwise; or, under
    /// <c>dataset.idFrom: key</c>, from the key's own values (<see cref="TargetId.ComposeFromKey"/>), checked against the
    /// pattern the template gives <c>id</c>. A key that gives no id that can be written holds the record with the reason, and
    /// the record keeps no id: an id is never cut short or changed to fit.
    /// </summary>
    private string? RecordId(DeliveryKey key, IReadOnlyList<string?> keyValues, string sourceKey, List<string> holds)
    {
        if (_mapping.Dataset.IdFrom == MappingIdSource.DeliveryKey)
        {
            return _mapping.RecordIdOf(_context.DataPartition, key, keyValues);
        }

        if (_mapping.RecordIdOf(_context.DataPartition, key, keyValues, out var problem) is not { } id)
        {
            holds.Add($"id: the mapping makes the OSDU id from the key (dataset.idFrom: key), and {sourceKey} gives none: {problem}");
            return null;
        }

        if (IdValues.Problem(id, _schema.Resolve("id")) is { } refused)
        {
            holds.Add($"id: the mapping makes the OSDU id from the key (dataset.idFrom: key), and the id {sourceKey} gives cannot be written: {refused}");
            return null;
        }

        return id;
    }

    internal ReferenceSnapshot References => _references;

    /// <summary>The mapping's searches, resolved against the schemas they pin.</summary>
    public ResolvedSearches Searches => _searches;

    /// <summary>Where a search source is answered.</summary>
    public IRecordSearch Search => _search;

    internal SchemaSnapshot Schema => _schema;

    /// <summary>
    /// Whether <paramref name="entry"/> of the mapping fills a list of the template: a list the record carries empty when the
    /// entry gives nothing for the row (docs: osdu/docs/reference/flow/mapping.md, What the record contains). Never for
    /// a DSPDM row.
    /// </summary>
    internal bool WritesList(MappingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return _writesLists && _listTargets.GetOrAdd(entry.Target.SchemaPath, path => _schema.Resolve(path)?.Type == SchemaType.Array);
    }

    internal string DataPartition => _context.DataPartition;

    internal string? ParameterValue(string name)
    {
        if (_context.Parameters.TryGetValue(name, out var value))
        {
            return value;
        }

        return _mapping.Parameters.TryGetValue(name, out var declared) ? declared.Default : null;
    }

    internal static string Where(MappingDefinition mapping) => mapping.SourcePath ?? mapping.Reference;

    /// <summary>
    /// The id template the entry's ref modifier builds with, <c>{$param.dataPartition}:&lt;group--Entity&gt;:{$value}:</c>,
    /// or null with why the template does not say which entity type the reference is of. The render holds the record with
    /// that reason and the preflight refuses the mapping with it, so the two never disagree.
    /// </summary>
    internal IdTemplate? ReferenceTemplate(MappingEntry entry, out string? problem)
    {
        var reference = entry.Modifiers.LastOrDefault(m => m.Kind == ModifierKind.Ref);
        if (reference is not null && _referenceTemplates.TryGetValue((entry.Target.Text, reference.EntityType), out var resolved))
        {
            problem = resolved.Problem;
            return resolved.Template;
        }

        problem = $"{entry.Target.Text} has no ref modifier";
        return null;
    }

    /// <summary>
    /// Which entity type a ref modifier references. Written in full, it is the one written. Written bare, it is the one
    /// entity type the variable's relationship names. Written by the entity's name alone, it is the one of the variable's
    /// relationships with that name, or the name in the group a relationship names without an entity. Lineage asks the same
    /// question of the same template, so the cache types it shows a mapping checking its references against are the ones a
    /// render checks them against.
    /// </summary>
    internal static (IdTemplate? Template, string? Problem) ResolveReference(MappingEntry entry, Modifier modifier, SchemaSnapshot schema)
    {
        if (modifier.Id is { } written)
        {
            return (written, null);
        }

        var target = entry.Target.Text;
        var relationships = schema.Resolve(entry.Target.SchemaPath) is { } property ? IdValues.Relationships(property) : [];
        var named = modifier.EntityType;
        var candidates = named is null
            ? relationships.Where(r => r.Contains("--", StringComparison.Ordinal)).ToList()
            : relationships
                .Select(r => r.Contains("--", StringComparison.Ordinal)
                    ? (r.EndsWith("--" + named, StringComparison.Ordinal) ? r : null)
                    : $"{r}--{named}")
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .ToList();

        if (candidates.Count == 1)
        {
            try
            {
                return (IdTemplate.Reference(candidates[0]), null);
            }
            catch (ArgumentException ex)
            {
                return (null, $"ref cannot reference {candidates[0]}, which the template names for {target}: {ex.Message}");
            }
        }

        if (relationships.Count == 0)
        {
            return (null,
                $"ref builds a reference of the entity type {target} points to, and the template names none for it; write the type in full, such as ref: reference-data--UnitOfMeasure");
        }

        var listed = string.Join(" or ", relationships);
        if (named is not null)
        {
            return (null, candidates.Count == 0
                ? $"{target} points to {listed}, and none of them is a {named}; name one of them, or write the type in full"
                : $"{target} points to {listed}, and {named} is more than one of them ({string.Join(", ", candidates)}); write the one meant in full");
        }

        var example = relationships.FirstOrDefault(r => r.Contains("--", StringComparison.Ordinal)) is { } first ? first[(first.IndexOf("--", StringComparison.Ordinal) + 2)..] : "<Entity>";
        return (null, $"{target} points to {listed}, so a bare ref cannot tell which the value is a code of; name it, such as ref: {example}");
    }

    /// <summary>
    /// Writes every entry's value into <paramref name="document"/>: the list of attributes a DSPDM business object row owns
    /// (<see cref="DspdmKinds.OwnedProperty"/>), the record's own entries at their targets, then each repeater's array with one
    /// item per row, then an empty list for each list the mapping defines and nothing fills for the row, the null items its
    /// lists' items do not allow dropped and the record's own lists written (<see cref="ListValues"/>), then the check that
    /// the data the schema requires is there. What a value cannot be written for is added to <paramref name="holds"/>. The one
    /// assembly a render, an inspection and a shape share.
    /// </summary>
    /// <param name="document">The record being written.</param>
    /// <param name="values">Where the values come from: a source record's rows, or a shape's placeholders.</param>
    /// <param name="holds">What the record is held for.</param>
    /// <param name="trail">
    /// For an inspection: the entries to evaluate, and where what each gave is noted. Null evaluates every entry and notes
    /// nothing, which is a render and a shape.
    /// </param>
    /// <returns>The properties of repeated items a redirect changed (<c>$alsoSet</c>), item by item.</returns>
    private IReadOnlyList<RedirectChange> Assemble(JsonObject document, IRecordValues values, List<string> holds, InspectionTrail? trail = null)
    {
        if (_owned is not null)
        {
            document[DspdmKinds.OwnedProperty] = new JsonArray(_owned.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray());
        }

        var selection = trail?.Selection ?? EntrySelection.All;

        // The lists the mapping defines that give nothing for the row, written empty once every value is in place, so an
        // empty list never makes the object that holds it.
        var empty = new List<IReadOnlyList<string>>();
        List<RedirectChange>? redirects = null;
        foreach (var entry in _recordEntries)
        {
            if (!selection.Includes(entry.Target.Text))
            {
                continue;
            }

            var held = holds.Count;
            var asked = values.Asked.Count;
            var missed = values.Misses.Count;
            var restricted = values.Restrictions;
            var value = values.Value(entry, item: null, ordinal: null, out var applied);
            if (value is not null)
            {
                SetPath(document, entry.Target.Segments.Select(s => s.Name).ToList(), value);
            }
            else if (holds.Count == held && values.Asked.Count == asked && WritesList(entry))
            {
                empty.Add(entry.Target.Segments.Select(s => s.Name).ToList());
            }

            trail?.Add(Outcome(entry, null, null, value, applied, holds, held, values, asked, missed, restricted));
        }

        foreach (var (repeater, items) in _repeaters)
        {
            var selected = selection.IsAll ? items : items.Where(item => selection.Includes(item.Target.Text)).ToList();
            var whole = selection.Covers(repeater.Target.Text);
            if (!whole && selected.Count == 0 && !selection.Includes(repeater.Target.Text))
            {
                continue;
            }

            // What the repeater itself is held for (a condition or a row filter it cannot test, no item where one is
            // required), apart from what the entries of its items hold the record for.
            var own = new List<string>();
            var start = holds.Count;
            if (!values.Applies(repeater))
            {
                own.AddRange(holds.Skip(start));
                if (trail is not null)
                {
                    var why = own.Count > 0 ? own : [$"$when {repeater.AppliesWhen} does not hold"];
                    if (whole)
                    {
                        trail.Add(new EntryOutcome
                        {
                            Target = repeater.Target.Text,
                            Entry = repeater,
                            Kind = own.Count > 0 ? EntryOutcomeKind.Held : EntryOutcomeKind.NotApplicable,
                            Reasons = why,
                        });
                    }

                    NoItem(trail, selected, $"{repeater.Target.Text} writes no item for the row: {string.Join("; ", why)}");
                }

                if (whole && own.Count == 0 && _writesLists)
                {
                    empty.Add(repeater.Target.Segments.Select(s => s.Name).ToList());
                }

                continue;
            }

            // Whether a record without any item is held is the array's to say, for the record's row: a $required condition the
            // row cannot be tested for holds the record, as the array's $when does.
            var deciding = holds.Count;
            var required = whole && values.Requires(repeater);
            own.AddRange(holds.Skip(deciding));

            var array = new JsonArray();
            var ordinal = -1;
            var kept = 0;
            var itemHolds = values.HoldsTheRecord ? new ItemHolds(repeater.Target.Text) : null;
            foreach (var row in values.Items(repeater))
            {
                ordinal++;
                var filtered = holds.Count;
                if (!values.Keeps(repeater, row))
                {
                    own.AddRange(holds.Skip(filtered));
                    continue;
                }

                kept++;
                var item = new JsonObject();
                var emptyInItem = new List<MappingEntry>();
                List<TemplatePath>? unwritten = null;
                var itemStart = holds.Count;
                foreach (var entry in selected)
                {
                    var held = holds.Count;
                    var asked = values.Asked.Count;
                    var missed = values.Misses.Count;
                    var restricted = values.Restrictions;
                    var value = values.Value(entry, row, ordinal, out var applied);
                    if (value is not null)
                    {
                        SetPath(item, entry.Target.WithinItem, value);
                    }
                    else if (holds.Count == held && values.Asked.Count == asked && WritesList(entry))
                    {
                        emptyInItem.Add(entry);
                    }

                    if (!applied)
                    {
                        (unwritten ??= []).Add(entry.Target);
                    }

                    trail?.Add(Outcome(entry, ordinal, row, value, applied, holds, held, values, asked, missed, restricted));
                    itemHolds?.Note(entry, holds, held);
                }

                itemHolds?.EndItem(holds, itemStart);

                // What a redirect sets is written once every node of the item has given its own value, so neither the order the
                // properties are written in nor the order they are evaluated in decides what the item holds. A property whose
                // $when does not hold for the row is not in the item, whatever the entry says of it.
                foreach (var set in values.TakeRedirected())
                {
                    if (unwritten?.Contains(set.Target) == true)
                    {
                        continue;
                    }

                    var before = Held(item, set.Target.WithinItem);
                    if (JsonNode.DeepEquals(before, set.Value))
                    {
                        continue;
                    }

                    var change = new RedirectChange(set.Target.Text, ordinal, before?.DeepClone(), set.Value.DeepClone(), set.By, set.Type, set.Record, set.Field);
                    SetPath(item, set.Target.WithinItem, set.Value);
                    (redirects ??= []).Add(change);
                    trail?.Redirected(change);
                }

                // An item none of whose properties gives a value adds nothing; one that does carries its empty lists too.
                if (item.Count > 0)
                {
                    foreach (var entry in emptyInItem)
                    {
                        SetEmptyList(item, entry.Target.WithinItem);
                    }

                    array.Add(item);
                }
            }

            if (itemHolds is not null)
            {
                holds.AddRange(itemHolds.Said(kept));
            }

            // An entry of the items met none because the row has no child row the repeater takes, or because testing its
            // $where held the record; what the array as a whole is held for is the array's, not theirs.
            if (trail is not null && kept == 0)
            {
                NoItem(trail, selected, own.Count > 0
                    ? $"{repeater.Target.Text} writes no item for the row: {string.Join("; ", own)}"
                    : $"the row has no child row in {repeater.Source}{(repeater.RowFilter is { } filter ? $" where {filter}" : string.Empty)}");
            }

            if (array.Count > 0)
            {
                SetPath(document, repeater.Target.Segments.Select(s => s.Name).ToList(), array);
            }
            else if (required)
            {
                // Whether the array is empty is known only when every entry of its items was evaluated.
                var none = $"{repeater.Target.Text}: {repeater.Source} has no rows with values{EntryValues.RequiredClauseOf(repeater)}";
                holds.Add(none);
                own.Add(none);
            }
            else if (whole && own.Count == 0 && _writesLists)
            {
                empty.Add(repeater.Target.Segments.Select(s => s.Name).ToList());
            }

            if (trail is null)
            {
                continue;
            }

            if (whole)
            {
                trail.Add(new EntryOutcome
                {
                    Target = repeater.Target.Text,
                    Entry = repeater,
                    Kind = own.Count > 0 ? EntryOutcomeKind.Held : array.Count > 0 ? EntryOutcomeKind.Value : EntryOutcomeKind.Empty,
                    Value = own.Count == 0 && array.Count > 0 ? array : null,
                    Reasons = own.Count > 0 || array.Count > 0
                        ? own
                        : [kept == 0 ? $"{repeater.Source} has no rows{(repeater.RowFilter is { } where ? $" where {where}" : string.Empty)}" : $"no row of {repeater.Source} gives a value to any property of its item"],
                });
            }
        }

        // A list the mapping defines and nothing fills for the row is written empty where the object that holds it is
        // written; a list it does not define is left out. A list holds no null its items do not allow, and a list of the
        // record's own (meta) nothing fills is written empty, since Storage holds a left-out one as null.
        foreach (var segments in empty)
        {
            SetEmptyList(document, segments);
        }

        _lists.RemoveNullItems(document, selection.IsAll ? null : selection.Covers);
        _lists.WriteRecordLists(document, selection.IsAll ? null : selection.Covers);

        if (document["data"] is JsonObject data)
        {
            foreach (var required in _requiredData)
            {
                var target = TemplatePath.TextOf(RecordPathNotation.Append("data", required));
                if (!selection.Covers(target) || data[required] is not null)
                {
                    continue;
                }

                var reason = $"schema-required property data.{required} rendered empty";
                holds.Add(reason);
                trail?.Required(target, reason);
            }
        }

        return redirects ?? (IReadOnlyList<RedirectChange>)[];
    }

    /// <summary>What <paramref name="root"/> holds at the property the names lead to, or null when it holds nothing there.</summary>
    private static JsonNode? Held(JsonObject root, IReadOnlyList<string> segments)
    {
        JsonNode? current = root;
        foreach (var segment in segments)
        {
            current = (current as JsonObject)?[segment];
        }

        return current;
    }

    /// <summary>
    /// What one entry gave, from what its evaluation left behind: a question it asked makes it wait, a hold it added holds
    /// it, a condition that did not hold makes it not apply, and no value leaves the variable out, with why. What the entry
    /// looked for and did not find goes with an outcome that holds or leaves the variable out.
    /// </summary>
    private static EntryOutcome Outcome(
        MappingEntry entry, int? item, SourceRow? row, JsonNode? value, bool applied, List<string> holds, int held, IRecordValues values, int asked, int missed,
        int restricted)
    {
        var target = entry.Target.Text;
        IReadOnlyList<RenderMiss> misses = values.Misses.Count > missed ? values.Misses.Skip(missed).ToList() : [];
        if (values.Asked.Count > asked)
        {
            return new EntryOutcome
            {
                Target = target,
                Entry = entry,
                Item = item,
                Kind = EntryOutcomeKind.Waiting,
                Reasons = values.Asked.Skip(asked).Select(Unanswerable).ToList(),
            };
        }

        if (holds.Count > held)
        {
            return new EntryOutcome { Target = target, Entry = entry, Item = item, Kind = EntryOutcomeKind.Held, Reasons = holds.Skip(held).ToList(), Misses = misses };
        }

        if (!applied)
        {
            return new EntryOutcome { Target = target, Entry = entry, Item = item, Kind = EntryOutcomeKind.NotApplicable, Reasons = [$"$when {entry.AppliesWhen} does not hold"] };
        }

        // A node marked $restrictWhenMissing that gave no value restricted the record for it: what it went without is the
        // record's access, not a value it may go without, and the check says so apart.
        if (value is null && values.Restrictions > restricted)
        {
            return new EntryOutcome { Target = target, Entry = entry, Item = item, Kind = EntryOutcomeKind.Restricted, Reasons = [values.WhyEmpty(entry, row)], Misses = misses };
        }

        return value is null
            ? new EntryOutcome { Target = target, Entry = entry, Item = item, Kind = EntryOutcomeKind.Empty, Reasons = [values.WhyEmpty(entry, row)], Misses = misses }
            : new EntryOutcome { Target = target, Entry = entry, Item = item, Kind = EntryOutcomeKind.Value, Value = value };
    }

    /// <summary>Notes, for every selected entry of a repeated item, that the row gives it no item to write, and why.</summary>
    private static void NoItem(InspectionTrail trail, IReadOnlyList<MappingEntry> selected, string reason)
    {
        foreach (var entry in selected)
        {
            trail.Add(new EntryOutcome { Target = entry.Target.Text, Entry = entry, Kind = EntryOutcomeKind.NotApplicable, Reasons = [reason] });
        }
    }

    /// <summary>
    /// One row per cached value a record actually consumed; a value read twice is one dependency. Two values of one path of
    /// one cached record are two (a curve type found by two of its aliases, the entries it holds asked for each), since a
    /// version may move one and keep the other.
    /// </summary>
    private static IReadOnlyList<CacheUsage> Distinct(List<CacheUsage> usages)
    {
        if (usages.Count <= 1)
        {
            return usages;
        }

        var seen = new HashSet<(string, string, string, CacheUsageKind, string)>();
        var unique = new List<CacheUsage>(usages.Count);
        foreach (var usage in usages)
        {
            if (seen.Add((usage.TypeName, usage.ItemId, usage.Path, usage.Kind, usage.Value)))
            {
                unique.Add(usage);
            }
        }

        return unique;
    }

    /// <summary>
    /// Writes an empty list at the property the names lead to below <paramref name="root"/>, where the object that holds it
    /// is written and holds nothing there yet. No object is made for it: a list in an object the record does not hold stays
    /// out with the object.
    /// </summary>
    internal static void SetEmptyList(JsonObject root, IReadOnlyList<string> segments)
    {
        var current = root;
        for (var i = 0; i < segments.Count - 1; i++)
        {
            if (current[segments[i]] is not JsonObject next)
            {
                return;
            }

            current = next;
        }

        if (current[segments[^1]] is null)
        {
            current[segments[^1]] = new JsonArray();
        }
    }

    /// <summary>Writes <paramref name="value"/> at the property the names lead to below <paramref name="root"/>, making the objects on the way.</summary>
    internal static void SetPath(JsonObject root, IReadOnlyList<string> segments, JsonNode value)
    {
        var current = root;
        for (var i = 0; i < segments.Count - 1; i++)
        {
            if (current[segments[i]] is not JsonObject next)
            {
                next = new JsonObject();
                current[segments[i]] = next;
            }

            current = next;
        }

        current[segments[^1]] = value;
    }

    /// <summary>Where an assembled record's values come from: a source record's rows, or the placeholders of a shape.</summary>
    private interface IRecordValues
    {
        /// <summary>
        /// The entry's value, for the record's row or for one item of a repeater (the child row <paramref name="ordinal"/> of
        /// its dataset); null leaves the variable out. <paramref name="applied"/> is false when the entry's <c>$when</c> does
        /// not hold for the row.
        /// </summary>
        JsonNode? Value(MappingEntry entry, SourceRow? item, int? ordinal, out bool applied);

        /// <summary>Whether the repeater's condition lets it write its array.</summary>
        bool Applies(MappingEntry repeater);

        /// <summary>
        /// Whether a record whose repeater writes no item is held: its <c>$required</c>, and a condition written there tested
        /// against the record's row, which holds the record when the row cannot be tested.
        /// </summary>
        bool Requires(MappingEntry repeater);

        /// <summary>The child rows the repeater reads, each of which <see cref="Keeps"/> decides on.</summary>
        IEnumerable<SourceRow?> Items(MappingEntry repeater);

        /// <summary>Whether the repeater's <c>$where</c> lets <paramref name="row"/> become an item.</summary>
        bool Keeps(MappingEntry repeater, SourceRow? row);

        /// <summary>The questions the values met so far are waiting on the platform for, in the order they were asked.</summary>
        IReadOnlyList<PlatformQuestion> Asked { get; }

        /// <summary>Why an entry that wrote nothing gave no value for the row, as a render holding it for that would say.</summary>
        string WhyEmpty(MappingEntry entry, SourceRow? item);

        /// <summary>What the <c>$alsoSet</c> of the nodes of the item in hand gave its other properties, handed over once (<see cref="RenderTrail.TakeRedirected"/>).</summary>
        IReadOnlyList<RedirectedValue> TakeRedirected();

        /// <summary>What the values met so far looked for and did not find, in the order the render met them.</summary>
        IReadOnlyList<RenderMiss> Misses { get; }

        /// <summary>How many times a node marked <c>$restrictWhenMissing</c> met so far gave no value (<see cref="RenderTrail.Restrictions"/>).</summary>
        int Restrictions { get; }

        /// <summary>
        /// Whether what the entries add to the holds is what holds the record, so a reason several items share is said once
        /// (<see cref="ItemHolds"/>); a shape's are notes on each entry, said as they are.
        /// </summary>
        bool HoldsTheRecord { get; }
    }

    /// <summary>A source record's values, as a delivery renders them.</summary>
    private sealed class RowValues(MappingRenderer renderer, SourceRecord record, List<string> holds, List<CacheUsage> usages, RenderTrail searched) : IRecordValues
    {
        public JsonNode? Value(MappingEntry entry, SourceRow? item, int? ordinal, out bool applied)
        {
            searched.Item = ordinal;
            return EntryValues.Evaluate(entry, record.Row, item, renderer, holds, usages, searched, out applied);
        }

        public bool Applies(MappingEntry repeater)
            => repeater.AppliesWhen is not { } condition || EntryValues.Applies(condition, record.Row, item: null, renderer, holds, repeater.Target.Text);

        public bool Requires(MappingEntry repeater)
            => repeater.Required
                && (repeater.RequiredWhen is not { } condition || EntryValues.RequiredFor(repeater, condition, record.Row, item: null, renderer, holds) == true);

        public IEnumerable<SourceRow?> Items(MappingEntry repeater) => record.ScopeRows(repeater.Source!.Child!);

        public bool Keeps(MappingEntry repeater, SourceRow? row)
            => repeater.RowFilter is not { } filter || EntryValues.Applies(filter, record.Row, row, renderer, holds, repeater.Target.Text);

        public IReadOnlyList<PlatformQuestion> Asked => searched.Unanswered;

        public string WhyEmpty(MappingEntry entry, SourceRow? item) => EntryValues.WhyEmpty(entry, record.Row, item, renderer, searched.Base);

        public IReadOnlyList<RedirectedValue> TakeRedirected() => searched.TakeRedirected();

        public IReadOnlyList<RenderMiss> Misses => searched.Misses;

        public int Restrictions => searched.Restrictions;

        public bool HoldsTheRecord => true;
    }

    /// <summary>Placeholders in place of a record's values: one item per repeater, whatever its condition, with a note saying how many a record takes.</summary>
    private sealed class ShapeValues(MappingRenderer renderer, List<string> notes) : IRecordValues
    {
        public JsonNode? Value(MappingEntry entry, SourceRow? item, int? ordinal, out bool applied)
        {
            applied = true;
            return EntryValues.Describe(entry, renderer, notes);
        }

        public bool Applies(MappingEntry repeater) => true;

        public bool Requires(MappingEntry repeater) => repeater.Required;

        public IEnumerable<SourceRow?> Items(MappingEntry repeater)
        {
            var when = repeater.AppliesWhen is { } condition ? $", only when {condition}" : string.Empty;
            var where = repeater.RowFilter is { } filter ? $" where {filter}" : string.Empty;
            var none = !repeater.Required ? "left out when there are none"
                : repeater.RequiredWhen is { } required ? $"a record without any is held where {EntryValues.ShownCondition(required)}, and goes without the array elsewhere"
                : "a record without any is held";
            notes.Add($"{repeater.Target.Text}: one item per row of {repeater.Source}{where}{when}; {none}");
            return [null];
        }

        public bool Keeps(MappingEntry repeater, SourceRow? row) => true;

        public IReadOnlyList<PlatformQuestion> Asked => [];

        public string WhyEmpty(MappingEntry entry, SourceRow? item) => "a shape reads no row";

        public IReadOnlyList<RedirectedValue> TakeRedirected() => [];

        public IReadOnlyList<RenderMiss> Misses => [];

        public int Restrictions => 0;

        public bool HoldsTheRecord => false;
    }

    /// <summary>
    /// What the entries of one repeater's items hold the record for, each reason said once with how many items said it
    /// (osdu/docs/reference/flow/mapping-values.md, $forEach). Three curves of twelve with no unit are one reason, not three:
    /// <c>osdu.data.Curves[].CurveUnit, in 3 of 12 items: dataset.curves.curve_unit is empty, and the entry is required</c>.
    /// Said once an item, a record's error would repeat the reason as many times as it has items holding for it, and records
    /// held for it would fall into as many issues as there are counts of such items. A reason whose values differ from item
    /// to item is a reason of its own for each.
    /// </summary>
    private sealed class ItemHolds(string repeater)
    {
        /// <summary>Each reason in the order an item first said it, with the entry that said it and how many items did.</summary>
        private readonly List<(string Reason, string Target, int Items)> _said = [];

        /// <summary>The entry each reason of the item in hand came from.</summary>
        private readonly Dictionary<string, string> _targets = new(StringComparer.Ordinal);

        /// <summary>Notes that the reasons <paramref name="entry"/> added to <paramref name="holds"/>, from <paramref name="from"/> on, are its own.</summary>
        public void Note(MappingEntry entry, List<string> holds, int from)
        {
            for (var i = from; i < holds.Count; i++)
            {
                _targets.TryAdd(holds[i], entry.Target.Text);
            }
        }

        /// <summary>
        /// Takes what one item held the record for out of <paramref name="holds"/>, from <paramref name="start"/> on, each
        /// reason counted once for the item however many of its entries gave it.
        /// </summary>
        public void EndItem(List<string> holds, int start)
        {
            foreach (var reason in holds.Skip(start).Distinct(StringComparer.Ordinal).ToList())
            {
                var at = _said.FindIndex(s => string.Equals(s.Reason, reason, StringComparison.Ordinal));
                if (at >= 0)
                {
                    _said[at] = _said[at] with { Items = _said[at].Items + 1 };
                }
                else
                {
                    _said.Add((reason, _targets.GetValueOrDefault(reason, repeater), 1));
                }
            }

            holds.RemoveRange(start, holds.Count - start);
            _targets.Clear();
        }

        /// <summary>
        /// Each reason once, after the entry it names: how many of the <paramref name="items"/> items the repeater kept said
        /// it, then what they said without the entry's own name.
        /// </summary>
        public IEnumerable<string> Said(int items) => _said.Select(s =>
        {
            var own = s.Target + ": ";
            var why = s.Reason.StartsWith(own, StringComparison.Ordinal) ? s.Reason[own.Length..] : s.Reason;
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{s.Target}, in {s.Items} of {items} items: {why}");
        });
    }
}

/// <summary>
/// The alternative of a <c>$coalesce</c> node that gave the value it wrote.
/// </summary>
/// <param name="Target">The variable the node fills.</param>
/// <param name="Alternative">Which alternative gave it, counting from one in the order they are tried.</param>
/// <param name="Of">How many alternatives the node lists.</param>
/// <param name="Origin">Where that alternative reads its value, as a record's shape names it.</param>
/// <param name="Values">How many values it gave: one, or one per item of a repeated array that took it.</param>
/// <param name="Unverified">True when a value it gave is an id the cache holds no record under, written because the alternative says <c>$unverified</c>.</param>
public sealed record CoalesceChoice(string Target, int Alternative, int Of, string Origin, int Values, bool Unverified);

/// <summary>The outcome of rendering one record.</summary>
public sealed record RenderResult
{
    public DeliveryKey? Key { get; init; }

    public required string SourceKey { get; init; }

    public string? TargetId { get; init; }

    public required JsonObject Document { get; init; }

    /// <summary>The canonical JSON of <see cref="Document"/>.</summary>
    public required string Canonical { get; init; }

    /// <summary>The hash of the canonical document.</summary>
    public required string MetadataHash { get; init; }

    /// <summary>Reasons the record cannot be delivered as it stands. Empty means deliverable.</summary>
    public required IReadOnlyList<string> Holds { get; init; }

    /// <summary>What the render consumed from the cache: the dependency trail a later cache version is checked against.</summary>
    public IReadOnlyList<CacheUsage> CacheUsages { get; init; } = [];

    /// <summary>What the render resolved by searching the platform, beside what it read from the cache.</summary>
    public IReadOnlyList<SearchUsage> SearchUsages { get; init; } = [];

    /// <summary>
    /// The record's parent as the render read it (osdu/docs/reference/flow/mapping-parent.md): its id, and the version its
    /// sections were taken from, or that the platform holds none. Null for a record whose mapping reads no parent.
    /// </summary>
    public ParentUsage? Parent { get; init; }

    /// <summary>
    /// The record's children as the render looked for them (osdu/docs/reference/flow/mapping-child.md): each one's id, and
    /// whether the platform held it, so the document links it. Empty for a record whose mapping links none, or whose render
    /// stopped before it reached a <c>$child</c> node.
    /// </summary>
    public IReadOnlyList<ChildUsage> Children { get; init; } = [];

    /// <summary>
    /// The unique segment the record's children's ids share with the id the record's key gives, when the render looked for
    /// any (<see cref="Children"/>): what the ledger keeps so a child landing finds the records that link it. Null when it
    /// looked for none.
    /// </summary>
    public string? ChildLinkKey => Children.Count == 0 ? null : Identity.TargetId.Unique(Children[0].Id);

    /// <summary>
    /// Questions the render needed answered and the run had not asked yet. A result carrying any of these is not
    /// finished: the caller answers them and renders the row again, and the second render finds them known. It is never
    /// delivered as it stands, because the values that depend on them are not in it.
    /// </summary>
    public IReadOnlyList<PlatformQuestion> Unanswered { get; init; } = [];

    /// <summary>True when the render could not finish because the platform has not been asked yet.</summary>
    public bool IsIncomplete => Unanswered.Count > 0;

    /// <summary>
    /// Which alternative each <c>$coalesce</c> node took the value it wrote from. It is not part of the document, which the
    /// ledger hashes, and follows from the same row, mapping version and cache version, so rendering the record again from
    /// what the ledger records tells it again.
    /// </summary>
    public IReadOnlyList<CoalesceChoice> Choices { get; init; } = [];

    /// <summary>
    /// The properties of the record's repeated items a redirect changed (<c>$alsoSet</c>,
    /// osdu/docs/reference/flow/mapping-lookups-redirect-entry.md), each with the value its own node gave and the one the record
    /// carries, in the order the items are written. Empty for a record no redirect changed another property of.
    /// </summary>
    public IReadOnlyList<RedirectChange> Redirects { get; init; } = [];

    /// <summary>
    /// The values the record goes without that nodes of its mapping marked <c>$restrictWhenMissing</c> should give
    /// (osdu/docs/reference/flow/mapping-restricted-access.md), each said once as a hold would say it without its required
    /// clause, in the order the render met them. Empty for a record that has them all. Not part of the document beyond the
    /// ACL it put there (<see cref="Restriction"/>): rendering the record again from what the ledger records tells it again.
    /// </summary>
    public IReadOnlyList<string> Missing { get; init; } = [];

    /// <summary>
    /// The access restriction whose groups are the document's ACL because <see cref="Missing"/> names a value, or null for a
    /// record whose ACL is the one its mapping gives.
    /// </summary>
    public RenderRestriction? Restriction { get; init; }

    public bool IsHeld => Holds.Count > 0 || Key is null;

    /// <summary>
    /// This render written under <paramref name="targetId"/> rather than the id the mapping made from the key: a record an
    /// operator gave a new OSDU id because OSDU lost the one it claimed. The document carries the id, and its canonical text
    /// and hash are of the document as it is sent.
    /// </summary>
    public RenderResult Under(string targetId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetId);
        var document = (JsonObject)Document.DeepClone();
        document["id"] = targetId;
        var normalized = (JsonObject)CanonicalJson.Normalize(document)!;
        var canonical = CanonicalJson.ToString(normalized);
        return this with { TargetId = targetId, Document = normalized, Canonical = canonical, MetadataHash = ContentHash.Of(canonical) };
    }

    /// <summary>
    /// What the mapping's assertions found of the record (osdu/docs/reference/flow/mapping-assertions.md), or null when it
    /// states none. Not part of the document, which the ledger hashes: it travels beside it to the check before sending,
    /// which holds the record for a failure whose action is hold. What an omission left out is already out of the document.
    /// </summary>
    public Validation.AssertionFindings? Assertions { get; init; }

    /// <summary>
    /// What each step of the flow's <c>enrich:</c> added to the document, in the order the steps rendered
    /// (osdu/docs/reference/flow/enrich.md): the paths each set and the items each added, which the record's composition
    /// shows. Empty for a flow that declares no step, or a render that stopped before its steps. Not part of the document's
    /// hash beyond what it put into the document: rendering the record again from what the ledger records tells it again.
    /// </summary>
    public IReadOnlyList<StepContribution> Enrichment { get; init; } = [];

    /// <summary>
    /// The datasets the record's steps register (osdu/docs/reference/flow/enrich-records.md), each with where its
    /// files are and their hash, and what the delivery does with them, which the plan resolves after the render
    /// (<see cref="EnrichParts.Resolve"/>) and the delivery follows; null for a record whose steps register no files.
    /// </summary>
    public EnrichWork? StepWork { get; init; }

    /// <summary>The datasets the record's steps register; empty for a record whose steps register no files.</summary>
    public IReadOnlyList<EnrichPart> StepParts => StepWork?.Parts ?? [];

    /// <summary>
    /// The steps that held and were set aside (<c>onHold: step</c>, osdu/docs/reference/flow/enrich-holds.md), in the order they
    /// render: the record goes ahead with what each added to its last delivery, and the ledger lists it with them held.
    /// </summary>
    public IReadOnlyList<string> StepsSetAside => Enrichment.Where(c => c.SetAside).Select(c => c.Step).ToList();
}

/// <summary>
/// The shape of the records a mapping renders (<see cref="MappingRenderer.Shape"/>): the record with placeholders where
/// values come from a row or the cache, laid out envelope first, and what the placeholders cannot say.
/// </summary>
public sealed record MappingShape(JsonObject Document, IReadOnlyList<string> Notes);
