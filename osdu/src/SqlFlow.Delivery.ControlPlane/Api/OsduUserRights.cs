using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SqlFlow.Catalog;
using SqlFlow.ControlPlane.Api;
using SqlFlow.ControlPlane.Configuration;
using SqlFlow.Core;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.ControlPlane.Configuration;
using SqlFlow.Delivery.Engine.Operations;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Model;

namespace SqlFlow.Delivery.ControlPlane.Api;

/// <summary>
/// What a person's read of an OSDU platform asks of Microsoft Entra: the scopes and the authority (the platform's tenant)
/// the GUI asks a token for, as the connection's own token endpoint and scope name them; or, in
/// <see cref="Unavailable"/>, why no token of the person's can reach that platform.
/// </summary>
public sealed record OsduRightsRequirement(IReadOnlyList<string> Scopes, string? Authority, string? Tenant, string? Unavailable)
{
    /// <summary>A platform no person's token can reach, and why.</summary>
    public static OsduRightsRequirement Cannot(string why) => new([], null, null, why);
}

/// <summary>A person's read: their own token, and what it was asked for, which a refusal of it names again.</summary>
public sealed record OsduRightsGrant(OsduPersonToken Person, OsduRightsRequirement Requirement);

/// <summary>
/// How the explorer's connection says reads are made with the person's own rights: the scopes and authority the GUI asks
/// Microsoft for, or why that cannot be done for this partition.
/// </summary>
public sealed record DeliveryUserRightsDto(IReadOnlyList<string> Scopes, string? Authority, string? Unavailable);

/// <summary>
/// Reads of OSDU with each person's own rights (osdu/docs/reference/concepts/user-rights.md): when
/// <see cref="UserRightsOptions.Enabled"/>, a read a person asks for is made with the token Microsoft Entra issued to
/// them for the platform, which the GUI sends in <see cref="HeaderName"/>, rather than with the partition's service
/// principal. What this checks is whose token it is: the person signed in with Microsoft, the token is theirs (its
/// <c>oid</c> is their account's), it is for the platform's tenant, and it has time left. OSDU checks the rest, its
/// signature and audience among it, so a token this lets through that is not genuine reads nothing.
/// </summary>
/// <remarks>
/// Every refusal is a problem whose <c>type</c> is <see cref="ProblemTypePrefix"/> and a reason, with an <c>osduRights</c>
/// member naming the reason, the scopes and the authority: the GUI asks Microsoft for a token and sends the read once more
/// for <see cref="TokenRequired"/>, <see cref="TokenInvalid"/>, <see cref="TokenExpired"/> and <see cref="Refused"/>, and
/// shows the others. None is a 401, which the GUI reads as its own session ending. The token never reaches a log line, a
/// message or an answer.
/// </remarks>
public sealed class OsduUserRights
{
    /// <summary>The request header the person's token travels in, as <c>Bearer &lt;token&gt;</c>.</summary>
    public const string HeaderName = "X-Osdu-Authorization";

    /// <summary>What every refusal's problem type starts with; the reason follows it.</summary>
    public const string ProblemTypePrefix = "urn:osdu-delivery:osdu-rights:";

    /// <summary>The problem member that carries the reason, the scopes and the authority.</summary>
    public const string ExtensionName = "osduRights";

    /// <summary>The person signed in without Microsoft (a local account, the bootstrap secret), so has no OSDU token.</summary>
    public const string LocalAccount = "local-account";

    /// <summary>The account signed in is deactivated: no token of it is let through.</summary>
    public const string Deactivated = "deactivated";

    /// <summary>The request carries no token: the GUI asks Microsoft for one and sends the read again.</summary>
    public const string TokenRequired = "token-required";

    /// <summary>The header holds no token as Entra issues one.</summary>
    public const string TokenInvalid = "token-invalid";

    /// <summary>The token has no time left.</summary>
    public const string TokenExpired = "token-expired";

    /// <summary>The token is another Microsoft account's than the one signed in.</summary>
    public const string OtherAccount = "other-account";

    /// <summary>The token was issued by another tenant than the platform's.</summary>
    public const string OtherTenant = "other-tenant";

    /// <summary>OSDU answered 401: it did not accept the token, or (its search) the person may not make the call at all.</summary>
    public const string Refused = "refused";

    /// <summary>OSDU accepted the person, whose own entitlements do not let them read this (403).</summary>
    public const string Forbidden = "forbidden";

    /// <summary>No token of the person's can reach this platform, as the deployment configures it.</summary>
    public const string Unavailable = "unavailable";

    /// <summary>The tenant names a token endpoint can carry that are no one tenant.</summary>
    private static readonly HashSet<string> SharedTenants = new(StringComparer.OrdinalIgnoreCase) { "common", "organizations", "consumers" };

    private readonly bool _enabled;
    private readonly AzureAdOptions _entra;
    private readonly ISecretResolver _secrets;
    private readonly TimeProvider _time;

    public OsduUserRights(UserRightsOptions options, IOptions<ControlPlaneOptions> controlPlane, ISecretResolver secrets, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(controlPlane);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(time);
        _enabled = options.Enabled;
        _entra = controlPlane.Value.AzureAd;
        _secrets = secrets;
        _time = time;
    }

    /// <summary>Whether a person's reads of OSDU are made with their own rights.</summary>
    public bool Enabled => _enabled;

    /// <summary>What a person's read through a partition's own connection asks of Entra (<see cref="PartitionConnection"/>).</summary>
    /// <param name="partition">The partition, as the registry spells it.</param>
    /// <param name="configured">The control plane's values for the partition over those for none.</param>
    /// <param name="ct">Stops the reading of the values.</param>
    public Task<OsduRightsRequirement> ForPartitionAsync(string partition, IReadOnlyDictionary<string, string> configured, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partition);
        ArgumentNullException.ThrowIfNull(configured);
        return RequirementAsync(
            "${env:" + PartitionConnection.TokenUrlName + "}", "${env:" + PartitionConnection.ScopeName + "}", configured, $"partition {partition}'s connection", ct);
    }

    /// <summary>
    /// What a person's read through <paramref name="flow"/>'s own target asks of Entra: the token endpoint and scope the flow
    /// signs in with. A flow that does not sign in with the client credentials grant names no Entra scope.
    /// </summary>
    /// <param name="flow">The flow, its interface bound to its partition.</param>
    /// <param name="configured">The control plane's values for the flow's partition over those for none.</param>
    /// <param name="ct">Stops the reading of the values.</param>
    public Task<OsduRightsRequirement> ForFlowAsync(FlowDefinition flow, IReadOnlyDictionary<string, string> configured, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(configured);
        var auth = flow.Target.Auth;
        if (auth.Type != TargetAuthType.OAuth2ClientCredentials || auth.Token?.Url is not { Length: > 0 } tokenUrl)
        {
            return Task.FromResult(OsduRightsRequirement.Cannot(
                $"{flow.Label} reaches OSDU with {auth.Type} credentials, not through a Microsoft Entra token endpoint, so there is no scope to ask a token of your own for."));
        }

        if (!auth.Token.Body.TryGetValue("scope", out var scope) || string.IsNullOrWhiteSpace(scope))
        {
            return Task.FromResult(OsduRightsRequirement.Cannot(
                $"{flow.Label} asks its token endpoint for no scope (target.auth.token.body.scope), so there is no scope to ask a token of your own for."));
        }

        return RequirementAsync(tokenUrl, scope, configured, $"flow {flow.Label}", ct);
    }

    /// <summary>What the explorer's connection says of reads with the person's own rights; null when they are not.</summary>
    public DeliveryUserRightsDto? Describe(OsduRightsRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        return _enabled ? new DeliveryUserRightsDto(requirement.Scopes, requirement.Authority, requirement.Unavailable) : null;
    }

    /// <summary>
    /// The person's grant for a read that asks <paramref name="requirement"/> of Entra, or the problem the read is refused
    /// with; neither while reads are not made with the person's own rights, so the read goes through the connection's own
    /// credentials as before.
    /// </summary>
    public async Task<(OsduRightsGrant? Grant, ProblemHttpResult? Problem)> GrantAsync(
        HttpRequest request, ClaimsPrincipal user, CatalogDbContext catalog, OsduRightsRequirement requirement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(requirement);
        if (!_enabled)
        {
            return (null, null);
        }

        var account = Guid.TryParse(user.FindFirst("uid")?.Value, out var userId)
            ? await catalog.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct).ConfigureAwait(false)
            : null;
        return Check(account, RequestActor.Of(user), request.Headers[HeaderName].ToString(), requirement);
    }

    /// <summary>
    /// Whether <paramref name="header"/> (the <see cref="HeaderName"/> header as sent) holds a token of
    /// <paramref name="account"/>'s for a platform that asks <paramref name="requirement"/>: the grant, or the problem the read
    /// is refused with. <paramref name="who"/> names the session where it has no account (the bootstrap secret's).
    /// </summary>
    public (OsduRightsGrant? Grant, ProblemHttpResult? Problem) Check(CatalogUser? account, string? who, string header, OsduRightsRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        if (requirement.Unavailable is { } why)
        {
            return (null, Problem(Unavailable, StatusCodes.Status409Conflict, "Your own OSDU rights cannot reach this platform", why, requirement));
        }

        if (account is { Active: false })
        {
            return (null, Problem(
                Deactivated,
                StatusCodes.Status403Forbidden,
                "This account is deactivated",
                $"{account.Username}'s account is deactivated in this deployment, so no OSDU read is made for it.",
                requirement));
        }

        if (account is null
            || !string.Equals(account.Provider, UserProviders.Entra, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(account.ExternalObjectId))
        {
            return (null, Problem(
                LocalAccount,
                StatusCodes.Status403Forbidden,
                "Sign in with Microsoft to read OSDU",
                $"This deployment reads OSDU with each person's own rights, which come from their Microsoft sign-in, and {account?.Username ?? who ?? "this session"} did not sign in with Microsoft. Sign out and sign in with Microsoft.",
                requirement));
        }

        if (!TryBearer(header, out var token))
        {
            return (null, Problem(
                TokenRequired,
                StatusCodes.Status403Forbidden,
                "Your OSDU token is needed",
                $"This deployment reads OSDU with each person's own rights, and the request carries no OSDU token of yours ({HeaderName}). The browser asks Microsoft for one; a command line or an assistant cannot make this read.",
                requirement));
        }

        if (Claims(token) is not { } claims || claims.Subject is null || claims.Expires is null)
        {
            return (null, Problem(
                TokenInvalid, StatusCodes.Status403Forbidden, "Your OSDU token could not be read", $"The {HeaderName} header holds no token as Microsoft Entra issues one.", requirement));
        }

        var person = new OsduPersonToken(token, claims.Subject, claims.Expires.Value);
        if (person.ExpiredAt(_time.GetUtcNow()))
        {
            return (null, Problem(
                TokenExpired,
                StatusCodes.Status403Forbidden,
                "Your OSDU token expired",
                string.Create(CultureInfo.InvariantCulture, $"Your OSDU token expired at {claims.Expires.Value:yyyy-MM-dd HH:mm:ss} UTC."),
                requirement));
        }

        if (!string.Equals(claims.Subject, account.ExternalObjectId.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return (null, Problem(
                OtherAccount,
                StatusCodes.Status403Forbidden,
                "That OSDU token is not yours",
                $"The OSDU token the browser sent is another Microsoft account's than {account.Username}, who is signed in. Sign out of Microsoft in this browser, then sign in again as {account.Username}.",
                requirement));
        }

        if (requirement.Tenant is { } tenant && Guid.TryParse(tenant, out _) && !string.Equals(claims.Tenant, tenant, StringComparison.OrdinalIgnoreCase))
        {
            return (null, Problem(
                OtherTenant,
                StatusCodes.Status403Forbidden,
                "That OSDU token is from another tenant",
                $"The OSDU token the browser sent was issued by tenant {claims.Tenant ?? "(none named)"}, and this platform's is {tenant}.",
                requirement));
        }

        return (new OsduRightsGrant(person, requirement), null);
    }

    /// <summary>The problem a read made with <paramref name="grant"/> answers when OSDU did not let it through.</summary>
    public static ProblemHttpResult ProblemFor(OsduPersonRefusedException refusal, OsduRightsGrant grant, string said)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        ArgumentNullException.ThrowIfNull(grant);
        return refusal.Refusal switch
        {
            OsduPersonRefusal.Expired => Problem(TokenExpired, StatusCodes.Status403Forbidden, "Your OSDU token expired", said, grant.Requirement),
            OsduPersonRefusal.Refused => Problem(Refused, StatusCodes.Status403Forbidden, "OSDU refused your token", said, grant.Requirement),
            _ => Problem(Forbidden, StatusCodes.Status403Forbidden, "Your OSDU rights do not let you read this", said, grant.Requirement),
        };
    }

    /// <summary>A refusal of a person's read, as a problem the GUI knows by its type.</summary>
    private static ProblemHttpResult Problem(string reason, int status, string title, string detail, OsduRightsRequirement requirement)
        => TypedResults.Problem(
            detail: detail,
            statusCode: status,
            title: title,
            type: ProblemTypePrefix + reason,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [ExtensionName] = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["reason"] = reason,
                    ["scopes"] = requirement.Scopes,
                    ["authority"] = requirement.Authority,
                },
            });

    /// <summary>
    /// The requirement a token endpoint and a scope, as written, make: each resolved with <paramref name="configured"/> ahead of
    /// the control plane's environment, as a read resolves them. The endpoint must be the Entra authority this control plane
    /// signs people in at, for one tenant. <paramref name="what"/> names the connection in what a refusal says.
    /// </summary>
    private async Task<OsduRightsRequirement> RequirementAsync(
        string writtenTokenUrl, string writtenScope, IReadOnlyDictionary<string, string> configured, string what, CancellationToken ct)
    {
        string tokenUrl;
        string scope;
        try
        {
            using (SuppliedReferences.Supply(configured))
            {
                tokenUrl = (await _secrets.ResolveAsync(writtenTokenUrl, ct).ConfigureAwait(false)).Trim();
                scope = (await _secrets.ResolveAsync(writtenScope, ct).ConfigureAwait(false)).Trim();
            }
        }
        catch (Exception ex) when (ex is SqlFlowException or InvalidOperationException or ArgumentException)
        {
            return OsduRightsRequirement.Cannot($"The token endpoint and scope of {what} could not be read: {HeaderRedaction.RedactMessage(ex.Message)}");
        }

        var scopes = scope.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();
        if (scopes.Count == 0)
        {
            return OsduRightsRequirement.Cannot($"The connection of {what} names no scope, so there is no scope to ask a token of your own for.");
        }

        if (!Uri.TryCreate(tokenUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            return OsduRightsRequirement.Cannot($"The token endpoint of {what} is not an https URL, so it is no Microsoft Entra tenant's.");
        }

        // The host people sign in at, whichever tenant the sign-in names.
        var host = new Uri(_entra.ResolveAuthority()).GetLeftPart(UriPartial.Authority);
        if (!string.Equals(url.GetLeftPart(UriPartial.Authority), host, StringComparison.OrdinalIgnoreCase))
        {
            return OsduRightsRequirement.Cannot(
                $"The connection of {what} signs in at {url.Host}, and people sign in to this deployment at {new Uri(host).Host}: a Microsoft sign-in here has no token for that platform.");
        }

        var segments = url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var isTokenPath = segments.Length >= 3
            && string.Equals(segments[1], "oauth2", StringComparison.OrdinalIgnoreCase)
            && string.Equals(segments[^1], "token", StringComparison.OrdinalIgnoreCase);
        if (!isTokenPath || SharedTenants.Contains(segments[0]))
        {
            return OsduRightsRequirement.Cannot(
                $"The token endpoint of {what} is not one tenant's (https://{url.Host}/<tenant>/oauth2/v2.0/token), so it names no tenant to ask a token of your own from.");
        }

        var tenant = segments[0];
        var allowed = _entra.AllowedTenantIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).ToList();
        if (Guid.TryParse(tenant, out _) && allowed.Count > 0 && !allowed.Contains(tenant, StringComparer.OrdinalIgnoreCase))
        {
            return OsduRightsRequirement.Cannot(
                $"The connection of {what} signs in at tenant {tenant}, which is not a tenant this deployment signs people in from ({string.Join(", ", allowed)}).");
        }

        return new OsduRightsRequirement(scopes, _entra.TenantAuthority(tenant), tenant, null);
    }

    /// <summary>The token a <c>Bearer</c> header value carries.</summary>
    private static bool TryBearer(string header, out string token)
    {
        token = string.Empty;
        var value = header.Trim();
        const string scheme = "Bearer ";
        if (!value.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        token = value[scheme.Length..].Trim();
        return token.Length > 0 && !token.Any(char.IsWhiteSpace);
    }

    /// <summary>
    /// The claims of a token as Entra issues one, a JWT, read without checking its signature: what is read here only says
    /// whose the token is, and OSDU, which checks the signature, refuses any token whose claims were not Entra's.
    /// </summary>
    private static (string? Subject, string? Tenant, DateTimeOffset? Expires)? Claims(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3 || parts.Any(p => p.Length == 0))
        {
            return null;
        }

        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            static string? Text(JsonElement root, string name)
                => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
                    ? value.GetString()!.Trim()
                    : null;

            DateTimeOffset? expires = root.TryGetProperty("exp", out var exp) && exp.ValueKind == JsonValueKind.Number && exp.TryGetInt64(out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : null;
            return (Text(root, "oid"), Text(root, "tid"), expires);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            return null;
        }
    }
}
