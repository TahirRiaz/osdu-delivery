using System.Text.Json;
using SqlFlow.Delivery.Tests;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// The MCP server's route table (<c>osdu/hosts/osdu-delivery-mcp/control-plane-routes.json</c>): every control-plane route
/// each delivery tool calls, by the name the control plane gives the endpoint. The server is built from it and reaches the
/// control plane through nothing else (<c>osdu/hosts/osdu-delivery-mcp/src/api.rs</c>), so it is what the tools call, read
/// without reading Rust.
/// </summary>
internal static class DeliveryToolRoutes
{
    /// <summary>One route a tool calls: the endpoint's name, the method it is mapped for, and its path with each parameter
    /// written <c>{name}</c>.</summary>
    internal sealed record Route(string Name, string Method, string Path)
    {
        /// <summary>A route of the delivery module's, which <c>DeliveryAssistantAccess</c> opens or keeps closed.</summary>
        public bool IsTheModules => Path.StartsWith("/api/v1/delivery/", StringComparison.Ordinal);

        public bool Reads => string.Equals(Method, "GET", StringComparison.Ordinal);
    }

    /// <summary>Where the table is, in the repository the suite was built from.</summary>
    public static string File => RepositoryRoot.Combine("osdu", "hosts", "osdu-delivery-mcp", "control-plane-routes.json");

    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<Route>>> Loaded = new(Load);

    /// <summary>Each delivery tool, with the routes it calls.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<Route>> Tools => Loaded.Value;

    /// <summary>The routes <paramref name="tools"/> call, a route two of them call once.</summary>
    public static IReadOnlyList<Route> Of(IEnumerable<string> tools)
        => tools.SelectMany(tool => Tools.TryGetValue(tool, out var routes) ? routes : []).Distinct().ToList();

    private static IReadOnlyDictionary<string, IReadOnlyList<Route>> Load()
    {
        using var document = JsonDocument.Parse(System.IO.File.ReadAllText(File));
        var root = document.RootElement;
        var routes = new Dictionary<string, Route>(StringComparer.Ordinal);
        foreach (var route in Member(root, "routes").EnumerateObject())
        {
            routes[route.Name] = new Route(route.Name, Text(route.Value, "method", route.Name), Text(route.Value, "path", route.Name));
        }

        var tools = new SortedDictionary<string, IReadOnlyList<Route>>(StringComparer.Ordinal);
        foreach (var tool in Member(root, "tools").EnumerateObject())
        {
            tools[tool.Name] = tool.Value.EnumerateArray()
                .Select(name => name.GetString() ?? throw new InvalidDataException($"{File}: {tool.Name} lists a route that is not a name."))
                .Select(name => routes.TryGetValue(name, out var route)
                    ? route
                    : throw new InvalidDataException($"{File}: {tool.Name} lists {name}, which its routes do not hold."))
                .ToList();
        }

        return tools;
    }

    private static JsonElement Member(JsonElement element, string name)
        => element.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.Object
            ? member
            : throw new InvalidDataException($"{File} has no {name} object.");

    private static string Text(JsonElement element, string name, string route)
        => element.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.String
            ? member.GetString()!
            : throw new InvalidDataException($"{File}: route {route} has no {name}.");
}
