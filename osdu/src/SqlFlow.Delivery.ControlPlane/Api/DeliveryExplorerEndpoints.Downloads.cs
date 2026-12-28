using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using SqlFlow.ControlPlane.Api;
using SqlFlow.Delivery.Catalog;
using SqlFlow.Delivery.Engine.Assertions;
using SqlFlow.Delivery.Engine.Operations;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Engine.Search;
using SqlFlow.Delivery.Identity;
using SqlFlow.Delivery.Model;

namespace SqlFlow.Delivery.ControlPlane.Api;

/// <summary>
/// What the explorer downloads of a record (osdu/docs/reference/concepts/explorer-downloads.md): the file
/// of a dataset record, by a link the browser opens itself, and the curves the Wellbore DDMS holds for one version of a
/// record, as a Parquet file sent through here, since the DDMS answers only to a token the browser has none of. Both are
/// read as every read of the explorer is, and the log says who was given what, by record id; never the link, which reads
/// the file for whoever holds it.
/// </summary>
public static partial class DeliveryExplorerEndpoints
{
    private static void MapDownloadEndpoints(RouteGroupBuilder delivery)
    {
        delivery.MapPost("/explorer/file", FileAsync).WithName("LinkDeliveryOsduFile");
        delivery.MapGet("/explorer/curves", CurvesAsync).WithName("DownloadDeliveryOsduCurves");
    }

    /// <summary>A link that downloads the file of one dataset record from where OSDU keeps it, for a few minutes.</summary>
    private static async Task<Results<ContentHttpResult, ProblemHttpResult>> FileAsync(
        DeliveryReadRequest? body, [FromQuery] string? partition, IPartitionRegistry partitions, DeliveryConfigStore config, DirectOperations direct,
        ILoggerFactory loggers, HttpContext http, ClaimsPrincipal user, CancellationToken ct)
    {
        if (DeliveryEndpoints.TargetProblem(body, out var asked, anyStorageId: true) is { } invalid)
        {
            return invalid;
        }

        var id = TargetId.WithoutVersion(asked);
        if (!FileDownloads.IsFile(id))
        {
            return DeliveryEndpoints.Invalid($"{id} is not a dataset of one file (dataset--File), which is what OSDU links to.");
        }

        http.Response.Headers.CacheControl = "no-store";
        var answered = await ExploreAsync(
            ExploreOperation.FileAction, new Dictionary<string, string>(StringComparer.Ordinal) { ["targetId"] = id },
            partition, partitions, config, direct, loggers, http.Request, user, ct).ConfigureAwait(false);
        if (answered.Result is ContentHttpResult)
        {
            LogFileLinked(loggers.CreateLogger(DirectOperationRunner.LogCategory), RequestActor.Label(user), id);
        }

        return answered;
    }

    /// <summary>
    /// The curves of one version of a record as a Parquet file. The file is made whole before the answer starts (in memory,
    /// and past a threshold in a temporary file), so a read OSDU refuses halfway is a problem that says so and never a file
    /// that ends early.
    /// </summary>
    private static async Task<Results<PushStreamHttpResult, ProblemHttpResult>> CurvesAsync(
        [FromQuery] string? targetId, [FromQuery] long? version, [FromQuery] string? partition, IPartitionRegistry partitions, DeliveryConfigStore config,
        DirectOperations direct, ILoggerFactory loggers, HttpContext http, ClaimsPrincipal user, CancellationToken ct)
    {
        if (DeliveryEndpoints.TargetProblem(new DeliveryReadRequest(targetId, version), out var asked, anyStorageId: true) is { } invalid)
        {
            return invalid;
        }

        var id = TargetId.WithoutVersion(asked);
        if (ExplorerCurves.CollectionOf(id) is null)
        {
            return DeliveryEndpoints.Invalid(ExplorerCurves.NoCurves(id));
        }

        if (version is not { } read)
        {
            return DeliveryEndpoints.Invalid("Name the version of the record whose curves to download.");
        }

        http.Response.Headers.CacheControl = "no-store";
        var file = new FileBufferingWriteStream();
        http.Response.RegisterForDisposeAsync(file);
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal) { ["targetId"] = id };
        DeliveryEndpoints.WithVersion(arguments, new DeliveryReadRequest(id, read));
        var answered = await ExploreAsync(
            ExploreOperation.CurvesAction, arguments, partition, partitions, config, direct, loggers, http.Request, user, ct, file).ConfigureAwait(false);
        if (answered.Result is ProblemHttpResult problem)
        {
            return problem;
        }

        LogCurvesDownloaded(loggers.CreateLogger(DirectOperationRunner.LogCategory), RequestActor.Label(user), read, id, file.Length);
        return TypedResults.Stream(sent => file.DrainBufferAsync(sent, ct), WellboreBulk.ParquetMediaType, CurvesFileName(id, read));
    }

    /// <summary>The name the curves of <paramref name="version"/> of <paramref name="id"/> are saved under: the record's type and own segment, and the version.</summary>
    internal static string CurvesFileName(string id, long version)
    {
        ArgumentNullException.ThrowIfNull(id);
        var parts = id.Split(':', 3);
        var type = parts[1][(parts[1].LastIndexOf("--", StringComparison.Ordinal) is >= 0 and var at ? at + 2 : 0)..];
        var own = string.Concat(parts[2].Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));
        return string.Create(CultureInfo.InvariantCulture, $"{type}-{own}-{version}.parquet");
    }

    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "{Actor} was given a link to the file of {TargetId}.")]
    private static partial void LogFileLinked(ILogger logger, string actor, string targetId);

    [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "{Actor} downloaded the curves of version {Version} of {TargetId}, {Bytes} bytes.")]
    private static partial void LogCurvesDownloaded(ILogger logger, string actor, long version, string targetId, long bytes);
}
