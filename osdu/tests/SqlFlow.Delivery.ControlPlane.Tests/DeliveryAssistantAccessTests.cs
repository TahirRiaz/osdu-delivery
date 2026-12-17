using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using SqlFlow.ControlPlane.Security;
using SqlFlow.Delivery.ControlPlane;
using SqlFlow.Delivery.ControlPlane.Configuration;
using SqlFlow.Delivery.Tests;
using Xunit;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// The fence around an AI assistant run, as the delivery module draws it (<see cref="DeliveryAssistantAccess"/>), on the
/// control plane as it is built: every route in the MCP server's route table (<see cref="DeliveryToolRoutes"/>) is the
/// endpoint the control plane maps under its name, for that method at that path; the module's endpoints the reader tools
/// call are open to the run's delegated token, and no other delivery endpoint is; nothing an operator action posts to is;
/// and SQLFlow's endpoints the readers call are open by SQLFlow's own fence. <c>DeliveryAssistantAccessRoutesTests</c>
/// holds the lists to the table without a host, in the unit tier.
/// </summary>
[Collection(SqlServerSuite.Name)]
[Trait("Category", "Integration")]
public sealed class DeliveryAssistantAccessTests
{
    private const string SomeGuid = "3f1c1b0e-8a53-4c1e-9d5e-6f0b7a2c9e41";

    /// <summary>A route pattern's parameter: its name, and any constraint, default or optional mark after it.</summary>
    private static readonly Regex Parameter = new(@"\{([^}:=?]+)[^}]*\}", RegexOptions.CultureInvariant);

    [Fact]
    public async Task EveryRouteOfTheToolsTable_IsTheEndpointTheControlPlaneMapsUnderItsName()
    {
        await using var factory = Host();
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory);

        var routes = DeliveryToolRoutes.Tools.Values.SelectMany(routes => routes).Distinct().ToList();
        Assert.True(routes.Count >= 60, $"Only {routes.Count} routes in {DeliveryToolRoutes.File}; the reading is probably wrong.");
        foreach (var route in routes)
        {
            Resolve(endpoints, route);
        }
    }

    [Fact]
    public async Task EveryRouteAReaderCalls_OfTheModules_IsOpenToAnAssistantRun_ForTheMethodItCallsWith()
    {
        await using var factory = Host();
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory);

        foreach (var route in DeliveryToolRoutes.Of(DeliveryAssistantAccess.ReaderTools).Where(route => route.IsTheModules))
        {
            var access = Resolve(endpoints, route).Metadata.GetMetadata<AssistantAccess>();
            Assert.True(access is not null, $"A reader tool calls {route.Method} {route.Path} ({route.Name}), which is closed to an assistant run.");
            if (!route.Reads)
            {
                Assert.True(access.AllowsUnsafeMethods, $"A reader tool posts to {route.Path} ({route.Name}), which an assistant run may only read.");
            }
        }
    }

    [Fact]
    public async Task NoDeliveryEndpoint_IsOpenToAnAssistantRun_ThatNoReaderCalls()
    {
        await using var factory = Host();
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory);

        var needed = DeliveryToolRoutes.Of(DeliveryAssistantAccess.ReaderTools)
            .Where(route => route.IsTheModules)
            .Select(route => Resolve(endpoints, route))
            .ToHashSet();
        var open = DeliveryEndpoints(endpoints).Where(e => e.Metadata.GetMetadata<AssistantAccess>() is not null).ToList();

        var unneeded = open.Where(e => !needed.Contains(e)).Select(Describe).ToList();
        Assert.True(unneeded.Count == 0, "Open to an assistant run though no reader tool calls them: " + string.Join(", ", unneeded));

        // A write the assistant may make is one of the previews, and nothing else.
        var writable = open.Where(e => e.Metadata.GetMetadata<AssistantAccess>()!.AllowsUnsafeMethods).Select(Name).Order(StringComparer.Ordinal);
        Assert.Equal(DeliveryAssistantAccess.Previews.Order(StringComparer.Ordinal), writable);
    }

    [Fact]
    public async Task EveryEndpointNamed_IsOneOfTheModules_AndNamedOnce()
    {
        await using var factory = Host();
        using var client = factory.CreateClient();
        var names = DeliveryEndpoints(Endpoints(factory)).Select(Name).ToHashSet(StringComparer.Ordinal);

        var phantom = DeliveryAssistantAccess.Reads.Concat(DeliveryAssistantAccess.Previews).Where(name => !names.Contains(name)).ToList();
        Assert.True(phantom.Count == 0, "Named as open to an assistant run but no delivery endpoint has the name: " + string.Join(", ", phantom));
        Assert.Empty(DeliveryAssistantAccess.Reads.Intersect(DeliveryAssistantAccess.Previews, StringComparer.Ordinal));
    }

    [Fact]
    public async Task NothingAnOperatorActionPostsTo_IsOpenToAnAssistantRun()
    {
        await using var factory = Host();
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory);

        // What an operator action posts is its action; reading what it reports on may be shared with a reader.
        var posts = DeliveryToolRoutes.Of(DeliveryAssistantAccess.ActionTools).Where(route => !route.Reads).ToList();
        Assert.True(posts.Count >= DeliveryAssistantAccess.ActionTools.Count, "Every operator action posts its action; the table says fewer posts.");
        foreach (var route in posts)
        {
            var access = Resolve(endpoints, route).Metadata.GetMetadata<AssistantAccess>();
            Assert.True(access is null, $"An operator action posts to {route.Path} ({route.Name}), which is open to an assistant run.");
        }
    }

    [Fact]
    public async Task WhatTheReadersCallOfSqlFlows_IsOpenToAnAssistantRun_BySqlFlowsOwnFence()
    {
        await using var factory = Host();
        using var client = factory.CreateClient();
        var endpoints = Endpoints(factory);

        // DeliveryAssistantAccess.SqlFlowRoutes says SQLFlow opens these; were it to close one, the tool's answer in the chat
        // would change, and its documentation with it.
        var routes = DeliveryToolRoutes.Of(DeliveryAssistantAccess.ReaderTools).Where(route => !route.IsTheModules).ToList();
        Assert.NotEmpty(routes);
        foreach (var route in routes)
        {
            var access = Resolve(endpoints, route).Metadata.GetMetadata<AssistantAccess>();
            Assert.True(access is not null, $"A reader tool calls SQLFlow's {route.Method} {route.Path} ({route.Name}), which SQLFlow keeps from an assistant run.");
            Assert.True(route.Reads || access.AllowsUnsafeMethods, $"A reader tool posts to SQLFlow's {route.Path} ({route.Name}), which SQLFlow lets an assistant run only read.");
        }
    }

    [Theory]
    [InlineData("GET", "/api/v1/delivery/partitions")]
    [InlineData("GET", "/api/v1/delivery/records?q=abc")]
    [InlineData("GET", "/api/v1/delivery/flows/" + SomeGuid + "/stats")]
    [InlineData("POST", "/api/v1/delivery/mapping-builder/coverage")]
    public async Task ADelegatedToken_PassesTheFence_OnTheRoutesTheDeliveryToolsCall(string method, string path)
    {
        // Past the fence the endpoint does its own work, and against a host with no module database may fail; this asserts
        // only that neither authentication nor the fence stopped the call.
        await using var factory = Host();
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, DelegatedToken(factory), method, path);

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain(AssistantDelegationMiddleware.DeniedTitle, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    // Operator actions: the tools that make them are kept from the assistant.
    [InlineData("POST", "/api/v1/delivery/flows/" + SomeGuid + "/release")]
    [InlineData("POST", "/api/v1/delivery/flows/" + SomeGuid + "/probe")]
    [InlineData("POST", "/api/v1/delivery/records/" + SomeGuid + "/" + SomeGuid + "/redeliver")]
    [InlineData("POST", "/api/v1/delivery/cache/tags/decide")]
    // Data no tool reads: a dimension's values and table, a record's source row, its rendered document, what OSDU
    // holds for it, its stored artifacts, and what its enrichments added.
    [InlineData("GET", "/api/v1/delivery/dimensions/1/values")]
    [InlineData("GET", "/api/v1/delivery/dimensions/1/table")]
    [InlineData("POST", "/api/v1/delivery/records/" + SomeGuid + "/" + SomeGuid + "/source")]
    [InlineData("POST", "/api/v1/delivery/records/" + SomeGuid + "/" + SomeGuid + "/preview")]
    [InlineData("POST", "/api/v1/delivery/records/" + SomeGuid + "/" + SomeGuid + "/read")]
    [InlineData("GET", "/api/v1/delivery/records/" + SomeGuid + "/" + SomeGuid + "/artifacts")]
    [InlineData("GET", "/api/v1/delivery/records/" + SomeGuid + "/" + SomeGuid + "/enrichments")]
    // A read route opened to the assistant does not open the operate route beside it, which an operator may take
    // (syncing the OSDU data definitions).
    [InlineData("POST", "/api/v1/delivery/templates/osdu/sync")]
    public async Task ADelegatedToken_IsRefused_OnEveryOtherDeliveryRoute(string method, string path)
    {
        await using var factory = Host();
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, DelegatedToken(factory), method, path);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(AssistantDelegationMiddleware.DeniedTitle, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APersonsOwnSession_IsNotFenced_OnARouteClosedToTheAssistant()
    {
        await using var factory = Host();
        using var client = factory.CreateClient();
        var nowUtc = DateTime.UtcNow;
        var session = factory.Services.GetRequiredService<TokenIssuer>()
            .Issue("chat-user", ["read", "operate"], nowUtc, "Operator", Guid.NewGuid(), nowUtc).Token;

        using var response = await SendAsync(client, session, "GET", "/api/v1/delivery/dimensions/1/values");

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain(AssistantDelegationMiddleware.DeniedTitle, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryEndpointNamedDestructive_IsOneOfTheModules_AndMarked_AndNoOtherIs()
    {
        await using var factory = Host();
        using var client = factory.CreateClient();
        var delivery = DeliveryEndpoints(Endpoints(factory));

        var names = delivery.Select(Name).ToHashSet(StringComparer.Ordinal);
        var phantom = DeliveryAssistantAccess.Destructive.Where(name => !names.Contains(name)).ToList();
        Assert.True(phantom.Count == 0, "Named destructive but no delivery endpoint has the name: " + string.Join(", ", phantom));

        var marked = delivery.Where(e => e.Metadata.GetMetadata<DestructiveEndpoint>() is not null).Select(Name).Order(StringComparer.Ordinal);
        Assert.Equal(DeliveryAssistantAccess.Destructive.Order(StringComparer.Ordinal), marked);
    }

    [Theory]
    [InlineData("/api/v1/delivery/flows/" + SomeGuid + "/records/remove")]
    [InlineData("/api/v1/delivery/records/" + SomeGuid + "/" + SomeGuid + "/delete")]
    [InlineData("/api/v1/delivery/flows/" + SomeGuid + "/records/purge")]
    [InlineData("/api/v1/delivery/flows/" + SomeGuid + "/reverse")]
    [InlineData("/api/v1/delivery/flows/" + SomeGuid + "/ledger/delete")]
    [InlineData("/api/v1/delivery/flows/" + SomeGuid + "/leave-in-osdu")]
    [InlineData("/api/v1/delivery/flows/" + SomeGuid + "/records/leave-in-osdu")]
    [InlineData("/api/v1/delivery/inventories/dev/1/removals")]
    [InlineData("/api/v1/delivery/inventories/dev/1/restores")]
    [InlineData("/api/v1/delivery/removals/flows/" + SomeGuid + "/approve")]
    [InlineData("/api/v1/delivery/ledgers/orphaned/delete")]
    public async Task AnMcpServersCall_IsRefused_WhereItWouldDestroyWhatRunsWrote_AndAPersonsIsNot(string path)
    {
        // A person's own assistant over stdio carries the person's own session; the MCP server marks the call as its own.
        await using var factory = Host();
        using var client = factory.CreateClient();
        var nowUtc = DateTime.UtcNow;
        var session = factory.Services.GetRequiredService<TokenIssuer>()
            .Issue("editor-user", ["read", "operate"], nowUtc, "Operator", Guid.NewGuid(), nowUtc).Token;

        using var marked = await SendAsync(client, session, "POST", path, SqlFlow.ControlPlane.Api.AssistantScope.McpValue);
        using var unmarked = await SendAsync(client, session, "POST", path);

        Assert.Equal(HttpStatusCode.Forbidden, marked.StatusCode);
        var refusal = await marked.Content.ReadAsStringAsync();
        Assert.Contains(DestructiveOperations.RefusedTitle, refusal, StringComparison.Ordinal);
        Assert.Contains("in the GUI or with the sqlflow CLI", refusal, StringComparison.Ordinal);
        Assert.NotEqual(HttpStatusCode.Unauthorized, unmarked.StatusCode);
        Assert.DoesNotContain(DestructiveOperations.RefusedTitle, await unmarked.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDelegatedTokenTheseTestsUse_IsOne()
    {
        // The refusals above are only meaningful if the token is the assistant's: one that carries the marker.
        await using var factory = Host();
        using var client = factory.CreateClient();
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(DelegatedToken(factory));
        Assert.Equal(AssistantDelegation.ClaimValue, jwt.GetClaim(AssistantDelegation.ClaimType).Value);
    }

    /// <summary>A route pattern as the route table writes it: a leading slash, no trailing one, and each parameter written
    /// <c>{name}</c> with no constraint.</summary>
    private static string Plain(string pattern)
    {
        var path = pattern.TrimEnd('/');
        return Parameter.Replace(path.StartsWith('/') ? path : "/" + path, "{$1}");
    }

    /// <summary>Every endpoint the built control plane routes: SQLFlow's and the module's.</summary>
    private static List<RouteEndpoint> Endpoints(ControlPlaneAppFactory factory)
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        Assert.True(DeliveryEndpoints(endpoints).Count > 100, "Fewer than 100 delivery endpoints were mapped; the module is probably not composed.");
        return endpoints;
    }

    /// <summary>The delivery module's endpoints among <paramref name="endpoints"/>.</summary>
    private static List<RouteEndpoint> DeliveryEndpoints(IEnumerable<RouteEndpoint> endpoints)
        => endpoints.Where(e => Plain(e.RoutePattern.RawText ?? string.Empty).StartsWith("/api/v1/delivery/", StringComparison.Ordinal)).ToList();

    /// <summary>The one endpoint the control plane maps under <paramref name="route"/>'s name, which answers its method at its
    /// path.</summary>
    private static RouteEndpoint Resolve(IReadOnlyList<RouteEndpoint> endpoints, DeliveryToolRoutes.Route route)
    {
        var named = endpoints.Where(e => string.Equals(Name(e), route.Name, StringComparison.Ordinal)).ToList();
        Assert.True(named.Count == 1, $"The route table names {route.Name}, which {named.Count} endpoints are named.");
        var endpoint = named[0];
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        Assert.True(
            methods.Contains(route.Method, StringComparer.OrdinalIgnoreCase),
            $"The route table calls {route.Name} with {route.Method}; the control plane maps it for {string.Join("|", methods)}.");
        Assert.True(
            string.Equals(Plain(endpoint.RoutePattern.RawText ?? string.Empty), route.Path, StringComparison.Ordinal),
            $"The route table calls {route.Name} at {route.Path}; the control plane maps it at {endpoint.RoutePattern.RawText}.");
        return endpoint;
    }

    private static string Name(RouteEndpoint endpoint)
        => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? endpoint.RoutePattern.RawText ?? string.Empty;

    private static string Describe(RouteEndpoint endpoint)
        => $"{Name(endpoint)} ({string.Join("|", endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])} {endpoint.RoutePattern.RawText})";

    private static string DelegatedToken(ControlPlaneAppFactory factory)
        => factory.Services.GetRequiredService<TokenIssuer>().IssueAssistantDelegation(
            new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, "chat-user"),
                new Claim("uid", Guid.NewGuid().ToString("D")),
                new Claim("role", "Operator"),
                new Claim("scope", "read operate"),
            ], "test")),
            TimeSpan.FromMinutes(4),
            DateTime.UtcNow).Token;

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string token, string method, string path, string? marker = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (marker is not null)
        {
            request.Headers.Add(SqlFlow.ControlPlane.Api.AssistantScope.HeaderName, marker);
        }

        if (method is "POST" or "PUT" or "DELETE")
        {
            request.Content = JsonContent.Create(new { });
        }

        return await client.SendAsync(request);
    }

    /// <summary>The control plane with the module, and without the settings a test host must not act on (no network warm-up).</summary>
    private static ControlPlaneAppFactory Host()
        => new ControlPlaneAppFactory()
            .WithModules(new DeliveryControlPlaneModule())
            .WithSetting("ControlPlane:Worker:Enabled", "false")
            .WithSetting("Osdu:SchemaRepository:WarmOnStart", "false");
}
