using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SqlFlow.Core;
using SqlFlow.Delivery.Expressions;
using SqlFlow.Delivery.Templates;

namespace SqlFlow.Delivery.Model;

/// <summary>
/// A mapping (osdu/docs/reference/flow/mapping.md) as it is loaded: which template version it fills, what
/// identifies a record of the incoming dataset, and one entry per template variable its record tree fills, each saying
/// where the value comes from.
/// </summary>
public sealed record MappingDefinition
{
    public const string DocumentTypeName = "mapping";

    public string? SourcePath { get; init; }

    /// <summary>
    /// The file the mapping was read from, as a full path, when it was read from disk: where the template folders it reads
    /// are walked from. Null for a mapping read from the catalog or from text, whose <see cref="SourcePath"/> names it.
    /// </summary>
    public string? Location { get; init; }

    /// <summary>
    /// The document the mapping's templates are read for: the file it was read from, or the path the catalog names it by,
    /// which the folders the catalog recorded for its repository are walked from the same way.
    /// </summary>
    public string? TemplateDocument => Location ?? SourcePath;

    public required string Name { get; init; }

    /// <summary>Semantic version of the mapping. Part of the render context and so of every record's render.</summary>
    public required string Version { get; init; }

    /// <summary>
    /// What the document says about how records render (<see cref="Documents.MappingFingerprint"/>), so an edit made in place
    /// under the same name and version still moves the render context. Null for a definition built in code.
    /// </summary>
    public string? Fingerprint { get; init; }

    /// <summary>
    /// The template version the mapping fills: the one it names, or, when it names the kind alone, the one version of the
    /// kind the nearest template folder on its path holds (osdu/docs/reference/concepts/templates.md, Template folders).
    /// </summary>
    public required TemplateReference Template { get; init; }

    /// <summary>
    /// Whether the document names its template's version (<c>template.version</c>), rather than following the version the
    /// template folders on its path hold. True for a definition built in code.
    /// </summary>
    public bool TemplateVersionNamed { get; init; } = true;

    public string? Description { get; init; }

    /// <summary>
    /// True for an enrichment mapping (<c>enrichment: true</c>, osdu/docs/reference/flow/enrich.md): what an enrichment of
    /// another mapping renders for each record that mapping renders. Of that mapping's kind, it adds paths to the record; of a
    /// dataset kind, it renders the dataset records the enrichment registers the files of its rows as. Either way it keys no
    /// record of its own, so its <see cref="Dataset"/> is <see cref="MappingDataset.None"/>, and writes no access or legal
    /// block, which the record's are, so its <see cref="Envelope"/> is empty. It reads the record as the mapping and the
    /// enrichments before it left it with <c>$base</c>.
    /// </summary>
    public bool Fragment { get; init; }

    /// <summary>
    /// What the mapping adds to every record it renders (<c>enrich:</c>, osdu/docs/reference/flow/enrich.md), in the order the
    /// enrichments render: the order the document lists them in, each moved after every one its <c>after:</c> names. Empty
    /// for a mapping that declares none, and for an enrichment mapping, which declares none of its own.
    /// </summary>
    public IReadOnlyList<MappingEnrichment> Enrich { get; init; } = [];

    /// <summary>
    /// The paths of the record the mapping's <c>$link</c> nodes write at, from the record's root (<c>data.Datasets</c>), each
    /// once, in document order: where its records list what its enrichments register.
    /// </summary>
    public IReadOnlyList<string> LinkPaths() => Entries
        .SelectMany(e => e.ValueNodes)
        .Where(n => n.Source?.Kind == MappingSourceKind.Link)
        .Select(n => n.Target.SchemaPath)
        .Distinct(StringComparer.Ordinal)
        .ToList();

    /// <summary>
    /// The enrichments the mapping links the records of (<c>$link</c>), each once, in ordinal order: those whose ids its
    /// records carry. Empty for a mapping that links none.
    /// </summary>
    public IReadOnlyList<string> LinkNames() => Entries
        .SelectMany(e => e.ValueNodes)
        .Where(n => n.Source is { Kind: MappingSourceKind.Link, LinkName: not null })
        .Select(n => n.Source!.LinkName!)
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToList();

    public required MappingDataset Dataset { get; init; }

    /// <summary>Parameters the mapping accepts from the flow under <c>render.parameters</c>.</summary>
    public IReadOnlyDictionary<string, MappingParameter> Parameters { get; init; } = new Dictionary<string, MappingParameter>(StringComparer.Ordinal);

    /// <summary>
    /// What each <c>search.&lt;name&gt;</c> source searches, by the name entries write it as. Empty for a mapping that
    /// resolves everything out of the cache.
    /// </summary>
    public IReadOnlyDictionary<string, MappingSearch> Searches { get; init; } = new Dictionary<string, MappingSearch>(StringComparer.Ordinal);

    /// <summary>
    /// The records a row is matched to once and read wherever the record needs them (<c>lookups.&lt;name&gt;</c>), by the name
    /// nodes write them as. Empty for a mapping that finds every record where it reads it.
    /// </summary>
    public IReadOnlyDictionary<string, MappingLookup> Lookups { get; init; } = new Dictionary<string, MappingLookup>(StringComparer.Ordinal);

    /// <summary>
    /// The mapping's <c>restrictedAccess</c> (osdu/docs/reference/flow/mapping-restricted-access.md), as written: the name of the
    /// access restriction, registered for the partition the flow delivers to, whose groups a record's ACL becomes while a value a
    /// node marks <c>$restrictWhenMissing</c> is missing. Its text reads a parameter as <c>{$param.&lt;name&gt;}</c>, as a
    /// literal does. Null for a mapping no node of which restricts; a mapping that loads names one exactly when a node does.
    /// </summary>
    public string? RestrictedAccess { get; init; }

    /// <summary>The nodes that restrict the record when their value is missing (<c>$restrictWhenMissing</c>), in document order.</summary>
    public IEnumerable<MappingEntry> RestrictingNodes() => Entries.SelectMany(e => e.ValueNodes).Where(n => n.RestrictWhenMissing);

    /// <summary>
    /// The name of the access restriction <see cref="RestrictedAccess"/> gives with <paramref name="parameter"/>'s values, or null
    /// for a mapping that names none. A parameter the text reads and no value is given for is refused rather than left as a
    /// token, since no restriction is registered under one.
    /// </summary>
    public string? RestrictionName(Func<string, string?> parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        if (RestrictedAccess is null)
        {
            return null;
        }

        if (MappingEntry.ParameterNames(RestrictedAccess).FirstOrDefault(name => string.IsNullOrWhiteSpace(parameter(name))) is { } missing)
        {
            throw new FlowValidationException(
                $"{Reference}: restrictedAccess reads parameter '{missing}', and the flow supplies no value for it under render.parameters, so no access restriction is named for the records it restricts.");
        }

        var name = MappingEntry.ExpandParameters(RestrictedAccess, parameter).Trim();
        return name.Length > 0
            ? name
            : throw new FlowValidationException($"{Reference}: restrictedAccess names no access restriction once its parameters are filled in.");
    }

    /// <summary>The entries, in the order the document lists them.</summary>
    public required IReadOnlyList<MappingEntry> Entries { get; init; }

    /// <summary>
    /// Every type of the partition's cache the mapping reads, in name order: those its cache sources read and their findBy
    /// lines compare, those a replace reads its table from, and those the tokens of an id modifier read, whatever the entry's
    /// source. A mapping that reads none of
    /// them renders against no cache at all; one that reads any renders against a version, whose label enters its records'
    /// render context. The render, lineage and the intake all ask this one question, so none of them misses a type.
    /// </summary>
    public IReadOnlyList<string> CacheTypesRead() => CacheTypesReadBy(Entries);

    /// <summary>The cached types <paramref name="entries"/> read, as <see cref="CacheTypesRead"/> counts them.</summary>
    public static IReadOnlyList<string> CacheTypesReadBy(IEnumerable<MappingEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var types = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries.SelectMany(e => e.ValueNodes))
        {
            if (entry.Source is { Kind: MappingSourceKind.Cache, CacheType: { } type })
            {
                types.Add(type);
                foreach (var find in entry.FindBy)
                {
                    types.Add(find.Type);
                }
            }

            var operandLookup = entry.FindAll?.Operand.Lookup;
            if (operandLookup is not null)
            {
                types.Add(operandLookup.CacheType);
            }

            foreach (var modifier in entry.Modifiers.Concat(operandLookup?.Modifiers ?? []))
            {
                if (modifier.Table is { } table)
                {
                    types.Add(table.CacheType);
                }

                if (modifier.Id is { } id)
                {
                    types.UnionWith(id.CacheTypes);
                }
            }
        }

        return types.ToList();
    }

    /// <summary>
    /// The paths the mapping reads in its records' parent (<c>$parent</c>), each once, in ordinal order: what a run reads of the
    /// parent record, and empty for a mapping that reads none (osdu/docs/reference/flow/mapping-parent.md).
    /// </summary>
    public IReadOnlyList<string> ParentPaths() => Entries
        .SelectMany(e => e.ValueNodes)
        .Where(n => n.Source is { Kind: MappingSourceKind.Parent, ParentPath: not null })
        .Select(n => n.Source!.ParentPath!)
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToList();

    /// <summary>True when the mapping reads a section of its records' parent.</summary>
    public bool ReadsParent => Entries.SelectMany(e => e.ValueNodes).Any(n => n.Source?.Kind == MappingSourceKind.Parent);

    /// <summary>
    /// The kinds whose records the mapping links its records to as their children (<c>$child</c>), each once, in ordinal order:
    /// what a run looks for of each record, and empty for a mapping that links none (osdu/docs/reference/flow/mapping-child.md).
    /// </summary>
    public IReadOnlyList<string> ChildKinds() => Entries
        .SelectMany(e => e.ValueNodes)
        .Where(n => n.Source is { Kind: MappingSourceKind.Child, ChildKind: not null })
        .Select(n => n.Source!.ChildKind!)
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToList();

    /// <summary>True when the mapping links its records to a child of theirs.</summary>
    public bool LinksChildren => Entries.SelectMany(e => e.ValueNodes).Any(n => n.Source?.Kind == MappingSourceKind.Child);

    /// <summary>
    /// The paths a fragment reads of the record as the steps before it left it (<c>$base</c>), each once, in ordinal order;
    /// empty for a mapping that reads none (osdu/docs/reference/flow/enrich.md).
    /// </summary>
    public IReadOnlyList<string> BasePaths() => Entries
        .SelectMany(e => e.ValueNodes)
        .Where(n => n.Source is { Kind: MappingSourceKind.Base, BasePath: not null })
        .Select(n => n.Source!.BasePath!)
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToList();

    /// <summary>The access list and legal block, as the static entries for them declare them (parameter tokens unexpanded).</summary>
    public required MappingEnvelope Envelope { get; init; }

    public string Reference => Name + "@" + Version;

    /// <summary>The OSDU kind of the records the mapping renders.</summary>
    public string Kind => Template.Kind;

    public string EntityType => Identity.TargetId.EntityTypeFromKind(Kind);

    /// <summary>
    /// The OSDU id a record of the row keyed <paramref name="key"/> is delivered under in <paramref name="partition"/>: made from
    /// the delivery key, as every mapping's is unless it says otherwise, or under <c>dataset.idFrom: key</c> from the key's own
    /// values; null when those values make no id, with why in <paramref name="problem"/>.
    /// </summary>
    public string? RecordIdOf(string partition, Identity.DeliveryKey key, IReadOnlyList<string?> keyValues, out string? problem)
    {
        problem = null;
        return Dataset.IdFrom == MappingIdSource.DeliveryKey
            ? Identity.TargetId.Compose(partition, EntityType, key)
            : Identity.TargetId.ComposeFromKey(partition, EntityType, keyValues, out problem);
    }

    /// <summary>The OSDU id a record of the row keyed <paramref name="key"/> is delivered under, or null when its key makes none.</summary>
    public string? RecordIdOf(string partition, Identity.DeliveryKey key, IReadOnlyList<string?> keyValues) => RecordIdOf(partition, key, keyValues, out _);

    /// <summary>The child datasets the mapping's repeaters read, in the order they are first named.</summary>
    public IReadOnlyList<string> ChildDatasets => Entries
        .Where(e => e.IsRepeater)
        .Select(e => e.Source!.Child!)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>
    /// Every assertion the mapping states, with the entry that states it, in document order: those of every node, the
    /// properties of a list of objects' items included (osdu/docs/reference/flow/mapping-assertions.md).
    /// </summary>
    public IEnumerable<(MappingEntry Entry, NodeAssertion Assertion)> Assertions()
        => Entries.SelectMany(e => e.Fillers).SelectMany(entry => entry.Assertions.Select(assertion => (entry, assertion)));

    /// <summary>The entries written into each item of a repeater's array.</summary>
    public IEnumerable<MappingEntry> ItemEntries(MappingEntry repeater)
    {
        ArgumentNullException.ThrowIfNull(repeater);
        return Entries.Where(e => repeater.Target.Equals(e.Target.Repeater));
    }
}

/// <summary>
/// One enrichment a mapping declares (<c>enrich.&lt;name&gt;</c>, osdu/docs/reference/flow/enrich.md): what it adds to every
/// record the mapping renders, from rows of its own. Its enrichment mapping, of the record's own kind, adds paths to the
/// record; of a dataset kind, it renders the dataset each row's files are registered as, which the record links with
/// <c>$link</c>. The flow binds its rows and files (<c>source.datasets.&lt;name&gt;</c>); the mapping says what they become.
/// </summary>
public sealed record MappingEnrichment
{
    /// <summary>The enrichment's name: the child dataset its rows are read as, and what messages and the ledger name it by.</summary>
    public required string Name { get; init; }

    public string? Description { get; init; }

    /// <summary>
    /// How many rows of the child dataset named after it one record takes (<c>rows:</c>); null for an enrichment that reads
    /// none, which renders from what the record holds and the mapping's parameters.
    /// </summary>
    public EnrichRows? Rows { get; init; }

    /// <summary>
    /// The enrichment mapping it renders, pinned as <c>Name@version</c> (<c>mapping:</c>); null for one that names the
    /// record's bulk data alone (<see cref="Bulk"/>).
    /// </summary>
    public string? Mapping { get; init; }

    /// <summary>
    /// The columns of a row that tell its dataset from the enrichment's other rows' (<c>key:</c>): required for an
    /// enrichment registering datasets from many rows, and refused for one taking one row.
    /// </summary>
    public IReadOnlyList<string> Key { get; init; } = [];

    /// <summary>The enrichments this one renders after, beside the order the mapping lists them in.</summary>
    public IReadOnlyList<string> After { get; init; } = [];

    /// <summary>What its hold does (<c>onHold:</c>): hold the record (the default), or set the enrichment aside.</summary>
    public EnrichHold OnHold { get; init; } = EnrichHold.Record;

    /// <summary>
    /// True when the files its one row names are the record's DDMS bulk data (<c>bulk: true</c>,
    /// osdu/docs/reference/flow/enrich-bulk.md).
    /// </summary>
    public bool Bulk { get; init; }
}

/// <summary>
/// The four envelope values OSDU requires on every record, which a mapping gives as static lists. A mapping of a DSPDM
/// business object's rows (<see cref="DspdmKinds"/>) has none: its rows are no OSDU records.
/// </summary>
public sealed record MappingEnvelope(
    IReadOnlyList<string> Owners, IReadOnlyList<string> Viewers, IReadOnlyList<string> LegalTags, IReadOnlyList<string> OtherRelevantDataCountries);

/// <summary>What identifies a record of the incoming dataset.</summary>
public sealed record MappingDataset
{
    /// <summary>The source system, entering the delivery key.</summary>
    public required string System { get; init; }

    /// <summary>The columns of the dataset's row the delivery key is derived from, in order.</summary>
    public required IReadOnlyList<string> Key { get; init; }

    /// <summary>Display text with <c>{column}</c> tokens naming columns of the dataset's own row, for the ledger and the GUI; never part of the record.</summary>
    public string? Label { get; init; }

    /// <summary>The columns of the dataset's own row <see cref="Label"/> reads.</summary>
    public IReadOnlyList<string> ReadColumns()
        => string.IsNullOrWhiteSpace(Label)
            ? []
            : Documents.MappingMapper.LabelToken().Matches(Label).Select(m => m.Groups["column"].Value).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>
    /// The display label of a row, its <see cref="Label"/> filled from what <paramref name="column"/> reads of it; null when it
    /// comes to nothing. Display only: it is stored on the ledger record for search and never enters the record or its hash.
    /// </summary>
    public string? LabelOf(Func<string, string?> column)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (string.IsNullOrWhiteSpace(Label))
        {
            return null;
        }

        var label = Documents.MappingMapper.LabelToken().Replace(Label, m => column(m.Groups["column"].Value) ?? string.Empty).Trim();
        return label.Length == 0 ? null : label.Length <= 400 ? label : label[..400];
    }

    /// <summary>
    /// The dataset's own columns whose values identify the record to a person (a wellbore id, a well name, a survey
    /// name), without the <c>dataset.</c> prefix. The ledger indexes each value so the record is found by it across
    /// every flow; search only, never part of the record.
    /// </summary>
    public IReadOnlyList<string> Identity { get; init; } = [];

    /// <summary>
    /// What the unique segment of every record's OSDU id is made from (<c>dataset.idFrom</c>): the delivery key, unless the
    /// mapping says the key's own values. Either way the ledger keys the record by its delivery key.
    /// </summary>
    public MappingIdSource IdFrom { get; init; } = MappingIdSource.DeliveryKey;

    /// <summary>
    /// The rules the mapping states on the rows it renders from (<c>dataset.assert</c>,
    /// osdu/docs/reference/flow/mapping-dataset-assertions.md), in document order: those judged as each record renders, over its
    /// own row or its rows of a child dataset, and those judged once a run over the record table's rows.
    /// </summary>
    public IReadOnlyList<DatasetAssertion> Assertions { get; init; } = [];

    /// <summary>
    /// The dataset of a fragment (<see cref="MappingDefinition.Fragment"/>), which keys no record of its own: no system and no
    /// key columns. Nothing derives a key, a label or an id from it, since a fragment only ever renders into a record the flow's
    /// own mapping keyed.
    /// </summary>
    public static MappingDataset None { get; } = new() { System = string.Empty, Key = [] };
}

/// <summary>What the unique segment of a mapping's OSDU ids is made from (<c>dataset.idFrom</c>).</summary>
public enum MappingIdSource
{
    /// <summary>The delivery key, 32 hexadecimal digits (<c>dev:master-data--Wellbore:6f1c...</c>): every mapping's, unless it says otherwise.</summary>
    DeliveryKey,

    /// <summary>
    /// The values of <c>dataset.key</c>, percent-encoded (<c>dev:reference-data--ExternalUnitOfMeasure:WELLDB::G%2FCC</c>), so
    /// the id reads as the code it stands for (<see cref="Identity.TargetId.ComposeFromKey"/>).
    /// </summary>
    Key,
}

public sealed record MappingParameter
{
    public bool Required { get; init; }

    public string? Default { get; init; }

    public string? Description { get; init; }
}

/// <summary>A column of the dataset's row (<c>dataset.log_source</c>) or of a child dataset's row (<c>dataset.curves.curve_id</c>).</summary>
public sealed record DatasetColumn(string? Child, string Column)
{
    public const string Prefix = "dataset";

    public override string ToString() => Child is null ? $"{Prefix}.{Column}" : $"{Prefix}.{Child}.{Column}";
}

public enum MappingSourceKind
{
    /// <summary>A column of the dataset's row or of a child dataset's row.</summary>
    DatasetColumn,

    /// <summary>The rows of a child dataset, one array item each: a repeater.</summary>
    DatasetRows,

    /// <summary>A field of a cached record.</summary>
    Cache,

    /// <summary>
    /// A field of a record the platform is searched for as the run needs it, rather than one captured into the
    /// partition's cache. For a set that is business data rather than a vocabulary: a partition's wellbores grow
    /// without bound and change constantly, so capturing them to answer one lookup costs more every day, while the
    /// units and the type codes a cache is for are closed sets that a capture holds cheaply.
    /// </summary>
    Search,

    /// <summary>A value an expression computes from the row, the dataset's own row and the parameters (<c>$expr</c>).</summary>
    Expression,

    /// <summary>
    /// A section of the record's parent (<c>$parent</c>, osdu/docs/reference/flow/mapping-parent.md): the record of the kind
    /// the mapping's template is linked to (<see cref="Templates.TemplateParent"/>), whose OSDU id is the record's own with
    /// the parent's entity type, read from the platform as the run needs it. A custom template's record takes from it what
    /// the canonical record holds, such as the bulk data a domain service wrote there.
    /// </summary>
    Parent,

    /// <summary>
    /// The reference to one of the record's children (<c>$child</c>, osdu/docs/reference/flow/mapping-child.md): the record of a
    /// kind whose template is linked to the mapping's own kind, whose OSDU id is the record's own with the child's entity type,
    /// looked for on the platform as the run needs it. A canonical record links the custom records that stand beside it, and
    /// is written without the link while the child is not there.
    /// </summary>
    Child,

    /// <summary>
    /// A section of the record an enrichment mapping renders into or beside (<c>$base</c>, osdu/docs/reference/flow/enrich.md):
    /// the record as its mapping rendered it and the enrichments before this one added to it, read as the enrichment renders,
    /// never from the platform.
    /// </summary>
    Base,

    /// <summary>
    /// The ids of the records an enrichment of the mapping registers for the record (<c>$link</c>,
    /// osdu/docs/reference/flow/enrich-records.md), each with the version separator and no version: made from the record's own
    /// id, the enrichment and its row, so the record links them from its first delivery.
    /// </summary>
    Link,
}

/// <summary>Where an entry's value comes from.</summary>
public sealed record MappingSource
{
    public const string CachePrefix = "cache";

    /// <summary>The prefix of a source resolved by searching the platform: <c>search.Wellbore.id</c>.</summary>
    public const string SearchPrefix = "search";

    /// <summary>The prefix a section of the record's parent is named with: <c>parent.data.DDMSDatasets</c>.</summary>
    public const string ParentPrefix = "parent";

    /// <summary>The prefix the reference to one of the record's children is named with: <c>child.welldb:wks:work-product-component--WellLogDetail:1.0.0</c>.</summary>
    public const string ChildPrefix = "child";

    /// <summary>The prefix a section of the record a fragment adds to is named with: <c>base.data.Name</c>.</summary>
    public const string BasePrefix = "base";

    /// <summary>The prefix the ids an enrichment registers are named with: <c>link.lasfile</c>.</summary>
    public const string LinkPrefix = "link";

    public required MappingSourceKind Kind { get; init; }

    /// <summary>The column a dataset column source reads.</summary>
    public DatasetColumn? Column { get; init; }

    /// <summary>For an expression source: the expression that computes the value.</summary>
    public MappingExpression? Expression { get; init; }

    /// <summary>The child dataset a repeater reads.</summary>
    public string? Child { get; init; }

    /// <summary>The cached type a cache source reads (<c>UnitOfMeasure</c>).</summary>
    public string? CacheType { get; init; }

    /// <summary>The cached field a cache source reads: <c>id</c> for the record id, or a field or path into one.</summary>
    public string? CacheField { get; init; }

    /// <summary>
    /// For a parent source: the path of the section it reads in the parent record, from the record's root, as the record
    /// writes it (<c>data.DDMSDatasets</c>, <c>data.ExtensionProperties.wdms</c>, <c>acl</c>).
    /// </summary>
    public string? ParentPath { get; init; }

    /// <summary>
    /// For a child source: the kind of the child it links to, as written (<c>welldb:wks:work-product-component--WellLogDetail:1.0.0</c>),
    /// a kind whose template names the mapping's own kind as its parent.
    /// </summary>
    public string? ChildKind { get; init; }

    /// <summary>
    /// For a base source: the path of the section it reads in the record the fragment adds to, from the record's root, as
    /// the record writes it (<c>data.Name</c>, <c>data.Datasets</c>).
    /// </summary>
    public string? BasePath { get; init; }

    /// <summary>For a link source: the enrichment of the mapping whose records' ids it gives (<c>lasfile</c>).</summary>
    public string? LinkName { get; init; }

    /// <summary>
    /// For a node written with <c>$lookup</c>, the lookup it reads (<see cref="MappingDefinition.Lookups"/>): its cached type
    /// is the lookup's, and the entry carries the lookup's findBy lines and modifiers, so it finds the record every other
    /// reader of the lookup finds. Null for any other source.
    /// </summary>
    public string? Lookup { get; init; }

    /// <summary>The prefix this source is written with: <c>cache</c> or <c>search</c>.</summary>
    public string Prefix => Kind == MappingSourceKind.Search ? SearchPrefix : CachePrefix;

    public override string ToString() => Kind switch
    {
        MappingSourceKind.DatasetColumn => Column!.ToString(),
        MappingSourceKind.DatasetRows => $"{DatasetColumn.Prefix}.{Child}",
        MappingSourceKind.Expression => Expression!.Text,
        MappingSourceKind.Parent => $"{ParentPrefix}.{ParentPath}",
        MappingSourceKind.Child => $"{ChildPrefix}.{ChildKind}",
        MappingSourceKind.Base => $"{BasePrefix}.{BasePath}",
        MappingSourceKind.Link => $"{LinkPrefix}.{LinkName}",
        _ when Lookup is not null => $"{MappingLookup.Prefix}.{Lookup}.{CacheField}",
        _ => $"{Prefix}.{CacheType}.{CacheField}",
    };

    /// <summary>True when the source reads the row it is evaluated for: a column, or an expression over it.</summary>
    public bool ReadsRow => Kind is MappingSourceKind.DatasetColumn or MappingSourceKind.Expression;

    /// <summary>True when a resolved source reads the record id, which renders in the reference form OSDU relationships use.</summary>
    public bool ReadsRecordId
        => Kind is MappingSourceKind.Cache or MappingSourceKind.Search && string.Equals(CacheField, "id", StringComparison.Ordinal);

    /// <summary>True when this source is resolved by matching a record, whether from the cache or from a search.</summary>
    public bool Resolves => Kind is MappingSourceKind.Cache or MappingSourceKind.Search;
}

/// <summary>
/// One line of a cache or a search source's <c>findBy</c>: the field compared, and the dataset value or literal it must
/// equal. <see cref="Type"/> is the cached type, or the search, the line compares a record of. A line of a cache source may
/// compare several fields at once (<c>Well = well_name and Mnemonic = curve_mnemonic</c>): this line holds the first
/// comparison and <see cref="And"/> the rest, and a record is found by the line only when it meets all of them.
/// </summary>
public sealed record FindBy(string Type, string Field, DatasetColumn? Column, string? Literal)
{
    /// <summary>The prefix the line is written with: <c>cache</c>, or <c>search</c> for a line of a search source.</summary>
    public string Prefix { get; init; } = MappingSource.CachePrefix;

    /// <summary>
    /// The comparisons after the first on a line written with <c>and</c>, in the order written, each of one field and with
    /// none of its own. Empty for a line of one comparison, which every search line is.
    /// </summary>
    public IReadOnlyList<FindBy> And { get; init; } = [];

    /// <summary>Every comparison the line makes, the first one first: this line alone, or this line and its <see cref="And"/>.</summary>
    public IReadOnlyList<FindBy> Comparisons => And.Count == 0 ? [this] : [this, .. And];

    /// <summary>True when the line compares several fields, each of which a record must meet.</summary>
    public bool IsComposite => And.Count > 0;

    public override string ToString()
        => string.Join(" and ", Comparisons.Select(c => $"{c.Prefix}.{c.Type}.{c.Field} = {(c.Column is not null ? c.Column.ToString() : "'" + c.Literal + "'")}"));
}

/// <summary>
/// One line of a cache node's or a lookup's <c>$redirect</c> (osdu/docs/reference/flow/mapping-lookups-redirect.md): the
/// record the node's findBy lines found is replaced by the record of the same type whose fields hold what the found record
/// holds at its own, one field (<c>id = RedirectTo</c>) or several joined by <c>and</c>
/// (<c>NameAlias.AliasName = RedirectAlias and NameAlias.AliasNameTypeID = RedirectAliasSet</c>), compared as a findBy line
/// compares them. A line applies to a record holding a value at every one of its own fields; the lines are tried in order,
/// and a record none applies to is the one the node reads.
/// </summary>
/// <param name="Comparisons">
/// Each field of the record to use, with the field of the found record whose value it must hold, in the order written. For a
/// redirect read from an entry (<see cref="Entry"/>), the <c>$to</c> line's: each field of the record to use, with the field
/// of the entry, its path from the record (<c>NameAliasRedirect.RedirectAliasName</c>), whose value it must hold.
/// </param>
public sealed record RedirectBy(IReadOnlyList<RedirectComparison> Comparisons)
{
    /// <summary>
    /// For a redirect read from one entry of a list the record found holds (<c>$redirect: { $entry: ..., $to: ... }</c>): the
    /// list, and how its entry is chosen by the alias the record was found by. Null for a line read from fields of the record
    /// itself, which every redirect of a lookup table's rows and of a dimension's dataset is.
    /// </summary>
    public RedirectEntry? Entry { get; init; }

    public override string ToString() => Entry is null
        ? string.Join(" and ", Comparisons)
        : $"$entry: {Entry}; $to: {string.Join(" and ", Comparisons)}";
}

/// <summary>
/// How a <c>$redirect</c> read from an entry of a list chooses the entry (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md):
/// the list the record holds (<c>NameAliasRedirect</c>, cached whole), and each field of an entry with the field of the record
/// whose value the entry must hold there, the value the lookup compared at that field to find the record
/// (<c>NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID</c>).
/// The fields of the record are the ones the <c>$to</c> line names the record to use by, so the alias an entry names is
/// looked up among the entries of the record it leads to by the same fields.
/// </summary>
/// <param name="List">The path of the list in the record, as the cache keeps it: the leading path every field of the entry shares.</param>
/// <param name="Key">
/// Each field of an entry, its path from the record, with the field of the record whose value it must hold, in the order
/// written; both as the cache keeps them, without <c>data.</c>.
/// </param>
public sealed record RedirectEntry(string List, IReadOnlyList<RedirectComparison> Key)
{
    /// <summary>
    /// The path inside an entry of a field named by its path from the record, as the cache keeps it: <c>AliasName</c> of
    /// <c>NameAliasRedirect.AliasName</c>.
    /// </summary>
    public string Inside(string field)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        return field.Length > List.Length + 1 && field.StartsWith(List + ".", StringComparison.OrdinalIgnoreCase)
            ? field[(List.Length + 1)..]
            : throw new ArgumentException($"'{field}' is not a field of an entry of {List}.", nameof(field));
    }

    public override string ToString() => string.Join(" and ", Key);
}

/// <summary>
/// One line of a node's <c>$alsoSet</c> (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md, Changing what belongs
/// with the value): a property of the item the node is in, given the value the entry its <c>$redirect</c> follows holds at a
/// field, <c>CurveID: RedirectCurveID</c>. The property keeps the value of its own node where no entry is followed, and
/// where the entry followed holds nothing at the field.
/// </summary>
/// <param name="Target">The property set, in the item the node is in.</param>
/// <param name="Field">The field read, its path inside an entry of the list as the cache keeps it (<c>RedirectCurveID</c>).</param>
public sealed record AlsoSet(TemplatePath Target, string Field)
{
    public override string ToString() => $"{string.Join('.', Target.WithinItem)}: {Field}";
}

/// <summary>One comparison of a <see cref="RedirectBy"/> line: a field of the record to use, and the field of the found record whose value it must hold.</summary>
/// <param name="Field">The field of the record redirected to, as a findBy line names it.</param>
/// <param name="From">The field of the record found whose value names it.</param>
public sealed record RedirectComparison(string Field, string From)
{
    public override string ToString() => $"{Field} = {From}";
}

/// <summary>
/// A record a mapping finds once for a row and reads wherever the record needs it (<c>lookups.&lt;name&gt;</c>): a cached
/// type, and the findBy lines, tried in order, that find the row's record in it. Every node reading the lookup reads the
/// record those lines find, so an id the record writes and a value derived from that record never come from two
/// different records. A lookup reads the dataset's own row.
/// </summary>
public sealed record MappingLookup
{
    /// <summary>How a lookup is named where it is read: <c>$lookup: wellbore.id</c>, <c>$lookup.wellbore.GeoContexts.FieldID</c>.</summary>
    public const string Prefix = "lookup";

    /// <summary>The name nodes read the lookup by.</summary>
    public required string Name { get; init; }

    /// <summary>The cached type the record is found in.</summary>
    public required string CacheType { get; init; }

    /// <summary>The lines that find the record, tried in order until one finds exactly one.</summary>
    public required IReadOnlyList<FindBy> FindBy { get; init; }

    /// <summary>The modifiers applied to the dataset value each line compares.</summary>
    public IReadOnlyList<Modifier> Modifiers { get; init; } = [];

    /// <summary>The <c>$redirect</c> lines that replace the record the lines found by another of the type; none redirects nothing.</summary>
    public IReadOnlyList<RedirectBy> Redirect { get; init; } = [];

    /// <summary>A last matching attempt with punctuation and spacing folded away, for names.</summary>
    public bool IgnoreSeparators { get; init; }

    /// <summary>
    /// <c>$caseSensitive: true</c>: a value is matched as written, case included, and never again once case is ignored, for
    /// codes and keys whose case tells records apart. Never set beside <see cref="IgnoreSeparators"/>.
    /// </summary>
    public bool CaseSensitive { get; init; }

    public string? Description { get; init; }

    /// <summary>Every dataset column the lookup's lines and modifiers read.</summary>
    public IEnumerable<DatasetColumn> Columns
        => FindBy.SelectMany(f => f.Comparisons).Where(f => f.Column is not null).Select(f => f.Column!)
            .Concat(Modifiers.Where(m => m.Id is not null).SelectMany(m => m.Id!.Columns));
}

/// <summary>
/// What the key condition of a <c>$findAll</c> compares a cached field with: a dataset column, a fixed text, or a path of
/// the record a lookup finds (<c>$lookup.wellbore.GeoContexts.FieldID</c>), whose every value is a key of its own.
/// </summary>
public sealed record FindAllOperand(DatasetColumn? Column, string? Literal, MappingLookup? Lookup, string? LookupPath)
{
    public override string ToString() => Column is not null
        ? Column.ToString()
        : Lookup is not null ? $"${MappingLookup.Prefix}.{Lookup.Name}.{LookupPath}" : $"'{Literal}'";
}

/// <summary>
/// A <c>$findAll</c>: the rows of a cached type a node reads every one of. A row is read when its <see cref="Field"/> holds
/// one of the values <see cref="Operand"/> gives (without regard to case, since a key names the same thing however it is
/// written), every field <see cref="Empty"/> names holds nothing, and every line of <see cref="Contains"/> holds. The node
/// gives the field it reads from each of those rows, as a list.
/// </summary>
/// <param name="Type">The cached type whose rows are read.</param>
/// <param name="Field">The field the key condition compares.</param>
/// <param name="Operand">What the field must hold.</param>
/// <param name="Empty">The fields a row must hold nothing under, in the order they are written.</param>
public sealed record FindAllQuery(string Type, string Field, FindAllOperand Operand, IReadOnlyList<string> Empty)
{
    /// <summary>The lines comparing two fields of the same row, in the order they are written.</summary>
    public IReadOnlyList<FindAllContains> Contains { get; init; } = [];

    public override string ToString()
        => string.Join(" and ", Empty.Select(field => $"{field} is empty").Concat(Contains.Select(line => line.ToString())).Prepend($"{Field} = {Operand}"));
}

/// <summary>
/// A <c>$findAll</c> line comparing two fields of the same row, <c>GroupName contains CountryName</c>: a row meets it when a
/// value under <see cref="Field"/> holds a value under <see cref="Part"/>, both compared by their letters and digits alone
/// and ignoring case (<c>dataoffice unitedkingdom seismic</c> holds <c>United Kingdom</c>). A row holding nothing under
/// either field does not meet it, since every text would hold an empty part.
/// </summary>
/// <param name="Field">The field whose text must hold the other's.</param>
/// <param name="Part">The field whose text must be found in it.</param>
public sealed record FindAllContains(string Field, string Part)
{
    /// <summary>The word a line compares its two fields with.</summary>
    public const string Word = "contains";

    public override string ToString() => $"{Field} {Word} {Part}";
}

public enum ModifierKind
{
    Trim,
    Upper,
    Lower,
    Split,
    Replace,
    Equals,
    Date,
    Number,

    /// <summary>Builds an OSDU id from a template (<see cref="IdTemplate"/>); always the last modifier.</summary>
    Id,

    /// <summary>
    /// Builds a reference to a record of the entity type the property points to, in the flow's partition, whose code is
    /// the value: the id template <c>{$param.dataPartition}:&lt;entity type&gt;:{$value}:</c> written for you. Always the
    /// last modifier.
    /// </summary>
    Ref,
}

/// <summary>One change to an incoming dataset value.</summary>
public sealed record Modifier
{
    public required ModifierKind Kind { get; init; }

    /// <summary>For split: the separator; a single space splits on any run of whitespace.</summary>
    public string? Separator { get; init; }

    /// <summary>For split: which part to keep, counting from one.</summary>
    public int? Part { get; init; }

    /// <summary>
    /// For replace: incoming values and what each becomes. A null value becomes no value, so the entry's required flag
    /// decides; what a value the table does not list becomes is <see cref="Otherwise"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string?> Replacements { get; init; } = new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>For replace: what a value the table does not list becomes; by default it passes on unchanged.</summary>
    public ReplaceFallback Otherwise { get; init; } = ReplaceFallback.Keep;

    /// <summary>
    /// For replace: the cached type the table is read from, in place of <see cref="Replacements"/>: a value is matched on
    /// one of its fields and replaced by another of the matched row. Null for a table written in the mapping.
    /// </summary>
    public CachedReplaceTable? Table { get; init; }

    /// <summary>
    /// For replace (<c>caseSensitive: true</c> beside it): a value is matched against the table's keys as written, case
    /// included, and never again once case is ignored, so <c>GR</c> and <c>gr</c> are two entries and a value written in a
    /// third way is not listed.
    /// </summary>
    public bool CaseSensitive { get; init; }

    /// <summary>For equals: the text the value is compared with; for date: the .NET format the value is written in, or null for an ISO 8601 date or date-time.</summary>
    public string? Text { get; init; }

    /// <summary>For number: the separator before the decimals, '.' or ','.</summary>
    public string? DecimalSeparator { get; init; }

    /// <summary>For number: the separator between groups of three digits, or null when the value is written without one.</summary>
    public string? GroupSeparator { get; init; }

    /// <summary>
    /// For id: the template the id is built from. For ref: the same, once the entity type is known; null until a render or
    /// the preflight reads it off the template variable the node fills.
    /// </summary>
    public IdTemplate? Id { get; init; }

    /// <summary>
    /// For ref: the entity type the reference names, as written (<c>UnitOfMeasure</c>, or in full
    /// <c>reference-data--UnitOfMeasure</c>), or null to take the one the template variable points to.
    /// </summary>
    public string? EntityType { get; init; }

    /// <summary>True for the modifiers that build the id a node writes, id and ref, which are always last.</summary>
    public bool BuildsId => Kind is ModifierKind.Id or ModifierKind.Ref;

    public override string ToString() => Kind switch
    {
        ModifierKind.Ref => EntityType is null ? "ref" : $"ref({EntityType})",
        ModifierKind.Split => $"split(separator '{Separator}', part {Part})",
        ModifierKind.Replace when Table is { } table => $"replace from {table}"
            + (Otherwise.Kind == ReplaceFallbackKind.Keep ? string.Empty : $", otherwise {Otherwise}")
            + (CaseSensitive ? ", case sensitive" : string.Empty),
        ModifierKind.Replace => "replace(" + string.Join(", ", Replacements.Select(kv => kv.Key + ": " + (kv.Value ?? "~")))
            + (Otherwise.Kind == ReplaceFallbackKind.Keep ? string.Empty : $"; otherwise {Otherwise}")
            + (CaseSensitive ? "; case sensitive" : string.Empty) + ")",
        ModifierKind.Equals => $"equals({Text})",
        ModifierKind.Date => Text is null ? "date" : $"date({Text})",
        ModifierKind.Number when GroupSeparator is null && DecimalSeparator is null or "." => "number",
        ModifierKind.Number => $"number(decimal '{DecimalSeparator ?? "."}'" + (GroupSeparator is null ? string.Empty : $", group '{GroupSeparator}'") + ")",
        ModifierKind.Id => $"id({Id})",
        _ => Kind.ToString().ToLowerInvariant(),
    };
}

/// <summary>
/// A replace reading its table from the partition's cache (<c>replace: $cache.CurveDictionary</c>): the value is matched on
/// <see cref="Match"/> and replaced by the matched row's <see cref="Field"/>. Either may be left for the cached type to
/// decide: a lookup table matches on its key, and replaces by the one field it holds beside it (a dictionary of pairs'
/// value).
/// </summary>
/// <param name="CacheType">The cached type the table is read from.</param>
/// <param name="Match">The field a value is matched on, or null for the type's key.</param>
/// <param name="Field">The field of the matched row a value is replaced by, or null for the one field beside the key.</param>
public sealed record CachedReplaceTable(string CacheType, string? Match, string? Field)
{
    /// <summary>The table as the mapping names it, with the fields it names: <c>$cache.CurveDictionary (mnemonic to log_curve_family_id)</c>.</summary>
    public override string ToString()
        => $"${MappingSource.CachePrefix}.{CacheType}" + (Match is null && Field is null ? string.Empty : $" ({Match ?? "its key"} to {Field ?? "its value"})");
}

/// <summary>What a replace does with a value its table does not list.</summary>
public enum ReplaceFallbackKind
{
    /// <summary>The value passes on unchanged, trimmed.</summary>
    Keep,

    /// <summary>The value becomes no value, so the entry's required flag decides what that does.</summary>
    Empty,

    /// <summary>The value becomes a fixed text.</summary>
    Text,
}

/// <summary>
/// A replace's <c>otherwise</c>: what a value its table does not list becomes. It applies only to a value that is there and
/// unlisted; an empty incoming value stays empty, and a listed value that becomes no value is not "unlisted".
/// </summary>
public sealed record ReplaceFallback(ReplaceFallbackKind Kind, string? Text = null)
{
    /// <summary>An unlisted value passes on unchanged: what a replace without <c>otherwise</c> does.</summary>
    public static ReplaceFallback Keep { get; } = new(ReplaceFallbackKind.Keep);

    /// <summary>An unlisted value becomes no value (<c>otherwise: ~</c>).</summary>
    public static ReplaceFallback Empty { get; } = new(ReplaceFallbackKind.Empty);

    /// <summary>An unlisted value becomes <paramref name="text"/>; text that is empty or blank is no value.</summary>
    public static ReplaceFallback Of(string? text)
        => string.IsNullOrWhiteSpace(text) ? Empty : new ReplaceFallback(ReplaceFallbackKind.Text, text);

    public override string ToString() => Kind switch
    {
        ReplaceFallbackKind.Keep => "keep",
        ReplaceFallbackKind.Empty => "~",
        _ => Text ?? string.Empty,
    };
}

/// <summary>One mapping entry: a template variable and where its value comes from.</summary>
public sealed partial record MappingEntry
{
    /// <summary>
    /// The entry's position in the record tree, in document order. An alternative or an item carries its node's; a property
    /// of an item of a list of objects is numbered by its place in the item.
    /// </summary>
    public required int Index { get; init; }

    /// <summary>Where the document writes the entry (<c>record.data.Curves.item.CurveUnit</c>), for messages.</summary>
    public string? Location { get; init; }

    public required TemplatePath Target { get; init; }

    /// <summary>The source, or null for a static entry.</summary>
    public MappingSource? Source { get; init; }

    /// <summary>The static value, or null for an entry with a source.</summary>
    public JsonNode? Static { get; init; }

    public IReadOnlyList<FindBy> FindBy { get; init; } = [];

    /// <summary>
    /// For a cache node written with <c>$findAll</c> in place of <c>$findBy</c>: the rows it reads every one of, giving the
    /// field it reads from each as a list. Null for any other node.
    /// </summary>
    public FindAllQuery? FindAll { get; init; }

    /// <summary>
    /// For a cache node found by <c>$findBy</c>, or one reading a lookup: the <c>$redirect</c> lines that replace the record
    /// found by another of the type, which the node then reads (<see cref="RedirectBy"/>). Empty for a node that redirects
    /// nothing, which every other node is.
    /// </summary>
    public IReadOnlyList<RedirectBy> Redirect { get; init; } = [];

    /// <summary>
    /// For a node redirected by an entry of a list, inside the items of a repeated array: the node's <c>$alsoSet</c>, the
    /// other properties of the item the entry followed gives a value (<see cref="Model.AlsoSet"/>). Empty for any other node.
    /// </summary>
    public IReadOnlyList<AlsoSet> AlsoSet { get; init; } = [];

    public IReadOnlyList<Modifier> Modifiers { get; init; } = [];

    /// <summary>
    /// The node's <c>$when</c>: the condition that decides whether the property is written for a row. Null writes it
    /// always. A repeater's decides for the whole array, so it reads the dataset's own row.
    /// </summary>
    public MappingExpression? AppliesWhen { get; init; }

    /// <summary>
    /// For a repeater: its <c>$where</c>, the condition a child row must hold to become an item, tested against each row.
    /// Null repeats every row.
    /// </summary>
    public MappingExpression? RowFilter { get; init; }

    /// <summary>What an empty value does: true holds the record, false leaves the variable out.</summary>
    public bool Required { get; init; } = true;

    /// <summary>
    /// The node's <c>$required</c> written as a condition (osdu/docs/reference/flow/mapping-values.md, $required: what an empty
    /// value does): the entry is required only for a row the condition holds for, read against the row the node reads (a
    /// <c>$forEach</c> node's, the dataset's own row), and a row it does not hold for leaves the variable out when it has no
    /// value, as <c>$required: false</c> does. A row it cannot be tested for holds the record, as a <c>$when</c> does. Set
    /// only beside <see cref="Required"/>, which stays true; null for <c>$required: true</c> or <c>false</c>, and for an
    /// alternative of a <c>$coalesce</c>, whose node decides for all of them.
    /// </summary>
    public MappingExpression? RequiredWhen { get; init; }

    /// <summary>
    /// The node's <c>$restrictWhenMissing: true</c> (osdu/docs/reference/flow/mapping-restricted-access.md): a value the node
    /// should give and does not leaves the variable out, as <c>$required: false</c> does, and the record goes out under the
    /// access restriction its mapping names (<see cref="MappingDefinition.RestrictedAccess"/>) instead of being held, until a
    /// render finds every such value. Only a missing value does so: a value the node cannot read, or several that answer to
    /// it, holds the record as it would without it. Set only beside <see cref="Required"/>, which stays true; never on an
    /// alternative of a <c>$coalesce</c>, whose node decides for all of them.
    /// </summary>
    public bool RestrictWhenMissing { get; init; }

    /// <summary>For a cache source: a last matching attempt with punctuation and spacing folded away, for names.</summary>
    public bool IgnoreSeparators { get; init; }

    /// <summary>
    /// For a cache source found by <c>$findBy</c>, or a search (<c>$caseSensitive: true</c>,
    /// osdu/docs/reference/flow/mapping-lookups.md, How a value is matched): a value is matched as written, case included,
    /// and never again once case is ignored, for codes and keys whose case tells records apart. A search then asks the
    /// platform the exact question alone. Never set beside <see cref="IgnoreSeparators"/>.
    /// </summary>
    public bool CaseSensitive { get; init; }

    /// <summary>
    /// For a node that builds an id with id or ref (<c>$unverified: true</c>): the id is written even when the cache the
    /// render reads holds records of its entity type and not this one. The render records it as an unverified reference,
    /// so a later capture that finds the record reaches the record built from it. Without it, such an id is a cache miss.
    /// </summary>
    public bool Unverified { get; init; }

    /// <summary>
    /// For a <c>$coalesce</c> node: the alternatives after the first, tried in order while the ones before them give no
    /// value. The entry itself is the first alternative: its source, findBy, modifiers and flags are that alternative's,
    /// and its target, <c>$when</c>, <c>$required</c> and description are the node's, which decide for all of them. Each
    /// alternative has the node's target and no condition or required flag of its own. Empty for any other node.
    /// </summary>
    public IReadOnlyList<MappingEntry> Alternatives { get; init; } = [];

    /// <summary>
    /// For a list whose items are not all literal: every item, in the order the list writes them, each with the list's
    /// target. The items of a list of values (<c>viewers: ["{$param.aclViewer}", {$cache: ...}]</c>) are each a literal or
    /// a value node; those of a list of objects (<c>TechnicalAssurances: [ { TechnicalAssuranceTypeID: { $expr: ... } } ]</c>)
    /// are each a literal object or an object whose properties read values (<see cref="Properties"/>). The list is what they
    /// give, one after another, with a text given twice (whatever its case) written once and a number or a boolean every
    /// time it is given. <see cref="Static"/> holds the
    /// literal items alone, which is what anything that reads a list's fixed part (the envelope, the gate) reads. Empty for
    /// any other entry.
    /// </summary>
    public IReadOnlyList<MappingEntry> Parts { get; init; } = [];

    /// <summary>
    /// For an item of a list of objects some of whose properties read values: the item's properties, in the order the item
    /// writes them, each an entry laid out as the record tree lays out a property (a literal, a value node, a
    /// <c>$coalesce</c> node, or a list of values, an object's properties each an entry of their own) and filling a variable
    /// inside the list's items (<c>osdu.data.TechnicalAssurances[].TechnicalAssuranceTypeID</c>). They read the row the list
    /// is in. The item is the object they give, and one none of them gives a value to adds nothing to the list. Empty for
    /// any other entry.
    /// </summary>
    public IReadOnlyList<MappingEntry> Properties { get; init; } = [];

    public string? Description { get; init; }

    /// <summary>
    /// The node's <c>$assert</c>: what its value has to be (osdu/docs/reference/flow/mapping-assertions.md), each judged on
    /// the value the record carries or on the value the row gives it, and saying what a record that breaks it does. Empty for
    /// a node that states none, and for an alternative of a <c>$coalesce</c> node, whose assertions are the node's.
    /// </summary>
    public IReadOnlyList<NodeAssertion> Assertions { get; init; } = [];

    /// <summary>The node's assertions judged on the value the row gives it, before its modifiers.</summary>
    public IEnumerable<NodeAssertion> IncomingAssertions => Assertions.Where(a => a.Stage == AssertionStage.Incoming);

    /// <summary>True for a <c>$coalesce</c> node: one whose value is the first of its alternatives that gives one.</summary>
    public bool IsCoalesce => Alternatives.Count > 0;

    /// <summary>True for a list some of whose items are value nodes, or objects whose properties read values.</summary>
    public bool IsList => Parts.Count > 0;

    /// <summary>True for an item of a list of objects some of whose properties read values.</summary>
    public bool IsObject => Properties.Count > 0;

    /// <summary>
    /// The value nodes the entry reads its value with: the entry itself, then its alternatives for a <c>$coalesce</c> node,
    /// or for a list the value nodes among its items and the value nodes of its object items' properties. Anything that asks
    /// what an entry reads (columns, cached types, searches, the ids it builds) asks each of them.
    /// </summary>
    public IEnumerable<MappingEntry> ValueNodes => Alternatives.Count > 0
        ? [this, .. Alternatives]
        : Parts.Count > 0 ? [this, .. Parts.SelectMany(PartNodes)] : [this];

    /// <summary>
    /// The entries that fill variables of the template through this one, each at its own target: the entry itself, then the
    /// properties of its object items and the properties inside those in turn. Anything that asks which variables a mapping
    /// fills, rather than what it reads, asks each of them.
    /// </summary>
    public IEnumerable<MappingEntry> Fillers => [this, .. Parts.SelectMany(part => part.Properties).SelectMany(property => property.Fillers)];

    /// <summary>
    /// The value nodes one item of a list reads with: none for a literal, the item itself for a value node, and for an object
    /// those of each of its properties.
    /// </summary>
    private static IEnumerable<MappingEntry> PartNodes(MappingEntry part)
        => part.IsObject ? part.Properties.SelectMany(property => property.ValueNodes) : part.IsPlainLiteral ? [] : [part];

    /// <summary>An item of a list written as the literal it is: no source, and no condition of its own.</summary>
    public bool IsPlainLiteral => IsStatic && AppliesWhen is null;

    /// <summary>True for an entry that reads nothing: a literal, or a list whose items it holds. An object item's properties read values, so it is not.</summary>
    public bool IsStatic => Source is null && Properties.Count == 0;

    public bool IsRepeater => Source?.Kind == MappingSourceKind.DatasetRows;

    /// <summary>How messages name the entry: where the document writes it, or its template variable.</summary>
    public string Where => Location ?? Target.Text;

    /// <summary>
    /// The entry's expressions: the one its value is computed by, its <c>$when</c>, its <c>$required</c> condition and its
    /// <c>$where</c>, then those of its alternatives, its items and an object item's properties.
    /// </summary>
    public IEnumerable<MappingExpression> Expressions
    {
        get
        {
            if (Source?.Expression is { } computed)
            {
                yield return computed;
            }

            if (AppliesWhen is { } condition)
            {
                yield return condition;
            }

            if (RequiredWhen is { } required)
            {
                yield return required;
            }

            if (RowFilter is { } filter)
            {
                yield return filter;
            }

            foreach (var alternative in Alternatives.Concat(Parts).Concat(Properties))
            {
                foreach (var expression in alternative.Expressions)
                {
                    yield return expression;
                }
            }
        }
    }

    /// <summary>
    /// Every dataset column the entry reads: the column its source reads, those its expressions read, its findBy values
    /// and the tokens of an id it builds, a <c>$findAll</c> operand and what its lookup reads, and for a <c>$coalesce</c>
    /// node or a list those of every alternative, item and object item's property.
    /// </summary>
    public IEnumerable<DatasetColumn> Columns
    {
        get
        {
            // The expressions include the alternatives' and the items' own, so their columns come through here once.
            foreach (var expressionColumn in Expressions.SelectMany(e => e.Columns))
            {
                yield return expressionColumn;
            }

            foreach (var node in ValueNodes)
            {
                if (node.Source?.Column is { } column)
                {
                    yield return column;
                }

                // An incoming assertion reads the row the node reads, so a column its conditions name is one the node reads.
                foreach (var assertionColumn in node.Assertions.SelectMany(a => a.Where).Select(w => w.Column).OfType<DatasetColumn>())
                {
                    yield return assertionColumn;
                }

                foreach (var find in node.FindBy.SelectMany(line => line.Comparisons))
                {
                    if (find.Column is { } findColumn)
                    {
                        yield return findColumn;
                    }
                }

                if (node.FindAll?.Operand is { } operand)
                {
                    if (operand.Column is { } operandColumn)
                    {
                        yield return operandColumn;
                    }

                    foreach (var lookupColumn in operand.Lookup?.Columns ?? [])
                    {
                        yield return lookupColumn;
                    }
                }

                foreach (var modifier in node.Modifiers)
                {
                    if (modifier.Id is { } id)
                    {
                        foreach (var idColumn in id.Columns)
                        {
                            yield return idColumn;
                        }
                    }
                }
            }
        }
    }

    /// <summary>A <c>{$param.name}</c> token inside a literal text.</summary>
    public const string ParameterTokenPattern = @"\{\$param\.(?<name>[A-Za-z0-9_]+)\}";

    /// <summary>Replaces <c>{$param.name}</c> tokens in a literal text; a parameter without a value leaves its token, which the preflight reports.</summary>
    public static string ExpandParameters(string text, Func<string, string?> parameter)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameter);
        return ParameterToken().Replace(text, m => parameter(m.Groups["name"].Value) ?? m.Value);
    }

    /// <summary>The parameter names a literal text's tokens name.</summary>
    public static IEnumerable<string> ParameterNames(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ParameterToken().Matches(text).Select(m => m.Groups["name"].Value);
    }

    [GeneratedRegex(ParameterTokenPattern)]
    private static partial Regex ParameterToken();
}

/// <summary>
/// One record set a mapping resolves by searching the platform. The kind is what a search is issued against; the name
/// is what entries write, so a mapping can search two sets of the same kind under different names.
/// </summary>
/// <param name="Name">The name nodes write, as in <c>$search: Wellbore</c>.</param>
/// <param name="Kind">
/// The OSDU kind searched: one entity type, at one version or at every version (<c>osdu:wks:master-data--Wellbore:*</c>).
/// </param>
/// <param name="Schema">
/// The template whose schema says how the searched kind's properties are indexed, settled the way a mapping settles its
/// own template, so the query a render sends is fixed by the mapping's version and not by whatever the platform says on
/// the day. It is a version of the same entity type as <paramref name="Kind"/>.
/// </param>
/// <param name="Description">What the set is, shown wherever the mapping is listed.</param>
public sealed record MappingSearch(string Name, string Kind, TemplateReference Schema, string? Description);

/// <summary>
/// Something a render needs from the platform before it can finish, which the run asks for between two renders of a row
/// (<see cref="Rendering.IRecordSearch"/>): a search (<see cref="SearchQuestion"/>), the record's parent read by its id
/// (<see cref="ParentQuestion"/>), or whether one of its children is there (<see cref="ChildQuestion"/>). Two renders asking
/// the same question ask one question, so a run asks it once.
/// </summary>
public abstract record PlatformQuestion;

/// <summary>
/// One of the record's children, looked for in the platform's storage by its OSDU id: the record of a kind whose template is
/// linked to the mapping's own kind, whose id is the record's own with the child's entity type
/// (osdu/docs/reference/flow/mapping-child.md). Only whether storage holds it is read, and the version it holds.
/// </summary>
/// <param name="Id">The child's OSDU id, without a version.</param>
/// <param name="Kind">The kind the mapping names the child by.</param>
public sealed record ChildQuestion(string Id, string Kind) : PlatformQuestion;

/// <summary>
/// The record's parent, to be read from the platform's storage by its OSDU id: the record of the kind the mapping's template
/// is linked to whose id is the record's own with the parent's entity type (osdu/docs/reference/flow/mapping-parent.md).
/// </summary>
/// <param name="Id">The parent's OSDU id, without a version.</param>
/// <param name="Kind">The kind the template names as its parent.</param>
/// <param name="Sections">
/// The paths the mapping reads in it, joined by <c>|</c> in ordinal order (<see cref="Paths"/>): all a run keeps of the record
/// it reads, so a run reading a parent per record keeps what it renders from and not every parent whole.
/// </param>
public sealed record ParentQuestion(string Id, string Kind, string Sections) : PlatformQuestion
{
    /// <summary>The paths the mapping reads in the parent, as <see cref="Sections"/> joins them.</summary>
    public IReadOnlyList<string> Paths => Sections.Length == 0 ? [] : Sections.Split('|');

    /// <summary>The paths <paramref name="paths"/> as a question carries them.</summary>
    public static string SectionsOf(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return string.Join('|', paths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }
}

/// <summary>
/// One question a render needs answered before it can finish: the query to run against a kind, with the property and
/// value it compares for anyone reading the answer. Two renders asking the same question are the same question, so a run
/// answers it once.
/// </summary>
/// <param name="Kind">The OSDU kind searched.</param>
/// <param name="Field">The property compared, as the mapping writes it.</param>
/// <param name="Value">What that property must equal, after the entry's modifiers have run.</param>
/// <param name="Query">The query sent, built from the property as the searched kind's schema says it is indexed.</param>
public sealed record SearchQuestion(string Kind, string Field, string Value, string Query) : PlatformQuestion;
