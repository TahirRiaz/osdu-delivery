using System.Text.Json.Serialization;
using SqlFlow.Delivery.Engine.Search;
using SqlFlow.Delivery.Snapshots;

namespace SqlFlow.Delivery.Model;

/// <summary>
/// A dimension flow (<c>flowType: dimension</c>, osdu/docs/reference/flow/dimension.md): the distinct values attributes of
/// OSDU records hold, each kept exactly as the search index holds it (an original) and grouped under a cleaned value (a
/// member), so an application can offer the clean values as a filter and search OSDU for every record holding any original
/// behind the ones picked. A build reads every distinct value through the search's aggregation, paged by value ranges, and
/// keeps them in the flow's ledger; nothing is ever written to OSDU.
/// </summary>
public sealed record DimensionFlowDefinition
{
    public const string FlowTypeName = "dimension";

    /// <summary>The most dimensions one flow declares.</summary>
    public const int MaxDimensions = 100;

    /// <summary>Path of the file the flow was loaded from, for error messages. Null for inline documents.</summary>
    public string? SourcePath { get; init; }

    /// <summary>The flow's name: its pipeline identity, and the name its ledger is kept under.</summary>
    public required string Name { get; init; }

    public string? Description { get; init; }

    /// <summary>The platform batch the flow belongs to, from the envelope.</summary>
    public string? Batch { get; init; }

    /// <summary>
    /// The flow's operation code (<c>telemetry.operation</c>), which its runs' correlation id says what ran with
    /// (osdu/docs/reference/concepts/request-correlation.md); the kind's own when the flow names none.
    /// </summary>
    public string TelemetryOperation { get; init; } = FlowTelemetry.Dimension;

    /// <summary>Parameters the dimensions' queries may use as <c>{name}</c> tokens.</summary>
    public IReadOnlyDictionary<string, FlowParameter> Parameters { get; init; } = new Dictionary<string, FlowParameter>(StringComparer.Ordinal);

    /// <summary>The OSDU platform the dimensions are read from.</summary>
    public required DimensionSource Source { get; init; }

    /// <summary>
    /// The partitions the flow builds dimensions in (<c>partitions</c>, osdu/docs/reference/flow/dimension.md,
    /// Partitions), in document order; empty for a flow that names none, which builds in the partition its
    /// <c>source.headers</c> name or in every registered one.
    /// </summary>
    public IReadOnlyList<string> Partitions { get; init; } = [];

    /// <summary>
    /// The partition this definition is bound to (<see cref="ForPartition"/>): the one a run builds in. Null for a flow whose
    /// partition is its header's, and for one that works in partitions before it is bound.
    /// </summary>
    public string? Partition { get; init; }

    /// <summary>The partitions the flow works in, and the one a run takes (<see cref="PartitionScope"/>).</summary>
    [JsonIgnore]
    public PartitionScope Scope => new(Partitions, FollowsRegistry, Partition, Words, Name);

    /// <summary>How a dimension flow says what it does in a partition, in the words its refusals use.</summary>
    private static readonly PartitionWords Words = new("Dimension", "build in", "builds in", "a run's builds describe one partition");

    /// <summary>True when the flow names the partitions it builds in.</summary>
    public bool DeclaresPartitions => Scope.DeclaresPartitions;

    /// <summary>True for a flow that names neither its partitions nor a <c>data-partition-id</c> header: it builds in every registered partition.</summary>
    public bool FollowsRegistry { get; init; }

    /// <summary>True when the flow builds in partitions, named or registered, rather than the one its header names.</summary>
    public bool Partitioned => Scope.Partitioned;

    /// <summary>The dimensions, in the order the document declares them; names are unique within the flow.</summary>
    public required IReadOnlyList<DimensionSpec> Dimensions { get; init; }

    public FlowReliability Reliability { get; init; } = new();

    /// <summary>
    /// How many dimensions one build run builds at once, and how many requests each asks of the search at once
    /// (<c>parallelism.recordsAtOnce</c>); and the most nodes a build is spread over (<c>parallelism.nodes</c>).
    /// </summary>
    public DimensionParallelism Parallelism { get; init; } = new();

    /// <summary>
    /// How a build loads the flow's dimensions after their first full load (osdu/docs/reference/flow/dimension-incremental.md):
    /// null for a flow that loads every dimension in full on every build.
    /// </summary>
    public DimensionIncremental? Incremental { get; init; }

    /// <summary>
    /// The module's database as the pipelines reading the flow's tables and views name it
    /// (osdu/docs/reference/flow/dimension-views.md), so SQLFlow's lineage orders them after the flow; null when the flow
    /// names none, which a flow declaring views must.
    /// </summary>
    public DimensionTarget? Target { get; init; }

    /// <summary>The views over the flow's dimension tables, in the order the document declares them; names are unique ignoring case.</summary>
    public IReadOnlyList<DimensionViewSpec> Views { get; init; } = [];

    /// <summary>
    /// The ledger identity the flow's dimensions are kept under: derived from the name and the bound partition for a flow that
    /// works in partitions, so each partition keeps dimensions of its own, and from the name alone for a flow whose partition
    /// is its header's.
    /// </summary>
    /// <exception cref="InvalidOperationException">The flow works in partitions and is bound to none.</exception>
    [JsonIgnore]
    public Guid LedgerId => Scope.LedgerId;

    /// <summary>The ledger's name as pages show it: <c>name@partition</c> for a flow that works in partitions, the name otherwise.</summary>
    [JsonIgnore]
    public string LedgerName => Scope.LedgerName;

    /// <summary>
    /// Whether settling the partition a run builds in (<paramref name="requested"/>, or none) needs the registry: always for a
    /// flow that follows it, and for one that names several partitions when none is named.
    /// </summary>
    public bool NeedsRegistry(string? requested) => Scope.NeedsRegistry(requested);

    /// <summary>The partitions the flow builds in: those it names, every registered one for a flow that follows the registry, none for a header flow.</summary>
    public IReadOnlyList<string> Served(RegisteredPartitions registry) => Scope.Served(registry);

    /// <summary>
    /// This definition bound to <paramref name="partition"/>: its requests carry the partition as <c>data-partition-id</c>, its
    /// <c>{partition}</c> token is the partition, and its dimensions are kept in the partition's ledger.
    /// </summary>
    /// <exception cref="DeliveryException">The flow's partition is its header's, or the flow does not build in this partition.</exception>
    public DimensionFlowDefinition ForPartition(string partition)
    {
        var declared = Scope.Bind(partition);
        var headers = new Dictionary<string, string>(Source.Headers, StringComparer.OrdinalIgnoreCase)
        {
            [CacheScope.PartitionHeader] = declared,
        };
        return this with { Partition = declared, Source = Source with { Headers = headers } };
    }

    /// <summary>
    /// The flow as a run builds it (osdu/docs/reference/flow/dimension.md, Partitions): the partition the run names, which
    /// the flow has to serve; when it names none, the registry's default when the flow serves it, else the flow's only
    /// partition. A flow whose partition is its header's is built as it is. A run builds in one partition:
    /// <see cref="PartitionNames.Every"/> is refused, since a run's result and its builds describe one partition.
    /// </summary>
    /// <exception cref="DeliveryException">The partition cannot be settled, or is not one the flow builds in.</exception>
    public DimensionFlowDefinition ForRun(string? requested, RegisteredPartitions registry)
        => Scope.Settle(requested, registry) is { } partition ? ForPartition(partition) : this;

    /// <summary>The dimension named <paramref name="name"/> (case-insensitively), or null.</summary>
    public DimensionSpec? Dimension(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Dimensions.FirstOrDefault(d => string.Equals(d.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The dimensions a run builds: those <paramref name="names"/> names, in document order; every dimension when it names none.</summary>
    /// <exception cref="DeliveryException">A name is not a dimension of the flow.</exception>
    public IReadOnlyList<DimensionSpec> Select(IReadOnlyCollection<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count == 0)
        {
            return Dimensions;
        }

        var unknown = names.Where(n => Dimension(n) is null).ToList();
        if (unknown.Count > 0)
        {
            var known = Dimensions.Select(d => d.Name).ToList();
            throw new DeliveryException(
                $"Dimension flow '{Name}' has no dimension named {string.Join(", ", unknown.Select(n => $"'{n}'"))}; its dimensions are "
                + (known.Count <= 20 ? string.Join(", ", known) : string.Join(", ", known.Take(20)) + $" and {known.Count - 20} more") + ".");
        }

        return Dimensions.Where(d => names.Contains(d.Name, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The secret references the source declares, keyed by document path; references only, never values.</summary>
    public IEnumerable<KeyValuePair<string, string>> CredentialReferences()
    {
        if (Source.Auth.SecretRef is { } secret)
        {
            yield return new("source.auth.secretRef", secret);
        }

        if (Source.Auth.SecondarySecretRef is { } secondary)
        {
            yield return new("source.auth.secondarySecretRef", secondary);
        }

        if (IsReference(Source.Endpoint))
        {
            yield return new("source.endpoint", Source.Endpoint);
        }

        foreach (var (name, value) in Source.Headers.Where(kv => IsReference(kv.Value)).OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            yield return new($"source.headers.{name}", value);
        }

        if (Source.Auth.Token is { } token)
        {
            foreach (var (name, value) in token.Body.Where(kv => IsReference(kv.Value)).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                yield return new($"source.auth.token.body.{name}", value);
            }
        }

        if (Target is { Connection: { } connection } && IsReference(connection))
        {
            yield return new("target.connection", connection);
        }
    }


    private static bool IsReference(string value) => value.Contains("${", StringComparison.Ordinal);
}

/// <summary>Where a flow's dimensions are read: the platform's endpoint and credentials, its search paths, and how many groups its aggregation returns.</summary>
/// <summary>
/// The <c>incremental</c> block of a dimension flow: each build reads again only the keys of the records that changed since
/// the last build read the dimension (by <see cref="DateColumns"/>), the keys those records held before (kept by their
/// unique key, <see cref="KeyColumns"/>), and the keys whose labels and attributes were read through a record that changed;
/// and reads a dimension in full when it has to.
/// </summary>
public sealed record DimensionIncremental
{
    /// <summary>How far behind now a window ends, unless the flow says otherwise: the retrieval flow's own default.</summary>
    public const int DefaultLagMinutes = 5;

    /// <summary>The most properties a record's unique key, or its change time, is read from.</summary>
    public const int MaxColumns = 3;

    /// <summary>
    /// When a record last changed unless the flow says otherwise: OSDU's <c>modifyTime</c>, which it sets from a record's
    /// second version on, and for a record never modified its <c>createTime</c>.
    /// </summary>
    public static IReadOnlyList<string> DefaultDateColumns { get; } = ["modifyTime", "createTime"];

    /// <summary>
    /// The properties whose values together identify one record (<c>id</c>): a full load keeps the keys each record holds
    /// by them, and an incremental load reads again the keys a changed record held before as well as those it holds now.
    /// </summary>
    public required IReadOnlyList<string> KeyColumns { get; init; }

    /// <summary>
    /// When a record last changed: the first of these properties it holds, each a date the index holds once a record. A
    /// window reads the records whose change time falls in it, each in the one window its change time falls in.
    /// </summary>
    public IReadOnlyList<string> DateColumns { get; init; } = DefaultDateColumns;

    /// <summary>The unique key as a full load keeps it with its records: the key columns, in order, comma-separated.</summary>
    public string RecordKey => string.Join(",", KeyColumns);

    /// <summary>The longest lag a flow names: a day.</summary>
    public const int MaxLagMinutes = 24 * 60;

    /// <summary>The longest a flow waits between full loads: a year.</summary>
    public const int MaxFullLoadAfterHours = 366 * 24;

    /// <summary>
    /// How far behind now a window ends, so records the indexer has not caught up with are read by the next build; a window
    /// also begins this far before the last one ended, so a record indexed up to twice as late is still read.
    /// </summary>
    public int LagMinutes { get; init; } = DefaultLagMinutes;

    /// <summary>
    /// A build loads a dimension in full when its last full load completed more than this many hours ago, so keys no record
    /// holds any more are removed and counts that went down are settled; null loads in full only when one is asked for or
    /// needed.
    /// </summary>
    public int? FullLoadAfterHours { get; init; }

    /// <summary>Every build loads in full, as without the block, keeping the block's settings for when this is taken out.</summary>
    public bool FullLoad { get; init; }

    /// <summary>
    /// A build loads a dimension in full when at least one record its last full load read is gone from the index or no longer
    /// matches its query, which no incremental load can see: so a soft delete leaves its keys and counts only until the next
    /// build, not until the next full load.
    /// </summary>
    public bool FullLoadWhenRecordsLeave { get; init; }
}

public sealed record DimensionSource
{
    public const string DefaultQueryPath = "/api/search/v2/query";
    public const string DefaultSearchPath = "/api/search/v2/query_with_cursor";
    public const string DefaultRecordQueryPath = "/api/storage/v2/query/records";

    /// <summary>
    /// The search service's own default for how many groups an aggregation returns (<c>aggregationSize</c> in
    /// <c>SearchConfigurationProperties</c>), which a platform's operators can change with <c>AGGREGATION_SIZE</c>.
    /// </summary>
    public const int DefaultAggregationSize = 1000;

    /// <summary>The platform base URL; ${env:NAME} and ${keyvault:NAME} references allowed.</summary>
    public required string Endpoint { get; init; }

    public TargetAuth Auth { get; init; } = new() { Type = TargetAuthType.None };

    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The offset search an aggregation and a count ask (openapi search v2, POST /query).</summary>
    public string QueryPath { get; init; } = DefaultQueryPath;

    /// <summary>The cursor search a scan pages through (openapi search v2, POST /query_with_cursor).</summary>
    public string SearchPath { get; init; } = DefaultSearchPath;

    /// <summary>
    /// The storage service's read of records by id (openapi storage v2, POST /query/records), which a dimension that reads its
    /// records whole (<see cref="DimensionSpec.FetchRecords"/>) reads them through.
    /// </summary>
    public string RecordQueryPath { get; init; } = DefaultRecordQueryPath;

    /// <summary>
    /// How a read of every record a search matches pages through them (<c>source.paging</c>): through the search cursor, the
    /// default, or in createTime order through the plain search, which holds nothing on the service between pages.
    /// </summary>
    public SearchPaging Paging { get; init; } = SearchPaging.Cursor;

    /// <summary>
    /// How many groups the platform's aggregation returns. A slice answered with fewer is taken as complete, so this must not
    /// be more than the platform's setting; less only asks more often.
    /// </summary>
    public int AggregationSize { get; init; } = DefaultAggregationSize;
}

/// <summary>
/// One dimension: the attribute of a kind's records whose distinct values it holds, and how each value is cleaned into the
/// member it belongs to.
/// </summary>
public sealed record DimensionSpec
{
    /// <summary>The most distinct values a dimension keeps unless it says otherwise.</summary>
    public const long DefaultMaxValues = 1_000_000;

    /// <summary>The most distinct values any dimension may keep: a build holds its values in memory while it groups them.</summary>
    public const long MaxValuesCeiling = 5_000_000;

    /// <summary>The longest clean value a member is kept under.</summary>
    public const int MaxCleanLength = 256;

    /// <summary>The longest original a dimension keeps; a longer one is counted and left out.</summary>
    public const int MaxOriginalLength = SqlFlow.Delivery.Data.DeliveryDimensionValue.MaxKeyLength;

    /// <summary>The most clean steps one dimension applies.</summary>
    public const int MaxCleanSteps = 20;

    public required string Name { get; init; }

    public string? Description { get; init; }

    /// <summary>The kind whose records are read, <c>authority:source:entityType:version</c>, wildcards allowed per segment.</summary>
    public required string Kind { get; init; }

    /// <summary>A Lucene query narrowing the records read, with <c>{parameter}</c> and <c>{partition}</c> tokens; null reads every record of the kind.</summary>
    public string? Query { get; init; }

    /// <summary>The attribute, as a path from the record's root: <c>data.Curves.Mnemonic</c>, <c>legal.legaltags</c>, <c>tags.Source</c>.</summary>
    public required string Path { get; init; }

    /// <summary>
    /// Where each key's human-friendly value is read, for a key that names an OSDU record (<c>data.WellboreID</c> holds
    /// <c>dev:master-data--Wellbore:...:</c>): a path of the record the key names (<c>data.FacilityName</c>), or several,
    /// each but the last reading a reference to the record the next is read from (<c>data.GeoContexts.GeoPoliticalEntityID</c>,
    /// then <c>data.GeoPoliticalEntityName</c>). Empty reads no label: a key is its own value, cleaned by <see cref="Clean"/>.
    /// </summary>
    public IReadOnlyList<string> Label { get; init; } = [];

    /// <summary>The most records a label reads through, one per step.</summary>
    public const int MaxLabelSteps = 3;

    /// <summary>
    /// The value of a key whose label is not read (it names no record, the search does not hold the record, or the record
    /// holds nothing where the label is read), cleaned like a label: <c>Not specified</c>, so a drop-down lists such keys
    /// under one value a person picks, as an application does. Null values such a key by the code its id ends with. It is
    /// also the value of each attribute a key holds none of, so every cascading drop-down lists such keys too.
    /// </summary>
    public string? Unlabelled { get; init; }

    /// <summary>
    /// Further facts of each key read the way its label is, each under a name: a path of the record the key names
    /// (<c>SpudDate: data.SpudDate</c>), or several read through its references (<c>Country:
    /// [data.GeoContexts.GeoPoliticalEntityID, data.GeoPoliticalEntityName]</c>). A key keeps each attribute's value, so a
    /// dimension's values and keys can be looked up and a search picked by them (<c>Wellbore where Country is United States</c>).
    /// </summary>
    public IReadOnlyList<DimensionAttributeSpec> Attributes { get; init; } = [];

    /// <summary>The most attributes a dimension reads, and attributes and element fields together: each is a column of its table.</summary>
    public const int MaxAttributes = 64;

    /// <summary>The longest attribute value kept; a longer one is cut, with a note.</summary>
    public const int MaxAttributeValueLength = 256;

    /// <summary>The longest value of an element's field kept; a longer one is cut, with a note. No index holds it, so it is longer than an attribute's.</summary>
    public const int MaxElementValueLength = 4000;

    /// <summary>The attribute <paramref name="name"/> names, ignoring case; null when the dimension reads none of that name.</summary>
    public DimensionAttributeSpec? Attribute(string name)
        => Attributes.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The objects of a nested array of each record, a row each with its fields; null when the dimension reads none.</summary>
    public DimensionElementsSpec? Elements { get; init; }

    /// <summary>
    /// The kind the records of an entity type are looked up in when a label or an attribute reads through a reference to
    /// one, by entity type (<c>master-data--Basin</c> to <c>osdu:wks:master-data--Basin:1.2.0</c>); an entity type it names
    /// none for is looked up in every kind of it, <c>*:*:&lt;entityType&gt;:*</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string> LookupKinds { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// The lookups the key's attributes read (osdu/docs/reference/flow/dimension-lookups.md): each finds one item of an array of
    /// objects the record a key names holds (a dataset in its extension properties), as a mapping's findBy line finds a record,
    /// and an attribute reads a field of the item found. Empty for a dimension that looks nothing up.
    /// </summary>
    public IReadOnlyList<DimensionLookupSpec> Lookups { get; init; } = [];

    /// <summary>
    /// Whether the records the dimension reads by id (the record a key names, and its elements' records) are read whole from the
    /// storage service rather than as the search index holds them: what the index leaves out, such as
    /// <c>data.ExtensionProperties</c>, can then be read and looked up in.
    /// </summary>
    public bool FetchRecords { get; init; }

    /// <summary>The kind the records of <paramref name="entityType"/> are looked up in: the one <see cref="LookupKinds"/> names, else any of the type.</summary>
    public string LookupKind(string entityType)
        => LookupKinds.TryGetValue(entityType, out var kind) ? kind : $"*:*:{entityType}:*";

    /// <summary>
    /// The column of the dimension's table that holds each key, exactly as the index holds it: named after the property
    /// the path ends with (<c>data.WellboreID</c> is <c>WellboreID</c>), with <c>Key</c> at its end where the value's
    /// column has that name (<c>SourceKey</c> beside <c>Source</c>), unless the document names it (<c>columns.key</c>).
    /// </summary>
    public string KeyColumn { get; init; } = DimensionColumnNames.KeyRole;

    /// <summary>
    /// The column of the dimension's table that holds each key's value: named after the property the label ends with
    /// (<c>data.FacilityName</c> is <c>FacilityName</c>), or after the dimension when it reads no label, unless the
    /// document names it (<c>columns.value</c>).
    /// </summary>
    public string ValueColumn { get; init; } = DimensionColumnNames.ValueRole;

    /// <summary>The steps each value is cleaned by, in order (a key's label when it has one, else the key); none keeps it as it is.</summary>
    public IReadOnlyList<CleanStep> Clean { get; init; } = [];

    /// <summary>
    /// Count each member's records exactly, with one count of the search per member whose originals could share a record: where
    /// the attribute repeats in a record, the index's own counts are of values held, not of records.
    /// </summary>
    public bool CountRecords { get; init; }

    /// <summary>The most distinct values the dimension keeps; a build that finds more fails before it writes anything.</summary>
    public long MaxValues { get; init; } = DefaultMaxValues;

    /// <summary>The partitions of the flow the dimension is built in, when not all of them; empty builds in every partition the flow does.</summary>
    public IReadOnlyList<string> Partitions { get; init; } = [];

    /// <summary>
    /// A hash of what the document says of the dimension, so a build says whether the dimension changed since the build
    /// before it. Two documents stating the same dimension the same way hash the same, whatever their layout.
    /// </summary>
    public string DefinitionHash { get; init; } = string.Empty;

    /// <summary>Whether the dimension is built in <paramref name="partition"/>: every partition when it names none.</summary>
    public bool BuildsIn(string? partition)
        => Partitions.Count == 0 || partition is null || Partitions.Contains(partition, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// One attribute of a dimension's keys: its name, and where its values come from. Either it is read from the record a key
/// names, as the label is (<see cref="Steps"/>: each path but the last reading the reference to the next record), one value
/// a key; or it is collected from the dimension's own records (<see cref="Collect"/>: every value the records holding a key
/// hold at that path, so a wellbore keyed by its logs' WellboreID collects the Source of each of its logs). Picking a
/// collected value in a search finds the records holding it, not every record of the keys that collected it.
/// </summary>
/// <param name="Name">A letter, then letters, digits and underscores, at most 64; unique in its dimension ignoring case.</param>
/// <param name="Steps">The paths read from the record a key names, one to <see cref="DimensionSpec.MaxLabelSteps"/>; empty for a collected attribute.</param>
/// <param name="Collect">The path of the dimension's own records whose values the attribute collects; null for one read from a key's record.</param>
/// <param name="Keep">How each value is kept: as a value shows it, or as a key another dimension's table is joined on.</param>
/// <param name="Many">
/// How the values the last step reaches are kept, over every record reached: the first that is not empty, every one joined,
/// or the greatest. A collected attribute keeps every value on a row of its own, so it takes the first.
/// </param>
/// <param name="Decode">What each value read is decoded from before it is kept; a collected attribute decodes nothing.</param>
/// <param name="MaxReferences">The most records each step but the last follows for one key, the rest left out with a note.</param>
/// <param name="Trim">Whether a value is kept without the white space at its ends; a key kept as a key or an id is always trimmed.</param>
public sealed record DimensionAttributeSpec(
    string Name, IReadOnlyList<string> Steps, string? Collect = null, DimensionValueKeep Keep = DimensionValueKeep.Value,
    DimensionValueMany Many = DimensionValueMany.First, DimensionValueDecode Decode = DimensionValueDecode.None,
    int MaxReferences = DimensionAttributeSpec.DefaultMaxReferences, bool Trim = true)
{
    /// <summary>
    /// For an attribute read out of a dataset the key's record holds, the lookup that finds the item and the path read in it;
    /// its <see cref="Steps"/> are then the lookup's <see cref="DimensionLookupSpec.In"/>. Null for an attribute read at a path.
    /// </summary>
    public DimensionLookupRead? Lookup { get; init; }

    /// <summary>The records a step follows for one key unless the attribute says otherwise: a wellbore names a handful of fields and political entities.</summary>
    public const int DefaultMaxReferences = 20;

    /// <summary>The most records an attribute may follow from one key at one step.</summary>
    public const int MaxReferencesCeiling = 1000;

    /// <summary>Whether the attribute's values are collected from the dimension's own records rather than read from a key's record.</summary>
    public bool IsCollected => Collect is not null;

    /// <summary>The longest attribute name.</summary>
    public const int MaxNameLength = 64;

    /// <summary>
    /// Names an attribute cannot take: the columns a cached dimension's rows and a dimension's table hold already, and the
    /// words a key's own facts are known by. The columns of a dimension's key and value take names of their own
    /// (<see cref="DimensionColumnNames"/>), which an attribute of the dimension cannot share either.
    /// </summary>
    public static readonly IReadOnlySet<string> Reserved =
        new HashSet<string>(
            ["value", "keys", "key", "key_id", "records", "filter", "label", "id", "partition", DimensionColumnNames.InsertedColumn, DimensionColumnNames.UpdatedColumn],
            StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="name"/> is an attribute name: a letter, then letters, digits and underscores.</summary>
    public static bool IsName(string? name)
        => name is { Length: > 0 and <= MaxNameLength } && char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
}

/// <summary>How a value read for an attribute or an element's field is kept in the dimension's table.</summary>
public enum DimensionValueKeep
{
    /// <summary>As a value shows it: a record reference by the code its id ends with, its escapes decoded; a longer text cut.</summary>
    Value,

    /// <summary>Exactly as the record holds it, so it is the text the key column of a dimension keyed by the same path holds.</summary>
    Key,

    /// <summary>
    /// A record reference as the id of the record it names (its version, or the trailing colon of the latest, taken off), so
    /// it is the text the key column of a dimension keyed by <c>id</c> holds; any other text as the record holds it.
    /// </summary>
    Id,

    /// <summary>
    /// A record reference with the trailing colon of the latest version taken off and any version it names kept, so a
    /// reference to the latest is the id of the record it names and one to a version is not: what a pipeline that strips a
    /// trailing colon alone joins by. It joins a dimension keyed by <c>id</c> as <see cref="Id"/> does.
    /// </summary>
    Reference,
}

/// <summary>
/// The objects of a nested array of each record (<c>data.Curves</c>), a row each in the dimension's table beside the key
/// of the record that holds them, with a column per field read from the object: so a dimension keyed by a well log's id
/// lists every curve of the log with its id, mnemonic, unit and depths, each curve's fields kept together.
/// </summary>
/// <remarks>
/// The path is read as a label's is (<see cref="DimensionPath"/>): every array on the way is stepped into, so a path through
/// two arrays (<c>data.Curves.Columns</c>) makes a row of every object of the inner one, and any segment can filter the
/// objects it holds (<c>data.GeoContexts[GeoTypeID$=:Field:]</c>). What the path reaches at its end is the element: an
/// object, whose fields are read inside it, or a plain value, which the field <c>@</c> reads.
/// </remarks>
/// <param name="Path">The array, as a path from the record's root, filters allowed.</param>
/// <param name="Fields">The fields read from each element, in their order, each a column of the table.</param>
/// <param name="KeepNulls">Whether a null in the array is an element, every field of it null, as Spark's explode keeps one; else it is no element.</param>
public sealed record DimensionElementsSpec(string Path, IReadOnlyList<DimensionElementField> Fields, bool KeepNulls = false)
{
    /// <summary>
    /// The lookups the element fields read: each finds, for every element, one item of an array of objects the element's record
    /// holds, comparing what the element (or the record) holds (osdu/docs/reference/flow/dimension-lookups.md).
    /// </summary>
    public IReadOnlyList<DimensionLookupSpec> Lookups { get; init; } = [];

    /// <summary>
    /// The column of the table that tells the rows of one key apart: each object's place among the key's, from 1, in the order
    /// of the records' ids and then of the objects in each record.
    /// </summary>
    public const string Column = "element";

    /// <summary>The most objects one build reads: a build holds them in memory while it writes them.</summary>
    public const long MaxElements = 5_000_000;

    /// <summary>The field path that reads the element itself, for an array of plain values.</summary>
    public const string Self = "@";

    /// <summary>The path, parsed; the document mapper refuses one that does not parse.</summary>
    public DimensionPath Parsed => DimensionPath.Parse(Path).Path ?? throw new InvalidOperationException($"'{Path}' is not an elements path.");

    /// <summary>
    /// What a search is asked to return to read every field: for each field, the property names of the path down to the object
    /// it is read from, then the field's own path, and the property each filter on the way compares.
    /// </summary>
    public IReadOnlyList<string> ReturnedFields()
    {
        var path = Parsed;
        var names = path.Segments.Select(s => s.Name).ToList();
        var fields = new List<string>(path.ReturnedFields.Skip(1));
        var element = string.Join('.', names);
        foreach (var field in Fields.Where(f => f.Lookup is null))
        {
            var at = string.Join('.', names.Take(names.Count - field.Up));
            if (field.Path == Self)
            {
                fields.Add(at);
                continue;
            }

            fields.AddRange(DimensionPath.Parse(field.Path).Path!.ReturnedFields.Select(f => at.Length == 0 ? f : at + "." + f));
        }

        // A lookup reads the dataset whole, and what its lines compare: a path of the element, or of the record.
        foreach (var lookup in Lookups.Where(l => Fields.Any(f => f.Lookup?.Lookup == l)))
        {
            fields.AddRange(DimensionPath.Parse(lookup.In[^1]).Path!.ReturnedFields);
            foreach (var comparison in lookup.FindBy.SelectMany(line => line.Comparisons).Where(c => c.Path is not null))
            {
                fields.AddRange(DimensionPath.Parse(comparison.Path).Path!.ReturnedFields.Select(f => comparison.FromRecord ? f : element + "." + f));
            }
        }

        return fields.Distinct(StringComparer.Ordinal).ToList();
    }
}

/// <summary>
/// How the values a path reaches several times are kept: an element's field's inside one element, an attribute's over every
/// record its last step reaches.
/// </summary>
public enum DimensionValueMany
{
    /// <summary>The first value that is not empty.</summary>
    First,

    /// <summary>Every value that is not empty, each once, in order, joined by <see cref="DimensionElementField.Separator"/>.</summary>
    Join,

    /// <summary>Every value that is not empty, a value held twice twice, in order, joined by <see cref="DimensionElementField.Separator"/>.</summary>
    All,

    /// <summary>
    /// The greatest value that is not empty, as kept, compared by Unicode code point (the order of their UTF-8 bytes), as
    /// SQL's <c>MAX</c> over a binary collation and Spark's <c>max</c> order text.
    /// </summary>
    Max,
}

/// <summary>What a value read for an attribute or an element's field is decoded from before it is kept.</summary>
public enum DimensionValueDecode
{
    /// <summary>Nothing: the value as the record holds it.</summary>
    None,

    /// <summary>
    /// Percent-encoding (<c>g%2Fcm3</c> is <c>g/cm3</c>), its bytes read as UTF-8; a <c>+</c> stays a <c>+</c>, and a value
    /// holding a <c>%</c> that starts no escape is kept as it is.
    /// </summary>
    Url,
}

/// <summary>One field of a dimension's elements: the column it is kept in, its path, and how it is read and kept.</summary>
/// <param name="Name">The column, named as an attribute is.</param>
/// <param name="Path">The path inside the element (<c>CurveUnit</c>, <c>Quantity.Code</c>, filters allowed), or <c>@</c> for the element itself.</param>
/// <param name="Keep">How each value is kept: as a value shows it, or as a key another dimension's table is joined on.</param>
/// <param name="Up">How many objects up the element's path the field is read from: 0 the element, 1 the object holding its array.</param>
/// <param name="Many">How a field the path reaches several times is kept.</param>
/// <param name="Decode">What each value read is decoded from before it is kept.</param>
/// <param name="Trim">Whether a value is kept without the white space at its ends; a key kept as a key or an id is always trimmed.</param>
public sealed record DimensionElementField(
    string Name, string Path, DimensionValueKeep Keep = DimensionValueKeep.Value, int Up = 0, DimensionValueMany Many = DimensionValueMany.First,
    DimensionValueDecode Decode = DimensionValueDecode.None, bool Trim = true)
{
    /// <summary>What joins several values of one field.</summary>
    public const string Separator = "; ";

    /// <summary>
    /// For a field read out of a dataset the element's record holds, the lookup that finds the item and the path read in it
    /// (<see cref="Path"/> is that path too). Null for a field read at a path of the element.
    /// </summary>
    public DimensionLookupRead? Lookup { get; init; }
}

/// <summary>
/// A lookup in a dataset a record holds (osdu/docs/reference/flow/dimension-lookups.md): an array of objects at a path of the
/// record, usually under <c>data.ExtensionProperties</c>, whose items are matched as a mapping's findBy lines match a cached
/// type's records. The lines are tried in order and the first that finds exactly one item wins; a line compares fields of an
/// item, joined by <c>and</c>, with values the record (or the element) holds or fixed text; an item found that names another
/// in its own fields (<see cref="Redirect"/>) is replaced by it. Matched exactly, then ignoring case, then, when asked,
/// ignoring punctuation and spacing; a field holding OSDU references meets their codes too; several items answering give no
/// value.
/// </summary>
/// <param name="Name">The name attributes and fields read it by: a letter, then letters, digits and underscores.</param>
/// <param name="In">
/// Where the dataset is: for a key's lookup, paths read as a label's are, each but the last reading the reference to the next
/// record, the last the dataset in the record reached; for an element's, one path of the element's record.
/// </param>
/// <param name="FindBy">The lines, tried in order.</param>
/// <param name="Redirect">The redirect lines an item found is followed through, in the same dataset; none when it is used as found.</param>
/// <param name="IgnoreSeparators">Whether a last tier compares with punctuation and spacing folded away.</param>
/// <param name="CaseSensitive">Whether values are compared as written only.</param>
public sealed record DimensionLookupSpec(
    string Name, IReadOnlyList<string> In, IReadOnlyList<DimensionLookupLine> FindBy, IReadOnlyList<RedirectBy> Redirect,
    bool IgnoreSeparators = false, bool CaseSensitive = false)
{
    /// <summary>The most lines a lookup tries.</summary>
    public const int MaxLines = 10;

    /// <summary>The most items of a dataset a lookup reads in one record; a dataset holding more is not looked up in, with a note.</summary>
    public const int MaxItems = 10_000;

    /// <summary>The longest explanation of how a value was found, or why none was, a build keeps beside it.</summary>
    public const int MaxHowLength = 1000;

    /// <summary>The dataset's path in the record that holds it: the last of <see cref="In"/>.</summary>
    public string Dataset => In[^1];
}

/// <summary>One line of a <see cref="DimensionLookupSpec"/>: the comparisons an item must meet together.</summary>
public sealed record DimensionLookupLine(IReadOnlyList<DimensionLookupComparison> Comparisons)
{
    public override string ToString() => string.Join(" and ", Comparisons);
}

/// <summary>
/// One comparison of a lookup line: a field of an item (on the left, a path inside it) with what it must hold, fixed text or a
/// value read where the lookup is made.
/// </summary>
/// <param name="Field">The path inside an item compared (<c>AliasName</c>, <c>Set.Code</c>).</param>
/// <param name="Path">
/// Where the value compared is read: for a key's lookup, a path of the record holding the dataset; for an element's, a path of
/// the element, or of its record when <see cref="FromRecord"/>. Null for fixed text.
/// </param>
/// <param name="Literal">The fixed text compared; null for a value read at <see cref="Path"/>.</param>
/// <param name="FromRecord">For an element's lookup, whether <see cref="Path"/> is read from the record rather than the element (written <c>$record.</c>).</param>
public sealed record DimensionLookupComparison(string Field, string? Path, string? Literal, bool FromRecord = false)
{
    /// <summary>How a line writes a path of the record in an element's lookup.</summary>
    public const string RecordPrefix = "$record.";

    public override string ToString()
        => Literal is not null ? $"{Field} = '{Literal}'" : $"{Field} = {(FromRecord ? RecordPrefix : string.Empty)}{Path}";
}

/// <summary>What an attribute or an element field reads of a lookup: the lookup, and the path inside the item it finds (<c>Family.Name</c>).</summary>
public sealed record DimensionLookupRead(DimensionLookupSpec Lookup, string Read);

/// <summary>What a clean step does.</summary>
public enum CleanStepKind
{
    /// <summary>Removes white space at both ends.</summary>
    Trim,

    /// <summary>Makes every run of white space one space.</summary>
    CollapseSpaces,

    /// <summary>Upper case, by the invariant culture's rules, so it never depends on the machine.</summary>
    Upper,

    /// <summary>Lower case, by the invariant culture's rules.</summary>
    Lower,

    /// <summary>Unicode normalization form C: composed characters.</summary>
    Nfc,

    /// <summary>Unicode normalization form KC: compatibility characters folded to their plain forms, then composed.</summary>
    Nfkc,

    /// <summary>Letters and digits kept in order, every run of anything else one hyphen, lower-cased: the cache's separator fold.</summary>
    FoldSeparators,

    /// <summary>A regular expression replaced, run without backtracking.</summary>
    Replace,

    /// <summary>A dictionary document looked up: the value it gives replaces the one looked up.</summary>
    Map,
}

/// <summary>What a <c>map</c> step does with a value the dictionary does not list.</summary>
public enum MapOtherwise
{
    /// <summary>The value goes on as it is.</summary>
    Keep,

    /// <summary>The value is left out of every member, with the reason kept on its original.</summary>
    LeaveOut,

    /// <summary>The value becomes <see cref="CleanStep.OtherwiseText"/>.</summary>
    Text,
}

/// <summary>One step a dimension cleans its originals by.</summary>
public sealed record CleanStep
{
    public required CleanStepKind Kind { get; init; }

    /// <summary>For <see cref="CleanStepKind.Replace"/>: the regular expression.</summary>
    public string? Pattern { get; init; }

    /// <summary>For <see cref="CleanStepKind.Replace"/>: what each match is replaced with, <c>$1</c> naming a group.</summary>
    public string? With { get; init; }

    /// <summary>For <see cref="CleanStepKind.Map"/>: the dictionary document looked up.</summary>
    public string? Dictionary { get; init; }

    /// <summary>
    /// For <see cref="CleanStepKind.Map"/>: the dictionary's field that gives the clean value; null takes the one field an entry
    /// holds beside its key.
    /// </summary>
    public string? Field { get; init; }

    /// <summary>For <see cref="CleanStepKind.Map"/>: what a value the dictionary does not list comes to.</summary>
    public MapOtherwise Otherwise { get; init; } = MapOtherwise.Keep;

    /// <summary>For <see cref="MapOtherwise.Text"/>: the text an unlisted value becomes.</summary>
    public string? OtherwiseText { get; init; }

    /// <summary>The step as a person reads it, the way the document writes it.</summary>
    public string Describe()
    {
        switch (Kind)
        {
            case CleanStepKind.Replace:
                return $"replace /{Pattern}/ with '{With}'";
            case CleanStepKind.Map:
                var field = Field is null ? string.Empty : $" ({Field})";
                var otherwise = Otherwise switch
                {
                    MapOtherwise.LeaveOut => "leave it out",
                    MapOtherwise.Text => $"'{OtherwiseText}'",
                    _ => "keep",
                };
                return $"map through dictionary {Dictionary}{field}, otherwise {otherwise}";
            default:
                return Name(Kind);
        }
    }

    /// <summary>How a step without settings is written in a document.</summary>
    public static string Name(CleanStepKind kind) => kind switch
    {
        CleanStepKind.Trim => "trim",
        CleanStepKind.CollapseSpaces => "collapseSpaces",
        CleanStepKind.Upper => "upper",
        CleanStepKind.Lower => "lower",
        CleanStepKind.Nfc => "nfc",
        CleanStepKind.Nfkc => "nfkc",
        CleanStepKind.FoldSeparators => "foldSeparators",
        CleanStepKind.Replace => "replace",
        _ => "map",
    };
}

/// <summary>
/// The <c>parallelism</c> of a dimension flow (osdu/docs/reference/flow/dimension-build.md, Spread over nodes): what one build
/// run works on at once, and how many nodes a build is spread over. A build whose dimensions read at least twice
/// <see cref="MinRecordsPerNode"/> records is split into parts, one per that many records and at most <see cref="Nodes"/>
/// (and never more than the dimensions it builds), each part building its share of the dimensions on a node of its own.
/// </summary>
public sealed record DimensionParallelism
{
    /// <summary>The fewest records a part reads unless the flow says otherwise.</summary>
    public const long DefaultMinRecordsPerNode = 50_000;

    /// <summary>
    /// How many dimensions one build run builds at once, and how many requests each of a dimension's reads asks of the search
    /// at once; the run as a whole asks at most this many times this many. Default 8.
    /// </summary>
    public int RecordsAtOnce { get; init; } = 8;

    /// <summary>
    /// The most nodes a build is spread over, the node of the run that splits it among them. <see cref="FlowParallelism.DefaultNodes"/>
    /// unless the flow says otherwise, at most <see cref="FlowParallelism.MaxNodes"/>; 1 keeps every build on one node.
    /// </summary>
    public int Nodes { get; init; } = FlowParallelism.DefaultNodes;

    /// <summary>
    /// The fewest records a part reads, so a node is started only for work enough to be worth starting it: a build whose
    /// dimensions read fewer than twice this many is built by one run. Default <see cref="DefaultMinRecordsPerNode"/>.
    /// </summary>
    public long MinRecordsPerNode { get; init; } = DefaultMinRecordsPerNode;

    /// <summary>
    /// The parts a build is split into when its <paramref name="dimensions"/> dimensions read <paramref name="records"/>
    /// records together: one per <see cref="MinRecordsPerNode"/> records, at least one, and at most <see cref="Nodes"/> and
    /// the dimensions themselves, since a dimension is built by one run. One part is no split at all.
    /// </summary>
    public int PartsFor(long records, int dimensions)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(records);
        ArgumentOutOfRangeException.ThrowIfNegative(dimensions);
        var most = Math.Max(1, Math.Min(Nodes, dimensions));
        return (int)Math.Clamp(records / Math.Max(1, MinRecordsPerNode), 1, most);
    }
}
