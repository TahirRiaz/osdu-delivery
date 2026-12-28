using SqlFlow.Delivery.Model;

namespace SqlFlow.Delivery.Engine.Search;

/// <summary>A link that downloads the file of one dataset record from where OSDU keeps it (osdu/docs/reference/concepts/explorer-downloads.md).</summary>
/// <param name="TargetId">The dataset record.</param>
/// <param name="Url">The link, signed by the platform: whoever holds it reads the file until it ends, so it is never logged or kept.</param>
/// <param name="ExpiresUtc">When the link ends.</param>
public sealed record ExplorerFileLink(string TargetId, string Url, DateTime ExpiresUtc);

/// <summary>The curves of one version of a record, as they were written to a Parquet file.</summary>
public sealed record ExplorerCurves(string TargetId, long Version, int Columns, long Rows, long Bytes)
{
    /// <summary>The collection the Wellbore DDMS keeps the curves of the record <paramref name="id"/> in, or null for a type it keeps none for.</summary>
    public static string? CollectionOf(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var parts = id.Split(':', 3);
        return parts.Length == 3
            ? DdmsCatalog.WellboreDdmsCollections.FirstOrDefault(c => c.Bulk && string.Equals(c.EntityType, parts[1], StringComparison.OrdinalIgnoreCase))?.Segment
            : null;
    }

    /// <summary>Why no curves are read for <paramref name="id"/>, a record of a type the Wellbore DDMS keeps none for.</summary>
    public static string NoCurves(string id)
        => $"{id} is not of a type the Wellbore DDMS keeps curves for: {string.Join(", ", DdmsCatalog.WellboreDdmsCollections.Where(c => c.Bulk).Select(c => c.EntityType))}.";
}
