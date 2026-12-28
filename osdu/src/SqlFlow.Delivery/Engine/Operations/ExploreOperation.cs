using System.Text.Json;
using Microsoft.Extensions.Logging;
using SqlFlow.Core;
using SqlFlow.Core.Compute;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Assertions;
using SqlFlow.Delivery.Engine.Dimensions;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Engine.Search;
using SqlFlow.Delivery.Engine.Snapshots;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Search;
using SqlFlow.Delivery.Snapshots;

namespace SqlFlow.Delivery.Engine.Operations;

/// <summary>
/// <c>delivery-explore</c>: the explorer's reads of what an OSDU partition holds, through the partition's own connection
/// (<see cref="PartitionConnection"/>, when the payload's <c>connection</c> is <c>partition</c> and its <c>partition</c> names
/// it), or through a record's own flow for the check a record page makes, and then nothing else of the flow: no ledger,
/// mapping or cache is read. The payload's <c>action</c> says which read:
/// <list type="bullet">
/// <item><description><c>types</c>: the kinds of the records a search finds, with their counts (<c>search</c>), completed from the kinds the partition's Schema service lists (<see cref="PartitionSchemaIndex.EnsureKinds"/>); <c>refresh</c> lists them again.</description></item>
/// <item><description><c>schemas</c>: the kinds the partition's Schema service lists, every status and scope, from the listing the engine keeps; <c>refresh</c> lists them again.</description></item>
/// <item><description><c>schema</c>: the schema of one <c>kind</c> as the partition's Schema service holds it, bundled, as the file a repository's template folder keeps.</description></item>
/// <item><description><c>search</c>: one page of the records a search finds (<c>search</c>).</description></item>
/// <item><description><c>fields</c>: the properties the records of a <c>kind</c> hold: the record's own, those the kind's schema declares (read from the Schema service), and those its records hold beyond them.</description></item>
/// <item><description><c>read</c>: one record from the storage service by its <c>targetId</c>, at its latest or at a <c>version</c>, with its version list.</description></item>
/// <item><description><c>dimension-keys</c>: the commonest keys of a drafted dimension's path, which the builder's example steps through (<see cref="DimensionSampler.KeysAsync"/>), asked by the <c>keys</c> long argument.</description></item>
/// <item><description><c>dimension-example</c>: one key of a drafted dimension made into its row as a build makes it (<see cref="DimensionSampler.ExampleAsync"/>): the dimension's item as YAML (<c>item</c>), the <c>key</c>, and how the key and each collected path are indexed (<c>fields</c>).</description></item>
/// <item><description><c>dimension-preview</c>: the commonest keys of a drafted dimension made into their rows as a build makes them, the table's preview (<see cref="DimensionSampler.PreviewAsync"/>): the item (<c>item</c>) and how its key and collected paths are indexed (<c>fields</c>), as an example is asked.</description></item>
/// <item><description><c>cache-preview</c>: the first records of a drafted cached type as the cache would keep them, read as a refresh reads a page (<see cref="SnapshotBuilder.SampleTypeAsync"/>): the type's item as YAML (<c>item</c>), read back by the document loader.</description></item>
/// <item><description><c>validate</c>: one record (<c>targetId</c>, at its latest or a <c>version</c>) checked against the schema of its kind, the Schema service's or a template a synced repository holds (<c>schema</c>, <c>templateVersion</c>), with the records it refers to looked up in storage, and the assertions of the synced <c>mapping</c> named by its id judged on it (<see cref="ExplorerChecks.RecordAsync"/>).</description></item>
/// <item><description><c>validate-list</c>: the records a <c>search</c> finds, up to <c>max</c>, checked the same way and counted by rule and by assertion (<see cref="ExplorerChecks.ListAsync"/>).</description></item>
/// <item><description><c>referenced-by</c>: the types whose schemas name records of a <c>type</c> (<see cref="ExplorerReferences"/>), answered from what the partition's Schema service holds, read once and kept (<see cref="PartitionSchemaIndex"/>); <c>refresh</c> reads it again.</description></item>
/// <item><description><c>file</c>: a link that downloads the file of one dataset record (<c>targetId</c>), which the File service signs for a few minutes (<see cref="FileDownloads"/>).</description></item>
/// <item><description><c>curves</c>: the curves the Wellbore DDMS holds for one <c>version</c> of a record (<c>targetId</c>), written as a Parquet file to the stream attached to the payload (<see cref="OperationFiles"/>, <see cref="WellboreCurves"/>); through a partition's own connection alone.</description></item>
/// </list>
/// Every read goes to the platform's own services (search, storage, schema, file and the Wellbore DDMS), whatever route a
/// flow delivers by.
/// </summary>
public sealed class ExploreOperation : DeliveryOperation
{
    public const string OperationName = "delivery-explore";

    /// <summary>
    /// The task argument naming what the reads go through: <see cref="PartitionConnectionValue"/> for the partition's own
    /// connection, the partition named by <see cref="DeliveryOperation.PartitionArgument"/> and no flow; left out, the flow
    /// the payload names, as every other operation of a flow is given it.
    /// </summary>
    public const string ConnectionArgument = "connection";

    /// <summary>The <see cref="ConnectionArgument"/> that reads through the partition's own connection.</summary>
    public const string PartitionConnectionValue = "partition";

    /// <summary>The task argument naming the read: <see cref="TypesAction"/>, <see cref="SearchAction"/>, <see cref="FieldsAction"/> or <see cref="ReadAction"/>.</summary>
    public const string ActionArgument = "action";

    /// <summary>The task argument carrying the search, as <see cref="ExplorerSearch.ToJson"/> writes it.</summary>
    public const string SearchArgument = "search";

    /// <summary>The task argument naming the kind whose properties are read.</summary>
    public const string KindArgument = "kind";

    /// <summary>The long argument (<see cref="LongArgument"/>) carrying a <see cref="DimensionKeysRequest"/> as JSON.</summary>
    public const string KeysArgument = "keys";

    /// <summary>The long argument carrying a drafted dimension's item, as <see cref="DimensionBuilder.ToYaml"/> writes it.</summary>
    public const string ItemArgument = "item";

    /// <summary>The task argument carrying the key a dimension example is made of.</summary>
    public const string KeyArgument = "key";

    /// <summary>The long argument carrying how a dimension example's key and collected paths are indexed, as <see cref="DimensionExampleFields"/> JSON.</summary>
    public const string FieldsArgument = "fields";

    public const string TypesAction = "types";
    public const string SearchAction = "search";
    public const string FieldsAction = "fields";
    public const string ReadAction = "read";
    public const string DimensionKeysAction = "dimension-keys";
    public const string DimensionExampleAction = "dimension-example";
    public const string DimensionPreviewAction = "dimension-preview";
    public const string CachePreviewAction = "cache-preview";
    public const string ValidateAction = "validate";
    public const string ValidateListAction = "validate-list";
    public const string ReferencedByAction = "referenced-by";
    public const string SchemasAction = "schemas";
    public const string SchemaAction = "schema";
    public const string FileAction = "file";
    public const string CurvesAction = "curves";

    /// <summary>
    /// How long an ask of the types or of the partition's kinds waits on a listing of the kinds before it answers without
    /// them, saying the listing is under way; the listing goes on, and the next ask answers from it.
    /// </summary>
    public static readonly TimeSpan KindsWait = TimeSpan.FromSeconds(4);

    /// <summary>The task argument naming the type whose referring types are asked for: a type, or a kind naming one.</summary>
    public const string TypeArgument = "type";

    /// <summary>The task argument that, as <c>true</c>, starts a pass reading the partition's schemas again.</summary>
    public const string RefreshArgument = "refresh";

    /// <summary>
    /// How long an ask of the types referring to a type waits on a pass reading the partition's schemas before it answers
    /// with where the pass stands; the pass goes on, and the next ask joins it.
    /// </summary>
    public static readonly TimeSpan ReferencesWait = TimeSpan.FromSeconds(5);

    /// <summary>The task argument naming the schema a check reads: <c>osdu</c> (the Schema service's, the default) or <c>template</c>.</summary>
    public const string SchemaArgument = "schema";

    /// <summary>
    /// The task argument naming the version of the template a check reads, among those the synced repositories hold; the
    /// version the most recently synced repository holds when left out.
    /// </summary>
    public const string TemplateVersionArgument = "templateVersion";

    /// <summary>The task argument naming how many records a check of a search reads at most.</summary>
    public const string MaxArgument = "max";

    /// <summary>
    /// The task argument naming, by its id, the synced mapping whose assertions a check judges on the records it reads
    /// (osdu/docs/reference/flow/mapping-assertions.md); a check that names none judges none.
    /// </summary>
    public const string MappingArgument = "mapping";

    /// <summary>Every read the task can name.</summary>
    public static readonly IReadOnlyList<string> Actions =
        [
            TypesAction, SearchAction, FieldsAction, ReadAction, DimensionKeysAction, DimensionExampleAction, DimensionPreviewAction, CachePreviewAction,
            ValidateAction, ValidateListAction, ReferencedByAction, SchemasAction, SchemaAction, FileAction, CurvesAction,
        ];

    /// <summary>How the dimension builder's requests and answers are written: the web's conventions, as the API writes them.</summary>
    public static JsonSerializerOptions BuilderJson { get; } = ReadOnly(new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private readonly HttpMessageHandler? _transport;
    private readonly bool _allowLoopback;

    public ExploreOperation(EngineContext context)
        : this(context, null, EngineContext.LoopbackAllowed)
    {
    }

    /// <summary>The operation sending through <paramref name="transport"/> instead of the network (the tests).</summary>
    internal ExploreOperation(EngineContext context, HttpMessageHandler? transport, bool allowLoopback)
        : base(context)
    {
        _transport = transport;
        _allowLoopback = allowLoopback;
    }

    public override string Name => OperationName;

    public override string CorrelationOperation => "explore";

    /// <summary>
    /// Runs a read through the partition's own connection when the payload asks for it (<see cref="ConnectionArgument"/>),
    /// with no flow file read; otherwise through the flow the payload names, as every operation of a flow runs.
    /// </summary>
    public override async Task<string> ExecuteAsync(ComputeTaskPayload payload, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Argument(ConnectionArgument) is not { } connection)
        {
            return await base.ExecuteAsync(payload, ct).ConfigureAwait(false);
        }

        if (!string.Equals(connection, PartitionConnectionValue, StringComparison.Ordinal))
        {
            throw new SqlFlowException($"'{connection}' is not what the explorer reads through: {PartitionConnectionValue}, or a flow the payload names.");
        }

        var partition = payload.RequireArgument(PartitionArgument).Trim();
        if (!CacheScope.IsPartitionId(partition))
        {
            throw new SqlFlowException($"'{partition}' is not a partition id.");
        }

        // A read of the partition is the explorer's own, as a read through a flow is (DeliveryOperation.ExecuteAsync).
        using var correlation = OsduCorrelation.Begin(CorrelationOperation);
        var result = await ExploreAsync(ContextFor(payload), PartitionConnection.Of(partition), payload, ct).ConfigureAwait(false);
        return JsonSerializer.Serialize(result, JsonOptions);
    }

    protected override Task<object> RunAsync(EngineContext context, FlowDefinition flow, ComputeTaskPayload payload, CancellationToken ct)
        => ExploreAsync(context, OsduReadTarget.Of(flow), payload, ct);

    /// <summary>
    /// The read the payload names, through <paramref name="target"/>, answered with the connection and partition it was read
    /// through: with the person's own OSDU token where the control plane attached one to the payload
    /// (<see cref="OsduPersonReads"/>), otherwise with the target's own credentials.
    /// </summary>
    private async Task<object> ExploreAsync(EngineContext context, OsduReadTarget target, ComputeTaskPayload payload, CancellationToken ct)
    {
        target = target with { Person = OsduPersonReads.Of(payload) };
        var action = payload.RequireArgument(ActionArgument);
        if (!Actions.Contains(action, StringComparer.Ordinal))
        {
            throw new SqlFlowException($"'{action}' is not a read the explorer makes: {string.Join(", ", Actions)}.");
        }

        // The connection the engine keeps for the target, so a person browsing is not given a new token and new connections
        // for every page; a transport of the tests' own is a connection of its own.
        using var lease = await OpenAsync(context, target, ct).ConfigureAwait(false);
        var client = await lease.ClientAsync(ct).ConfigureAwait(false);
        if (action == ReadAction)
        {
            // The storage service's own read, whatever a flow delivers by: the explorer shows the record OSDU keeps.
            var storage = new OsduRecordProtocol(client, new ProtocolOptions { VerifyPath = ReadPathOf(target.Target) }, context.Time);
            var targetId = TargetId.WithoutVersion(payload.RequireArgument("targetId").Trim());
            return await ReadRecordOperation.ReadBackAsync(storage, target.Label, targetId, null, ReadRecordOperation.VersionOf(payload), null, context.Time, ct).ConfigureAwait(false);
        }

        var partition = await PartitionOfAsync(context, target, ct).ConfigureAwait(false);
        var explorer = new RecordExplorer(client, partition, context.Loggers.CreateLogger<RecordExplorer>());
        using var correlation = OsduCorrelation.Begin(CorrelationOperation);
        object answer = action switch
        {
            ValidateAction => await (await ChecksAsync(context, target, client, ct).ConfigureAwait(false)).RecordAsync(
                TargetId.WithoutVersion(payload.RequireArgument("targetId").Trim()), ReadRecordOperation.VersionOf(payload), SchemaSourceOf(payload),
                payload.Argument(TemplateVersionArgument), await AssertionsAsync(context, payload, ct).ConfigureAwait(false), ct).ConfigureAwait(false),
            ValidateListAction => await (await ChecksAsync(context, target, client, ct).ConfigureAwait(false)).ListAsync(
                explorer, ExplorerSearch.Parse(payload.Argument(SearchArgument)), MaxOf(payload), SchemaSourceOf(payload),
                await AssertionsAsync(context, payload, ct).ConfigureAwait(false), ct).ConfigureAwait(false),
            TypesAction => await explorer.TypesAsync(
                ExplorerSearch.Parse(payload.Argument(SearchArgument)), await KindsAsync(context, target, client, partition, payload, ct).ConfigureAwait(false), ct).ConfigureAwait(false),
            SchemasAction => ExplorerSchemas.Of(await KindsAsync(context, target, client, partition, payload, ct).ConfigureAwait(false)),
            SchemaAction => await SchemaAsync(context, client, partition, payload, ct).ConfigureAwait(false),
            SearchAction => await explorer.SearchAsync(ExplorerSearch.Parse(payload.Argument(SearchArgument)), ct).ConfigureAwait(false),
            DimensionKeysAction => await Sampler(client, context).KeysAsync(KeysOf(payload, partition), ct).ConfigureAwait(false),
            DimensionExampleAction => await ExampleAsync(context, Sampler(client, context), payload, partition, ct).ConfigureAwait(false),
            DimensionPreviewAction => await PreviewAsync(context, Sampler(client, context), payload, partition, ct).ConfigureAwait(false),
            CachePreviewAction => await CachePreviewAsync(context, client, payload, ct).ConfigureAwait(false),
            ReferencedByAction => await ReferencedByAsync(context, target, client, partition, payload, ct).ConfigureAwait(false),
            FileAction => await FileAsync(client, payload, context.Time, ct).ConfigureAwait(false),
            CurvesAction => await CurvesAsync(context, client, payload, ct).ConfigureAwait(false),
            _ => await explorer.FieldsAsync(payload.RequireArgument(KindArgument), new SchemaServiceReader(client, context.Time), ct).ConfigureAwait(false),
        };

        return new
        {
            connection = target.Label,
            partition,
            correlationId = correlation.Id,
            answeredUtc = context.Time.GetUtcNow().UtcDateTime,
            answer,
        };
    }

    /// <summary>A hold on the connection to <paramref name="target"/>: the one the engine keeps for it, or one of its own.</summary>
    private async Task<ConnectionLease> OpenAsync(EngineContext context, OsduReadTarget target, CancellationToken ct)
        => _transport is null && context.Clients is { } clients
            ? await clients.OpenAsync(context, target, ct).ConfigureAwait(false)
            : TargetClients.OneOff(context, target, _transport, _allowLoopback);

    /// <summary>
    /// The explorer's checks through the connection, reading storage where the explorer reads it, the templates the synced
    /// repositories hold (from their files) where the host keeps the module database, and the data definitions' example
    /// records where the host keeps them.
    /// </summary>
    private static async Task<ExplorerChecks> ChecksAsync(EngineContext context, OsduReadTarget target, OsduHttpClient client, CancellationToken ct)
        => new(
            client,
            new OsduRecordProtocol(client, new ProtocolOptions { VerifyPath = ReadPathOf(target.Target) }, context.Time),
            target.Target.ProtocolOptions.VerifyBatchPath ?? OsduRecordProtocol.DefaultVerifyBatchPath,
            context.Ledger is { } ledger ? await Catalog.RepositoryTemplates.ReadAsync(ledger, context.RepositoryFolders, ct).ConfigureAwait(false) : null,
            context.Time,
            examples: context.Examples);

    /// <summary>
    /// The types whose schemas name records of the payload's type, from the index of the partition's schemas the engine
    /// keeps, which a pass fills through a connection of its own to the target. An ask waits on a pass under way for
    /// <see cref="ReferencesWait"/>, then answers with where it stands. A host that keeps no index reads every schema for
    /// the ask, and answers once they are read.
    /// </summary>
    private async Task<ExplorerReferences> ReferencedByAsync(
        EngineContext context, OsduReadTarget target, OsduHttpClient client, string? partition, ComputeTaskPayload payload, CancellationToken ct)
    {
        var asked = payload.RequireArgument(TypeArgument);
        var entityType = ExplorerReferences.EntityTypeOf(asked) ?? throw new SqlFlowException(ExplorerReferences.TypeProblem(asked));
        var refresh = string.Equals(payload.Argument(RefreshArgument)?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        using var own = context.SchemaIndexes is null ? new PartitionSchemaIndexes(context.Time, context.Loggers) : null;
        var index = (context.SchemaIndexes ?? own!).For(client.Endpoint, partition ?? client.Header(CacheScope.PartitionHeader));
        if (index.Ensure(token => SchemaConnectionAsync(context, target, token), refresh) is { } pass)
        {
            try
            {
                await (own is null ? pass.WaitAsync(ReferencesWait, ct) : pass.WaitAsync(ct)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // The pass goes on; the answer says where it stands.
            }
        }

        return ExplorerReferences.Of(entityType, index.View());
    }

    /// <summary>
    /// The kinds the partition's Schema service lists, from the listing the engine keeps of them, which a listing through a
    /// connection of its own to the target brings up to date when it is due (or the payload asks for it). An ask waits on a
    /// listing under way for <see cref="KindsWait"/>, then answers with where it stands. A host that keeps no index lists
    /// them for the ask, and answers once they are listed.
    /// </summary>
    private async Task<SchemaKindsView> KindsAsync(
        EngineContext context, OsduReadTarget target, OsduHttpClient client, string? partition, ComputeTaskPayload payload, CancellationToken ct)
    {
        var refresh = string.Equals(payload.Argument(RefreshArgument)?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        using var own = context.SchemaIndexes is null ? new PartitionSchemaIndexes(context.Time, context.Loggers) : null;
        var index = (context.SchemaIndexes ?? own!).For(client.Endpoint, partition ?? client.Header(CacheScope.PartitionHeader));
        if (index.EnsureKinds(token => SchemaConnectionAsync(context, target, token), refresh) is { } listing)
        {
            try
            {
                await (own is null ? listing.WaitAsync(KindsWait, ct) : listing.WaitAsync(ct)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // The listing goes on; the answer says it is under way.
            }
        }

        return index.KindsView();
    }

    /// <summary>
    /// The schema of the payload's kind as the partition's Schema service holds it, bundled with every schema it refers to,
    /// as the file a repository's template folder keeps; its status and scope from the listing the engine keeps, where it
    /// holds the kind. A kind the service holds no schema of is refused, naming it.
    /// </summary>
    private static async Task<ExplorerSchemaFile> SchemaAsync(EngineContext context, OsduHttpClient client, string? partition, ComputeTaskPayload payload, CancellationToken ct)
    {
        var kind = payload.RequireArgument(KindArgument).Trim();
        if (ExplorerSchemaFile.KindProblem(kind) is { } wrong)
        {
            throw new SqlFlowException(wrong);
        }

        var read = await new SchemaServiceReader(client, context.Time).ReadAsync(kind, ct).ConfigureAwait(false);
        if (read.Schema is null)
        {
            throw new SqlFlowException($"The Schema service of {(partition is null ? "the partition" : $"partition '{partition}'")} holds no schema {kind}.");
        }

        SchemaListing? listed = null;
        context.SchemaIndexes?.For(client.Endpoint, partition ?? client.Header(CacheScope.PartitionHeader)).KindsView().Last?.Kinds.TryGetValue(kind, out listed);
        return ExplorerSchemaFile.Of(kind, listed, read);
    }

    /// <summary>The link that downloads the file of the dataset record the payload names, with when it ends.</summary>
    private static async Task<ExplorerFileLink> FileAsync(OsduHttpClient client, ComputeTaskPayload payload, TimeProvider time, CancellationToken ct)
    {
        var id = TargetId.WithoutVersion(payload.RequireArgument("targetId").Trim());
        if (!FileDownloads.IsFile(id))
        {
            throw new SqlFlowException($"{id} is not a dataset of one file (dataset--File), which is what OSDU links to.");
        }

        var ends = time.GetUtcNow().UtcDateTime + FileDownloads.Lifetime;
        var link = await new FileDownloads(client).LinkAsync(id, ct).ConfigureAwait(false)
            ?? throw new SqlFlowException($"The File service holds no file for {id}.");
        return new ExplorerFileLink(id, link.AbsoluteUri, ends);
    }

    /// <summary>
    /// Writes the curves of the record version the payload names to the stream attached to it, and answers with what was
    /// written.
    /// </summary>
    private static async Task<ExplorerCurves> CurvesAsync(EngineContext context, OsduHttpClient client, ComputeTaskPayload payload, CancellationToken ct)
    {
        var file = OperationFiles.Of(payload) ?? throw new SqlFlowException("The curves of a record are written to a file, and none was given to write them to.");
        if (payload.Argument(ConnectionArgument) is null)
        {
            throw new SqlFlowException("The curves of a record are read through a partition's own connection.");
        }

        var id = TargetId.WithoutVersion(payload.RequireArgument("targetId").Trim());
        var version = ReadRecordOperation.VersionOf(payload) ?? throw new SqlFlowException("Name the version of the record whose curves to download.");
        var collection = ExplorerCurves.CollectionOf(id) ?? throw new SqlFlowException(ExplorerCurves.NoCurves(id));
        var root = PartitionConnection.WellboreDdmsRoot(context.Effective, Environment.GetEnvironmentVariable);
        var written = await new WellboreCurves(new WellboreBulk(client, root)).WriteAsync(collection, id, version, file, ct).ConfigureAwait(false)
            ?? throw new SqlFlowException($"The Wellbore DDMS holds no curves for version {version} of {id}.");
        return new ExplorerCurves(id, version, written.Columns, written.Rows, written.Bytes);
    }

    /// <summary>
    /// A connection to the target of the pass's own, held until the pass ends: the one the engine keeps for the target, or one
    /// of its own. Always with the target's own credentials, never a person's: the index the pass fills is the partition's,
    /// kept for every reader after this one, and the pass outlives the read that started it.
    /// </summary>
    private async Task<SchemaIndexConnection> SchemaConnectionAsync(EngineContext context, OsduReadTarget target, CancellationToken ct)
    {
        var lease = await OpenAsync(context, target with { Person = null }, ct).ConfigureAwait(false);
        try
        {
            return new SchemaIndexConnection(await lease.ClientAsync(ct).ConfigureAwait(false), lease);
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The mapping whose assertions a check judges, as the task names it by its synced id, read from the module database; or
    /// why it cannot be read, which the answer says. Null when the task names none.
    /// </summary>
    internal static async Task<ExplorerAssertions?> AssertionsAsync(EngineContext context, ComputeTaskPayload payload, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Argument(MappingArgument)?.Trim() is not { Length: > 0 } text)
        {
            return null;
        }

        if (!Guid.TryParse(text, out var id))
        {
            throw new SqlFlowException($"'{text}' is not the id of a synced mapping, as the Mappings page lists them.");
        }

        var (mapping, problem) = await SyncedMappings.ByIdAsync(context, id, ct).ConfigureAwait(false);
        return new ExplorerAssertions(mapping, problem);
    }

    /// <summary>The schema a check reads, as the task names it: <c>osdu</c> (the default) or <c>template</c>.</summary>
    internal static ExplorerSchemaSource SchemaSourceOf(ComputeTaskPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return payload.Argument(SchemaArgument)?.Trim().ToLowerInvariant() switch
        {
            null or "" or "osdu" => ExplorerSchemaSource.Osdu,
            "template" => ExplorerSchemaSource.Template,
            var other => throw new SqlFlowException($"'{other}' is not a schema a record is checked against: osdu or template."),
        };
    }

    /// <summary>How many records a check of a search reads, as the task names it: 1 to <see cref="ExplorerChecks.MaxRecords"/>, the most when left out.</summary>
    internal static int MaxOf(ComputeTaskPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Argument(MaxArgument) is not { } text)
        {
            return ExplorerChecks.MaxRecords;
        }

        return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var max) && max is >= 1 and <= ExplorerChecks.MaxRecords
            ? max
            : throw new SqlFlowException($"'{text}' is not how many records a check reads: 1 to {ExplorerChecks.MaxRecords}.");
    }

    private static DimensionSampler Sampler(OsduHttpClient client, EngineContext context)
    {
        var log = context.Loggers.CreateLogger<DimensionSampler>();
        return new DimensionSampler(new OsduSearch(client, RecordExplorer.QueryPath, RetrievalSource.DefaultSearchPath, log), log);
    }

    /// <summary>
    /// The builder's keys request, checked again here as the control plane checked it, its query's <c>{partition}</c> filled
    /// with the partition the connection reads, as a build fills it.
    /// </summary>
    internal static DimensionKeysRequest KeysOf(ComputeTaskPayload payload, string? partition)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var request = Deserialize<DimensionKeysRequest>(LongArgument.Require(payload, KeysArgument), KeysArgument);
        if (ExplorerKinds.Problem(request.Kind) is { } wrong)
        {
            throw new SqlFlowException(wrong);
        }

        if (string.IsNullOrWhiteSpace(request.Path) || !OsduPath.IsPath(request.Path.Trim()))
        {
            throw new SqlFlowException($"'{request.Path}' is not a property path a key is read at, such as data.WellboreID.");
        }

        return request with { Path = request.Path.Trim(), Query = Filled(request.Query, partition) };
    }

    /// <summary>
    /// One key of the drafted dimension the payload carries made into its row: the item read back by the document loader, as a
    /// flow's own would be, so what the builder shows is what a build of that YAML would make.
    /// </summary>
    private static async Task<DimensionExample> ExampleAsync(
        EngineContext context, DimensionSampler sampler, ComputeTaskPayload payload, string? partition, CancellationToken ct)
    {
        var key = payload.RequireArgument(KeyArgument);
        var draft = DraftOf(context, payload);
        return await sampler.ExampleAsync(draft.Dimension, key, Filled(draft.Dimension.Query, partition), draft.KeyField, draft.Collected, draft.Cleaner, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The commonest keys of the drafted dimension the payload carries made into their rows, the item read back as an
    /// example's is, so the preview is what a build of that YAML would make of those keys.
    /// </summary>
    private static async Task<DimensionPreview> PreviewAsync(
        EngineContext context, DimensionSampler sampler, ComputeTaskPayload payload, string? partition, CancellationToken ct)
    {
        var draft = DraftOf(context, payload);
        return await sampler.PreviewAsync(draft.Dimension, Filled(draft.Dimension.Query, partition), draft.KeyField, draft.Collected, draft.Cleaner, ct)
            .ConfigureAwait(false);
    }

    /// <summary>How many records the preview of a drafted cached type reads.</summary>
    public const int CachePreviewRecords = 25;

    /// <summary>
    /// The first records of the drafted cached type the payload's <c>item</c> carries, as the cache would keep them: the item
    /// read back by the document loader, as a cache flow's own would be, and its records read as a refresh reads a page, so
    /// the preview is what a refresh of that YAML would cache of those records.
    /// </summary>
    private static async Task<CacheSample> CachePreviewAsync(EngineContext context, OsduHttpClient client, ComputeTaskPayload payload, CancellationToken ct)
    {
        var item = LongArgument.Require(payload, ItemArgument);
        var type = context.Documents.ParseCache(CacheTypeBuilder.Document(item), CacheTypeBuilder.CheckSource).Types[0];
        try
        {
            return await SnapshotBuilder.SampleTypeAsync(
                client, type, CachePreviewRecords, context.Loggers.CreateLogger<SnapshotBuilder>(), SnapshotBuilder.DefaultStoragePath, ct).ConfigureAwait(false);
        }
        catch (DeliveryException ex)
        {
            throw new SqlFlowException(ex.Message, ex);
        }
    }

    /// <summary>A drafted dimension as the payload carries it, read back: the dimension, how its key and each collected path are indexed, and its cleaner.</summary>
    private sealed record DraftRead(DimensionSpec Dimension, OsduField? KeyField, IReadOnlyDictionary<string, OsduField> Collected, DimensionCleaner Cleaner);

    /// <summary>
    /// The drafted dimension the payload's <c>item</c> carries, read back by the document loader as a flow's own item is, with
    /// how its key and collected paths are indexed (<c>fields</c>) and the cleaner its clean steps make.
    /// </summary>
    private static DraftRead DraftOf(EngineContext context, ComputeTaskPayload payload)
    {
        var item = LongArgument.Require(payload, ItemArgument);
        var fields = Deserialize<DimensionExampleFields>(LongArgument.Read(payload, FieldsArgument) ?? "{}", FieldsArgument);
        var dimension = context.Documents.ParseDimension(DimensionBuilder.Document(item), DimensionBuilder.CheckSource).Dimensions[0];
        var collected = new Dictionary<string, OsduField>(StringComparer.Ordinal);
        foreach (var (name, wire) in fields.Collected ?? new Dictionary<string, DimensionFieldWire>(StringComparer.Ordinal))
        {
            if (wire.Field() is { } field)
            {
                collected[name] = field;
            }
        }

        try
        {
            // A map step reads a dictionary of the flow's repository, which a drafted dimension has none of.
            var cleaner = DimensionCleaner.Build(dimension.Clean, name => throw new DeliveryException(
                $"The clean step map reads the dictionary {name} of the flow's repository, which the builder cannot read, so the draft is not cleaned by it."));
            return new DraftRead(dimension, fields.Key?.Field(), collected, cleaner);
        }
        catch (DeliveryException ex)
        {
            throw new SqlFlowException(ex.Message, ex);
        }
    }

    /// <summary>A query with its <c>{partition}</c> token filled with the partition the connection reads; any other token stays as written.</summary>
    private static string? Filled(string? query, string? partition)
        => query is null || partition is null
            ? query
            : FlowParameters.Substitute(query, new Dictionary<string, string>(StringComparer.Ordinal) { [PartitionNames.RunValue] = partition });

    private static JsonSerializerOptions ReadOnly(JsonSerializerOptions options)
    {
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    private static T Deserialize<T>(string json, string argument)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, BuilderJson) ?? throw new SqlFlowException($"The '{argument}' argument is empty.");
        }
        catch (JsonException ex)
        {
            throw new SqlFlowException($"The '{argument}' argument is not what the dimension builder sends: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// The storage service's record path the explorer reads by: the one a storage flow points its reads at, which follows a
    /// deployment that serves storage elsewhere, and the platform's own for a partition's connection and for a flow of any
    /// other route, whose read path (where it names one) is its DDMS's.
    /// </summary>
    internal static string ReadPathOf(FlowTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Protocol == DeliveryProtocol.Storage && target.ProtocolOptions.VerifyPath is { Length: > 0 } path
            ? path
            : OsduRecordProtocol.DefaultVerifyPath;
    }

    /// <summary>
    /// The data partition the connection reads: the one it is bound to, or what its partition header resolves to. A
    /// connection whose header names no partition still reads; only an id written without its partition then stays as typed.
    /// </summary>
    private static async Task<string?> PartitionOfAsync(EngineContext context, OsduReadTarget target, CancellationToken ct)
    {
        if (target.Partition is { } bound)
        {
            return bound;
        }

        var declared = target.Target.Headers.FirstOrDefault(h => h.Key.Equals(CacheScope.PartitionHeader, StringComparison.OrdinalIgnoreCase)).Value;
        return string.IsNullOrWhiteSpace(declared)
            ? null
            : CacheScope.Normalize(await context.Secrets.ResolveAsync(declared, ct).ConfigureAwait(false), $"{target.Label}: target.headers");
    }
}

/// <summary>How a drafted dimension's key and each of its collected paths are indexed, as the control plane settled them from the templates the synced repositories hold.</summary>
public sealed record DimensionExampleFields(DimensionFieldWire? Key, IReadOnlyDictionary<string, DimensionFieldWire>? Collected);
