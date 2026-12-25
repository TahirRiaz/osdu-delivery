using SqlFlow.Core.Runs;

namespace SqlFlow.Catalog;

/// <summary>
/// Which of a repository's flows a sync takes, by the lifecycle they declare (the YAML <c>lifecycle:</c>). One repository
/// serves the development, test and production environments, each a catalog of its own; the environment asks for a
/// lifecycle, and its syncs ignore the flows that have not reached it. A caller that knows no environment passes no gate,
/// and the sync keeps to what the repository's row recorded (<see cref="CatalogRepo.RequiredLifecycle"/>).
/// </summary>
/// <param name="Required">The lifecycle a flow has to have reached; development takes every flow.</param>
/// <param name="Doubt">Why every flow is taken without the environment having asked for it: a sentence a sync that takes a
/// flow below production repeats in its warnings. Null when the environment's lifecycle is known, or there is none.</param>
public sealed record LifecycleGate(FlowLifecycle Required, string? Doubt = null)
{
    /// <summary>Takes every flow, whatever its lifecycle.</summary>
    public static LifecycleGate Everything { get; } = new(FlowLifecycle.Development);

    /// <summary>The gate a repository's row recorded (<see cref="CatalogRepo.RequiredLifecycle"/>).</summary>
    internal static LifecycleGate FromRecorded(string? requiredLifecycle)
        => FlowLifecycles.TryParse(requiredLifecycle, out var required) ? new LifecycleGate(required) : Everything;

    /// <summary>The gate as the repository's row records it: null when it takes every flow.</summary>
    internal string? Recorded => Required == FlowLifecycle.Development ? null : PipelineLifecycles.From(Required);
}
