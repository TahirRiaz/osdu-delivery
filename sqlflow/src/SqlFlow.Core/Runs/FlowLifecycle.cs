namespace SqlFlow.Core.Runs;

/// <summary>
/// Which stage of its life a flow document declares itself in (the YAML <c>lifecycle:</c>, valid on every
/// document kind). It decides two things. Which environments take the flow: one repository serves them all, and an
/// environment's sync takes the flows that have reached the lifecycle it asks for and ignores the rest
/// (<see cref="FlowLifecycles.HasReached"/>), so a flow being built never reaches production by being merged. And
/// whether it notifies: only <see cref="Production"/> pipelines generate notification events, so a failing flow under
/// active development never pages its subscribers. Where a flow is taken it runs, schedules and records history the same
/// whatever its lifecycle, so promotion is a one-line YAML change with no behavioral surprises. The values are in the order
/// a flow reaches them, and the first is what a document that declares nothing is.
/// </summary>
public enum FlowLifecycle
{
    /// <summary>A pipeline under active development (the default when the document declares nothing, so a flow goes no
    /// further than its file says): only a development environment takes it, and it never generates notification
    /// events.</summary>
    Development = 0,

    /// <summary>A pipeline being tested: development and test environments take it, production does not, and it never
    /// generates notification events.</summary>
    Test = 1,

    /// <summary>A live pipeline: every environment takes it, and its failures alert subscribers.</summary>
    Production = 2,
}

/// <summary>
/// The words a <see cref="FlowLifecycle"/> is written with, and its order. One vocabulary for the document key, the
/// setting that says which lifecycle an environment asks for, and the catalog, so none of them reads a word the others
/// do not.
/// </summary>
public static class FlowLifecycles
{
    /// <summary>The words a lifecycle may be written with, as an error lists them.</summary>
    public const string Allowed = "development (or dev), test, production (or prod)";

    /// <summary>Reads a lifecycle from its word, long or short, ignoring case and the space around it. False, with
    /// <paramref name="lifecycle"/> left at development, for anything else, a blank value included: what a missing value
    /// means is the caller's to say.</summary>
    public static bool TryParse(string? value, out FlowLifecycle lifecycle)
    {
        (var known, lifecycle) = value?.Trim().ToLowerInvariant() switch
        {
            "development" or "dev" => (true, FlowLifecycle.Development),
            "test" => (true, FlowLifecycle.Test),
            "production" or "prod" => (true, FlowLifecycle.Production),
            _ => (false, FlowLifecycle.Development),
        };
        return known;
    }

    /// <summary>The lifecycle's word, in full: <c>development</c>, <c>test</c> or <c>production</c>.</summary>
    public static string Name(FlowLifecycle lifecycle) => lifecycle switch
    {
        FlowLifecycle.Production => "production",
        FlowLifecycle.Test => "test",
        _ => "development",
    };

    /// <summary>Whether a flow of <paramref name="lifecycle"/> has come as far as <paramref name="required"/>, in the order
    /// development, test, production: what an environment that asks for <paramref name="required"/> takes.</summary>
    public static bool HasReached(this FlowLifecycle lifecycle, FlowLifecycle required) => lifecycle >= required;
}
