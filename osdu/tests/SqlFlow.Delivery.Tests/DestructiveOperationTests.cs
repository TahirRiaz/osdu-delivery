using SqlFlow.Core.Runs;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine;
using SqlFlow.Yaml;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// Which operations of the module's flow kinds destroy or reverse what earlier runs wrote
/// (<see cref="FlowKindOperation.Destructive"/>), which the control plane refuses to an AI client: a delivery's reverse,
/// undo, remove and delete-ledger, an inventory's remove and restore, and a removal flow's remove, its default. Every other
/// operation adds to what runs wrote or reads it, a redelivery and a replan included.
/// </summary>
public sealed class DestructiveOperationTests
{
    private static readonly DeliveryDocumentLoader Loader = new();

    public static TheoryData<string, string[]> Kinds => new()
    {
        { "delivery", [DeliveryOperations.Reverse, DeliveryOperations.Undo, DeliveryOperations.Remove, DeliveryOperations.DeleteLedger] },
        { "inventory", [DeliveryOperations.Remove, DeliveryOperations.Restore] },
        { "removal", [DeliveryOperations.Remove] },
        { "cache", [] },
        { "retrieval", [] },
        { "assertion", [] },
        { "dimension", [] },
        { "download", [] },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Each_kind_marks_destructive_exactly_the_operations_that_take_back_what_runs_wrote(string flowType, string[] destructive)
    {
        var kind = Kind(flowType);

        Assert.Equal(destructive.Order(StringComparer.Ordinal), kind.Operations.Where(o => o.Destructive).Select(o => o.Name).Order(StringComparer.Ordinal));
        // What destroys writes the target; reading or planning never destroys.
        Assert.All(kind.Operations.Where(o => o.Destructive), o => Assert.True(o.WritesTarget, o.Name));
    }

    [Fact]
    public void A_removal_flow_run_naming_no_operation_performs_its_remove_which_is_destructive()
    {
        var documents = YamlDocumentLoader.CreateDefault([new RemovalFlowKind(Loader), new DeliveryFlowKind(Loader)]);

        var performed = documents.PerformedOperation("removal", operation: null);
        Assert.NotNull(performed);
        Assert.Equal((DeliveryOperations.Remove, true), (performed.Name, performed.Destructive));
        Assert.False(documents.PerformedOperation("removal", DeliveryOperations.Plan)!.Destructive);

        // A delivery flow's default delivers, which adds to what runs wrote.
        Assert.Equal((DeliveryOperations.Deliver, false), (documents.PerformedOperation("delivery", null)!.Name, documents.PerformedOperation("delivery", null)!.Destructive));
    }

    private static IFlowDocumentKind Kind(string flowType) => flowType switch
    {
        "delivery" => new DeliveryFlowKind(Loader),
        "inventory" => new InventoryFlowKind(Loader),
        "removal" => new RemovalFlowKind(Loader),
        "cache" => new CacheFlowKind(Loader),
        "retrieval" => new RetrievalFlowKind(Loader),
        "assertion" => new AssertionFlowKind(Loader),
        "dimension" => new DimensionFlowKind(Loader),
        "download" => new DownloadFlowKind(Loader),
        _ => throw new ArgumentOutOfRangeException(nameof(flowType), flowType, "Not a flow kind of the module."),
    };
}
