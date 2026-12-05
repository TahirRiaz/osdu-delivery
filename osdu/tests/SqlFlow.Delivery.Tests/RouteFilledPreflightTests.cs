using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Worker;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Templates;
using SqlFlow.Delivery.Validation;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// What a flow's route fills when it sends a record is not asked of its mapping (osdu/docs/reference/concepts/preflight.md):
/// a dataset's <c>DatasetProperties</c>, which the Dataset service registration points at the staged files, on the dataset
/// route and for a workflow's dataset anchor. Without a flow, or on a route that fills nothing there, the template's rule
/// stands.
/// </summary>
public sealed class RouteFilledPreflightTests
{
    private const string FileGenericKind = "osdu:wks:dataset--File.Generic:1.0.0";
    private const string Missing = "requires osdu.data.DatasetProperties, which the mapping does not fill";

    /// <summary>File.Generic 1.0.0 as the Open Group publishes it: it requires <c>data.DatasetProperties</c>.</summary>
    private static readonly SchemaSnapshot Schema = LoadSchema();

    private static SchemaSnapshot LoadSchema()
    {
        var file = Path.Combine(Samples.FixtureTemplateFiles, "osdu_wks_dataset--File.Generic_1.0.0.json");
        return TemplateSources.FromBundledJson(File.ReadAllText(file), FileGenericKind, DateTimeOffset.UnixEpoch, file);
    }

    /// <summary>A mapping of the files a source keeps, naming each, and filling nothing under <c>DatasetProperties</c>.</summary>
    private static MappingDefinition Mapping(string extra = "") => new DeliveryDocumentLoader().ParseMapping(($$"""
        documentType: mapping
        name: FileGeneric
        version: 1.0.0
        template:
          kind: {{FileGenericKind}}
          version: {{Schema.Version}}
        dataset:
          system: files
          key: [file_key]
        parameters:
          dataPartition: { required: true }
        record:
          acl:
            owners: [owners@x]
            viewers: [viewers@x]
          legal:
            legaltags: [tag]
            otherRelevantDataCountries: [US]
          data:
            Name: { $from: file_name }
        {{extra}}
        """).ReplaceLineEndings("\n"), "FileGeneric@1.0.0.yaml");

    private static FlowDefinition Flow(string target, string payloads = "") => new DeliveryDocumentLoader().ParseFlow(($$"""
        flowType: delivery
        name: files
        source:
          connection: ${env:ESTATE_DB}
          work: ../.work/files
          record: { object: Estate.ing.File, key: [file_key] }
        {{payloads}}
        render:
          mapping: FileGeneric@1.0.0
        target:
          endpoint: ${env:OSDU_URL}
          headers:
            data-partition-id: dev
        {{target}}
        """).ReplaceLineEndings("\n"), "files.yaml");

    private const string Files = """
          payloads:
            files: { root: ../data/files, locationColumn: file_folder, hashColumn: file_hash }
        """;

    private static string Workflow(string anchor) => $$"""
          protocol: workflow
          workflow:
            {{anchor}}
            stages:
              - workflow: csv_ingestion
                context:
                  id: "{record:id}"
                  dataPartitionId: "{partition}"
        """;

    private static IReadOnlyList<ValidationIssue> Errors(MappingDefinition mapping, IReadOnlySet<string>? routeFilled)
        => Preflight.Check(mapping, Schema, TestSchema.References(), TestSchema.Context("FileGeneric@1.0.0") with { SchemaSnapshotVersion = Schema.Version }, null, null, routeFilled)
            .Where(i => i.Severity == IssueSeverity.Error)
            .ToList();

    [Fact]
    public void A_dataset_mapping_need_not_fill_the_dataset_properties_the_dataset_route_fills()
    {
        var flow = Flow("  protocol: dataset", Files);

        Assert.Contains("data.DatasetProperties", RouteFilledPaths.Of(flow));
        Assert.Empty(Errors(Mapping(), RouteFilledPaths.Of(flow)));
    }

    [Fact]
    public void A_workflow_anchored_on_a_dataset_fills_its_dataset_properties_and_one_anchored_on_storage_does_not()
    {
        // Declaring files anchors the workflow on a dataset unless it says otherwise.
        var dataset = Flow(Workflow(string.Empty), Files);
        Assert.Equal(WorkflowAnchor.Dataset, dataset.Target.Workflow!.Anchor);
        Assert.Contains("data.DatasetProperties", RouteFilledPaths.Of(dataset));
        Assert.Empty(Errors(Mapping(), RouteFilledPaths.Of(dataset)));

        var storage = Flow(Workflow("anchor: storage"));
        Assert.Equal(WorkflowAnchor.Storage, storage.Target.Workflow!.Anchor);
        Assert.DoesNotContain("data.DatasetProperties", RouteFilledPaths.Of(storage));
        Assert.Contains(Errors(Mapping(), RouteFilledPaths.Of(storage)), i => i.Message.Contains(Missing, StringComparison.Ordinal));
    }

    [Fact]
    public void A_route_that_fills_nothing_there_and_a_check_without_a_flow_hold_the_mapping_to_the_template()
    {
        var storage = Flow("  protocol: storage");
        Assert.DoesNotContain("data.DatasetProperties", RouteFilledPaths.Of(storage));
        Assert.Contains(Errors(Mapping(), RouteFilledPaths.Of(storage)), i => i.Message.Contains(Missing, StringComparison.Ordinal));

        // The file route registers a record's files as datasets of their own and names them; it fills no dataset's properties.
        var file = Flow("  protocol: file", Files);
        Assert.DoesNotContain("data.DatasetProperties", RouteFilledPaths.Of(file));
        Assert.Contains(Errors(Mapping(), RouteFilledPaths.Of(file)), i => i.Message.Contains(Missing, StringComparison.Ordinal));

        Assert.Contains(Errors(Mapping(), routeFilled: null), i => i.Message.Contains(Missing, StringComparison.Ordinal));
    }

    [Fact]
    public void What_the_route_fills_is_what_the_record_gate_leaves_unjudged()
    {
        foreach (var flow in new[] { Flow("  protocol: dataset", Files), Flow(Workflow(string.Empty), Files), Flow("  protocol: storage") })
        {
            var gate = ValidationGate.RouteFilled(flow, new System.Text.Json.Nodes.JsonObject());
            Assert.Subset(gate.ToHashSet(StringComparer.Ordinal), RouteFilledPaths.Of(flow).ToHashSet(StringComparer.Ordinal));
            Assert.Equal(RouteFilledPaths.Of(flow).Contains("data.DatasetProperties"), gate.Contains("data.DatasetProperties"));
        }

        // The anchor a workflow registers through the Dataset service is not held for the properties that service fills.
        Assert.Contains("data.DatasetProperties", ValidationGate.RouteFilled(Flow(Workflow(string.Empty), Files), new System.Text.Json.Nodes.JsonObject()));
    }

    [Fact]
    public void A_record_the_dataset_route_sends_is_not_held_for_the_dataset_properties_the_route_fills()
    {
        // The render is where a record is held for a required property it rendered empty; on the dataset route the Dataset
        // service registration fills DatasetProperties after it, so the record goes on. Rendered for no route, it is held.
        var context = TestSchema.Context("FileGeneric@1.0.0") with { SchemaSnapshotVersion = Schema.Version };
        var row = new SourceRecord { Row = new SourceRow(new Dictionary<string, object?> { ["file_key"] = "f-1", ["file_name"] = "report.txt" }) };
        const string Empty = "schema-required property data.DatasetProperties rendered empty";

        var routed = new MappingRenderer(Mapping(), Schema, TestSchema.References(), context, routeFilled: RouteFilledPaths.Of(Flow("  protocol: dataset", Files))).Render(row);
        Assert.False(routed.IsHeld, string.Join("; ", routed.Holds));
        Assert.Equal("report.txt", routed.Document["data"]!["Name"]!.GetValue<string>());
        Assert.Null(routed.Document["data"]!["DatasetProperties"]);

        var unrouted = new MappingRenderer(Mapping(), Schema, TestSchema.References(), context).Render(row);
        Assert.Contains(unrouted.Holds, h => h.Contains(Empty, StringComparison.Ordinal));

        var storage = new MappingRenderer(Mapping(), Schema, TestSchema.References(), context, routeFilled: RouteFilledPaths.Of(Flow("  protocol: storage"))).Render(row);
        Assert.Contains(storage.Holds, h => h.Contains(Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void A_mapping_that_fills_the_dataset_properties_itself_is_still_judged_on_what_it_writes()
    {
        // The route fills the property, so the mapping may leave it out; what the mapping does write there is still checked
        // against the template, as every node is.
        var flow = Flow("  protocol: dataset", Files);
        var bad = Mapping("    DatasetProperties: { NoSuchProperty: { $from: file_name } }");

        Assert.Contains(Errors(bad, RouteFilledPaths.Of(flow)), i => i.Message.Contains("NoSuchProperty", StringComparison.Ordinal));
    }
}
