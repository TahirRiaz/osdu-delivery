using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SqlFlow.Catalog;
using SqlFlow.ControlPlane.Configuration;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.ControlPlane.Api;
using SqlFlow.Delivery.ControlPlane.Configuration;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Tests;
using Xunit;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// What a person's read of OSDU with their own rights asks of Microsoft Entra, and whose token the control plane lets
/// through (osdu/docs/reference/concepts/user-rights.md): the scopes and the tenant's authority read from the connection's
/// own token endpoint and scope, refused with what to fix for a platform no person's token can reach; and a token let
/// through only for a person who signed in with Microsoft, when it is theirs, from the platform's tenant, and current, each
/// refusal a problem the GUI knows by its type, never a 401.
/// </summary>
public sealed class OsduUserRightsTests
{
    private const string Tenant = "11111111-2222-3333-4444-555555555555";
    private const string OtherTenant = "99999999-2222-3333-4444-555555555555";
    private const string Oid = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
    private const string Scope = "https://energy.azure.com/.default";

    /// <summary>A variable no other suite sets, which a configured value names.</summary>
    private const string TokenUrlVariable = "OSDU_USER_RIGHTS_TEST_TOKEN_URL";

    private static readonly DateTimeOffset Now = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_partitions_connection_asks_for_its_own_scope_from_its_own_tenant()
    {
        var requirement = await Rights().ForPartitionAsync("dev", Connection($"https://login.microsoftonline.com/{Tenant}/oauth2/v2.0/token"), CancellationToken.None);

        Assert.Null(requirement.Unavailable);
        Assert.Equal([Scope], requirement.Scopes);
        Assert.Equal(($"https://login.microsoftonline.com/{Tenant}/v2.0", Tenant), (requirement.Authority, requirement.Tenant));

        // The tenant's version 1 endpoint names the same tenant.
        var v1 = await Rights().ForPartitionAsync("dev", Connection($"https://login.microsoftonline.com/{Tenant}/oauth2/token"), CancellationToken.None);
        Assert.Equal(Tenant, v1.Tenant);
    }

    [Fact]
    public async Task A_scope_and_a_token_endpoint_are_read_as_a_read_resolves_them()
    {
        // A configured value naming another variable reads it from the control plane's environment, as a run reads it.
        Environment.SetEnvironmentVariable(TokenUrlVariable, $"https://login.microsoftonline.com/{Tenant}/oauth2/v2.0/token");
        var configured = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["OSDU_TOKEN_URL"] = "${env:" + TokenUrlVariable + "}",
            ["OSDU_SCOPE"] = $" {Scope}  {Scope} api://other/.default ",
        };

        var requirement = await Rights().ForPartitionAsync("dev", configured, CancellationToken.None);

        Assert.Null(requirement.Unavailable);
        Assert.Equal([Scope, "api://other/.default"], requirement.Scopes);
        Assert.Equal(Tenant, requirement.Tenant);
    }

    [Theory]
    [InlineData("https://login.example.com/oauth2/token", "signs in at login.example.com")]
    [InlineData("http://login.microsoftonline.com/tenant/oauth2/v2.0/token", "is not an https URL")]
    [InlineData("https://login.microsoftonline.com/organizations/oauth2/v2.0/token", "is not one tenant's")]
    [InlineData("https://login.microsoftonline.com/common/oauth2/v2.0/token", "is not one tenant's")]
    [InlineData("https://login.microsoftonline.com/" + Tenant + "/v2.0/.well-known/openid-configuration", "is not one tenant's")]
    [InlineData("https://login.microsoftonline.com/" + OtherTenant + "/oauth2/v2.0/token", "which is not a tenant this deployment signs people in from")]
    [InlineData("${keyvault:estate-vault/osdu-token-url}", "could not be read")]
    public async Task A_platform_no_persons_token_can_reach_is_said_with_what_to_fix(string tokenUrl, string said)
    {
        var requirement = await Rights().ForPartitionAsync("dev", Connection(tokenUrl), CancellationToken.None);

        Assert.Empty(requirement.Scopes);
        Assert.Null(requirement.Authority);
        Assert.Contains(said, requirement.Unavailable, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tenant_named_by_its_domain_is_asked_without_a_check_of_its_id()
    {
        var requirement = await Rights().ForPartitionAsync("dev", Connection("https://login.microsoftonline.com/contoso.onmicrosoft.com/oauth2/v2.0/token"), CancellationToken.None);

        Assert.Null(requirement.Unavailable);
        Assert.Equal("contoso.onmicrosoft.com", requirement.Tenant);
    }

    [Fact]
    public async Task A_connection_naming_no_scope_has_nothing_to_ask_for()
    {
        var configured = Connection($"https://login.microsoftonline.com/{Tenant}/oauth2/v2.0/token");
        configured["OSDU_SCOPE"] = "   ";

        var requirement = await Rights().ForPartitionAsync("dev", configured, CancellationToken.None);

        Assert.Contains("names no scope", requirement.Unavailable, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_flow_asks_for_the_scope_its_own_token_endpoint_signs_in_with()
    {
        var flow = new DeliveryDocumentLoader().LoadFlow(Samples.Flow);
        var configured = Connection($"https://login.microsoftonline.com/{Tenant}/oauth2/v2.0/token");

        var requirement = await Rights().ForFlowAsync(flow, configured, CancellationToken.None);
        Assert.Null(requirement.Unavailable);
        Assert.Equal((Scope, Tenant), (Assert.Single(requirement.Scopes), requirement.Tenant));

        // A flow that does not sign in through a token endpoint names no scope to ask for.
        var bearer = flow with { Target = flow.Target with { Auth = new TargetAuth { Type = TargetAuthType.Bearer, SecretRef = "${env:OSDU_TOKEN}" } } };
        Assert.Contains("reaches OSDU with Bearer credentials", (await Rights().ForFlowAsync(bearer, configured, CancellationToken.None)).Unavailable, StringComparison.Ordinal);

        var unscoped = flow with
        {
            Target = flow.Target with
            {
                Auth = flow.Target.Auth with { Token = flow.Target.Auth.Token! with { Body = new Dictionary<string, string>(StringComparer.Ordinal) } },
            },
        };
        Assert.Contains("asks its token endpoint for no scope", (await Rights().ForFlowAsync(unscoped, configured, CancellationToken.None)).Unavailable, StringComparison.Ordinal);
    }

    [Fact]
    public void A_persons_own_current_token_from_the_platforms_tenant_is_let_through()
    {
        var (grant, problem) = Rights().Check(Person(), null, "Bearer " + Token(Oid, Tenant, Now.AddMinutes(30)), Requirement());

        Assert.Null(problem);
        Assert.NotNull(grant);
        Assert.Equal((Oid, Now.AddMinutes(30)), (grant.Person.Subject, grant.Person.ExpiresUtc));
        Assert.Equal((Tenant, Scope), (grant.Requirement.Tenant, Assert.Single(grant.Requirement.Scopes)));

        // The scheme is read in any case, as HTTP reads it.
        Assert.NotNull(Rights().Check(Person(), null, "bearer " + Token(Oid.ToUpperInvariant(), Tenant, Now.AddMinutes(30)), Requirement()).Grant);
    }

    [Fact]
    public void A_person_who_did_not_sign_in_with_Microsoft_is_told_to()
    {
        var local = new CatalogUser { Username = "local-admin", Provider = UserProviders.Local };
        var inactive = Person();
        inactive.Active = false;

        Refused(Rights().Check(local, null, "Bearer " + Token(Oid, Tenant, Now.AddMinutes(30)), Requirement()), OsduUserRights.LocalAccount, 403, "local-admin did not sign in with Microsoft");
        Refused(Rights().Check(null, "bootstrap", string.Empty, Requirement()), OsduUserRights.LocalAccount, 403, "bootstrap did not sign in with Microsoft");
        Refused(Rights().Check(inactive, null, "Bearer " + Token(Oid, Tenant, Now.AddMinutes(30)), Requirement()), OsduUserRights.Deactivated, 403, "alex@example.com's account is deactivated");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Basic dXNlcjpwYXNz")]
    [InlineData("Bearer ")]
    [InlineData("Bearer two words")]
    public void A_request_carrying_no_token_asks_for_one(string header)
        => Refused(Rights().Check(Person(), null, header, Requirement()), OsduUserRights.TokenRequired, 403, OsduUserRights.HeaderName);

    [Theory]
    [InlineData("not-a-jwt")]
    [InlineData("a.b")]
    [InlineData("a.!!!.c")]
    [InlineData("eyJhbGciOiJub25lIn0.W10.c2ln")]
    public void A_header_holding_no_token_as_Entra_issues_one_is_refused(string token)
        => Refused(Rights().Check(Person(), null, "Bearer " + token, Requirement()), OsduUserRights.TokenInvalid, 403, "no token as Microsoft Entra issues one");

    [Fact]
    public void A_token_without_whose_it_is_or_when_it_lapses_is_refused()
    {
        Refused(Rights().Check(Person(), null, "Bearer " + Jwt(new { tid = Tenant, exp = Now.AddMinutes(30).ToUnixTimeSeconds() }), Requirement()), OsduUserRights.TokenInvalid, 403, "no token");
        Refused(Rights().Check(Person(), null, "Bearer " + Jwt(new { oid = Oid, tid = Tenant }), Requirement()), OsduUserRights.TokenInvalid, 403, "no token");
    }

    [Fact]
    public void A_token_with_no_time_left_is_refused_for_a_fresh_one()
        => Refused(
            Rights().Check(Person(), null, "Bearer " + Token(Oid, Tenant, Now.AddSeconds(10)), Requirement()),
            OsduUserRights.TokenExpired,
            403,
            "expired at 2026-12-05 09:00:10 UTC");

    [Fact]
    public void Another_accounts_token_is_refused_naming_who_is_signed_in()
        => Refused(
            Rights().Check(Person(), null, "Bearer " + Token("bbbbbbbb-bbbb-cccc-dddd-eeeeeeeeeeee", Tenant, Now.AddMinutes(30)), Requirement()),
            OsduUserRights.OtherAccount,
            403,
            "another Microsoft account's than alex@example.com");

    [Fact]
    public void A_token_from_another_tenant_than_the_platforms_is_refused()
    {
        Refused(
            Rights().Check(Person(), null, "Bearer " + Token(Oid, OtherTenant, Now.AddMinutes(30)), Requirement()),
            OsduUserRights.OtherTenant,
            403,
            $"issued by tenant {OtherTenant}");

        // A platform whose tenant is named by its domain is not checked against the token's tenant id.
        var byDomain = Requirement() with { Tenant = "contoso.onmicrosoft.com" };
        Assert.NotNull(Rights().Check(Person(), null, "Bearer " + Token(Oid, OtherTenant, Now.AddMinutes(30)), byDomain).Grant);
    }

    [Fact]
    public void A_platform_no_persons_token_can_reach_is_a_conflict_of_the_deployments_not_the_persons()
        => Refused(
            Rights().Check(Person(), null, "Bearer " + Token(Oid, Tenant, Now.AddMinutes(30)), OsduRightsRequirement.Cannot("The platform signs in elsewhere.")),
            OsduUserRights.Unavailable,
            409,
            "The platform signs in elsewhere.");

    [Fact]
    public void OSDU_refusing_a_persons_read_is_answered_by_why()
    {
        var grant = new OsduRightsGrant(new OsduPersonToken("token", Oid, Now.AddMinutes(30)), Requirement());

        Assert.Equal(
            OsduUserRights.ProblemTypePrefix + OsduUserRights.Refused,
            OsduUserRights.ProblemFor(new OsduPersonRefusedException(OsduPersonRefusal.Refused, 401, "no"), grant, "no").ProblemDetails.Type);
        Assert.Equal(
            OsduUserRights.ProblemTypePrefix + OsduUserRights.TokenExpired,
            OsduUserRights.ProblemFor(new OsduPersonRefusedException(OsduPersonRefusal.Expired, null, "late"), grant, "late").ProblemDetails.Type);
        var forbidden = OsduUserRights.ProblemFor(new OsduPersonRefusedException(OsduPersonRefusal.Forbidden, 403, "not yours"), grant, "not yours");
        Refused((null, forbidden), OsduUserRights.Forbidden, 403, "not yours");
    }

    [Fact]
    public void Reads_go_through_the_connections_own_client_while_the_switch_is_off()
    {
        var off = Rights(enabled: false);

        Assert.False(off.Enabled);
        Assert.Null(off.Describe(Requirement()));
        var described = Rights().Describe(Requirement());
        Assert.NotNull(described);
        Assert.Equal((Scope, Requirement().Authority, (string?)null), (Assert.Single(described.Scopes), described.Authority, described.Unavailable));
    }

    [Fact]
    public void The_switch_is_refused_where_no_one_signs_in_with_Microsoft()
    {
        var options = new UserRightsOptions { Enabled = true };

        var refused = Assert.Throws<InvalidOperationException>(() => options.Validate(microsoftSignIn: false));
        Assert.Contains("Osdu:UserRights:Enabled", refused.Message, StringComparison.Ordinal);
        Assert.Contains("ControlPlane:AzureAd:AllowedTenantIds", refused.Message, StringComparison.Ordinal);

        options.Validate(microsoftSignIn: true);
        new UserRightsOptions().Validate(microsoftSignIn: false);
    }

    /// <summary>A refusal: of <paramref name="reason"/>, with <paramref name="status"/>, saying <paramref name="said"/>, and naming what to ask Entra for.</summary>
    private static void Refused((OsduRightsGrant? Grant, ProblemHttpResult? Problem) answer, string reason, int status, string said)
    {
        Assert.Null(answer.Grant);
        var problem = Assert.IsType<ProblemHttpResult>(answer.Problem);
        Assert.Equal(status, problem.StatusCode);
        Assert.NotEqual(401, problem.StatusCode);
        Assert.Equal(OsduUserRights.ProblemTypePrefix + reason, problem.ProblemDetails.Type);
        Assert.Contains(said, problem.ProblemDetails.Detail, StringComparison.Ordinal);
        var rights = JsonSerializer.SerializeToElement(problem.ProblemDetails.Extensions[OsduUserRights.ExtensionName]);
        Assert.Equal(reason, rights.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Array, rights.GetProperty("scopes").ValueKind);
    }

    private static OsduUserRights Rights(bool enabled = true)
        => new(
            new UserRightsOptions { Enabled = enabled },
            Options.Create(new ControlPlaneOptions { AzureAd = new AzureAdOptions { AllowedTenantIds = [Tenant], ClientId = "client" } }),
            new SecretResolver([new EnvSecretProvider()]),
            new FixedTime(Now));

    private static OsduRightsRequirement Requirement() => new([Scope], $"https://login.microsoftonline.com/{Tenant}/v2.0", Tenant, null);

    private static CatalogUser Person() => new()
    {
        Username = "alex@example.com",
        Provider = UserProviders.Entra,
        ExternalObjectId = Oid,
        Active = true,
    };

    private static Dictionary<string, string> Connection(string tokenUrl) => new(StringComparer.Ordinal)
    {
        ["OSDU_URL"] = "https://adme.example.com",
        ["OSDU_TOKEN_URL"] = tokenUrl,
        ["OSDU_SCOPE"] = Scope,
        ["OSDU_CLIENT_ID"] = "delivery",
        ["OSDU_CLIENT_SECRET"] = "${keyvault:estate-vault/osdu-client-secret}",
    };

    /// <summary>A token as Entra issues one, for the account and tenant named, lapsing at <paramref name="expires"/>; its signature is not read here.</summary>
    private static string Token(string oid, string tid, DateTimeOffset expires) => Jwt(new { oid, tid, exp = expires.ToUnixTimeSeconds(), aud = "bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc" });

    private static string Jwt(object claims)
        => $"{Encode("{\"alg\":\"RS256\",\"typ\":\"JWT\"}")}.{Encode(JsonSerializer.Serialize(claims))}.c2lnbmF0dXJl";

    private static string Encode(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
