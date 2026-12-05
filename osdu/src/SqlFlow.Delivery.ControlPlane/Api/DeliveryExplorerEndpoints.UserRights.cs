using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using SqlFlow.Catalog;
using SqlFlow.Delivery.Catalog;

namespace SqlFlow.Delivery.ControlPlane.Api;

/// <summary>
/// The person's grant for a read of OSDU a person asks for (osdu/docs/reference/concepts/user-rights.md): what every
/// endpoint that reads OSDU for a person asks before it runs the read, through a partition's own connection or a flow's.
/// </summary>
public static partial class DeliveryExplorerEndpoints
{
    /// <summary>
    /// The grant the person's read is made with, or the problem it is refused with; neither while reads are not made with
    /// each person's own rights, so the read goes through the connection's own credentials. <c>requirement</c> says what the
    /// read asks of Microsoft Entra: the partition's connection's, or a flow's target's. The check and the catalog are the
    /// request's own services, so every endpoint that reads OSDU for a person asks the same way whatever it is given.
    /// </summary>
    internal static async Task<(OsduRightsGrant? Grant, ProblemHttpResult? Problem)> PersonGrantAsync(
        HttpRequest request, ClaimsPrincipal user, Func<OsduUserRights, CancellationToken, Task<OsduRightsRequirement>> requirement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(requirement);
        var services = request.HttpContext.RequestServices;
        var rights = services.GetRequiredService<OsduUserRights>();
        if (!rights.Enabled)
        {
            return (null, null);
        }

        var catalog = services.GetRequiredService<CatalogDbContext>();
        return await rights.GrantAsync(request, user, catalog, await requirement(rights, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    /// <summary>The grant for a person's read through <paramref name="partition"/>'s own connection, or the problem it is refused with.</summary>
    internal static Task<(OsduRightsGrant? Grant, ProblemHttpResult? Problem)> PartitionGrantAsync(
        HttpRequest request, ClaimsPrincipal user, string partition, IReadOnlyDictionary<string, string> configured, CancellationToken ct)
        => PersonGrantAsync(request, user, (rights, token) => rights.ForPartitionAsync(partition, configured, token), ct);

    /// <summary>The grant for a person's read through <paramref name="flow"/>'s own target, or the problem it is refused with.</summary>
    internal static Task<(OsduRightsGrant? Grant, ProblemHttpResult? Problem)> FlowGrantAsync(
        HttpRequest request, ClaimsPrincipal user, DeliveryConfigStore config, DeliveryEndpoints.FlowContext flow, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(flow);
        return PersonGrantAsync(
            request,
            user,
            async (rights, token) => await rights.ForFlowAsync(
                flow.Flow, (await config.ConfigurationAsync(flow.Pipeline.RepoId, token).ConfigureAwait(false)).For(flow.Flow.Partition), token).ConfigureAwait(false),
            ct);
    }

    /// <summary>Whether <paramref name="problem"/> refuses a person's read over their token or their rights (<see cref="OsduUserRights"/>).</summary>
    internal static bool IsRightsProblem(ProblemHttpResult problem)
        => problem.ProblemDetails.Type?.StartsWith(OsduUserRights.ProblemTypePrefix, StringComparison.Ordinal) == true;
}
