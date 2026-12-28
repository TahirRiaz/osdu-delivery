using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SqlFlow.Catalog;
using SqlFlow.ControlPlane.Api;
using SqlFlow.ControlPlane.Security;
using SqlFlow.Delivery.Catalog;
using SqlFlow.Delivery.ControlPlane;
using SqlFlow.Delivery.ControlPlane.Api;
using SqlFlow.Delivery.Engine.Operations;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Tests;
using Xunit;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// The explorer reading OSDU with each person's own rights, as the API serves it (osdu/docs/reference/concepts/user-rights.md):
/// the connection says what the browser asks Microsoft for; a session nobody signed in to with Microsoft is told to; a
/// person's read without their token asks for one, naming the scopes and the authority; a person's read with their own
/// token is run with it beside the payload and never in it; and OSDU refusing the token is answered for the browser to ask
/// again. With the switch off nothing of it shows. The operations are stood in for (<see cref="RecordedOperations"/>):
/// nothing here reaches an OSDU or Microsoft.
/// </summary>
[Trait("Category", "Integration")]
[Collection(SqlServerSuite.Name)]
public sealed class OsduUserRightsApiTests
{
    private const string Tenant = "11111111-2222-3333-4444-555555555555";
    private const string Scope = "https://energy.azure.com/.default";

    [Fact]
    public async Task A_persons_explorer_read_is_made_with_their_own_token_and_refused_with_what_to_ask_for_without_it()
    {
        var cs = OsduTestServer.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await SampleEstate.MigrateModuleAsync(cs);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var partition = "r" + suffix;
        var oid = Guid.NewGuid().ToString("D");
        var userId = Guid.NewGuid();
        var username = $"person-{suffix}@example.com";
        var operations = new RecordedOperations();
        await RegisterAsync(cs, partition);
        try
        {
            await using var factory = Host(operations, enabled: true);
            using var client = factory.CreateClient();
            await AddPersonAsync(factory, userId, username, oid);
            var session = factory.Services.GetRequiredService<TokenIssuer>().Issue(username, ["read", "operate"], DateTime.UtcNow, RoleNames.Operator, userId, DateTime.UtcNow).Token;

            // The connection says what the browser asks Microsoft for: the partition's own scope, from its own tenant.
            using (var connection = await SendAsync(client, session, HttpMethod.Get, $"/api/v1/delivery/explorer/connection?partition={partition}"))
            {
                var rights = (await JsonAsync(connection)).GetProperty("userRights");
                Assert.Equal(Scope, Assert.Single(rights.GetProperty("scopes").EnumerateArray()).GetString());
                Assert.Equal($"https://login.microsoftonline.com/{Tenant}/v2.0", rights.GetProperty("authority").GetString());
            }

            // A session nobody signed in to with Microsoft (the bootstrap secret's) is told to sign in with Microsoft.
            using (var bootstrap = await SendAsync(client, await BootstrapAsync(client), HttpMethod.Post, Search(partition), new { text = "W1" }))
            {
                await RefusedAsync(bootstrap, HttpStatusCode.Forbidden, OsduUserRights.LocalAccount);
            }

            // A person's read without their token asks for one, naming what to ask Microsoft for, and runs nothing.
            using (var without = await SendAsync(client, session, HttpMethod.Post, Search(partition), new { text = "W1" }))
            {
                var rights = await RefusedAsync(without, HttpStatusCode.Forbidden, OsduUserRights.TokenRequired);
                Assert.Equal(Scope, Assert.Single(rights.GetProperty("scopes").EnumerateArray()).GetString());
                Assert.Equal($"https://login.microsoftonline.com/{Tenant}/v2.0", rights.GetProperty("authority").GetString());
            }

            Assert.Empty(operations.Given);

            // Another account's token is refused before anything runs.
            using (var other = await SendAsync(client, session, HttpMethod.Post, Search(partition), new { text = "W1" }, Token(Guid.NewGuid().ToString("D"))))
            {
                await RefusedAsync(other, HttpStatusCode.Forbidden, OsduUserRights.OtherAccount);
            }

            Assert.Empty(operations.Given);

            // With their own token the read runs, the token beside the payload and never in it.
            var token = Token(oid);
            using (var read = await SendAsync(client, session, HttpMethod.Post, Search(partition), new { text = "W1" }, token))
            {
                Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            }

            var payload = operations.Last();
            var person = OsduPersonReads.Of(payload);
            Assert.NotNull(person);
            Assert.Equal(oid, person.Subject);
            Assert.DoesNotContain(token, JsonSerializer.Serialize(payload), StringComparison.Ordinal);

            // A download is a read as any other: refused without the token, and made with it.
            var curves = $"/api/v1/delivery/explorer/curves?partition={partition}&version=1&targetId={partition}:work-product-component--WellLog:gamma";
            using (var without = await SendAsync(client, session, HttpMethod.Get, curves))
            {
                await RefusedAsync(without, HttpStatusCode.Forbidden, OsduUserRights.TokenRequired);
            }

            Assert.Empty(operations.Given);
            using (var downloaded = await SendAsync(client, session, HttpMethod.Get, curves, null, token))
            {
                Assert.Equal(HttpStatusCode.OK, downloaded.StatusCode);
            }

            Assert.Equal(oid, OsduPersonReads.Of(operations.Last())?.Subject);

            // OSDU not accepting the token is answered for the browser to ask Microsoft again.
            operations.Answer = _ => throw new OsduPersonRefusedException(OsduPersonRefusal.Refused, 401, "OSDU refused your token (401): 401 Unauthorized");
            using (var refused = await SendAsync(client, session, HttpMethod.Post, Search(partition), new { text = "W1" }, token))
            {
                await RefusedAsync(refused, HttpStatusCode.Forbidden, OsduUserRights.Refused);
            }
        }
        finally
        {
            await TestPartitions.ForgetAsync(cs, partition);
            await ForgetPersonAsync(cs, userId);
        }
    }

    [Fact]
    public async Task With_the_switch_off_the_partitions_client_reads_for_everyone_and_nothing_of_it_shows()
    {
        var cs = OsduTestServer.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await SampleEstate.MigrateModuleAsync(cs);
        var partition = "o" + Guid.NewGuid().ToString("N")[..10];
        var operations = new RecordedOperations();
        await RegisterAsync(cs, partition);
        try
        {
            await using var factory = Host(operations, enabled: false);
            using var client = factory.CreateClient();
            var token = await BootstrapAsync(client);

            using (var connection = await SendAsync(client, token, HttpMethod.Get, $"/api/v1/delivery/explorer/connection?partition={partition}"))
            {
                var answer = await JsonAsync(connection);
                Assert.True(!answer.TryGetProperty("userRights", out var rights) || rights.ValueKind == JsonValueKind.Null);
            }

            using (var read = await SendAsync(client, token, HttpMethod.Post, Search(partition), new { text = "W1" }))
            {
                Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            }

            Assert.Null(OsduPersonReads.Of(operations.Last()));
        }
        finally
        {
            await TestPartitions.ForgetAsync(cs, partition);
        }
    }

    [Fact]
    public void The_switch_on_where_no_one_signs_in_with_Microsoft_keeps_the_control_plane_from_starting()
    {
        var factory = new ControlPlaneAppFactory()
            .WithModules(new DeliveryControlPlaneModule())
            .WithSetting("ControlPlane:Worker:Enabled", "false")
            .WithSetting("Osdu:SchemaRepository:WarmOnStart", "false")
            .WithSetting("Osdu:UserRights:Enabled", "true");

        var refused = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var said = string.Join(" | ", Chain(refused).Select(e => e.Message));
        Assert.Contains("Osdu:UserRights:Enabled", said, StringComparison.Ordinal);
        Assert.Contains("ControlPlane:AzureAd:AllowedTenantIds", said, StringComparison.Ordinal);
        factory.Dispose();
    }

    private static string Search(string partition) => $"/api/v1/delivery/explorer/search?partition={partition}";

    private static ControlPlaneAppFactory Host(RecordedOperations operations, bool enabled)
    {
        var factory = new ControlPlaneAppFactory()
            .WithCatalog(OsduTestServer.Require())
            .WithModules(new DeliveryControlPlaneModule())
            .WithSetting("ControlPlane:Worker:Enabled", "false")
            .WithSetting("Osdu:SchemaRepository:WarmOnStart", "false")
            .WithServices(services => services.AddSingleton(operations.Registry()));
        return enabled
            ? factory
                .WithSetting("Osdu:UserRights:Enabled", "true")
                .WithSetting("ControlPlane:AzureAd:AllowedTenantIds:0", Tenant)
                .WithSetting("ControlPlane:AzureAd:ClientId", "0d3e6b4a-1c2f-4e5a-9b8c-7d6e5f4a3b2c")
            : factory;
    }

    /// <summary>Registers <paramref name="partition"/> with an ADME-like connection: the shared ADME scope, from a tenant's own token endpoint.</summary>
    private static async Task RegisterAsync(string cs, string partition)
    {
        var now = DateTime.UtcNow;
        await new DeliveryPartitionRegistry(() => SampleEstate.Context(cs)).AddAsync(partition, null, makeDefault: false, "tests", now);
        var store = new DeliveryConfigStore(() => SampleEstate.Context(cs));
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PartitionConnection.UrlName] = $"https://{partition}.energy.azure.com",
            [PartitionConnection.TokenUrlName] = $"https://login.microsoftonline.com/{Tenant}/oauth2/v2.0/token",
            [PartitionConnection.ScopeName] = Scope,
            [PartitionConnection.ClientIdName] = "explorer-tests",
            [PartitionConnection.ClientSecretName] = "${keyvault:explorer-tests/osdu-client-secret}",
        };
        foreach (var (name, value) in values)
        {
            await store.SetAsync(null, partition, name, value, null, "tests", now, null);
        }
    }

    /// <summary>An account that signed in with Microsoft, as the exchange provisions it: an operator, since the explorer is
    /// an operator's, and a session acts with its account's role as the catalog holds it.</summary>
    private static async Task AddPersonAsync(ControlPlaneAppFactory factory, Guid id, string username, string oid)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        catalog.Users.Add(new CatalogUser
        {
            Id = id,
            Username = username,
            Email = username,
            Provider = UserProviders.Entra,
            ExternalObjectId = oid,
            Role = RoleNames.Operator,
            Active = true,
            CreatedUtc = DateTime.UtcNow,
            UpdatedUtc = DateTime.UtcNow,
        });
        await catalog.SaveChangesAsync();
    }

    private static async Task ForgetPersonAsync(string cs, Guid id)
    {
        await using var catalog = new CatalogDbContext(CatalogDatabase.BuildOptions(cs));
        await catalog.Users.Where(u => u.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>A token as Entra issues one for <paramref name="oid"/> in the partition's tenant; its signature is OSDU's to check.</summary>
    private static string Token(string oid)
    {
        static string Encode(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var claims = JsonSerializer.Serialize(new { oid, tid = Tenant, exp = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() });
        return $"{Encode("{\"alg\":\"RS256\"}")}.{Encode(claims)}.c2lnbmF0dXJl";
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string session, HttpMethod method, string path, object? body = null, string? osduToken = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session);
        if (osduToken is not null)
        {
            request.Headers.Add(OsduUserRights.HeaderName, "Bearer " + osduToken);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    /// <summary>The refusal: its status, its type and the <c>osduRights</c> member naming the same reason.</summary>
    private static async Task<JsonElement> RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string reason)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status}, and it answered {(int)response.StatusCode}: {text}");
        var problem = JsonDocument.Parse(text).RootElement;
        Assert.Equal(OsduUserRights.ProblemTypePrefix + reason, problem.GetProperty("type").GetString());
        var rights = problem.GetProperty(OsduUserRights.ExtensionName);
        Assert.Equal(reason, rights.GetProperty("reason").GetString());
        return rights.Clone();
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Answered {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/auth/token", UriKind.Relative),
            new TokenRequest(ControlPlaneAppFactory.BootstrapSecret, null, ["read", "operate"]));
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(token);
        return token.AccessToken;
    }

    private static IEnumerable<Exception> Chain(Exception error)
    {
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            yield return current;
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Chain))
                {
                    yield return inner;
                }
            }
        }
    }
}
