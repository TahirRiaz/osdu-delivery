using System.Text.Json;
using System.Text.Json.Nodes;
using SqlFlow.Core;
using SqlFlow.Core.Compute;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine.Operations;
using SqlFlow.Delivery.Engine.Preview;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// What a preview's answer says of a record restricted until complete, as the preview operation writes it for the API, and
/// the working copy of a mapping as a preview carries it to the operation: put into the payload's arguments and read back
/// whole, and refused when it names no mapping, has no text or is too long. Nothing here renders or reaches a database.
/// </summary>
public sealed class PreviewWorkingCopyShapeTests
{
    [Fact]
    public void A_restricted_document_says_its_restriction_and_what_it_goes_without_and_one_with_its_own_access_says_nothing()
    {
        var restricted = new PreviewDocument
        {
            Kind = "osdu:wks:reference-data--LogCurveType:1.1.0",
            MetadataHash = "abc",
            Characters = 10,
            Restriction = new PreviewRestriction(7, "Well Log Team Temp Access", ["osdu.data.ExtensionProperties.NewValue: dataset.NewValue is empty"]),
        };

        var written = JsonNode.Parse(JsonSerializer.Serialize(restricted, DeliveryOperation.JsonOptions))!;
        var restriction = written["restriction"]!.AsObject();
        Assert.Equal(["id", "name", "missing"], restriction.Select(p => p.Key));
        Assert.Equal(7, restriction["id"]!.GetValue<int>());
        Assert.Equal("Well Log Team Temp Access", restriction["name"]!.GetValue<string>());
        Assert.Equal(["osdu.data.ExtensionProperties.NewValue: dataset.NewValue is empty"], restriction["missing"]!.AsArray().Select(m => m!.GetValue<string>()));

        var own = JsonNode.Parse(JsonSerializer.Serialize(restricted with { Restriction = null }, DeliveryOperation.JsonOptions))!;
        Assert.Null(own["restriction"]);
    }

    [Fact]
    public void A_working_copy_travels_to_the_operation_whole_and_one_that_cannot_be_read_is_refused()
    {
        var yaml = "documentType: mapping\nname: LogCurveType\n" + new string('#', LongArgument.PieceLength * 2);
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal);
        PreviewRecordOperation.PutWorkingCopy(arguments, new MappingWorkingCopy("LogCurveType@1.1.0", yaml));
        Assert.All(arguments.Values, value => Assert.True(value.Length <= ComputeTaskPayload.MaxArgumentLength));

        var read = PreviewRecordOperation.WorkingCopy(Payload(arguments));
        Assert.Equal(new MappingWorkingCopy("LogCurveType@1.1.0", yaml), read);
        Assert.Null(PreviewRecordOperation.WorkingCopy(Payload(new Dictionary<string, string>(StringComparer.Ordinal) { ["key"] = "k" })));

        // A text without the mapping it stands in for is refused, not previewed as the synced mapping.
        arguments.Remove(PreviewRecordOperation.WorkingCopyReferenceArgument);
        var refused = Assert.Throws<SqlFlowException>(() => PreviewRecordOperation.WorkingCopy(Payload(arguments)));
        Assert.Contains("Name the mapping the working copy stands in for as Name@version", refused.Message, StringComparison.Ordinal);

        Assert.Null(MappingWorkingCopy.Problem("LogCurveType@1.1.0", "name: x", 100));
        Assert.Contains("as Name@version", MappingWorkingCopy.Problem("LogCurveType", "name: x", 100), StringComparison.Ordinal);
        Assert.Contains("Send the text of the working copy of LogCurveType@1.1.0", MappingWorkingCopy.Problem("LogCurveType@1.1.0", " ", 100), StringComparison.Ordinal);
        Assert.Contains("is 101 characters; a preview renders one of at most 100", MappingWorkingCopy.Problem("LogCurveType@1.1.0", new string('x', 101), 100), StringComparison.Ordinal);
    }

    private static ComputeTaskPayload Payload(IReadOnlyDictionary<string, string> arguments)
        => new() { Operation = PreviewRecordOperation.OperationName, SourceRef = "working-copy-preview", Arguments = arguments };
}
