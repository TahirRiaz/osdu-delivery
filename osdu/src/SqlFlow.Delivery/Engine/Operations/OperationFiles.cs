using System.Runtime.CompilerServices;
using SqlFlow.Core.Compute;

namespace SqlFlow.Delivery.Engine.Operations;

/// <summary>
/// Where an operation writes a file its answer is about, carried beside its payload rather than in it: the control plane
/// attaches the stream a download is sent from to the payload of a read it runs in its own process, and the operation
/// writes the file there and answers with what it wrote. An operation answers in JSON, which a file has no place in. The
/// stream stays its owner's to dispose, and the attachment lives as long as the payload does.
/// </summary>
public static class OperationFiles
{
    private static readonly ConditionalWeakTable<ComputeTaskPayload, Stream> Files = new();

    /// <summary>Has the file <paramref name="payload"/>'s operation makes written to <paramref name="file"/>; answers the payload.</summary>
    public static ComputeTaskPayload For(ComputeTaskPayload payload, Stream file)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(file);
        Files.AddOrUpdate(payload, file);
        return payload;
    }

    /// <summary>Where <paramref name="payload"/>'s operation writes its file; null when whoever asked takes none.</summary>
    public static Stream? Of(ComputeTaskPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return Files.TryGetValue(payload, out var file) ? file : null;
    }
}
