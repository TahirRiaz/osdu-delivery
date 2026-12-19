using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using SqlFlow.Core.Abstractions;
using SqlFlow.Delivery.Engine;
using SqlFlow.Execution;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>The source readers a host of the product has: SQLFlow's, without its DuckDB reader.</summary>
public sealed class SourceReadersTests
{
    [Fact]
    public void No_reader_of_the_product_reads_duckdb_or_delta_and_every_other_format_is_read_as_before()
    {
        using var provider = new ServiceCollection().AddLogging().AddSqlFlowEngine().AddDeliveryKind().BuildServiceProvider();
        var readers = provider.GetServices<ISourceReader>().ToList();

        Assert.DoesNotContain(readers, r => r.CanHandle("duckdb") || r.CanHandle("delta"));
        foreach (var type in new[] { "csv", "xlsx", "json", "jsonl", "xml", "parquet", "prq" })
        {
            Assert.Contains(readers, r => r.CanHandle(type));
        }
    }

    [Fact]
    public void The_editor_offers_exactly_the_source_types_a_reader_of_the_product_handles()
    {
        // SQLFlow's census names every source type SQLFlow has; the product's narrowing withholds the rest
        // (osdu/docs/census/narrow.sqlflow.json), so the editor and the MCP server offer what a flow can run and no more.
        var sqlflow = JsonNode.Parse(File.ReadAllText(RepositoryRoot.Combine("sqlflow", "docs", "reference", "flow", "keys.json")))!;
        var types = sqlflow["keys"]!.AsArray()
            .Single(k => k!["path"]!.GetValue<string>() == "source.type")!["enumValues"]!.AsArray()
            .Select(v => v!.GetValue<string>())
            .ToList();
        var narrowing = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "census", "narrow.sqlflow.json")))!;
        var withheld = narrowing["narrow"]!["values"]!["source.type"]!.AsArray().Select(v => v!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var provider = new ServiceCollection().AddLogging().AddSqlFlowEngine().AddDeliveryKind().BuildServiceProvider();
        var readers = provider.GetServices<ISourceReader>().ToList();
        foreach (var type in types)
        {
            Assert.True(
                readers.Any(r => r.CanHandle(type)) != withheld.Contains(type),
                $"'{type}': a type no reader of the product handles is withheld from the editor, and a type one handles is offered.");
        }
    }

    [Fact]
    public void SQLFlow_on_its_own_still_reads_duckdb_and_delta()
    {
        // The product leaves the reader out; SQLFlow keeps it. Were SQLFlow to register it another way, the module would no
        // longer find it to take out, and the test above fails rather than this one.
        using var provider = new ServiceCollection().AddLogging().AddSqlFlowEngine().BuildServiceProvider();

        Assert.Contains(provider.GetServices<ISourceReader>(), r => r.CanHandle("duckdb") && r.CanHandle("delta"));
    }
}
