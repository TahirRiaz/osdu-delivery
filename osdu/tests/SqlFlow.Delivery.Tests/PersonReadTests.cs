using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using SqlFlow.Core.Compute;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Engine.Operations;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Engine.Protocols.Etp;
using SqlFlow.Delivery.Engine.Search;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Storage;
using SqlFlow.Delivery.Tests.Etp;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A read a person asks for, made with their own OSDU token (osdu/docs/reference/concepts/user-rights.md): every request
/// carries the person's token and the partition's client never signs in for it; OSDU's 401 and 403 to the token are the
/// person's refusal, never tried again with the partition's client; a token too close to its expiry is not sent; the
/// partition's schema listing, kept for every reader, is still read with the partition's client; and a kept connection
/// serves a person's read and the partition's own without either one's token reaching the other.
/// </summary>
public class PersonReadTests
{
    /// <summary>The client secret's reference, which no other suite sets.</summary>
    private const string SecretVariable = "OSDU_PERSON_READ_TEST_SECRET";

    private const string SearchPath = "/api/search/v2/query";

    [Fact]
    public async Task A_persons_read_carries_their_own_token_and_the_partitions_client_never_signs_in_for_it()
    {
        var handler = Platform();
        var operation = new ExploreOperation(Engine(), handler, allowLoopback: true);

        var answered = JsonNode.Parse(await operation.ExecuteAsync(AsPerson(Search(), Person("person-token")), CancellationToken.None))!;

        Assert.Equal(1, answered["answer"]!["total"]!.GetValue<long>());
        var search = Assert.Single(handler.Calls, c => c.Uri.AbsolutePath == SearchPath);
        Assert.Equal(("test", "Bearer person-token"), (search.Headers["data-partition-id"], search.Headers["Authorization"]));
        Assert.DoesNotContain(handler.Calls, c => c.Uri.AbsolutePath == "/token");
    }

    [Fact]
    public async Task A_read_with_no_person_attached_signs_in_with_the_partitions_client_as_before()
    {
        Environment.SetEnvironmentVariable(SecretVariable, "partition-client-secret");
        var handler = Platform();
        var operation = new ExploreOperation(Engine(), handler, allowLoopback: true);

        await operation.ExecuteAsync(Search(), CancellationToken.None);

        Assert.Single(handler.Calls, c => c.Uri.AbsolutePath == "/token");
        Assert.Equal("Bearer partition-token", Assert.Single(handler.Calls, c => c.Uri.AbsolutePath == SearchPath).Headers["Authorization"]);
    }

    [Fact]
    public async Task OSDU_not_accepting_a_persons_token_is_their_refusal_and_never_tried_again_with_the_partitions_client()
    {
        var handler = Platform(search: HttpStatusCode.Unauthorized);
        var operation = new ExploreOperation(Engine(), handler, allowLoopback: true);

        var refused = await Assert.ThrowsAsync<OsduPersonRefusedException>(
            () => operation.ExecuteAsync(AsPerson(Search(), Person("stale-token")), CancellationToken.None));

        Assert.Equal((OsduPersonRefusal.Refused, (int?)401), (refused.Refusal, refused.StatusCode));
        Assert.Contains("OSDU refused your token (401)", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("stale-token", refused.Message, StringComparison.Ordinal);
        Assert.Single(handler.Calls, c => c.Uri.AbsolutePath == SearchPath);
        Assert.DoesNotContain(handler.Calls, c => c.Uri.AbsolutePath == "/token");
        Assert.True(OsduPersonRefusedException.IsTokenRefusal(refused));
    }

    [Fact]
    public async Task OSDU_forbidding_a_person_a_read_is_what_their_own_rights_do_not_let_them_read()
    {
        var handler = Platform(search: HttpStatusCode.Forbidden);
        var operation = new ExploreOperation(Engine(), handler, allowLoopback: true);

        var refused = await Assert.ThrowsAsync<OsduPersonRefusedException>(
            () => operation.ExecuteAsync(AsPerson(Search(), Person("person-token")), CancellationToken.None));

        Assert.Equal((OsduPersonRefusal.Forbidden, (int?)403), (refused.Refusal, refused.StatusCode));
        Assert.Contains("Your own OSDU rights do not let you read this", refused.Message, StringComparison.Ordinal);
        Assert.False(OsduPersonRefusedException.IsTokenRefusal(refused));
        Assert.DoesNotContain(handler.Calls, c => c.Uri.AbsolutePath == "/token");
    }

    [Fact]
    public async Task A_token_too_close_to_its_expiry_is_not_sent_at_all()
    {
        var handler = Platform();
        var operation = new ExploreOperation(Engine(), handler, allowLoopback: true);
        var lapsing = new OsduPersonToken("lapsing-token", "person-oid", DateTimeOffset.UtcNow + OsduPersonToken.ExpiryLeeway - TimeSpan.FromSeconds(1));

        var refused = await Assert.ThrowsAsync<OsduPersonRefusedException>(
            () => operation.ExecuteAsync(AsPerson(Search(), lapsing), CancellationToken.None));

        Assert.Equal((OsduPersonRefusal.Expired, (int?)null), (refused.Refusal, refused.StatusCode));
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task The_partitions_schema_listing_kept_for_every_reader_is_read_with_its_client_while_the_persons_search_carries_their_token()
    {
        Environment.SetEnvironmentVariable(SecretVariable, "partition-client-secret");
        var handler = Platform()
            .On(HttpMethod.Get, "/api/schema-service/v1/schema", HttpStatusCode.OK, "{\"schemaInfos\":[],\"offset\":0,\"count\":0,\"totalCount\":0}");
        var operation = new ExploreOperation(Engine(), handler, allowLoopback: true);

        await operation.ExecuteAsync(AsPerson(Search(ExploreOperation.TypesAction), Person("person-token")), CancellationToken.None);

        var searches = handler.Calls.Where(c => c.Uri.AbsolutePath == SearchPath).ToList();
        Assert.NotEmpty(searches);
        Assert.All(searches, c => Assert.Equal("Bearer person-token", c.Headers["Authorization"]));

        // The listing pages through every status and scope the Schema service keeps, each with the partition's client.
        var listing = handler.Calls.Where(c => c.Uri.AbsolutePath == "/api/schema-service/v1/schema").ToList();
        Assert.NotEmpty(listing);
        Assert.All(listing, c => Assert.Equal("Bearer partition-token", c.Headers["Authorization"]));
    }

    [Fact]
    public async Task A_kept_connection_serves_a_person_and_the_partition_without_either_ones_token_reaching_the_other()
    {
        Environment.SetEnvironmentVariable(SecretVariable, "partition-client-secret");
        var handler = Platform();
        using var clients = new TargetClients(TimeProvider.System, handler, allowLoopback: true);
        var operation = new ExploreOperation(Engine() with { Clients = clients });

        await operation.ExecuteAsync(AsPerson(Search(), Person("first-person-token")), CancellationToken.None);
        await operation.ExecuteAsync(Search(), CancellationToken.None);
        await operation.ExecuteAsync(AsPerson(Search(), Person("second-person-token", "second-oid")), CancellationToken.None);
        await operation.ExecuteAsync(Search(), CancellationToken.None);

        Assert.Equal(
            ["Bearer first-person-token", "Bearer partition-token", "Bearer second-person-token", "Bearer partition-token"],
            handler.Calls.Where(c => c.Uri.AbsolutePath == SearchPath).Select(c => c.Headers["Authorization"]).ToList());

        // The partition's token was asked for once and kept; neither person's read asked for one.
        Assert.Single(handler.Calls, c => c.Uri.AbsolutePath == "/token");
    }

    [Fact]
    public async Task A_record_read_through_a_flows_own_route_for_a_person_carries_their_token_and_keeps_nothing_of_it()
    {
        Environment.SetEnvironmentVariable(SecretVariable, "partition-client-secret");
        const string Id = "dev:master-data--Wellbore:W1";
        var handler = new FakeHttpHandler()
            .On(HttpMethod.Post, "/token", _ => FakeHttpHandler.Json(HttpStatusCode.OK, "{\"access_token\":\"flow-token\",\"expires_in\":600}"))
            .On(HttpMethod.Get, "W1", HttpStatusCode.OK, "{\"id\":\"" + Id + "\",\"version\":1,\"kind\":\"osdu:wks:master-data--Wellbore:1.0.0\",\"data\":{}}");
        var flow = new DeliveryDocumentLoader().LoadFlow(Samples.Flow);
        flow = flow with { Target = flow.Target with { Protocol = DeliveryProtocol.Storage } };
        using var clients = new TargetClients(TimeProvider.System, handler, allowLoopback: true);
        var context = Engine().WithSuppliedReferences(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["OSDU_URL"] = "http://localhost",
            ["OSDU_TOKEN_URL"] = "http://localhost/token",
            ["OSDU_SCOPE"] = "api://osdu/.default",
            ["OSDU_CLIENT_ID"] = "flow-client",
            ["OSDU_CLIENT_SECRET"] = "${env:" + SecretVariable + "}",
        }) with { Clients = clients };

        using (var lease = await clients.OpenAsync(context, flow, Person("person-token"), CancellationToken.None))
        {
            var protocol = await lease.ProtocolAsync(CancellationToken.None);
            Assert.NotNull(await protocol.ReadAsync(Id, null, CancellationToken.None));
        }

        // The flow's own read afterwards signs in with the flow's client: the person's protocol was never kept.
        using (var lease = await clients.OpenAsync(context, flow, CancellationToken.None))
        {
            var protocol = await lease.ProtocolAsync(CancellationToken.None);
            Assert.NotNull(await protocol.ReadAsync(Id, null, CancellationToken.None));
        }

        Assert.Equal(
            ["Bearer person-token", "Bearer flow-token"],
            handler.Calls.Where(c => c.Method == HttpMethod.Get).Select(c => c.Headers["Authorization"]).ToList());
        Assert.Single(handler.Calls, c => c.Uri.AbsolutePath == "/token");
    }

    [Fact]
    public async Task A_persons_session_with_the_reservoir_ddms_opens_with_their_token()
    {
        await using var server = new FakeEtpServer();
        using var http = Stack();

        await using (await Connection(http.ForPerson(Person("person-token")), server).OpenAsync())
        {
            Assert.Equal("Bearer person-token", server.UpgradeHeaders["Authorization"]);
        }
    }

    [Theory]
    [InlineData(401, OsduPersonRefusal.Refused, "refused your token (401)")]
    [InlineData(403, OsduPersonRefusal.Forbidden, "Your own OSDU rights do not let you open a session")]
    public async Task The_reservoir_ddms_refusing_a_persons_session_is_their_refusal(int status, OsduPersonRefusal refusal, string said)
    {
        await using var server = new FakeEtpServer { RefuseUpgradeWith = status };
        using var http = Stack();

        var refused = await Assert.ThrowsAsync<OsduPersonRefusedException>(() => Connection(http.ForPerson(Person("person-token")), server).OpenAsync());

        Assert.Equal((refusal, (int?)status), (refused.Refusal, refused.StatusCode));
        Assert.Contains(said, refused.Message, StringComparison.Ordinal);
        Assert.IsType<EtpUpgradeException>(refused.InnerException);
    }

    [Fact]
    public async Task The_reservoir_ddms_refusing_the_flows_own_session_stays_the_flows_refusal()
    {
        await using var server = new FakeEtpServer { RefuseUpgradeWith = 401 };
        using var http = Stack();

        var refused = await Assert.ThrowsAsync<EtpUpgradeException>(() => Connection(http, server).OpenAsync());
        Assert.Contains("the token the flow presents", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_persons_token_is_never_written_where_its_holder_is_named()
    {
        var person = Person("eyJhbGciOiJSUzI1NiJ9.e30.c2ln");

        Assert.DoesNotContain("eyJ", person.ToString(), StringComparison.Ordinal);
        Assert.Contains("person-oid", person.ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => new OsduPersonToken("two words", "person-oid", DateTimeOffset.UtcNow.AddHours(1)));
        Assert.Throws<ArgumentException>(() => new OsduPersonToken("token", " ", DateTimeOffset.UtcNow.AddHours(1)));
    }

    [Fact]
    public async Task A_stack_made_for_a_person_shares_the_connection_and_leaves_it_open_when_let_go()
    {
        using var handler = new FakeHttpHandler();
        using var shared = new HttpRuntime(new FlowReliability(), new SecretResolver([new EnvSecretProvider()]), TimeProvider.System, handler, allowLoopback: true);
        var person = Person("person-token");

        var view = shared.ForPerson(person);
        view.Dispose();

        Assert.Same(person, view.Person);
        Assert.Null(shared.Person);
        Assert.Same(shared.Data, view.Data);
        Assert.Same(shared.Invoker, view.Invoker);

        // The shared stack still sends after the view was let go.
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://localhost/still-open");
        using var answer = await shared.Invoker.SendAsync(request, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Fact]
    public void A_payload_carries_no_person_until_one_is_attached_and_the_attachment_is_never_in_it()
    {
        var payload = Search();
        Assert.Null(OsduPersonReads.Of(payload));

        var person = Person("person-token");
        Assert.Same(payload, OsduPersonReads.For(payload, person));
        Assert.Same(person, OsduPersonReads.Of(payload));
        Assert.DoesNotContain("person-token", System.Text.Json.JsonSerializer.Serialize(payload), StringComparison.Ordinal);

        // Another payload, even one with the same arguments, is not the person's.
        Assert.Null(OsduPersonReads.Of(Search()));
    }

    private static OsduPersonToken Person(string token, string subject = "person-oid") => new(token, subject, DateTimeOffset.UtcNow.AddHours(1));

    /// <summary>An HTTP stack that reaches the loopback the fake Reservoir DDMS listens on.</summary>
    private static HttpRuntime Stack()
        => new(new FlowReliability { TimeoutSeconds = 20 }, new SecretResolver([new EnvSecretProvider()]), TimeProvider.System, handler: null, allowLoopback: true);

    /// <summary>A connection to <paramref name="server"/> over <paramref name="http"/>, with no credentials of the flow's own.</summary>
    private static EtpConnection Connection(HttpRuntime http, FakeEtpServer server)
        => new(
            http,
            server.Uri,
            new TargetAuth { Type = TargetAuthType.None },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["data-partition-id"] = "dev" },
            [],
            new EtpSessionOptions { MaxMessageBytes = 2_000_000, RequestTimeout = TimeSpan.FromSeconds(20), KeepAlive = TimeSpan.Zero },
            NullLogger.Instance);

    private static ComputeTaskPayload AsPerson(ComputeTaskPayload payload, OsduPersonToken person) => OsduPersonReads.For(payload, person);

    /// <summary>A platform with a token endpoint for the partition's client and a search answering as asked.</summary>
    private static FakeHttpHandler Platform(HttpStatusCode search = HttpStatusCode.OK)
        => new FakeHttpHandler()
            .On(HttpMethod.Post, "/token", _ => FakeHttpHandler.Json(HttpStatusCode.OK, "{\"access_token\":\"partition-token\",\"expires_in\":600}"))
            .On(HttpMethod.Post, SearchPath, search, search == HttpStatusCode.OK
                ? "{\"results\":[{\"id\":\"test:master-data--Wellbore:W1\",\"kind\":\"osdu:wks:master-data--Wellbore:1.0.0\"}],\"totalCount\":1,\"aggregations\":[]}"
                : "{\"code\":" + (int)search + ",\"reason\":\"refused\",\"message\":\"The user is not authorized to perform this action\"}");

    /// <summary>A search of partition <c>test</c> through its own connection, as the control plane hands it over.</summary>
    private static ComputeTaskPayload Search(string action = ExploreOperation.SearchAction) => new()
    {
        Operation = ExploreOperation.OperationName,
        SourceRef = "test",
        Arguments = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ExploreOperation.ConnectionArgument] = ExploreOperation.PartitionConnectionValue,
            [DeliveryOperation.PartitionArgument] = "test",
            [ExploreOperation.ActionArgument] = action,
            [ExploreOperation.SearchArgument] = new ExplorerSearch { Kind = "*:*:master-data--Wellbore:*" }.ToJson(),
        },
        References = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["OSDU_URL"] = "http://localhost",
            ["OSDU_TOKEN_URL"] = "http://localhost/token",
            ["OSDU_SCOPE"] = "api://osdu/.default",
            ["OSDU_CLIENT_ID"] = "partition-client",
            ["OSDU_CLIENT_SECRET"] = "${env:" + SecretVariable + "}",
        },
    };

    /// <summary>The engine as a host without the module's database composes it: no ledger, no cache, no kept connections.</summary>
    private static EngineContext Engine()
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
            CompositeDeliveryListener.Empty);
    }
}
