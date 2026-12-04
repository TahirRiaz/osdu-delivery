using System.Text.Json.Nodes;
using SqlFlow.Delivery.Json;
using SqlFlow.Delivery.Planning;
using SqlFlow.Delivery.Protocols;

namespace SqlFlow.Delivery.Engine.Protocols;

/// <summary>
/// The document part of a content check (osdu/docs/reference/concepts/content-verification.md): the record OSDU holds,
/// read as a client writes it (<see cref="OwnedContent.Projection"/>), compared path by path with the paths the ledger keeps
/// of the document the record's last delivery sent. The paths the target or the route writes itself (a DDMS's bulk link,
/// the content URNs it lists, a dataset's file locations) are left out on both sides, and so is an empty optional block,
/// which a client may send and a store may drop. A path the target added is not a difference: the version check finds a
/// later writer, and what a service adds as it stores a record (a DDMS's own keys) is its own. A path sent and not held, or
/// held with another value, is one, named without either value.
/// </summary>
internal static class HeldDocument
{
    /// <summary>The name of the part in a check's result.</summary>
    public const string Part = "document";

    private static readonly ulong EmptyList = RenderPaths.Of("{\"x\":[]}").HashOf("x")!.Value;
    private static readonly ulong EmptyObject = RenderPaths.Of("{\"x\":{}}").HashOf("x")!.Value;

    /// <summary>
    /// What differs between <paramref name="held"/> and the document whose paths are <paramref name="delivered"/>, the paths
    /// under <paramref name="written"/> left out (each a record path, <c>data.DDMSDatasets</c>, covering the paths below it).
    /// </summary>
    public static ContentPart Compare(JsonObject? held, RenderPaths? delivered, IReadOnlyList<string> written)
    {
        ArgumentNullException.ThrowIfNull(written);
        if (delivered is null)
        {
            return ContentPart.NotCompared(Part, "the ledger keeps no paths of the document delivered: it was delivered before the ledger kept them, and its next delivery records them");
        }

        if (held is null)
        {
            return ContentPart.Compared(Part, ["OSDU holds no record at its id"]);
        }

        var stored = RenderPaths.Of(CanonicalJson.ToString(OwnedContent.Projection(held, [])));
        var changes = RenderPaths.Compare(Kept(delivered, written), Kept(stored, written), int.MaxValue);
        var differences = changes.Listed
            .Where(c => c.Change != PathChangeKind.Added)
            .Select(c => c.Change == PathChangeKind.Removed ? $"{c.Path} sent, not held" : $"{c.Path} held with another value than sent")
            .ToList();
        return ContentPart.Compared(Part, differences);
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="under"/> or a path below it.</summary>
    public static bool IsUnder(string path, string under)
        => path.Length == under.Length
            ? string.Equals(path, under, StringComparison.Ordinal)
            : path.Length > under.Length && path.StartsWith(under, StringComparison.Ordinal) && path[under.Length] is '.' or '[';

    private static RenderPaths Kept(RenderPaths paths, IReadOnlyList<string> written)
    {
        // An optional block counts as absent when everything under it is empty, as the projection of a stored record drops it.
        var empty = OwnedContent.OptionalBlocks
            .Where(block => paths.Paths.Where(p => IsUnder(p, block)).ToList() is { Count: > 0 } under
                && under.All(p => paths.HashOf(p) is { } h && (h == EmptyList || h == EmptyObject)))
            .ToList();
        return paths.Without((path, _) => written.Any(w => IsUnder(path, w)) || empty.Any(b => IsUnder(path, b)));
    }
}
