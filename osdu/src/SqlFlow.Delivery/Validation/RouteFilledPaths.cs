using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;

namespace SqlFlow.Delivery.Validation;

/// <summary>
/// The parts of a record a flow's route fills or replaces when it sends it, whatever the record holds
/// (osdu/docs/reference/concepts/preflight.md): the dataset list of a route that registers files or datasets, whose ids
/// the File or Dataset service mints; the dataset properties a Dataset service registration points at the staged files;
/// and the bulk link a DDMS manages. The preflight does not require a mapping to fill them, and the record gate does not
/// judge them as rendered. What an update carries forward from the version OSDU holds depends on the document, so the gate
/// adds it to these (<c>ValidationGate.RouteFilled</c>).
/// </summary>
public static class RouteFilledPaths
{
    /// <summary>
    /// The record paths (<c>data.DatasetProperties</c>) <paramref name="flow"/>'s route fills when it sends a record.
    /// </summary>
    public static IReadOnlySet<string> Of(FlowDefinition flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        var options = flow.Target.ProtocolOptions;
        var filled = new HashSet<string>(StringComparer.Ordinal);
        switch (flow.Target.Protocol)
        {
            case DeliveryProtocol.File or DeliveryProtocol.Manifest or DeliveryProtocol.FileAndDdms or DeliveryProtocol.ManifestAndDdms:
                filled.Add($"data.{options.DatasetsProperty}");
                break;
            case DeliveryProtocol.Workflow:
                filled.Add($"data.{options.DatasetsProperty}");

                // A dataset anchor is registered through the Dataset service, which points its dataset properties at the
                // staged files, and a rewrite of it carries the ones storage holds (OsduWorkflowProtocol).
                if (flow.Target.Workflow is { Anchor: WorkflowAnchor.Dataset })
                {
                    filled.Add("data.DatasetProperties");
                }

                break;
            case DeliveryProtocol.Dataset:
                filled.Add($"data.{options.DatasetsProperty}");
                filled.Add("data.DatasetProperties");
                break;
        }

        if (DeliveryProtocols.ReachesDdms(flow.Target.Protocol))
        {
            filled.Add("data.ExtensionProperties.wdms");
        }

        return filled;
    }
}
