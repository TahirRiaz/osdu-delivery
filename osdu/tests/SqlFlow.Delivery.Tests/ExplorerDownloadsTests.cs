using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.Extensions.Logging.Abstractions;
using Parquet;
using Parquet.Schema;
using SqlFlow.Core;
using SqlFlow.Core.Compute;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Engine.Assertions;
using SqlFlow.Delivery.Engine.Operations;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Engine.Search;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Storage;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// What the explorer downloads of a record (osdu/docs/reference/concepts/explorer-downloads.md): the
/// link the File service signs for a dataset's file, and the curves the Wellbore DDMS holds for one version of a record, as
/// the DDMS wrote them where one read answers them all and joined from ranges of rows where it does not. Every request is
/// checked against the contracts pinned in osdu/specs.
/// </summary>
public class ExplorerDownloadsTests
{
    private const string FileId = "test:dataset--File.Generic:0737-enrich.lasfile";
    private const string LogId = "test:work-product-component--WellLog:gamma";
    private const string Signed = "https://files.example.com/landing/0737?sig=not-to-be-shown";
    private const long Version = 1_700_000_000_000_001;

    private static readonly IReadOnlyDictionary<string, string> Nothing = new Dictionary<string, string>(StringComparer.Ordinal);

    [Fact]
    public async Task A_dataset_answers_the_link_the_File_service_signs_for_five_minutes()
    {
        var handler = Platform().On(HttpMethod.Get, "/downloadURL", HttpStatusCode.OK, $$"""{"SignedUrl":"{{Signed}}"}""");

        var before = DateTime.UtcNow;
        var answer = await AnswerAsync(handler, ExploreOperation.FileAction, FileId + ":");

        Assert.Equal((FileId, Signed), (answer["targetId"]!.GetValue<string>(), answer["url"]!.GetValue<string>()));
        Assert.InRange(answer["expiresUtc"]!.GetValue<DateTime>(), before.AddMinutes(5).AddSeconds(-1), DateTime.UtcNow.AddMinutes(5));
        var asked = Assert.Single(handler.Calls, c => c.Uri.AbsolutePath.EndsWith("/downloadURL", StringComparison.Ordinal));
        Assert.Equal("?expiryTime=5M", asked.Uri.Query);
        OsduContracts.AssertConform(handler.Calls, SignIn, OsduContracts.File);
    }

    [Fact]
    public async Task A_record_that_is_no_file_a_file_OSDU_does_not_hold_and_an_answer_without_a_link_are_said_as_they_are()
    {
        var none = Platform();
        foreach (var id in new[] { LogId, "test:dataset--FileCollection.SEGY:survey", "test:dataset--File.:nothing" })
        {
            Assert.Contains("is not a dataset of one file", (await RefusedAsync(none, ExploreOperation.FileAction, id)).Message, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(none.Calls, c => c.Uri.AbsolutePath.Contains("/files/", StringComparison.Ordinal));

        var gone = Platform().On(HttpMethod.Get, "/downloadURL", HttpStatusCode.NotFound, "{}");
        Assert.Contains("holds no file for " + FileId, (await RefusedAsync(gone, ExploreOperation.FileAction, FileId)).Message, StringComparison.Ordinal);

        // What the service answered is never quoted: it may hold a link, whoever can use it.
        foreach (var body in new[] { "{}", """{"SignedUrl":null}""", """{"SignedUrl":"landing/0737?sig=not-to-be-shown"}""", """{"SignedUrl":"file:///etc/0737?sig=not-to-be-shown"}""" })
        {
            var handler = Platform().On(HttpMethod.Get, "/downloadURL", HttpStatusCode.OK, body);
            var refused = await RefusedAsync(handler, ExploreOperation.FileAction, FileId);
            Assert.Contains("answered without a link to the file", refused.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("not-to-be-shown", refused.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Curves_one_read_answers_are_the_file_the_DDMS_wrote_byte_for_byte()
    {
        var written = await FileOfAsync([("MD", typeof(double)), ("GR", typeof(double))], [[100.0, 55.5], [100.5, null]]);
        var handler = Ddms(["MD", "GR"], 2, (_, _) => written);
        using var file = new MemoryStream();

        var answer = await AnswerAsync(handler, ExploreOperation.CurvesAction, LogId, Version, file);

        Assert.Equal(written, file.ToArray());
        Assert.Equal((2, 2L, (long)written.Length), (answer["columns"]!.GetValue<int>(), answer["rows"]!.GetValue<long>(), answer["bytes"]!.GetValue<long>()));

        // Described, then read once with no range, both of the version and never of the latest.
        var bulk = handler.Calls.Where(c => c.Uri.AbsolutePath.EndsWith("/data", StringComparison.Ordinal)).ToList();
        Assert.Equal(["?describe=true", string.Empty], bulk.Select(c => c.Uri.Query));
        Assert.All(bulk, c => Assert.Equal($"/api/os-wellbore-ddms/ddms/v3/welllogs/{LogId}/versions/{Version}/data", Uri.UnescapeDataString(c.Uri.AbsolutePath)));
        Assert.Contains("application/x-parquet", bulk[1].Headers["Accept"], StringComparison.Ordinal);
        Assert.DoesNotContain("parquet", bulk[0].Headers["Accept"], StringComparison.Ordinal);
        OsduContracts.AssertConform(handler.Calls, SignIn, OsduContracts.WellboreDdms);
    }

    [Fact]
    public async Task More_curves_than_one_read_answers_are_read_in_ranges_and_joined_in_order()
    {
        // Six rows of three columns, two rows a read (six values). PASS has a gap in the last range alone, so the DDMS's
        // dataframe gives it decimals there and whole numbers before; NOTE has no value in the first range, which then says
        // nothing of its type.
        object?[][] rows =
        [
            [100.0, 1L, null],
            [100.5, 2L, null],
            [101.0, 3L, "casing"],
            [101.5, 4L, null],
            [102.0, null, "shoe"],
            [102.5, 6L, null],
        ];
        var handler = Ddms(["MD", "PASS", "NOTE"], rows.Length, (offset, limit) =>
        {
            var page = rows.Skip((int)offset).Take((int)limit).ToArray();
            return FileOfAsync(
                [("MD", typeof(double)), ("PASS", offset == 4 ? typeof(double) : typeof(long)), ("NOTE", offset == 0 ? typeof(int) : typeof(string))], page).GetAwaiter().GetResult();
        });
        using var file = new MemoryStream();
        using var http = Http(handler);

        var written = await new WellboreCurves(new WellboreBulk(Client(http), "/api/os-wellbore-ddms"), valuesPerRead: 6)
            .WriteAsync("welllogs", LogId, Version, file, CancellationToken.None);

        Assert.Equal(new CurvesFile(3, 6, file.Length), written);
        var ranges = handler.Calls.Where(c => c.Uri.Query.Contains("offset", StringComparison.Ordinal)).Select(c => c.Uri.Query).Order(StringComparer.Ordinal);
        Assert.Equal(["?offset=0&limit=2", "?offset=2&limit=2", "?offset=4&limit=2"], ranges);
        OsduContracts.AssertConform(handler.Calls, SignIn, OsduContracts.WellboreDdms);

        var (names, read) = await ReadAsync(file);
        Assert.Equal(["MD", "PASS", "NOTE"], names);
        Assert.Equal(new object?[] { 100.0, 100.5, 101.0, 101.5, 102.0, 102.5 }, read[0]);
        Assert.Equal(new object?[] { 1.0, 2.0, 3.0, 4.0, null, 6.0 }, read[1]);
        Assert.Equal(new object?[] { null, null, "casing", null, "shoe", null }, read[2]);
    }

    [Fact]
    public async Task Ranges_that_do_not_make_one_file_of_every_row_are_refused_and_nothing_is_written()
    {
        // A range short of rows, columns that differ between ranges, and values of two types no one column holds.
        var shortOf = Ddms(["MD"], 4, (offset, _) => FileOf([("MD", typeof(double))], offset == 0 ? [[1.0], [2.0]] : [[3.0]]));
        Assert.Contains("describes 4 rows of curves", (await JoinRefusedAsync(shortOf)).Message, StringComparison.Ordinal);

        var other = Ddms(["MD"], 4, (offset, _) => FileOf([(offset == 0 ? "MD" : "TVD", typeof(double))], [[1.0], [2.0]]));
        Assert.Contains("holds other columns than the first", (await JoinRefusedAsync(other)).Message, StringComparison.Ordinal);

        var mixed = Ddms(["MD"], 4, (offset, _) => offset == 0 ? FileOf([("MD", typeof(double))], [[1.0], [2.0]]) : FileOf([("MD", typeof(string))], [["a"], ["b"]]));
        Assert.Contains("The column MD holds", (await JoinRefusedAsync(mixed)).Message, StringComparison.Ordinal);

        // A whole number no decimal holds exactly is not rounded into one.
        var rounded = Ddms(["MD"], 4, (offset, _) => offset == 0 ? FileOf([("MD", typeof(long))], [[(1L << 53) + 1], [2L]]) : FileOf([("MD", typeof(double))], [[1.5], [2.5]]));
        Assert.Contains("is not written exactly", (await JoinRefusedAsync(rounded)).Message, StringComparison.Ordinal);

        static async Task<SqlFlowException> JoinRefusedAsync(FakeHttpHandler handler)
        {
            using var file = new MemoryStream();
            using var http = Http(handler);
            var curves = new WellboreCurves(new WellboreBulk(Client(http), "/api/os-wellbore-ddms"), valuesPerRead: 2);
            var refused = await Assert.ThrowsAnyAsync<SqlFlowException>(() => curves.WriteAsync("welllogs", LogId, Version, file, CancellationToken.None));
            Assert.Equal(0, file.Length);
            return refused;
        }
    }

    [Fact]
    public async Task Curves_too_many_for_one_file_are_refused_before_any_is_read()
    {
        var wide = new BulkShape([.. Enumerable.Range(0, 3_001).Select(i => "WF" + i.ToString(CultureInfo.InvariantCulture))], 10);
        Assert.Contains("3,001 columns of curves", WellboreCurves.Refused(LogId, wide), StringComparison.Ordinal);
        Assert.Null(WellboreCurves.Refused(LogId, new BulkShape(["MD", "GR"], 25_000_000)));

        var handler = Ddms(["MD", "GR"], 25_000_001, (_, _) => throw new InvalidOperationException("no curve is read"));
        using var file = new MemoryStream();
        var refused = await RefusedAsync(handler, ExploreOperation.CurvesAction, LogId, Version, file);

        Assert.Contains("50,000,002 curve values (25,000,001 rows by 2 columns), more than the 50,000,000 one download holds", refused.Message, StringComparison.Ordinal);
        Assert.Equal(0, file.Length);
    }

    [Fact]
    public async Task Curves_that_cannot_be_read_say_why()
    {
        using var file = new MemoryStream();
        var empty = Platform().On(HttpMethod.Get, "/data", HttpStatusCode.NotFound, """{"detail":"Record not found"}""");
        Assert.Contains(
            $"holds no curves for version {Version} of {LogId}", (await RefusedAsync(empty, ExploreOperation.CurvesAction, LogId, Version, file)).Message, StringComparison.Ordinal);

        // A type the DDMS keeps none for, no version named, and nowhere to write them: refused before anything is asked.
        var unasked = Platform();
        Assert.Contains(
            "is not of a type the Wellbore DDMS keeps curves for",
            (await RefusedAsync(unasked, ExploreOperation.CurvesAction, "test:master-data--Wellbore:one", Version, file)).Message, StringComparison.Ordinal);
        Assert.Contains("Name the version", (await RefusedAsync(unasked, ExploreOperation.CurvesAction, LogId, null, file)).Message, StringComparison.Ordinal);
        Assert.Contains("none was given to write them to", (await RefusedAsync(unasked, ExploreOperation.CurvesAction, LogId, Version)).Message, StringComparison.Ordinal);
        Assert.DoesNotContain(unasked.Calls, c => c.Uri.AbsolutePath.Contains("/ddms/", StringComparison.Ordinal));

        // An answer that is no Parquet file is not sent on as one.
        var json = Ddms(["MD"], 1, (_, _) => "{\"columns\":[]}"u8.ToArray());
        Assert.Contains("which is not a Parquet file", (await RefusedAsync(json, ExploreOperation.CurvesAction, LogId, Version, file)).Message, StringComparison.Ordinal);
        Assert.Equal(0, file.Length);
    }

    [Fact]
    public async Task The_DDMS_is_read_at_the_path_the_partition_names_and_never_at_another_host()
    {
        Assert.Equal("/api/os-wellbore-ddms", PartitionConnection.WellboreDdmsRoot(Nothing, _ => null));
        Assert.Equal("/wellbore", PartitionConnection.WellboreDdmsRoot(Nothing, name => name == "OSDU_WELLBORE_DDMS_ROOT" ? "/wellbore" : null));
        Assert.DoesNotContain(PartitionConnection.WellboreDdmsRootName, PartitionConnection.Names);
        foreach (var elsewhere in new[] { "https://other.example.com/ddms", "//other.example.com/ddms", "wellbore", "/ddms?x=1", "/\\other.example.com", "${env:ROOT}", "/{id}" })
        {
            Assert.Throws<SqlFlowException>(() => PartitionConnection.WellboreDdmsRoot(Values(("OSDU_WELLBORE_DDMS_ROOT", elsewhere)), _ => null));
        }

        var written = await FileOfAsync([("MD", typeof(double))], [[1.0]]);
        var handler = Ddms(["MD"], 1, (_, _) => written);
        using var file = new MemoryStream();
        await AnswerAsync(handler, ExploreOperation.CurvesAction, LogId, Version, file, ("OSDU_WELLBORE_DDMS_ROOT", "/platform/wellbore/"));
        Assert.All(
            handler.Calls.Where(c => c.Uri.AbsolutePath.EndsWith("/data", StringComparison.Ordinal)),
            c => Assert.StartsWith("/platform/wellbore/ddms/v3/welllogs/", c.Uri.AbsolutePath, StringComparison.Ordinal));
    }

    private static bool SignIn(FakeHttpHandler.Request request) => request.Uri.AbsolutePath == "/token";

    private static FakeHttpHandler Platform()
        => new FakeHttpHandler().On(HttpMethod.Post, "/token", _ => FakeHttpHandler.Json(HttpStatusCode.OK, "{\"access_token\":\"partition-token\",\"expires_in\":600}"));

    /// <summary>A platform whose DDMS describes <paramref name="rows"/> rows of <paramref name="columns"/>, and answers a read of a range (every row when none is asked) with <paramref name="read"/>.</summary>
    private static FakeHttpHandler Ddms(string[] columns, long rows, Func<long, long, byte[]> read)
    {
        var handler = Platform();
        handler.OnMatch(
            r => r.RequestUri!.AbsolutePath.EndsWith("/data", StringComparison.Ordinal) && r.RequestUri.Query == "?describe=true",
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new { numberOfRows = rows, columns })));

        // The range is read where the request is matched, which the handler does under one lock with answering it.
        (long Offset, long Limit) asked = default;
        return handler.OnMatch(
            r =>
            {
                var query = HttpUtility.ParseQueryString(r.RequestUri!.Query);
                asked = (long.Parse(query["offset"] ?? "0", CultureInfo.InvariantCulture), long.Parse(query["limit"] ?? rows.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
                return r.RequestUri.AbsolutePath.EndsWith("/data", StringComparison.Ordinal);
            },
            _ =>
            {
                var content = new ByteArrayContent(read(asked.Offset, asked.Limit));
                content.Headers.ContentType = new("application/x-parquet");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            });
    }

    private static async Task<JsonNode> AnswerAsync(
        FakeHttpHandler handler, string action, string id, long? version = null, Stream? file = null, params (string Name, string Value)[] settings)
        => JsonNode.Parse(await new ExploreOperation(Engine(), handler, allowLoopback: true).ExecuteAsync(Payload(action, id, version, file, settings), CancellationToken.None))!["answer"]!;

    private static Task<SqlFlowException> RefusedAsync(FakeHttpHandler handler, string action, string id, long? version = null, Stream? file = null)
        => Assert.ThrowsAnyAsync<SqlFlowException>(() => AnswerAsync(handler, action, id, version, file));

    private static ComputeTaskPayload Payload(string action, string id, long? version, Stream? file, (string Name, string Value)[] settings)
    {
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ExploreOperation.ConnectionArgument] = ExploreOperation.PartitionConnectionValue,
            [DeliveryOperation.PartitionArgument] = "test",
            [ExploreOperation.ActionArgument] = action,
            ["targetId"] = id,
        };
        if (version is { } read)
        {
            arguments["version"] = read.ToString(CultureInfo.InvariantCulture);
        }

        var payload = new ComputeTaskPayload
        {
            Operation = ExploreOperation.OperationName,
            SourceRef = "test",
            Arguments = arguments,
            References = Values(
            [
                ("OSDU_URL", "http://localhost"), ("OSDU_TOKEN_URL", "http://localhost/token"), ("OSDU_SCOPE", "api://osdu/.default"),
                ("OSDU_CLIENT_ID", "partition-client"), ("OSDU_CLIENT_SECRET", "${env:" + SecretVariable + "}"), .. settings,
            ]),
        };
        return file is null ? payload : OperationFiles.For(payload, file);
    }

    /// <summary>The client secret's reference, which no other suite sets.</summary>
    private const string SecretVariable = "OSDU_EXPLORER_DOWNLOADS_TEST_SECRET";

    private static EngineContext Engine()
    {
        Environment.SetEnvironmentVariable(SecretVariable, "partition-client-secret");
        var stores = Samples.Stores();
        return new EngineContext(
            new DeliveryDocumentLoader(), new MemoryIngestionTables(), new StoragePayloadFiles(stores), stores, new SecretResolver([new EnvSecretProvider()]), Ledger: null,
            TimeProvider.System, NullLoggerFactory.Instance, new DefaultProtocolFactory(), CompositeDeliveryListener.Empty);
    }

    private static HttpRuntime Http(FakeHttpHandler handler)
        => new(new FlowReliability(), new SecretResolver([new EnvSecretProvider()]), TimeProvider.System, handler, allowLoopback: true);

    private static OsduHttpClient Client(HttpRuntime http)
        => new(http, "http://localhost", new TargetAuth { Type = TargetAuthType.None }, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["data-partition-id"] = "test" });

    private static Dictionary<string, string> Values(params (string Name, string Value)[] values)
        => values.ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);

    private static byte[] FileOf((string Name, Type ClrType)[] columns, object?[][] rows) => FileOfAsync(columns, rows).GetAwaiter().GetResult();

    /// <summary>A Parquet file of <paramref name="rows"/>, each its values in column order.</summary>
    private static async Task<byte[]> FileOfAsync((string Name, Type ClrType)[] columns, object?[][] rows)
    {
        using var file = new MemoryStream();
        await ParquetFiles.WriteAsync(
            file, columns, [.. rows.Select(row => (IReadOnlyDictionary<string, object?>)columns.Select((c, i) => (c.Name, Value: row[i])).ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal))]);
        return file.ToArray();
    }

    /// <summary>The columns of a Parquet file by name, and every value of each, its row groups one after another.</summary>
    private static async Task<(List<string> Names, List<List<object?>> Values)> ReadAsync(MemoryStream file)
    {
        file.Position = 0;
        await using var reader = await ParquetReader.CreateAsync(file, leaveStreamOpen: true);
        var fields = reader.Schema.Fields.OfType<DataField>().ToList();
        var values = fields.ConvertAll(_ => new List<object?>());
        for (var group = 0; group < reader.RowGroupCount; group++)
        {
            using var rows = reader.OpenRowGroupReader(group);
            for (var c = 0; c < fields.Count; c++)
            {
                values[c].AddRange((await ParquetFiles.ReadColumnValuesAsync(rows, fields[c], CancellationToken.None)).Cast<object?>());
            }
        }

        return (fields.ConvertAll(f => f.Name), values);
    }
}
