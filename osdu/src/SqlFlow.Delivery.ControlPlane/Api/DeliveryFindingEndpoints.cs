using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SqlFlow.Catalog;
using SqlFlow.Delivery.Catalog;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;

namespace SqlFlow.Delivery.ControlPlane.Api;

/// <summary>
/// One issue the last checks of a flow's records found (osdu/docs/reference/concepts/record-lifecycle.md, Findings), whether
/// or not it held them: its id, what found it (<c>invalid</c>, a rule of the schema; <c>assertion</c>, an assertion of the
/// mapping), the property every record of it shares, the rule broken or the assertion failed, what is wrong with every part
/// that names a record replaced, how many records it was found on and when it was first and last found, its most recently
/// found record as an example with what is wrong as that record says it, its shape (<c>set</c> or <c>rows</c>) and the values
/// the example names, and <c>Shared</c>, what is wrong as the records looked at say it.
/// </summary>
public sealed record DeliveryFindingDto(
    string Finding, string Kind, string Property, string Rule, string Pattern, long Records, DateTime FirstFoundUtc, DateTime LastFoundUtc,
    DeliveryRecordDto? Example, string? ExampleMessage, string Shape, IReadOnlyList<string> Values, string Shared);

/// <summary>
/// Records delivered under their mapping's restricted access because the same values are missing: what is missing as a
/// Records listing narrows to it (<c>Missing</c>, its <c>missing</c> filter), how many records, and one of them, whose
/// <c>IncompleteMissing</c> says what is missing.
/// </summary>
public sealed record DeliveryRestrictedGroupDto(string Missing, long Records, DeliveryRecordDto Example);

/// <summary>
/// What the last checks of a flow's records found wrong with them, whatever state the records are in: the issues, the most
/// records first, how many there are and how many records they were found on, how many records checked before the ledger
/// kept findings are still to be read, and the records restricted until complete grouped by what is missing.
/// </summary>
public sealed record DeliveryFindingListDto(
    IReadOnlyList<DeliveryFindingDto> Findings, long TotalFindings, long TotalRecords, long Unsorted,
    IReadOnlyList<DeliveryRestrictedGroupDto> Restricted, long TotalRestricted);

/// <summary>A record an issue was found on, looked at closely: what is wrong as it says it, and the values that names.</summary>
public sealed record DeliveryFindingSampleDto(DeliveryRecordDto Record, string Message, IReadOnlyList<string> Values);

/// <summary>
/// One issue of a flow's findings with samples spread evenly across its records (the most recently found, the one found
/// longest ago and the ones between), which are what tell its shape: <c>Shape</c> and <c>Shared</c> here are the samples' word.
/// </summary>
public sealed record DeliveryFindingDetailDto(DeliveryFindingDto Finding, IReadOnlyList<DeliveryFindingSampleDto> Samples);

/// <summary>
/// The findings of a flow: what the last check of each record's document found wrong with it, whether or not that held the
/// record, grouped by the issue each finding names, so the records a delivery sent with a value their schema does not accept,
/// or failing an assertion of their mapping that does not hold them, are listed beside the records it blocked. Every count is
/// the ledger's, read through the findings' issue index.
/// </summary>
public static class DeliveryFindingEndpoints
{
    /// <summary>The issues a listing names unless asked for fewer.</summary>
    private const int DefaultFindings = 100;

    /// <summary>The samples an issue names unless asked for another number.</summary>
    private const int DefaultSamples = 5;

    public static void MapReads(RouteGroupBuilder delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        delivery.MapGet("/flows/{pipelineId:guid}/findings", ListFindingsAsync).WithName("ListDeliveryFindings");
        delivery.MapGet("/flows/{pipelineId:guid}/findings/{finding}", GetFindingAsync).WithName("GetDeliveryFinding");
    }

    /// <summary>The findings of one interface's ledger, the most records first, at most <paramref name="max"/> issues.</summary>
    private static async Task<Results<Ok<DeliveryFindingListDto>, ProblemHttpResult>> ListFindingsAsync(
        Guid pipelineId, int? max, [FromQuery(Name = "interface")] string? interfaceName, [FromQuery] string? partition,
        CatalogDbContext db, DeliveryDocumentLoader documents, IPartitionRegistry partitions, ILedger ledger, CancellationToken ct)
    {
        var (flow, unresolved) = await DeliveryEndpoints.ResolveKeptAsync(db, documents, partitions, ledger, pipelineId, interfaceName, partition, ct).ConfigureAwait(false);
        if (flow is null)
        {
            return unresolved!;
        }

        var listing = await ledger.ListFindingsAsync(flow.FlowId, Math.Clamp(max ?? DefaultFindings, 1, OsduLedger.MaxFindings), ct).ConfigureAwait(false);
        return TypedResults.Ok(new DeliveryFindingListDto(
            listing.Findings.Select(ToDto).ToList(),
            listing.TotalFindings,
            listing.TotalRecords,
            listing.Unsorted,
            listing.Restricted.Select(g => new DeliveryRestrictedGroupDto(ProblemSignature.Format(g.Missing), g.Records, DeliveryEndpoints.ToDto(g.Example))).ToList(),
            listing.TotalRestricted));
    }

    /// <summary>One issue of one interface's findings, with samples spread across its records.</summary>
    private static async Task<Results<Ok<DeliveryFindingDetailDto>, ProblemHttpResult>> GetFindingAsync(
        Guid pipelineId, string finding, int? samples, [FromQuery(Name = "interface")] string? interfaceName, [FromQuery] string? partition,
        CatalogDbContext db, DeliveryDocumentLoader documents, IPartitionRegistry partitions, ILedger ledger, CancellationToken ct)
    {
        if (!ProblemSignature.TryParse(finding.Trim().ToLowerInvariant(), out var hash))
        {
            return TypedResults.Problem(
                detail: $"'{finding}' is not an issue of the flow's findings: it is the {ProblemSignature.TextLength} characters the flow's findings listing gives it.",
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid request");
        }

        var (flow, unresolved) = await DeliveryEndpoints.ResolveKeptAsync(db, documents, partitions, ledger, pipelineId, interfaceName, partition, ct).ConfigureAwait(false);
        if (flow is null)
        {
            return unresolved!;
        }

        var group = await ledger.GetFindingAsync(flow.FlowId, hash, ct).ConfigureAwait(false);
        if (group is null)
        {
            return TypedResults.Problem(
                detail: $"No record of {flow.Flow.Label} was last found with issue {finding}: the records it was found on were checked again since, and found otherwise.",
                statusCode: StatusCodes.Status404NotFound,
                title: "Not found");
        }

        var sampled = await ledger.ListFindingSamplesAsync(flow.FlowId, hash, Math.Clamp(samples ?? DefaultSamples, 1, OsduLedger.MaxFindingSamples), ct).ConfigureAwait(false);
        return TypedResults.Ok(new DeliveryFindingDetailDto(
            ToDto(group.Sampled(sampled)),
            sampled.Select(s => new DeliveryFindingSampleDto(DeliveryEndpoints.ToDto(s.Record), s.Message, ProblemSignature.Values(s.Message))).ToList()));
    }

    private static DeliveryFindingDto ToDto(FindingGroup group) => new(
        ProblemSignature.Format(group.Finding), group.Kind, group.Property, group.Rule, group.Pattern, group.Records, group.FirstFoundUtc, group.LastFoundUtc,
        group.Example is { } example ? DeliveryEndpoints.ToDto(example) : null, group.ExampleMessage,
        group.Shape == ProblemShape.Rows ? "rows" : "set", group.Values, group.Shared);
}
