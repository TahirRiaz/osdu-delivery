using System.Text;
using System.Text.Json.Nodes;
using Parquet;
using Parquet.Schema;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Storage;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// The columns of a record's bulk data sent under other names than its files give them (osdu/docs/reference/guides/bulk-data.md,
/// Curves a redirect renames): a file's footer alone is written again, so its values are the file's own bytes and its rows keep
/// their labels, and names the columns cannot take hold the record before anything is sent. The fixture is a file pandas wrote,
/// with a stored row index, nulls, an array curve, three row groups and a column whose values are curve names.
/// </summary>
public sealed class RenamedBulkTests
{
    private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "bulk", "curves-pandas.parquet");

    private const string Index = "__index_level_0__";

    private static BulkNames Names(string json) => BulkNames.Decode(json)!;

    private static async Task<byte[]> RenamedAsync(byte[] file, Func<string, string> name)
    {
        using var stream = new MemoryStream(file, writable: false);
        var footer = await ParquetFooter.ReadAsync(stream);
        return [.. file.AsSpan(0, (int)footer.DataLength), .. footer.Renamed(name)];
    }

    /// <summary>Every column of a file with its type and its values, as the platform's own parquet reader gives them.</summary>
    private static async Task<List<(string Name, Type Type, List<object?> Values)>> ColumnsAsync(byte[] file)
    {
        using var stream = new MemoryStream(file, writable: false);
        await using var reader = await ParquetReader.CreateAsync(stream);
        var columns = reader.Schema.GetDataFields().Select(field => (Field: field, Values: new List<object?>())).ToList();
        for (var group = 0; group < reader.RowGroupCount; group++)
        {
            using var rows = reader.OpenRowGroupReader(group);
            foreach (var (field, values) in columns)
            {
                values.AddRange((await ParquetFiles.ReadColumnValuesAsync(rows, field, CancellationToken.None)).Cast<object?>());
            }
        }

        return columns.Select(column => (column.Field.Name, column.Field.ClrType, column.Values)).ToList();
    }

    private static async Task<JsonObject> PandasAsync(byte[] file)
    {
        using var stream = new MemoryStream(file, writable: false);
        await using var reader = await ParquetReader.CreateAsync(stream);
        return (JsonObject)JsonNode.Parse(reader.CustomMetadata[ParquetFiles.PandasMetadataKey])!;
    }

    [Fact]
    public async Task A_renamed_file_gives_the_same_values_under_the_new_names_and_its_data_is_the_files_own_bytes()
    {
        var file = await File.ReadAllBytesAsync(Fixture);
        var names = Names("""{"AMP":"CBL","CBL":"X","ZCVECT":"AIMAP"}""");
        var renamed = await RenamedAsync(file, names.Column);

        var before = await ColumnsAsync(file);
        var after = await ColumnsAsync(renamed);
        Assert.Equal(["MD", "AMP", "CBL", "ZCVECT[0]", "ZCVECT[1]", "FLAG", "NOTE", "AT", Index], before.Select(c => c.Name));
        Assert.Equal(["MD", "CBL", "X", "AIMAP[0]", "AIMAP[1]", "FLAG", "NOTE", "AT", Index], after.Select(c => c.Name));
        Assert.Equal(before.Select(c => c.Type), after.Select(c => c.Type));
        Assert.All(before.Zip(after), pair => Assert.Equal(pair.First.Values, pair.Second.Values));
        Assert.Contains(after.Single(c => c.Name == "CBL").Values, value => value is null);

        // A value that reads as a curve's name is a value: only names change.
        Assert.Contains("AMP", after.Single(c => c.Name == "NOTE").Values);

        using var stream = new MemoryStream(file, writable: false);
        var footer = await ParquetFooter.ReadAsync(stream);
        Assert.Equal(file[..(int)footer.DataLength], renamed[..(int)footer.DataLength]);
        Assert.Equal([Index], footer.Index);

        // The same names give the same bytes every time, and no name that differs gives the file as it is.
        Assert.Equal(renamed, await RenamedAsync(file, names.Column));
        Assert.Equal(file, await RenamedAsync(file, name => name));
    }

    [Fact]
    public async Task A_dataframe_reader_finds_the_new_names_and_the_same_row_labels()
    {
        var file = await File.ReadAllBytesAsync(Fixture);
        var renamed = await RenamedAsync(file, Names("""{"AMP":"CBL","CBL":"AMP"}""").Column);

        var pandas = await PandasAsync(renamed);
        Assert.Equal([Index], pandas["index_columns"]!.AsArray().Select(c => c!.GetValue<string>()));
        var described = pandas["columns"]!.AsArray().Select(c => (Name: c!["name"]?.GetValue<string>(), Field: c["field_name"]?.GetValue<string>())).ToList();
        Assert.Equal(("CBL", "CBL"), described[1]);
        Assert.Equal(("AMP", "AMP"), described[2]);
        Assert.Equal((null, Index), described[^1]);

        // The labels a chunk is judged by are the ones the file had.
        using var original = new MemoryStream(file, writable: false);
        using var changed = new MemoryStream(renamed, writable: false);
        var was = await ParquetFiles.ReadShapeAsync(original);
        var now = await ParquetFiles.ReadShapeAsync(changed);
        Assert.Equal((was.Rows, was.Columns, was.RowIndex), (now.Rows, now.Columns, now.RowIndex));
        Assert.Null(now.PandasDefect);
        Assert.Equal(["MD", "CBL", "AMP", "ZCVECT[0]", "ZCVECT[1]", "FLAG", "NOTE", "AT"], now.ColumnNames);

        // The schema Arrow leaves for its own readers names the columns as the file does, in its fields and its pandas entry.
        var (fields, entry) = await ArrowAsync(renamed);
        Assert.Equal(["MD", "CBL", "AMP", "ZCVECT[0]", "ZCVECT[1]", "FLAG", "NOTE", "AT", Index], fields);
        Assert.True(JsonNode.DeepEquals(pandas, JsonNode.Parse(entry)));
    }

    /// <summary>The names an Arrow reader finds in the schema the file's footer carries for it, and the pandas entry in it.</summary>
    private static async Task<(List<string> Fields, string Pandas)> ArrowAsync(byte[] file)
    {
        using var stream = new MemoryStream(file, writable: false);
        await using var reader = await ParquetReader.CreateAsync(stream);
        var encoded = reader.CustomMetadata[ParquetFooter.ArrowSchemaKey];
        var fields = new List<string>();
        var pandas = string.Empty;
        Assert.Equal(encoded, ArrowSchema.Renamed(
            encoded,
            name =>
            {
                fields.Add(name);
                return name;
            },
            entry => pandas = entry));
        return (fields, pandas);
    }

    [Fact]
    public async Task The_row_index_keeps_its_name_whatever_a_name_asks_for()
    {
        var file = await File.ReadAllBytesAsync(Fixture);
        var renamed = await RenamedAsync(file, name => name == "MD" ? "DEPT" : "X-" + name);
        var columns = await ColumnsAsync(renamed);
        Assert.Equal(("DEPT", Index), (columns[0].Name, columns[^1].Name));
    }

    [Fact]
    public async Task A_footer_larger_than_one_read_and_a_much_longer_name_are_written_whole()
    {
        // Two thousand columns make a footer larger than the first read of a file's end takes.
        var columns = Enumerable.Range(0, 2000).Select(i => ($"CURVE_{i}", typeof(double))).ToList();
        using var buffer = new MemoryStream();
        await ParquetFiles.WriteAsync(buffer, columns, [columns.ToDictionary(c => c.Item1, c => (object?)1.5, StringComparer.Ordinal)], PandasMetadata.Range(columns, 0, 1));
        var file = buffer.ToArray();
        var longer = new string('N', 300);

        var renamed = await RenamedAsync(file, name => name == "CURVE_1999" ? longer : name);
        var read = await ColumnsAsync(renamed);
        Assert.Equal((2000, "CURVE_0", longer), (read.Count, read[0].Name, read[^1].Name));
        Assert.Equal([1.5], read[^1].Values.Select(value => Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("PAR1", "too short")]
    [InlineData("a file of another kind altogether", "does not end as a parquet file does")]
    [InlineData("PAR1....................PARE", "encrypted")]
    public async Task What_is_no_parquet_file_is_refused_by_name(string content, string message)
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(content));
        Assert.Contains(message, (await Assert.ThrowsAsync<InvalidDataException>(() => ParquetFooter.ReadAsync(stream))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_damaged_footer_is_refused_and_never_read_past_its_end()
    {
        var file = await File.ReadAllBytesAsync(Fixture);
        using var whole = new MemoryStream(file, writable: false);
        var start = (int)(await ParquetFooter.ReadAsync(whole)).DataLength;
        byte[] footer = file[start..^8];

        // Every way of cutting the footer short, and a length that does not fit the file.
        foreach (var kept in new[] { 1, 7, footer.Length / 2, footer.Length - 1 })
        {
            byte[] cut = [.. "PAR1"u8, .. footer[..kept], .. BitConverter.GetBytes(kept), .. "PAR1"u8];
            using var stream = new MemoryStream(cut, writable: false);
            await Assert.ThrowsAsync<InvalidDataException>(() => ParquetFooter.ReadAsync(stream));
        }

        byte[] beyond = [.. "PAR1"u8, .. BitConverter.GetBytes(5000), .. "PAR1"u8];
        using var longer = new MemoryStream(beyond, writable: false);
        Assert.Contains("length does not fit", (await Assert.ThrowsAsync<InvalidDataException>(() => ParquetFooter.ReadAsync(longer))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_spliced_stream_reads_the_file_up_to_its_end_and_then_the_new_end()
    {
        var file = Enumerable.Range(0, 100).Select(i => (byte)i).ToArray();
        byte[] end = [200, 201, 202, 203];
        byte[] expected = [.. file[..90], .. end];

        await using var read = new SplicedStream(new MemoryStream(file, writable: false), 90, end);
        Assert.Equal(94, read.Length);
        using var copied = new MemoryStream();
        await read.CopyToAsync(copied);
        Assert.Equal(expected, copied.ToArray());

        // Read again from any place, over the seam between the two, as a retry and a size check do.
        read.Position = 0;
        using var again = new MemoryStream();
        var some = new byte[7];
        for (var count = read.Read(some); count > 0; count = read.Read(some))
        {
            again.Write(some, 0, count);
        }

        Assert.Equal(expected, again.ToArray());
        Assert.Equal(88, read.Seek(-6, SeekOrigin.End));
        var seam = new byte[6];
        await read.ReadExactlyAsync(seam);
        Assert.Equal([88, 89, 200, 201, 202, 203], seam);
        Assert.Equal(0, await read.ReadAsync(some));

        // A file that became shorter is an error: its new end would stand in the wrong place.
        await using var cut = new SplicedStream(new MemoryStream(file[..50], writable: false), 90, end);
        using var target = new MemoryStream();
        await Assert.ThrowsAsync<EndOfStreamException>(() => cut.CopyToAsync(target));
    }

    /// <summary>Payload files held in memory, which a test can write over between two reads.</summary>
    private sealed class Files(params byte[][] chunks) : IPayloadSource
    {
        public byte[][] Chunks { get; } = chunks;

        public int Opened { get; private set; }

        public Task<IReadOnlyList<PayloadFile>> ListChunksAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<PayloadFile>>(Chunks.Select((bytes, i) => new PayloadFile(i, $"mem://log/chunk_{i}.parquet", bytes.Length)).ToList());

        public Task<Stream> OpenAsync(PayloadFile file, CancellationToken ct = default)
        {
            Opened++;
            return Task.FromResult<Stream>(new MemoryStream(Chunks[file.Index], writable: false));
        }
    }

    private const string Parquet = "application/x-parquet";

    private static byte[] Chunk(int row, params string[] columns)
    {
        var types = columns.Select(c => (c, typeof(double))).ToList();
        using var buffer = new MemoryStream();
        ParquetFiles.WriteAsync(buffer, types, [columns.ToDictionary(c => c, c => (object?)(row + (c.Length / 10.0)), StringComparer.Ordinal)], PandasMetadata.Range(types, row, row + 1)).GetAwaiter().GetResult();
        return buffer.ToArray();
    }

    private static async Task<byte[]> ReadAsync(IPayloadSource source, PayloadFile file)
    {
        await using var stream = await source.OpenAsync(file);
        using var read = new MemoryStream();
        await stream.CopyToAsync(read);
        return read.ToArray();
    }

    [Fact]
    public async Task Every_chunk_is_listed_at_the_size_it_is_sent_at_and_read_under_the_new_names()
    {
        // A curve one chunk of a session leaves out is renamed in the ones that have it.
        var files = new Files(Chunk(0, "MD", "AMP"), Chunk(1, "MD", "AMP", "TT"));
        var source = new RenamedPayloadSource(files, Names("""{"AMP":"A_MUCH_LONGER_NAME","TT":"TTRA"}"""), Parquet);

        var chunks = await source.ListChunksAsync();
        Assert.Equal(2, chunks.Count);
        foreach (var chunk in chunks)
        {
            var sent = await ReadAsync(source, chunk);
            Assert.Equal(chunk.Size, sent.Length);
            Assert.True(sent.Length > files.Chunks[chunk.Index].Length);
            Assert.Equal((await ColumnsAsync(files.Chunks[chunk.Index])).Select(c => c.Values), (await ColumnsAsync(sent)).Select(c => c.Values));
        }

        Assert.Equal(["MD", "A_MUCH_LONGER_NAME", "TTRA"], (await ColumnsAsync(await ReadAsync(source, chunks[1]))).Select(c => c.Name));

        // A store cannot copy the file itself: it holds the old names.
        Assert.Null(await ((IPayloadSource)source).CopySourceAsync(chunks[0], null));
    }

    [Fact]
    public async Task A_file_written_over_after_it_was_listed_is_not_sent_with_the_end_of_the_one_before_it()
    {
        var files = new Files(Chunk(0, "MD", "AMP"));
        var source = new RenamedPayloadSource(files, Names("""{"AMP":"CBL"}"""), Parquet);
        var chunk = Assert.Single(await source.ListChunksAsync());
        files.Chunks[0] = Chunk(0, "MD", "AMP", "GR");

        var refused = await Assert.ThrowsAsync<DeliveryException>(() => source.OpenAsync(chunk));
        Assert.Contains("payload chunk 0 (chunk_0.parquet) changed after the delivery read its columns", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"AMP":"CBL"}""", "MD,GR", "the record renames the curve(s) AMP to CBL, and no column of the bulk data has the name(s) AMP. The columns are GR, MD")]
    [InlineData("""{"AMP":"CBL"}""", "MD,AMP,CBL", "the record renames the curve(s) AMP to CBL, and the bulk data already has a column of the name(s) CBL, so two curves would go under one name")]
    [InlineData("""{"AMP":"ARR"}""", "MD,AMP,ARR[0],ARR[1]", "already has a column of the name(s) ARR")]
    public async Task Names_the_columns_cannot_take_hold_the_record_naming_the_curves(string names, string columns, string message)
    {
        var source = new RenamedPayloadSource(new Files(Chunk(0, columns.Split(','))), Names(names), Parquet);
        Assert.Contains(message, (await Assert.ThrowsAsync<RecordHeldException>(() => source.ListChunksAsync())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_curve_that_is_the_files_row_index_and_bulk_data_that_is_no_parquet_hold_the_record()
    {
        var types = new List<(string, Type)> { ("DEPTH", typeof(double)), ("GR", typeof(double)) };
        using var buffer = new MemoryStream();
        await ParquetFiles.WriteAsync(buffer, types, [new Dictionary<string, object?> { ["DEPTH"] = 1d, ["GR"] = 2d }], PandasMetadata.Stored(types, "DEPTH"));
        var labels = new RenamedPayloadSource(new Files(buffer.ToArray()), Names("""{"DEPTH":"MD"}"""), Parquet);
        Assert.Contains("(DEPTH is the files' row index, which is never renamed)", (await Assert.ThrowsAsync<RecordHeldException>(() => labels.ListChunksAsync())).Message, StringComparison.Ordinal);

        var json = new RenamedPayloadSource(new Files("{}"u8.ToArray()), Names("""{"AMP":"CBL"}"""), "application/json");
        Assert.Contains("columns are renamed in parquet files alone", (await Assert.ThrowsAsync<RecordHeldException>(() => json.ListChunksAsync())).Message, StringComparison.Ordinal);

        var damaged = new RenamedPayloadSource(new Files("not a parquet file at all"u8.ToArray()), Names("""{"AMP":"CBL"}"""), Parquet);
        Assert.Contains("the columns of payload chunk 0 (chunk_0.parquet) cannot be renamed: it does not end as a parquet file does", (await Assert.ThrowsAsync<RecordHeldException>(() => damaged.ListChunksAsync())).Message, StringComparison.Ordinal);
    }

    private static RenderResult Rendered(string[] curves, params (string? From, string To)[] changed) => new()
    {
        Document = new JsonObject { ["data"] = new JsonObject { ["Curves"] = new JsonArray(curves.Select(c => (JsonNode)new JsonObject { ["CurveID"] = c }).ToArray()) } },
        Key = SqlFlow.Delivery.Identity.DeliveryKey.Derive("test", ["log-1"]),
        SourceKey = "[\"log-1\"]",
        Canonical = "{}",
        MetadataHash = "m",
        Holds = [],
        Redirects = changed.Select((c, i) => new RedirectChange("osdu.data.Curves[].CurveID", i, c.From is null ? null : JsonValue.Create(c.From), JsonValue.Create(c.To), "osdu.data.Curves[].LogCurveTypeID", "LogCurveType", "id", "RedirectCurveID")).ToList(),
    };

    [Fact]
    public void The_names_are_those_a_redirect_changed_in_the_order_of_the_old_ones()
    {
        Assert.Equal((null, null), BulkNames.Of(Rendered(["MD", "GR"])));

        var (names, problem) = BulkNames.Of(Rendered(["MD", "X", "CBL"], ("CBL", "X"), ("AMP", "CBL")));
        Assert.Null(problem);
        Assert.Equal("""{"AMP":"CBL","CBL":"X"}""", names!.Encode());
        Assert.Equal("AMP to CBL, CBL to X", BulkNames.Describe(names.Encode()));
        Assert.Equal(names.Names, BulkNames.Decode(names.Encode())!.Names);
        Assert.Equal(["CBL", "X", "CBL[2]", "GR"], new[] { "AMP", "CBL", "AMP[2]", "GR" }.Select(names.Column));

        // A curve whose own node gave no name has no column to rename.
        Assert.Equal((null, null), BulkNames.Of(Rendered(["MD", "CBL"], (null, "CBL"))));
    }

    [Fact]
    public void Two_curves_under_one_name_and_one_name_split_in_two_are_refused_naming_the_curves()
    {
        Assert.StartsWith("the curves 'AMP' and 'TT' would all be sent as 'CBL'", BulkNames.Of(Rendered(["CBL", "CBL"], ("AMP", "CBL"), ("TT", "CBL"))).Problem, StringComparison.Ordinal);
        Assert.StartsWith("the curves 'AMP' and 'CBL', which keeps its name would all be sent as 'CBL'", BulkNames.Of(Rendered(["CBL", "CBL"], ("AMP", "CBL"))).Problem, StringComparison.Ordinal);
        Assert.StartsWith("the record describes the curve 'AMP' 2 times, to be sent as 'CBL' and 'TT'", BulkNames.Of(Rendered(["CBL", "TT"], ("AMP", "CBL"), ("AMP", "TT"))).Problem, StringComparison.Ordinal);
        Assert.StartsWith("the record describes the curve 'AMP' 2 times, to be sent as 'CBL' and its own name", BulkNames.Of(Rendered(["CBL", "AMP"], ("AMP", "CBL"))).Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"AMP":1}""")]
    [InlineData("""{"AMP":""}""")]
    [InlineData("{")]
    public void Names_the_ledger_could_not_have_kept_are_refused_saying_what_to_do(string stored)
        => Assert.Contains("redeliver the record to plan it again", Assert.Throws<DeliveryException>(() => BulkNames.Decode(stored)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_payload_without_names_hashes_as_its_files_do_and_other_names_make_another_payload()
    {
        const string files = "0a1b";
        Assert.Null(BulkNames.Decode(null));
        Assert.Equal(files, BulkNames.PayloadHash(files, null));
        Assert.Null(BulkNames.PayloadHash(null, """{"AMP":"CBL"}"""));
        var one = BulkNames.PayloadHash(files, """{"AMP":"CBL"}""");
        var other = BulkNames.PayloadHash(files, """{"AMP":"X"}""");
        Assert.Equal(3, new[] { files, one, other }.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(one, BulkNames.PayloadHash(files, """{"AMP":"CBL"}"""));

        Assert.Equal(one, BulkNames.CarriedHash(one, """{"AMP":"CBL"}""", """{"AMP":"CBL"}"""));
        Assert.NotEqual(files, BulkNames.CarriedHash(files, null, """{"AMP":"CBL"}"""));
        Assert.NotEqual(one, BulkNames.CarriedHash(one, """{"AMP":"CBL"}""", null));
    }
}
