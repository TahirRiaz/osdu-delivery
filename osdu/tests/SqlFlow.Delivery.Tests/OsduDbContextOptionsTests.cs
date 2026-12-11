using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SqlFlow.Delivery.Data;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A ledger read that filters by a list sends the list as one JSON parameter, whichever way its options were built, so a
/// read over thousands of records never meets SQL Server's limit of 2,100 parameters (EF Core 10 sends a parameter per
/// value unless told otherwise). No database is touched: the SQL is generated without connecting.
/// </summary>
public sealed class OsduDbContextOptionsTests
{
    private const string Placeholder = "Server=127.0.0.1,1;Database=unused;TrustServerCertificate=True;Connect Timeout=1;ConnectRetryCount=0";

    [Fact]
    public void A_list_filter_over_a_connection_string_is_one_json_parameter()
    {
        using var context = new OsduDbContext(OsduDbContext.SqlServerOptions(Placeholder));
        AssertOneParameter(context);
    }

    [Fact]
    public void A_list_filter_over_a_given_connection_is_one_json_parameter()
    {
        using var connection = new SqlConnection(Placeholder);
        using var context = new OsduDbContext(OsduDbContext.SqlServerOptions(connection));
        AssertOneParameter(context);
    }

    private static void AssertOneParameter(OsduDbContext context)
    {
        var keys = Enumerable.Range(0, 3000).Select(_ => Guid.NewGuid()).ToList();
        var sql = context.DeliveryRecords.Where(r => keys.Contains(r.DeliveryKey)).ToQueryString();
        Assert.Contains("OPENJSON(", sql, StringComparison.Ordinal);
        Assert.Single(sql.Split('\n'), line => line.StartsWith("DECLARE @", StringComparison.Ordinal));
    }
}
