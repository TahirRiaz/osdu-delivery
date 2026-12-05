using System.Runtime.CompilerServices;
using SqlFlow.Core.Compute;
using SqlFlow.Delivery.Http;

namespace SqlFlow.Delivery.Engine.Operations;

/// <summary>
/// The person a read is made for, carried beside its payload rather than in it (osdu/docs/reference/concepts/user-rights.md):
/// the control plane attaches the person's own OSDU token to the payload of a read it runs in its own process, and the
/// operation reads it back from that same payload. A payload is written to the queue, to logs and to answers, so the token
/// never goes into one; a payload with nothing attached (every run, every queued task, every operator action) reads
/// through its connection's own credentials. The attachment lives as long as the payload does, and no longer.
/// </summary>
public static class OsduPersonReads
{
    private static readonly ConditionalWeakTable<ComputeTaskPayload, OsduPersonToken> People = new();

    /// <summary>Has <paramref name="payload"/>'s read made with <paramref name="person"/>'s own token; answers the payload.</summary>
    public static ComputeTaskPayload For(ComputeTaskPayload payload, OsduPersonToken person)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(person);
        People.AddOrUpdate(payload, person);
        return payload;
    }

    /// <summary>The person <paramref name="payload"/>'s read is made for; null for a read through the connection's own credentials.</summary>
    public static OsduPersonToken? Of(ComputeTaskPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return People.TryGetValue(payload, out var person) ? person : null;
    }
}
