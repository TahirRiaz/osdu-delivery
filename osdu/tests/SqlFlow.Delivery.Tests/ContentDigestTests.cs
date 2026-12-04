using System.Text;
using System.Text.Json;
using SqlFlow.Delivery.Hashing;
using SqlFlow.Delivery.Storage;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// The digests a content check compares (osdu/docs/reference/concepts/content-verification.md): a table's digest is the
/// same in every form a DDMS takes or returns and changes with any value, row or column; an XML object's digest ignores how
/// its text is laid out and changes with what it says.
/// </summary>
public sealed class ContentDigestTests
{
    private static readonly double[] Depths = [1000, 1001, 1002, 1003];
    private static readonly double[] Gamma = [45.5, 47.25, 52, 60.75];

    private static async Task<TableDigest> ParquetDigest(IReadOnlyList<(string Name, Type Type)> columns, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        using var buffer = new MemoryStream();
        await ParquetFiles.WriteAsync(buffer, columns, rows);
        using var written = new MemoryStream(buffer.ToArray(), writable: false);
        var builder = new TableDigestBuilder();
        await TableDigests.AppendParquetAsync(builder, written);
        return builder.Build();
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows(double[] md, double[] gr)
        => md.Zip(gr, (m, g) => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["MD"] = m, ["GR"] = g }).ToList();

    private static TableDigest JsonDigest(string json)
    {
        using var document = JsonDocument.Parse(json);
        var builder = new TableDigestBuilder();
        TableDigests.AppendJson(builder, document.RootElement);
        return builder.Build();
    }

    [Fact]
    public async Task A_table_digests_the_same_as_parquet_as_split_json_and_as_records_whatever_the_column_order()
    {
        var parquet = await ParquetDigest([("MD", typeof(double)), ("GR", typeof(double))], Rows(Depths, Gamma));

        // The Wellbore DDMS answers its bulk as split JSON with the columns in another order, and RAFS as records.
        var split = JsonDigest("{\"columns\":[\"GR\",\"MD\"],\"index\":[0,1,2,3],\"data\":[[45.5,1000.0],[47.25,1001.0],[52.0,1002.0],[60.75,1003.0]]}");
        var records = JsonDigest("[{\"MD\":1000,\"GR\":45.5},{\"MD\":1001,\"GR\":47.25},{\"GR\":52,\"MD\":1002},{\"MD\":1003,\"GR\":60.75}]");

        Assert.Equal(parquet.Encode(), split.Encode());
        Assert.Equal(parquet.Encode(), records.Encode());
        Assert.Empty(TableDigest.Compare(parquet, split));
        Assert.Equal(["GR", "MD"], parquet.Columns.Select(c => c.Name));
        Assert.All(parquet.Columns, c => Assert.Equal(4, c.Rows));
    }

    [Fact]
    public async Task A_changed_value_a_dropped_row_a_lost_column_and_an_added_one_are_each_named_without_a_value()
    {
        var sent = await ParquetDigest([("MD", typeof(double)), ("GR", typeof(double))], Rows(Depths, Gamma));

        var changed = await ParquetDigest([("MD", typeof(double)), ("GR", typeof(double))], Rows(Depths, [45.5, 47.25, 52, 61]));
        Assert.Equal(["column GR: its 4 value(s) differ from those sent"], TableDigest.Compare(sent, changed));

        var shorter = await ParquetDigest([("MD", typeof(double)), ("GR", typeof(double))], Rows(Depths[..3], Gamma[..3]));
        Assert.Equal(["column GR: 4 row(s) sent, 3 held", "column MD: 4 row(s) sent, 3 held"], TableDigest.Compare(sent, shorter));

        var other = JsonDigest("{\"columns\":[\"MD\",\"RHOB\"],\"index\":[0,1,2,3],\"data\":[[1000,2.1],[1001,2.2],[1002,2.3],[1003,2.4]]}");
        Assert.Equal(["column GR: sent, not held", "column RHOB: held, not sent"], TableDigest.Compare(sent, other));

        Assert.All(TableDigest.Compare(sent, changed), line => Assert.DoesNotContain("61", line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_number_a_target_widens_is_the_same_value_and_one_it_narrows_is_not()
    {
        var ints = await ParquetDigest([("COUNT", typeof(int))], [new Dictionary<string, object?> { ["COUNT"] = 3 }, new Dictionary<string, object?> { ["COUNT"] = 7 }]);
        var longs = await ParquetDigest([("COUNT", typeof(long))], [new Dictionary<string, object?> { ["COUNT"] = 3L }, new Dictionary<string, object?> { ["COUNT"] = 7L }]);
        Assert.Empty(TableDigest.Compare(ints, longs));

        var precise = await ParquetDigest([("GR", typeof(double))], [new Dictionary<string, object?> { ["GR"] = 0.1 }]);
        var single = await ParquetDigest([("GR", typeof(float))], [new Dictionary<string, object?> { ["GR"] = 0.1f }]);
        Assert.Single(TableDigest.Compare(precise, single));
    }

    [Fact]
    public void Nothing_zero_and_nan_each_digest_one_way_and_texts_cannot_run_together()
    {
        var a = new ColumnDigestBuilder();
        a.Append(new double?[] { 0d, double.NaN, null });
        var b = new ColumnDigestBuilder();
        b.Append(new double?[] { -0d, BitConverter.Int64BitsToDouble(unchecked((long)0xFFF8000000000001)), null });
        Assert.Equal(a.Build("X"), b.Build("X"));

        var joined = new ColumnDigestBuilder();
        joined.Append(new[] { "ab", "c" });
        var split = new ColumnDigestBuilder();
        split.Append(new[] { "a", "bc" });
        Assert.NotEqual(joined.Build("X").Hash, split.Build("X").Hash);
    }

    [Fact]
    public async Task A_digest_reads_back_as_it_was_written_and_a_digest_that_is_not_one_says_why()
    {
        var digest = await ParquetDigest([("MD", typeof(double)), ("GR", typeof(double))], Rows(Depths, Gamma));

        var read = TableDigest.Decode(digest.Encode(), out var problem);

        Assert.Null(problem);
        Assert.Equal(digest.Encode(), read!.Encode());
        Assert.Null(TableDigest.Decode(null, out var none));
        Assert.Equal("no content digest was recorded", none);
        Assert.Null(TableDigest.Decode("[\"t9\"]", out var format));
        Assert.Equal("the content digest is not in format t1", format);
        Assert.Null(TableDigest.Decode("[\"t1\",[\"GR\",\"ten\",\"0\"]]", out var broken));
        Assert.StartsWith("the content digest cannot be read", broken, StringComparison.Ordinal);
    }

    [Fact]
    public void An_xml_object_digests_by_what_it_says_not_how_its_text_is_laid_out()
    {
        const string sent = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"
            + "<resqml2:Grid xmlns:resqml2=\"urn:resqml\" xmlns:eml=\"urn:eml\" uuid=\"a4\" schemaVersion=\"2.0\">\r\n"
            + "  <eml:Citation>\r\n    <eml:Title>grid</eml:Title>\r\n  </eml:Citation>\r\n  <resqml2:Count>4</resqml2:Count>\r\n</resqml2:Grid>";

        // The Reservoir DDMS returns it in a wrapper, with its own line ends; another writer may reorder attributes or
        // pick other prefixes.
        const string held = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><DataObjects>\n"
            + "<r:Grid xmlns:r=\"urn:resqml\" schemaVersion=\"2.0\" uuid=\"a4\"><e:Citation xmlns:e=\"urn:eml\"><e:Title>grid</e:Title></e:Citation><r:Count>4</r:Count></r:Grid>\n"
            + "</DataObjects>";
        const string changed = "<DataObjects><r:Grid xmlns:r=\"urn:resqml\" schemaVersion=\"2.0\" uuid=\"a4\"><e:Citation xmlns:e=\"urn:eml\"><e:Title>grid</e:Title></e:Citation><r:Count>5</r:Count></r:Grid></DataObjects>";

        Assert.Equal(XmlDigest.Of(sent), XmlDigest.OfWrapped(held, "DataObjects"));
        Assert.NotEqual(XmlDigest.Of(sent), XmlDigest.OfWrapped(changed, "DataObjects"));
        Assert.Null(XmlDigest.OfWrapped("<DataObjects><a/><b/></DataObjects>", "DataObjects"));
        Assert.Null(XmlDigest.OfWrapped("<Other><a/></Other>", "DataObjects"));
    }

    [Fact]
    public void An_xml_document_with_a_dtd_is_refused_rather_than_expanded()
    {
        const string bomb = "<?xml version=\"1.0\"?><!DOCTYPE a [<!ENTITY x \"xxxxxxxx\">]><a>&x;</a>";

        Assert.Throws<System.Xml.XmlException>(() => XmlDigest.Of(bomb));
        Assert.NotEqual(XmlDigest.Of("<a>1</a>"), XmlDigest.Of(Encoding.UTF8.GetString(Encoding.UTF8.GetBytes("<a>2</a>"))));
    }
}
