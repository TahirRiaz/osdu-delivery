using SqlFlow.Delivery.ControlPlane.Configuration;
using Xunit;

namespace SqlFlow.ControlPlane.Tests;

/// <summary>
/// The fence around an AI assistant run (<see cref="DeliveryAssistantAccess"/>) against the routes the delivery tools
/// call, as the MCP server's route table holds them (<see cref="DeliveryToolRoutes"/>), with no host: what an assistant run
/// may reach of the module is exactly what the reader tools call, and nothing an operator action posts to. A tool that
/// starts calling a route fails here until the route is opened or the tool is an action, and an opened route no reader
/// calls fails here too, on every pull request. <c>DeliveryAssistantAccessTests</c> holds the table to the endpoints the
/// control plane maps.
/// </summary>
public sealed class DeliveryAssistantAccessRoutesTests
{
    private static IReadOnlyList<DeliveryToolRoutes.Route> Readers => DeliveryToolRoutes.Of(DeliveryAssistantAccess.ReaderTools);

    private static IReadOnlyList<DeliveryToolRoutes.Route> Actions => DeliveryToolRoutes.Of(DeliveryAssistantAccess.ActionTools);

    [Fact]
    public void EveryToolOfTheTable_IsAReaderOrAnAction_AndEveryToolListedIsInTheTable()
    {
        var table = DeliveryToolRoutes.Tools.Keys.ToHashSet(StringComparer.Ordinal);
        var listed = DeliveryAssistantAccess.ReaderTools.Concat(DeliveryAssistantAccess.ActionTools).ToHashSet(StringComparer.Ordinal);

        Assert.True(table.Count >= 30, $"Only {table.Count} tools in {DeliveryToolRoutes.File}; the reading is probably wrong.");
        Assert.True(
            table.SetEquals(listed),
            "The route table's tools and DeliveryAssistantAccess's lists differ. In the table only: "
            + string.Join(", ", table.Except(listed).Order(StringComparer.Ordinal))
            + "; listed only: " + string.Join(", ", listed.Except(table).Order(StringComparer.Ordinal)) + ".");
    }

    [Fact]
    public void TheReadsOpenedToAnAssistantRun_AreExactlyTheModulesRoutesTheReadersRead()
    {
        var read = Readers.Where(route => route.IsTheModules && route.Reads).Select(route => route.Name).ToHashSet(StringComparer.Ordinal);

        AssertSame(read, DeliveryAssistantAccess.Reads, "Reads", "read by a reader tool");
    }

    [Fact]
    public void TheWritesOpenedToAnAssistantRun_AreExactlyTheModulesRoutesTheReadersPostTo()
    {
        // A reader that posts sends a draft for the control plane to answer about (a preview), and stores nothing.
        var posted = Readers.Where(route => route.IsTheModules && !route.Reads).Select(route => route.Name).ToHashSet(StringComparer.Ordinal);

        AssertSame(posted, DeliveryAssistantAccess.Previews, "Previews", "posted to by a reader tool");
    }

    [Fact]
    public void NothingAnOperatorActionPostsTo_IsOpenToAnAssistantRun()
    {
        var opened = DeliveryAssistantAccess.Reads.Concat(DeliveryAssistantAccess.Previews).ToHashSet(StringComparer.Ordinal);
        var posts = Actions.Where(route => !route.Reads).ToList();

        Assert.True(posts.Count >= DeliveryAssistantAccess.ActionTools.Count, "Every operator action posts its action; the table says fewer posts.");
        var open = posts.Where(route => opened.Contains(route.Name)).Select(route => $"{route.Method} {route.Path} ({route.Name})").ToList();
        Assert.True(open.Count == 0, "An operator action's write is open to an assistant run: " + string.Join(", ", open));
    }

    [Fact]
    public void NoToolOfTheTable_CallsAnEndpointThatDestroysWhatRunsWrote()
    {
        // The control plane refuses every MCP client on these (DeliveryAssistantAccess.Destructive), so a tool calling one
        // would only ever be refused: a removal, a reversal or a deletion is the person's to make, in the GUI.
        var called = DeliveryToolRoutes.Tools.SelectMany(tool => tool.Value.Select(route => (Tool: tool.Key, route.Name)))
            .Where(call => DeliveryAssistantAccess.Destructive.Contains(call.Name))
            .Select(call => $"{call.Tool} calls {call.Name}")
            .ToList();

        Assert.True(called.Count == 0, "A delivery tool calls an endpoint refused to every AI client: " + string.Join(", ", called));
        Assert.Empty(DeliveryAssistantAccess.Destructive.Intersect(DeliveryAssistantAccess.Reads.Concat(DeliveryAssistantAccess.Previews), StringComparer.Ordinal));
    }

    [Fact]
    public void EveryOperatorAction_PostsWhatItDoes()
    {
        // A tool that only reads is a reader: kept from the chat as an action, it would be refused for nothing.
        var readOnly = DeliveryAssistantAccess.ActionTools
            .Where(tool => DeliveryToolRoutes.Of([tool]).All(route => route.Reads))
            .ToList();

        Assert.True(readOnly.Count == 0, "Listed as operator actions, but they only read: " + string.Join(", ", readOnly));
    }

    [Fact]
    public void WhatTheReadersCallOfSqlFlows_IsWhatTheModuleNames()
    {
        var called = Readers.Where(route => !route.IsTheModules).Select(route => route.Name).ToHashSet(StringComparer.Ordinal);

        AssertSame(called, DeliveryAssistantAccess.SqlFlowRoutes, "SqlFlowRoutes", "of SQLFlow's, called by a reader tool");
    }

    [Fact]
    public void EveryRouteOfTheTable_IsAWholeRouteOfTheControlPlane()
    {
        // build.rs refuses a table that breaks these, so a failure here means the file was read wrong.
        foreach (var route in DeliveryToolRoutes.Tools.Values.SelectMany(routes => routes))
        {
            Assert.True(route.Method is "GET" or "POST", $"{route.Name} has method {route.Method}.");
            Assert.StartsWith("/api/v1/", route.Path, StringComparison.Ordinal);
            Assert.DoesNotContain(":", route.Path, StringComparison.Ordinal);
            Assert.DoesNotContain("?", route.Path, StringComparison.Ordinal);
        }
    }

    private static void AssertSame(IReadOnlySet<string> called, IReadOnlySet<string> named, string list, string what)
    {
        var missing = called.Where(name => !named.Contains(name)).Order(StringComparer.Ordinal).ToList();
        var extra = named.Where(name => !called.Contains(name)).Order(StringComparer.Ordinal).ToList();
        Assert.True(
            missing.Count == 0,
            $"Endpoints {what} that DeliveryAssistantAccess.{list} does not name, so an assistant run is refused them: "
            + string.Join(", ", missing) + ". Name each there, or make the tool an operator action.");
        Assert.True(
            extra.Count == 0,
            $"DeliveryAssistantAccess.{list} names endpoints no reader tool calls, so an assistant run may reach more than its "
            + "tools need: " + string.Join(", ", extra) + ". Take each out.");
    }
}
