using System.Net.Http.Json;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using SqlFlow.Core.Compute;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Engine.Dimensions;
using SqlFlow.Delivery.Engine.Operations;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Engine.Search;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Storage;
using Xunit;
using Xunit.Abstractions;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// Reads of a live OSDU with each person's own rights (osdu/docs/reference/concepts/user-rights.md), against a platform a
/// live test set up: a reader who may read both of its wellbores, an outsider who may read only the open one, and the
/// partition's own client. Every read the explorer makes, and every route's read back of a record, is made with the
/// person's token and answers what that person may read; a token OSDU does not accept is the person's refusal and is
/// never tried again with the client. Read only: it writes nothing. Configured from the environment
/// (<see cref="LiveRights.FromEnvironment"/>), which <c>tools/test.sh --full</c> fills from <c>.sqlflow/env</c>; skipped when
/// none of it is set, and failing, naming the rest, when only some is.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PersonReadLiveTests : IDisposable
{
    private static readonly TimeSpan IndexWait = TimeSpan.FromSeconds(120);

    /// <summary>
    /// How long past its expiry a platform may still accept a token: its validator's clock skew (Istio's JWT filter allows
    /// 60 seconds, Microsoft.IdentityModel 5 minutes), with room to spare.
    /// </summary>
    private static readonly TimeSpan ClockSkewBound = TimeSpan.FromMinutes(10);

    private readonly LiveRights? _live = LiveRights.FromEnvironment();
    private readonly HttpMessageHandler? _transport;
    private readonly ITestOutputHelper _output;

    public PersonReadLiveTests(ITestOutputHelper output)
    {
        _output = output;
        _transport = _live?.Transport();
    }

    public void Dispose() => _transport?.Dispose();

    [SkippableFact]
    public async Task A_member_finds_every_wellbore_and_reads_it_with_their_own_token_through_every_read_of_the_explorer()
    {
        var live = Require();
        await WaitForIndexAsync(live);
        var member = await live.TokenAsync(live.Member, _transport!);
        var search = Search(live);

        var found = await SearchIdsAsync(live, member);
        Assert.Contains(live.OpenId, found);
        Assert.Contains(live.HiddenId, found);
        Assert.Contains(live.DdmsId, found);

        // A record's read answers as a record page's read back does: the record and its versions at the top.
        var read = await ExploreAsync(live, ExploreOperation.ReadAction, member, new() { ["targetId"] = live.HiddenId });
        Assert.True(read["found"]!.GetValue<bool>());
        Assert.Equal(live.HiddenId, read["record"]!["id"]!.GetValue<string>());
        Assert.NotEmpty(read["versions"]!.AsArray());

        var types = await ExploreAsync(live, ExploreOperation.TypesAction, member, new() { [ExploreOperation.SearchArgument] = search });
        Assert.Equal(3, types["answer"]!["total"]!.GetValue<long>());

        var fields = await ExploreAsync(live, ExploreOperation.FieldsAction, member, new() { [ExploreOperation.KindArgument] = LiveRights.Kind });
        Assert.Contains("FacilityName", fields["answer"]!.ToJsonString(), StringComparison.Ordinal);

        var schema = await ExploreAsync(live, ExploreOperation.SchemaAction, member, new() { [ExploreOperation.KindArgument] = LiveRights.Kind });
        Assert.Equal(LiveRights.Kind, schema["answer"]!["kind"]!.GetValue<string>());

        var schemas = await ExploreAsync(live, ExploreOperation.SchemasAction, member, new());
        Assert.NotNull(schemas["answer"]);

        var validated = await ExploreAsync(live, ExploreOperation.ValidateAction, member, new() { ["targetId"] = live.HiddenId });
        Assert.True(validated["answer"]!["found"]!.GetValue<bool>());

        var listed = await ExploreAsync(live, ExploreOperation.ValidateListAction, member, new() { [ExploreOperation.SearchArgument] = search, [ExploreOperation.MaxArgument] = "10" });
        Assert.Contains(live.HiddenId, listed["answer"]!.ToJsonString(), StringComparison.Ordinal);

        var references = await ExploreAsync(live, ExploreOperation.ReferencedByAction, member, new() { [ExploreOperation.TypeArgument] = "master-data--Wellbore" });
        Assert.NotNull(references["answer"]);

        // The dimension builder's keys are what the member may read: the three wellbores' names.
        Assert.Equal(3, await KeyCountAsync(live, member));
    }

    [SkippableFact]
    public async Task Every_routes_read_back_carries_the_members_own_token()
    {
        var live = Require();
        var member = await live.TokenAsync(live.Member, _transport!);
        using var clients = new TargetClients(TimeProvider.System, _transport, allowLoopback: true);
        var context = Engine(live) with { Clients = clients };

        foreach (var route in Routes)
        {
            using var lease = await clients.OpenAsync(context, Flow(live, route), member, CancellationToken.None);
            var record = await (await lease.ProtocolAsync(CancellationToken.None)).ReadAsync(live.HiddenId, CancellationToken.None);
            Assert.True(record is not null, $"The {route} route read nothing of {live.HiddenId} with the member's token.");
            Assert.Equal(live.HiddenId, record["id"]!.GetValue<string>());
        }

        // The wellbore the Wellbore DDMS wrote, read back through it.
        using (var lease = await clients.OpenAsync(context, Flow(live, "ddms"), member, CancellationToken.None))
        {
            var record = await (await lease.ProtocolAsync(CancellationToken.None)).ReadAsync(live.DdmsId, CancellationToken.None);
            Assert.Equal(live.DdmsId, record?["id"]?.GetValue<string>());
        }
    }

    [SkippableFact]
    public async Task An_outsider_never_sees_the_hidden_wellbore_and_its_read_is_refused_as_theirs_on_every_route()
    {
        var live = Require();
        Skip.If(live.Outsider is null, $"Set {LiveRights.OutsiderVariable} and {LiveRights.OutsiderVariable}_SECRET to read as someone OSDU does not let read the hidden wellbore.");
        await WaitForIndexAsync(live);
        var outsider = await live.TokenAsync(live.Outsider!, _transport!);

        // Not in what a search answers the outsider, or the search itself refused them: either way not shown.
        try
        {
            Assert.DoesNotContain(live.HiddenId, await SearchIdsAsync(live, outsider));
        }
        catch (OsduPersonRefusedException refused)
        {
            Assert.Equal(OsduPersonRefusal.Refused, refused.Refusal);
        }

        var read = await Assert.ThrowsAsync<OsduPersonRefusedException>(
            () => ExploreAsync(live, ExploreOperation.ReadAction, outsider, new() { ["targetId"] = live.HiddenId }));
        Assert.Equal(OsduPersonRefusal.Forbidden, read.Refusal);

        using var clients = new TargetClients(TimeProvider.System, _transport, allowLoopback: true);
        var context = Engine(live) with { Clients = clients };
        foreach (var route in Routes)
        {
            using var lease = await clients.OpenAsync(context, Flow(live, route), outsider, CancellationToken.None);
            var protocol = await lease.ProtocolAsync(CancellationToken.None);
            var refused = await Assert.ThrowsAsync<OsduPersonRefusedException>(() => protocol.ReadAsync(live.HiddenId, CancellationToken.None));
            Assert.True(refused.Refusal is OsduPersonRefusal.Forbidden or OsduPersonRefusal.Refused, $"The {route} route answered the outsider {refused.Refusal}.");
        }
    }

    [SkippableFact]
    public async Task The_reservoir_ddms_is_read_with_the_members_token_and_refuses_one_it_does_not_accept()
    {
        var live = Require();
        Skip.If(live.EtpUri is null, $"Set {LiveRights.EtpUriVariable} and {LiveRights.EtpDataspaceVariable} to read an object of the Reservoir DDMS.");
        var member = await live.TokenAsync(live.Member, _transport!);
        using var clients = new TargetClients(TimeProvider.System, _transport, allowLoopback: true);
        var context = Engine(live) with { Clients = clients };
        var flow = Flow(live, "etp");

        using (var lease = await clients.OpenAsync(context, flow, member, CancellationToken.None))
        {
            var held = await (await lease.ProtocolAsync(CancellationToken.None)).ReadAsync(live.EtpUri!, EtpState(live), CancellationToken.None);
            Assert.Equal(live.EtpUri, held?["uri"]?.GetValue<string>());
        }

        using (var lease = await clients.OpenAsync(context, flow, Garbage(), CancellationToken.None))
        {
            var protocol = await lease.ProtocolAsync(CancellationToken.None);
            var refused = await Assert.ThrowsAsync<OsduPersonRefusedException>(() => protocol.ReadAsync(live.EtpUri!, EtpState(live), CancellationToken.None));
            Assert.Equal((OsduPersonRefusal.Refused, (int?)401), (refused.Refusal, refused.StatusCode));
        }
    }

    [SkippableFact]
    public async Task A_token_osdu_does_not_accept_is_the_persons_refusal_on_every_service_and_never_tried_with_the_client()
    {
        var live = Require();
        var garbage = Garbage();

        foreach (var (action, arguments) in new (string, Dictionary<string, string>)[]
        {
            (ExploreOperation.SearchAction, new() { [ExploreOperation.SearchArgument] = Search(live) }),
            (ExploreOperation.ReadAction, new() { ["targetId"] = live.OpenId }),
            (ExploreOperation.FieldsAction, new() { [ExploreOperation.KindArgument] = LiveRights.Kind }),
        })
        {
            var refused = await Assert.ThrowsAsync<OsduPersonRefusedException>(() => ExploreAsync(live, action, garbage, arguments));
            Assert.Equal((OsduPersonRefusal.Refused, (int?)401), (refused.Refusal, refused.StatusCode));
        }

        using var clients = new TargetClients(TimeProvider.System, _transport, allowLoopback: true);
        var context = Engine(live) with { Clients = clients };
        foreach (var route in Routes)
        {
            using var lease = await clients.OpenAsync(context, Flow(live, route), garbage, CancellationToken.None);
            var protocol = await lease.ProtocolAsync(CancellationToken.None);
            var refused = await Assert.ThrowsAsync<OsduPersonRefusedException>(() => protocol.ReadAsync(live.OpenId, CancellationToken.None));
            Assert.Equal(OsduPersonRefusal.Refused, refused.Refusal);
        }
    }

    [SkippableFact]
    public async Task A_token_past_its_expiry_is_refused_by_osdu_as_the_persons()
    {
        var live = Require();
        var token = await live.TokenAsync(live.Member, _transport!);
        var left = token.ExpiresUtc - DateTimeOffset.UtcNow;
        Skip.If(left > live.ExpiryWait, $"The platform's tokens last {left:g}; this test waits for one to lapse only when that is at most {LiveRights.ExpiryWaitVariable} ({live.ExpiryWait.TotalMinutes:0} minutes), and up to {ClockSkewBound.TotalMinutes:0} minutes more for the platform's clock skew.");

        // OSDU's own refusal of a lapsed token: sent as one with time left, so the engine's own check does not stop it first.
        // A platform accepts a token a little while past its expiry, as its validator's clock skew allows, so the search is
        // sent again until OSDU refuses it, and it must have refused it by ClockSkewBound past the expiry.
        if (left > TimeSpan.Zero)
        {
            await Task.Delay(left);
        }

        var lapsed = new OsduPersonToken(token.AccessToken, token.Subject, DateTimeOffset.UtcNow.AddHours(1));
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal) { [ExploreOperation.SearchArgument] = Search(live) };
        while (true)
        {
            var past = DateTimeOffset.UtcNow - token.ExpiresUtc;
            try
            {
                await ExploreAsync(live, ExploreOperation.SearchAction, lapsed, arguments);
            }
            catch (OsduPersonRefusedException refused)
            {
                Assert.Equal((OsduPersonRefusal.Refused, (int?)401), (refused.Refusal, refused.StatusCode));
                _output.WriteLine($"OSDU refused the token {past.TotalSeconds:0} seconds past its expiry.");
                return;
            }

            _output.WriteLine($"OSDU still accepted the token {past.TotalSeconds:0} seconds past its expiry.");
            Assert.True(past < ClockSkewBound, $"OSDU still accepted a token {past.TotalSeconds:0} seconds past its expiry.");
            await Task.Delay(TimeSpan.FromSeconds(15));
        }
    }

    /// <summary>The routes whose read back of a record a person's token reaches over HTTP.</summary>
    private static readonly string[] Routes = ["storage", "ddms", "file", "dataset", "manifest", "workflow"];

    private LiveRights Require()
    {
        Skip.If(_live is null, $"Set {string.Join(", ", LiveRights.Names)} to read a live OSDU with each person's own rights.");
        return _live!;
    }

    /// <summary>What an ETP object's delivery kept of it: its URI, which its read back asks the Reservoir DDMS for.</summary>
    private static Dictionary<string, string> EtpState(LiveRights live)
        => new(StringComparer.Ordinal) { [OsduEtpProtocol.UriValue] = live.EtpUri! };

    /// <summary>A token no platform accepts: three parts, none of them a signed token's.</summary>
    private static OsduPersonToken Garbage() => new("not.a-token.at-all", "nobody", DateTimeOffset.UtcNow.AddHours(1));

    private static string Search(LiveRights live)
        => new ExplorerSearch { Text = $"tags.RunMarker:{live.Marker}", Lucene = true, Kind = LiveRights.Kind, Limit = 50 }.ToJson();

    /// <summary>The ids a search for the live test's records finds, read with <paramref name="person"/>'s token (or the client's).</summary>
    private async Task<IReadOnlyList<string>> SearchIdsAsync(LiveRights live, OsduPersonToken? person)
    {
        var page = await ExploreAsync(live, ExploreOperation.SearchAction, person, new() { [ExploreOperation.SearchArgument] = Search(live) });
        return page["answer"]!["hits"]!.AsArray().Select(h => h!["id"]!.GetValue<string>()).ToList();
    }

    /// <summary>Waits for the platform's index to hold the live test's three wellbores, read with the client's own rights.</summary>
    private async Task WaitForIndexAsync(LiveRights live)
    {
        var until = DateTimeOffset.UtcNow + IndexWait;
        while (true)
        {
            var ids = await SearchIdsAsync(live, null);
            if (new[] { live.OpenId, live.HiddenId, live.DdmsId }.All(ids.Contains))
            {
                return;
            }

            Assert.True(DateTimeOffset.UtcNow < until, $"The index did not hold the live test's wellbores within {IndexWait}; it holds {string.Join(", ", ids)}.");
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }

    private async Task<int> KeyCountAsync(LiveRights live, OsduPersonToken person)
    {
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal);
        var request = new DimensionKeysRequest
        {
            Kind = LiveRights.Kind,
            Query = $"tags.RunMarker:{live.Marker}",
            Path = "data.FacilityName",
            // A text property, grouped by its keyword subfield, as a Wellbore's template indexes it.
            KeyField = new DimensionFieldWire("data.FacilityName", "text", null),
        };
        LongArgument.Put(arguments, ExploreOperation.KeysArgument, JsonSerializer.Serialize(request, ExploreOperation.BuilderJson));
        var answered = await ExploreAsync(live, ExploreOperation.DimensionKeysAction, person, arguments);
        var keys = answered["answer"]!.Deserialize<DimensionKeys>(ExploreOperation.BuilderJson)!;
        Assert.Null(keys.Refusal);
        return keys.Keys.Count;
    }

    /// <summary>One of the explorer's reads through the partition's own connection, made with <paramref name="person"/>'s token, or the client's when null.</summary>
    private async Task<JsonNode> ExploreAsync(LiveRights live, string action, OsduPersonToken? person, Dictionary<string, string> arguments)
    {
        var payload = new ComputeTaskPayload
        {
            Operation = ExploreOperation.OperationName,
            SourceRef = live.Partition,
            Arguments = new Dictionary<string, string>(arguments, StringComparer.Ordinal)
            {
                [ExploreOperation.ConnectionArgument] = ExploreOperation.PartitionConnectionValue,
                [DeliveryOperation.PartitionArgument] = live.Partition,
                [ExploreOperation.ActionArgument] = action,
            },
            References = live.References(),
        };
        if (person is not null)
        {
            OsduPersonReads.For(payload, person);
        }

        var operation = new ExploreOperation(Engine(live), _transport, allowLoopback: true);
        return JsonNode.Parse(await operation.ExecuteAsync(payload, CancellationToken.None))!;
    }

    /// <summary>A flow reaching the live platform by <paramref name="route"/>, bound to its partition, as a record page reads through it.</summary>
    private static FlowDefinition Flow(LiveRights live, string route)
    {
        var target = route switch
        {
            "ddms" => $"""
                  protocol: ddms
                  protocolOptions:
                    ddmsRoot: {live.DdmsRoot}
                """,
            // A read back reads the storage anchor and never triggers the stage, so any stage its contract accepts will do.
            "workflow" => """
                  protocol: workflow
                  workflow:
                    anchor: storage
                    stages:
                      - workflow: eds_ingest
                        context: { connectedSourceDataJobId: "{record:id}" }
                """,
            "etp" => $"""
                  protocol: etp
                  etp:
                    dataspace: {live.EtpDataspace}
                """,
            _ => $"""
                  protocol: {route}
                """,
        };
        // A route that stores files reads them from where the source says; a read back reads none of them.
        var payloads = route is "file" or "dataset"
            ? Environment.NewLine + "  payloads:" + Environment.NewLine + "    files: { root: ../data/files, locationColumn: file_folder, pattern: \"*.las\", hashColumn: file_hash }"
            : string.Empty;
        var yaml = $$"""
            flowType: delivery
            name: live-rights-{{route}}
            source:
              connection: ${env:LIVE_RIGHTS_DB}
              work: ../.work/live
              record: { object: Live.odlive.Wellbore, key: [wellbore_key] }{{payloads}}
            render:
              mapping: LiveRights@1.0.0
            target:
              endpoint: ${env:OSDU_URL}
              auth:
                type: oauth2ClientCredentials
                secondarySecretRef: ${env:OSDU_CLIENT_ID}
                secretRef: ${env:OSDU_CLIENT_SECRET}
                token:
                  url: ${env:OSDU_TOKEN_URL}
                  body:
                    scope: ${env:OSDU_SCOPE}
              headers:
                data-partition-id: {{live.Partition}}
            {{target}}
            """.ReplaceLineEndings("\n");
        return new DeliveryDocumentLoader().ParseSource(yaml, $"flows/live-rights-{route}.yaml").Interface(null);
    }

    private static EngineContext Engine(LiveRights live)
    {
        var stores = Samples.Stores();
        return new EngineContext(
            new DeliveryDocumentLoader(),
            new MemoryIngestionTables(),
            new StoragePayloadFiles(stores),
            stores,
            new SecretResolver([new EnvSecretProvider()]),
            Ledger: null,
            TimeProvider.System,
            NullLoggerFactory.Instance,
            new DefaultProtocolFactory(),
            CompositeDeliveryListener.Empty).WithSuppliedReferences(live.References());
    }
}

/// <summary>
/// Who a live read is made as: a person, signed in by their name and password at the platform's token endpoint through
/// its public client, or a client, by its id and secret. Written <c>password:&lt;name&gt;</c> or <c>client:&lt;id&gt;</c>.
/// </summary>
internal sealed record LiveIdentity(bool Person, string Name, string Secret)
{
    /// <summary>The identity a setting names, with its secret from the setting beside it; refused when it is neither form.</summary>
    public static LiveIdentity Of(string variable, string written, string secret)
    {
        var cut = written.IndexOf(':', StringComparison.Ordinal);
        var (kind, name) = cut < 0 ? (string.Empty, string.Empty) : (written[..cut], written[(cut + 1)..].Trim());
        return kind switch
        {
            "password" when name.Length > 0 => new LiveIdentity(true, name, secret),
            "client" when name.Length > 0 => new LiveIdentity(false, name, secret),
            _ => throw new InvalidOperationException($"{variable} is written password:<name> or client:<id>, and it is '{written}'."),
        };
    }

    /// <summary>Who it is, never its secret.</summary>
    public override string ToString() => (Person ? "person " : "client ") + Name;
}

/// <summary>
/// Where the live user rights suite reads: the platform, the partition, the token endpoint people and clients sign in at,
/// the partition's client (its secret by reference only), a member OSDU lets read the live test's wellbores, an outsider it
/// does not let read the hidden one (optional), and the records that live test delivered. The Reservoir DDMS's object is
/// optional.
/// </summary>
internal sealed record LiveRights(
    string Url, string Partition, string TokenUrl, string? PersonClient, LiveIdentity Member, LiveIdentity? Outsider, string ClientId,
    string OpenId, string HiddenId, string DdmsId, string Marker, string DdmsRoot, bool InsecureTls, string? EtpDataspace, string? EtpUri,
    TimeSpan ExpiryWait)
{
    public const string Kind = "osdu:wks:master-data--Wellbore:1.3.0";
    public const string EtpUriVariable = "OSDU_RIGHTS_LIVE_ETP_URI";
    public const string EtpDataspaceVariable = "OSDU_RIGHTS_LIVE_ETP_DATASPACE";
    public const string OutsiderVariable = "OSDU_RIGHTS_LIVE_OUTSIDER";
    public const string ExpiryWaitVariable = "OSDU_RIGHTS_LIVE_EXPIRY_WAIT_MINUTES";
    private const string ClientSecretVariable = "OSDU_RIGHTS_LIVE_CLIENT_SECRET";

    /// <summary>Every setting the suite needs, in the order a message names them.</summary>
    public static IReadOnlyList<string> Names { get; } =
    [
        "OSDU_RIGHTS_LIVE_URL", "OSDU_RIGHTS_LIVE_PARTITION", "OSDU_RIGHTS_LIVE_TOKEN_URL", "OSDU_RIGHTS_LIVE_CLIENT_ID", ClientSecretVariable,
        "OSDU_RIGHTS_LIVE_MEMBER", "OSDU_RIGHTS_LIVE_MEMBER_SECRET", "OSDU_RIGHTS_LIVE_OPEN_ID", "OSDU_RIGHTS_LIVE_HIDDEN_ID",
        "OSDU_RIGHTS_LIVE_DDMS_ID", "OSDU_RIGHTS_LIVE_MARKER",
    ];

    /// <summary>Where the suite reads, never a secret: what a failure message may name.</summary>
    public override string ToString() => $"live user rights against {Url}, partition {Partition}, as {Member}{(Outsider is null ? string.Empty : $" and {Outsider}")}";

    /// <summary>The settings, from the environment; null when none is set.</summary>
    /// <exception cref="InvalidOperationException">Some are set and some are not, or one is written wrongly; the message names them.</exception>
    public static LiveRights? FromEnvironment()
    {
        static string? Read(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value.Trim() : null;
        var values = Names.ToDictionary(n => n, Read, StringComparer.Ordinal);
        var missing = values.Where(v => v.Value is null).Select(v => v.Key).ToList();
        if (missing.Count == Names.Count)
        {
            return null;
        }

        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"The live user rights suite is configured in part: set {string.Join(", ", missing)} too, or none of its settings.");
        }

        var member = LiveIdentity.Of("OSDU_RIGHTS_LIVE_MEMBER", values["OSDU_RIGHTS_LIVE_MEMBER"]!, values["OSDU_RIGHTS_LIVE_MEMBER_SECRET"]!);
        var outsider = Read(OutsiderVariable) is { } written
            ? LiveIdentity.Of(OutsiderVariable, written, Read(OutsiderVariable + "_SECRET") ?? throw new InvalidOperationException($"Set {OutsiderVariable}_SECRET beside {OutsiderVariable}."))
            : null;
        var personClient = Read("OSDU_RIGHTS_LIVE_PERSON_CLIENT");
        if (personClient is null && (member.Person || outsider?.Person == true))
        {
            throw new InvalidOperationException("A person signs in through the platform's public client: set OSDU_RIGHTS_LIVE_PERSON_CLIENT.");
        }

        // How long the expiry test may wait for a token to lapse: ten minutes unless set, since a platform's tokens often last an hour.
        var expiryWait = Read(ExpiryWaitVariable) is { } minutes
            ? int.TryParse(minutes, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var m) && m is >= 0 and <= 1440
                ? TimeSpan.FromMinutes(m)
                : throw new InvalidOperationException($"{ExpiryWaitVariable} is a whole number of minutes from 0 to 1440, not '{minutes}'.")
            : TimeSpan.FromMinutes(10);

        return new LiveRights(
            values["OSDU_RIGHTS_LIVE_URL"]!.TrimEnd('/'), values["OSDU_RIGHTS_LIVE_PARTITION"]!, values["OSDU_RIGHTS_LIVE_TOKEN_URL"]!, personClient, member,
            outsider, values["OSDU_RIGHTS_LIVE_CLIENT_ID"]!, values["OSDU_RIGHTS_LIVE_OPEN_ID"]!, values["OSDU_RIGHTS_LIVE_HIDDEN_ID"]!,
            values["OSDU_RIGHTS_LIVE_DDMS_ID"]!, values["OSDU_RIGHTS_LIVE_MARKER"]!, Read("OSDU_RIGHTS_LIVE_DDMS_ROOT") ?? "/api/os-wellbore-ddms",
            string.Equals(Read("OSDU_RIGHTS_LIVE_INSECURE_TLS"), "true", StringComparison.OrdinalIgnoreCase), Read(EtpDataspaceVariable), Read(EtpUriVariable),
            expiryWait);
    }

    /// <summary>The values the partition's connection and a flow's target resolve with: the client's secret by reference.</summary>
    public IReadOnlyDictionary<string, string> References() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["OSDU_URL"] = Url,
        ["OSDU_TOKEN_URL"] = TokenUrl,
        ["OSDU_SCOPE"] = "openid",
        ["OSDU_CLIENT_ID"] = ClientId,
        ["OSDU_CLIENT_SECRET"] = "${env:" + ClientSecretVariable + "}",
    };

    /// <summary>
    /// What the suite's calls go through: the network, with a platform's certificate checked unless the settings say the
    /// platform is a local one whose gateway this machine does not trust.
    /// </summary>
    public HttpMessageHandler Transport()
    {
        var handler = new SocketsHttpHandler();
        if (InsecureTls)
        {
#pragma warning disable CA5359 // A local stack's gateway has a certificate of its own CA; only OSDU_RIGHTS_LIVE_INSECURE_TLS=true accepts it, for this suite alone.
            handler.SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = (_, _, _, _) => true };
#pragma warning restore CA5359
        }

        return handler;
    }

    /// <summary><paramref name="identity"/>'s own token, as the platform's token endpoint issues it.</summary>
    public async Task<OsduPersonToken> TokenAsync(LiveIdentity identity, HttpMessageHandler transport)
    {
        ArgumentNullException.ThrowIfNull(identity);
        using var http = new HttpClient(transport, disposeHandler: false);
        var form = identity.Person
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["grant_type"] = "password", ["client_id"] = PersonClient!, ["username"] = identity.Name, ["password"] = identity.Secret, ["scope"] = "openid",
            }
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["grant_type"] = "client_credentials", ["client_id"] = identity.Name, ["client_secret"] = identity.Secret, ["scope"] = "openid",
            };
        using var content = new FormUrlEncodedContent(form);
        using var response = await http.PostAsync(new Uri(TokenUrl), content);
        Assert.True(response.IsSuccessStatusCode, $"{identity} could not sign in at the platform's token endpoint: {(int)response.StatusCode}.");
        var answer = await response.Content.ReadFromJsonAsync<JsonObject>();
        var token = answer!["access_token"]!.GetValue<string>();
        var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
        var claims = JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)))!;

        // Who the token says it is, for the person's token's own record: its subject, else its holder's name.
        var subject = claims["sub"]?.GetValue<string>() ?? claims["email"]?.GetValue<string>() ?? identity.Name;
        return new OsduPersonToken(token, subject, DateTimeOffset.FromUnixTimeSeconds(claims["exp"]!.GetValue<long>()));
    }
}
