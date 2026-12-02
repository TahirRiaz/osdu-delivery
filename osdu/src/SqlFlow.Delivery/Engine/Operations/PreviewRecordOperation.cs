using System.Text.Json;
using SqlFlow.Core;
using SqlFlow.Core.Compute;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Preview;
using SqlFlow.Delivery.Model;

namespace SqlFlow.Delivery.Engine.Operations;

/// <summary>
/// <c>delivery-preview</c>: one record of the flow rendered as a delivery would render it, and nothing sent
/// (<see cref="RecordPreviewer"/>), for the flow's Preview tab and a record page's comparison with what OSDU holds. The
/// operation reads the ingestion tables with the flow's own connection reference, renders with the pinned template and the
/// partition's cache, and asks the platform's search only what the mapping's searches ask a run. The payload names the row by
/// <c>key</c> (a delivery key, an OSDU id the ledger holds, a source key or a JSON array of the key's parts), or names none
/// for the scope's first renderable row; <c>values</c> are the flow parameter values the scope is read with; and
/// <c>schemaCheck</c> <c>true</c> holds the document to the partition's Schema service as well. A page over the working copy
/// of a mapping an editor holds sends its text as <c>workingCopy</c> (a <see cref="LongArgument"/>) with the mapping it stands
/// in for as <c>workingCopyReference</c>, and the record renders with that text in place of the synced file
/// (<see cref="MappingWorkingCopy"/>). Nothing is written: not the ledger, not the work location, not OSDU.
/// </summary>
public sealed class PreviewRecordOperation : DeliveryOperation
{
    public const string OperationName = "delivery-preview";

    /// <summary>The argument asking for the document to be held to the partition's Schema service.</summary>
    public const string SchemaCheckArgument = "schemaCheck";

    /// <summary>The long argument carrying the text of a mapping's working copy (<see cref="MappingWorkingCopy.Yaml"/>).</summary>
    public const string WorkingCopyArgument = "workingCopy";

    /// <summary>The argument naming the mapping the working copy stands in for (<see cref="MappingWorkingCopy.Reference"/>).</summary>
    public const string WorkingCopyReferenceArgument = "workingCopyReference";

    /// <summary>The most characters the answer carries, so one outsized record cannot swamp the page that asked for it.</summary>
    public const int MaxResultChars = 7_000_000;

    public PreviewRecordOperation(EngineContext context)
        : base(context)
    {
    }

    public override string Name => OperationName;

    public override string CorrelationOperation => "preview";

    protected override async Task<object> RunAsync(EngineContext context, FlowDefinition flow, ComputeTaskPayload payload, CancellationToken ct)
    {
        using var runtime = await FlowRuntime.CreateAsync(
            flow.Interface is null ? context : context.ForInterface(flow.Interface), flow, Values(payload), WorkingCopy(payload), ct).ConfigureAwait(false);
        var schemaCheck = string.Equals(payload.Argument(SchemaCheckArgument), "true", StringComparison.Ordinal);
        var preview = await new RecordPreviewer(runtime).PreviewAsync(payload.Argument("key"), schemaCheck, ct).ConfigureAwait(false);

        // Measured as the answer is written, escapes and all, so what fits here is what the page is sent.
        return RecordPreviewer.Fit(preview, MaxResultChars, p => JsonSerializer.Serialize(p, JsonOptions).Length);
    }

    /// <summary>Puts a working copy into an operation's <paramref name="arguments"/>, as <see cref="WorkingCopy"/> reads it back.</summary>
    public static void PutWorkingCopy(IDictionary<string, string> arguments, MappingWorkingCopy workingCopy)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(workingCopy);
        arguments[WorkingCopyReferenceArgument] = workingCopy.Reference;
        LongArgument.Put(arguments, WorkingCopyArgument, workingCopy.Yaml);
    }

    /// <summary>
    /// The working copy the payload carries, or null when it carries none; one whose reference or text is missing or wrong is
    /// refused rather than rendering the synced mapping in its place.
    /// </summary>
    internal static MappingWorkingCopy? WorkingCopy(ComputeTaskPayload payload)
    {
        var reference = payload.Argument(WorkingCopyReferenceArgument);
        var yaml = LongArgument.Read(payload, WorkingCopyArgument);
        if (reference is null && yaml is null)
        {
            return null;
        }

        return MappingWorkingCopy.Problem(reference, yaml, LongArgument.MaxLength) is { } problem
            ? throw new SqlFlowException($"The '{OperationName}' operation's working copy cannot be read: {problem}")
            : new MappingWorkingCopy(reference!.Trim(), yaml!);
    }
}
