using SqlFlow.Catalog;
using SqlFlow.Core;
using SqlFlow.Core.Runs;
using SqlFlow.Lineage.Collection;
using SqlFlow.Yaml;
using Xunit;

namespace SqlFlow.Tests;

/// <summary>
/// The <c>lifecycle:</c> document contract, shared by every flow kind: absent or blank is development, so
/// a flow goes no further than its file says, <c>development</c> and <c>test</c> keep the flow from notifying anyone,
/// the short forms <c>dev</c> and <c>prod</c> and any casing are read, and anything else fails the load with the allowed
/// values named. Parsing is asserted per representative kind (the same helper serves them all), and the catalog
/// projection is asserted to carry the value onto the pipeline row, where notification detection reads it. The order the
/// lifecycles are reached in, which decides what an environment takes, is asserted pair by pair.
/// </summary>
public sealed class FlowLifecycleTests
{
    private const string MinimalFileFlow = """
        name: orders
        source:
          type: csv
          location: ./data
        target:
          connection: Server=trg;Database=pre;Integrated Security=True
          schema: pre
          table: Orders
        """;

    private const string MinimalIngestionFlow = """
        flowType: ing
        name: ext-orders
        source:
          connection: Server=src;Database=d;Integrated Security=True
          object: dbo.Orders
        target:
          connection: Server=trg;Database=pre;Integrated Security=True
          object: dbo.Orders
        """;

    [Fact]
    public void FileFlow_DefaultsToDevelopment()
    {
        var flow = new YamlFlowLoader().Parse(MinimalFileFlow);
        Assert.Equal(FlowLifecycle.Development, flow.Lifecycle);
    }

    [Fact]
    public void FileFlow_ParsesProduction()
    {
        var flow = new YamlFlowLoader().Parse(MinimalFileFlow + "\nlifecycle: production\n");
        Assert.Equal(FlowLifecycle.Production, flow.Lifecycle);
    }

    [Fact]
    public void FileFlow_IsCaseInsensitive_AndTrims()
    {
        var flow = new YamlFlowLoader().Parse(MinimalFileFlow + "\nlifecycle: '  Production '\n");
        Assert.Equal(FlowLifecycle.Production, flow.Lifecycle);
    }

    [Fact]
    public void FileFlow_BlankMeansDevelopment()
    {
        var flow = new YamlFlowLoader().Parse(MinimalFileFlow + "\nlifecycle: ''\n");
        Assert.Equal(FlowLifecycle.Development, flow.Lifecycle);
    }

    [Fact]
    public void FileFlow_RejectsUnknownValue_NamingTheAllowedOnes()
    {
        var ex = Assert.Throws<FlowValidationException>(
            () => new YamlFlowLoader().Parse(MinimalFileFlow + "\nlifecycle: staging\n"));
        Assert.Contains("'lifecycle' has unknown value 'staging'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Allowed: development (or dev), test, production (or prod).", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("dev", FlowLifecycle.Development)]
    [InlineData("Development", FlowLifecycle.Development)]
    [InlineData("test", FlowLifecycle.Test)]
    [InlineData("TEST", FlowLifecycle.Test)]
    [InlineData("prod", FlowLifecycle.Production)]
    [InlineData("production", FlowLifecycle.Production)]
    public void EveryWord_LongOrShort_IsRead_AndStoredInFull(string written, FlowLifecycle expected)
    {
        var flow = new YamlFlowLoader().Parse(MinimalFileFlow + $"\nlifecycle: {written}\n");

        Assert.Equal(expected, flow.Lifecycle);
        Assert.Equal(expected.ToString().ToLowerInvariant(), PipelineLifecycles.From(flow.Lifecycle));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("staging")]
    [InlineData("1")]
    public void AnythingElse_IsNoLifecycle(string? written)
    {
        Assert.False(FlowLifecycles.TryParse(written, out var lifecycle));
        Assert.Equal(FlowLifecycle.Development, lifecycle);
    }

    [Fact]
    public void AValueNobodySet_IsDevelopment_WhereverItIsHeld()
    {
        // Every model and row a flow passes through starts from the same answer, so none of them can promote one.
        Assert.Equal(FlowLifecycle.Development, default);
        Assert.Equal(PipelineLifecycles.Development, new CatalogPipeline().Lifecycle);
        Assert.Equal(FlowLifecycle.Development, new DocumentFlowHeader("orders", "file", null, null, "trg", null).Lifecycle);
    }

    [Theory]
    [InlineData(FlowLifecycle.Development, FlowLifecycle.Development, true)]
    [InlineData(FlowLifecycle.Development, FlowLifecycle.Test, false)]
    [InlineData(FlowLifecycle.Development, FlowLifecycle.Production, false)]
    [InlineData(FlowLifecycle.Test, FlowLifecycle.Development, true)]
    [InlineData(FlowLifecycle.Test, FlowLifecycle.Test, true)]
    [InlineData(FlowLifecycle.Test, FlowLifecycle.Production, false)]
    [InlineData(FlowLifecycle.Production, FlowLifecycle.Development, true)]
    [InlineData(FlowLifecycle.Production, FlowLifecycle.Test, true)]
    [InlineData(FlowLifecycle.Production, FlowLifecycle.Production, true)]
    public void AFlow_HasReachedWhatItsEnvironmentAsksFor_InOrder(FlowLifecycle flow, FlowLifecycle required, bool reached)
        => Assert.Equal(reached, flow.HasReached(required));

    [Fact]
    public void IngestionFlow_DefaultsToDevelopment_AndParsesProduction()
    {
        var loader = new YamlIngestionFlowLoader();
        Assert.Equal(FlowLifecycle.Development, loader.Parse(MinimalIngestionFlow).Flow.Lifecycle);
        Assert.Equal(
            FlowLifecycle.Production,
            loader.Parse(MinimalIngestionFlow + "\nlifecycle: production\n").Flow.Lifecycle);
    }

    [Fact]
    public void BatchFlow_ParsesProduction()
    {
        var doc = new YamlBatchFlowLoader().Parse("""
            flowType: batch
            name: nightly
            lifecycle: production
            members:
              include:
                - "*.flow.yaml"
            """);
        Assert.Equal(FlowLifecycle.Production, doc.Flow.Lifecycle);
    }

    [Theory]
    [InlineData("""
        flowType: api
        name: early
        source:
          transport: http
          baseUrl: https://api.example.com
          request:
            path: /orders
        landing:
          target: ./landing
          pathTemplate: orders.json
        """)]
    [InlineData("""
        flowType: cpy
        name: early
        source: { location: ./in }
        target: { location: ./out }
        """)]
    [InlineData("""
        flowType: sftp
        name: early
        direction: download
        server: { host: sftp.example.com, username: loader, passwordRef: "${env:SFTP_PASSWORD}" }
        remotePath: /out
        local: ./in
        """)]
    public void AcquisitionFlow_DeclaresItLikeEveryOther(string yaml)
    {
        // These kinds hold no lifecycle in their own model: the envelope reads it, and the header every catalog consumer
        // goes by carries it, so a production environment ignores one being built like any other.
        var loader = YamlDocumentLoader.CreateDefault();

        Assert.Equal(FlowLifecycle.Development, Assert.Single(FlowDocumentHeaders.Project(loader.Parse(yaml))).Lifecycle);
        Assert.Equal(FlowLifecycle.Production, Assert.Single(FlowDocumentHeaders.Project(loader.Parse(yaml + "\nlifecycle: prod\n"))).Lifecycle);
        var ex = Assert.Throws<FlowValidationException>(() => loader.Parse(yaml + "\nlifecycle: staging\n"));
        Assert.Contains("'lifecycle' has unknown value 'staging'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CatalogProjection_CarriesLifecycleOntoThePipelineRow()
    {
        var repoId = Guid.NewGuid();
        var production = CatalogProjection.Pipeline(
            repoId, "orders", "file", null, "orders.flow.yaml", null, "trg", "hash", "yaml", "{}",
            new DateTime(2026, 7, 11, 0, 0, 0, DateTimeKind.Utc),
            lifecycle: FlowLifecycle.Production);
        var development = CatalogProjection.Pipeline(
            repoId, "orders-dev", "file", null, "orders-dev.flow.yaml", null, "trg", "hash", "yaml", "{}",
            new DateTime(2026, 7, 11, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal(PipelineLifecycles.Production, production.Lifecycle);
        Assert.Equal(PipelineLifecycles.Development, development.Lifecycle);
    }
}
