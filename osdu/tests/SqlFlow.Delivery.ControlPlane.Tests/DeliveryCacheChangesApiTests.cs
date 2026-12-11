using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using SqlFlow.Catalog;
using SqlFlow.ControlPlane.Api;
using SqlFlow.ControlPlane.Security;
using SqlFlow.Delivery.ControlPlane;
using SqlFlow.Delivery.Data;
using SqlFlow.Delivery.Tests;
using Xunit;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// The cache changes as the control plane lists them (<c>GET /api/v1/delivery/cache/tags</c>): a person reads the values
/// before and after and the sentence that says them, and an AI client, an MCP server's call (either marker) or an assistant
/// run's token, reads the same change without a value, so the metadata-only rule holds at the server whichever client
/// asks.
/// </summary>
[Trait("Category", "Integration")]
[Collection(SqlServerSuite.Name)]
public sealed class DeliveryCacheChangesApiTests
{
    [Fact]
    public async Task A_cache_change_reaches_an_ai_client_without_the_values_that_moved()
    {
        var cs = OsduTestServer.Require();
        await CatalogDatabase.MigrateAsync(cs);
        await SampleEstate.MigrateModuleAsync(cs);
        var partition = "cc" + Guid.NewGuid().ToString("N")[..10];
        await using (var osdu = SampleEstate.Context(cs))
        {
            osdu.DeliveryUpdateTags.Add(new DeliveryUpdateTag
            {
                Scope = partition, TypeName = "Units", ItemId = "GAPI", Path = "osdu_unit", OldValue = "\"gapi-before\"", NewValue = "\"gapi-after\"",
                FromVersion = "v1", ToVersion = "v2", DetectedUtc = DateTime.UtcNow,
            });
            await osdu.SaveChangesAsync();
        }

        try
        {
            await using var factory = new ControlPlaneAppFactory()
                .WithCatalog(cs)
                .WithModules(new DeliveryControlPlaneModule())
                .WithSetting("ControlPlane:Worker:Enabled", "false")
                .WithSetting("Osdu:SchemaRepository:WarmOnStart", "false");
            using var client = factory.CreateClient();
            var issuer = factory.Services.GetRequiredService<TokenIssuer>();
            var nowUtc = DateTime.UtcNow;
            // A session acts with its account as the catalog holds it, so the person and the chat run's person are accounts there.
            var personId = await factory.AddAccountAsync("cache-user", RoleNames.Operator);
            var chatPersonId = await factory.AddAccountAsync("chat-user", RoleNames.Operator);
            var session = issuer.Issue("cache-user", ["read", "operate"], nowUtc, RoleNames.Operator, personId, nowUtc).Token;
            var delegated = issuer.IssueAssistantDelegation(
                new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(JwtRegisteredClaimNames.Sub, "chat-user"),
                    new Claim("uid", chatPersonId.ToString("D")),
                    new Claim("role", RoleNames.Operator),
                    new Claim("scope", "read operate"),
                ], "test")),
                TimeSpan.FromMinutes(4),
                nowUtc).Token;
            var path = $"/api/v1/delivery/cache/tags?scope={partition}";

            var person = await ChangeAsync(client, session, path, marker: null);
            Assert.Equal(("\"gapi-before\"", "\"gapi-after\""), (person.GetProperty("oldValue").GetString(), person.GetProperty("newValue").GetString()));
            Assert.Equal("Units 'GAPI': osdu_unit changed from '\"gapi-before\"' to '\"gapi-after\"'", person.GetProperty("summary").GetString());

            foreach (var (token, marker) in new[] { (session, AssistantScope.McpValue), (session, AssistantScope.AssistantValue), (delegated, null) })
            {
                var change = await ChangeAsync(client, token, path, marker);
                Assert.Equal(JsonValueKind.Null, change.GetProperty("oldValue").ValueKind);
                Assert.Equal(JsonValueKind.Null, change.GetProperty("newValue").ValueKind);
                Assert.Equal("Units 'GAPI': osdu_unit changed", change.GetProperty("summary").GetString());
                // The rest of the change is the metadata a person reads.
                Assert.Equal(("Units", "GAPI", "osdu_unit", "changed", "v2"), (
                    change.GetProperty("typeName").GetString(), change.GetProperty("itemId").GetString(), change.GetProperty("path").GetString(),
                    change.GetProperty("change").GetString(), change.GetProperty("toVersion").GetString()));
                Assert.DoesNotContain("gapi-before", change.GetRawText(), StringComparison.Ordinal);
                Assert.DoesNotContain("gapi-after", change.GetRawText(), StringComparison.Ordinal);
            }
        }
        finally
        {
            await using var osdu = SampleEstate.Context(cs);
            await osdu.DeliveryUpdateTags.Where(t => t.Scope == partition).ExecuteDeleteAsync();
        }
    }

    /// <summary>The one change <paramref name="path"/> lists, read as <paramref name="token"/> with the surface marker given.</summary>
    private static async Task<JsonElement> ChangeAsync(HttpClient client, string token, string path, string? marker)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (marker is not null)
        {
            request.Headers.Add(AssistantScope.HeaderName, marker);
        }

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path} ({marker ?? "no marker"}) answered {(int)response.StatusCode}: {body}");
        using var page = JsonDocument.Parse(body);
        return Assert.Single(page.RootElement.GetProperty("items").EnumerateArray()).Clone();
    }
}
