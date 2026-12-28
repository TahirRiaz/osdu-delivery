using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using SqlFlow.Delivery.Cli;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Engine.Preview;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Engine.Snapshots;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Planning;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Source;
using SqlFlow.Delivery.Storage;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A log whose curves a redirect renames, delivered with its bulk data (osdu/docs/reference/guides/bulk-data.md, Curves a
/// redirect renames): the sample well logs through the ddms route to a stand-in OSDU, the ledger on SQL Server, and a mapping
/// whose <c>$alsoSet</c> takes a curve's name from the entry its type is redirected by. The record and its bulk data take a
/// name together; a name changed in the cache alone sends both again though no file moved; the ledger keeps the names with the
/// record and every attempt, so a redelivery and a reversal send what they stand for; and a plan that cannot send the bulk
/// data holds the log rather than leave the two under different names.
/// </summary>
[Collection(SqlServerSuite.Name)]
[Trait("Category", "Integration")]
public sealed class RenamedBulkLedgerTests : IDisposable
{
    private const string Named = """{"GR":"GAMMA"}""";

    private readonly OsduTestDatabase _db = new();
    private readonly TestClock _clock = new();
    private readonly string _root = Samples.NewTempDirectory();
    private readonly FakeOsduPlatform _platform = new();
    private readonly FakeOsduProtocols _protocols;

    public RenamedBulkLedgerTests() => _protocols = new FakeOsduProtocols(_platform);

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public void Dispose()
    {
        _protocols.Dispose();
        _platform.Dispose();
        _db.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A file a run still holds open is the temporary folder's to clean up.
        }
    }

    /// <summary>The sample mapping with each curve's type found by its alias, redirected by the record's entries, which also name the curve.</summary>
    private string Mappings()
    {
        var folder = Path.Combine(_root, "mappings");
        Directory.CreateDirectory(folder);
        var sample = File.ReadAllText(Path.Combine(Samples.Mappings, "WellLog@1.4.0.yaml")).ReplaceLineEndings("\n");
        const string from = "        LogCurveTypeID:\n";
        const string to = "        LogCurveMainFamilyID:\n";
        var start = sample.IndexOf(from, StringComparison.Ordinal);
        var end = sample.IndexOf(to, StringComparison.Ordinal);
        Assert.True(start > 0 && end > start);
        File.WriteAllText(Path.Combine(folder, "WellLog@1.4.0.yaml"), sample[..start] + """
                    LogCurveTypeID:
                      $cache: LogCurveType.id
                      $findBy: NameAlias.AliasName = curve_id
                      $redirect:
                        $entry: NameAliasRedirect.AliasName = NameAlias.AliasName
                        $to: NameAlias.AliasName = NameAliasRedirect.RedirectAliasName
                      $alsoSet: { CurveID: RedirectCurveID }
                      $required: false

            """.ReplaceLineEndings("\n") + sample[end..]);
        return folder;
    }

    /// <summary>The curve types: one holding GR as an alias, whose entry reads it as another record's and names the curve <paramref name="name"/>.</summary>
    private static ReferenceType Curves(string? name)
    {
        static ReferenceItem Item(string code, string alias, params JsonObject[] redirects)
        {
            var fields = new Dictionary<string, ReferenceValue>(StringComparer.OrdinalIgnoreCase)
            {
                ["Code"] = ReferenceValue.Of(code),
                ["NameAlias"] = ReferenceValue.From(new JsonArray(new JsonObject { ["AliasName"] = alias })),
            };
            if (redirects.Length > 0)
            {
                fields["NameAliasRedirect"] = ReferenceValue.From(new JsonArray(redirects));
            }

            return new ReferenceItem($"dev:reference-data--LogCurveType:{code}", fields);
        }

        var entry = new JsonObject { ["AliasName"] = "GR", ["RedirectAliasName"] = "NEW-GR" };
        if (name is not null)
        {
            entry["RedirectCurveID"] = name;
        }

        return new ReferenceType("LogCurveType", "reference-data--LogCurveType",
        [
            Item("Acme-GR-OLD", "GR", entry),
            Item("Acme-GR", "NEW-GR"),

            // An entry of a curve no log has, so the field is one the entries hold whatever the entry above names.
            Item("Acme-OTHER", "OTHER", new JsonObject { ["AliasName"] = "OTHER", ["RedirectAliasName"] = "NEW-GR", ["RedirectCurveID"] = "ANOTHER" }),
        ]);
    }

    private static async Task<ReferenceSnapshot> CacheAsync(string version, ReferenceType curves)
    {
        var sample = (await Samples.SampleCache.LoadAsync(Samples.SampleCacheScope, (await Samples.SampleCache.CurrentVersionAsync(Samples.SampleCacheScope))!))!;
        return new ReferenceSnapshot(version, sample.CapturedUtc, sample.Types.Where(type => type.Name != curves.Name).Append(curves));
    }

    /// <summary>The sample flow with that mapping and a cache whose entry names the curve <paramref name="name"/>.</summary>
    private async Task<FlowRuntime> RuntimeAsync(MemoryIngestionTables tables, OsduLedger ledger, string cacheVersion, string? name, ChangeDetection detect = ChangeDetection.ContentHash)
    {
        var cache = new FixedCacheStore(Samples.SampleCacheScope, Samples.FixtureCacheFlowName, await CacheAsync(cacheVersion, Curves(name)));
        var engine = Samples.Engine(ledger, _clock, protocols: _protocols, sources: tables, cache: cache);
        var flow = Samples.LocalFlow(_root);
        flow = flow with
        {
            Render = flow.Render with { MappingsDirectory = Mappings() },
            Change = flow.Change with { PayloadDetect = detect },
            Target = flow.Target with
            {
                Endpoint = FakeOsduPlatform.Endpoint,
                Auth = new TargetAuth { Type = TargetAuthType.None },
                Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["data-partition-id"] = "dev" },
            },
            Reliability = flow.Reliability with { Retry = new FlowRetry { Attempts = 1, BaseDelayMs = 1, MaxDelayMs = 1 } },
        };
        var runtime = await FlowRuntime.CreateAsync(engine, flow, SampleEstate.Values);
        await ledger.RegisterAsync(runtime.Flow);
        return runtime;
    }

    private async Task<Guid> DeliverAsync(FlowRuntime runtime)
    {
        var run = Guid.CreateVersion7();
        runtime.RunId = run;
        runtime.Actor = "schedule:test";
        runtime.Selection = SourceSelection.Full();
        runtime.SubmissionId = null;
        await runtime.RunAsync(false);
        _clock.Advance(TimeSpan.FromMinutes(1));
        return run;
    }

    /// <summary>What a refresh to a version naming the curve <paramref name="to"/> does to the records built from the one before.</summary>
    private Task<CacheImpactResult> RefreshedAsync(OsduLedger ledger, string? from, string? to, string fromVersion, string toVersion)
        => new CacheImpactAnalyzer(ledger, _clock, NullLogger.Instance).AnalyzeAsync(Samples.SampleCacheScope, Curves(from), Curves(to), CacheChangeMode.Auto, fromVersion, toVersion);

    private static string TargetOf(int log) => "dev:work-product-component--WellLog:" + SampleEstate.Key(log).Value.ToString("N");

    private async Task<IReadOnlyList<string>> ColumnsAsync(int log)
    {
        using var bulk = new MemoryStream(_platform.Bulk[TargetOf(log)], writable: false);
        return (await ParquetFiles.ReadShapeAsync(bulk)).ColumnNames;
    }

    private List<string> CurvesOf(int log, string property = "CurveID")
        => _platform.Records[TargetOf(log)]["data"]!["Curves"]!.AsArray().Select(curve => curve![property]!.GetValue<string>()).ToList();

    /// <summary>The writes OSDU was sent since <paramref name="mark"/>: how many of records, and how many of bulk data.</summary>
    private (int Records, int Bulk) Sent(int mark)
    {
        var posts = _platform.Calls.Skip(mark).Where(c => c.Method == HttpMethod.Post && c.Uri.AbsolutePath.Contains("/welllogs", StringComparison.Ordinal)).ToList();
        return (posts.Count(c => c.Uri.AbsolutePath.EndsWith("/welllogs", StringComparison.Ordinal)), posts.Count(c => c.Uri.AbsolutePath.EndsWith("/data", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_name_an_entry_gives_goes_with_the_record_and_its_bulk_data_and_a_change_of_it_alone_sends_both_again()
    {
        var tables = await SampleEstate.BuildAsync(_root, Now.AddMinutes(-5), time: _clock);
        var logs = SampleEstate.Logs();
        var files = Directory.GetFiles(Path.Combine(_root, "curves"), "*.parquet", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
        var ledger = _db.Ledger(_clock);
        using (var first = await RuntimeAsync(tables, ledger, "names-1", "GAMMA"))
        {
            await DeliverAsync(first);
            Assert.Equal((logs.Count, logs.Count), Sent(0));
            for (var i = 0; i < logs.Count; i++)
            {
                // The record and the bulk data carry the new name together; the mnemonic stays what the source calls the curve.
                var columns = logs[i].Columns();
                Assert.Contains("GR", columns);
                var renamed = columns.Select(c => c == "GR" ? "GAMMA" : c).ToList();
                Assert.Equal(renamed, await ColumnsAsync(i));
                Assert.Equal(renamed, CurvesOf(i));
                Assert.Equal(columns, CurvesOf(i, "Mnemonic"));

                // The ledger keeps the names with the record and the attempt, and a payload hash that covers them.
                var record = (await ledger.GetRecordAsync(first.Flow.Id, SampleEstate.Key(i)))!;
                Assert.Equal((RecordStatus.Delivered, Named, (string?)null), (record.Status, record.BulkNames, record.PendingBulkNames));
                Assert.Equal(BulkNames.PayloadHash(logs[i].GridHash(), Named), record.PayloadHash);
                Assert.Equal(Named, Assert.Single(await ledger.ListAttemptsAsync(first.Flow.Id, SampleEstate.Key(i), 10)).BulkNames);
            }

            // Nothing moved: nothing is sent, neither read again nor rendered again.
            var idle = _platform.Calls.Count;
            await DeliverAsync(first);
            Assert.Equal((0, 0), Sent(idle));
            var plan = await first.PlanAsync();
            Assert.All(plan.Entries, e => Assert.Equal(SkipTier.Fingerprint, e.SkipTier));
        }

        // The entry names another curve and no source row or file moved: every log takes the new name in both.
        Assert.Equal(logs.Count, (await RefreshedAsync(ledger, "GAMMA", "GRC", "names-1", "names-2")).AffectedRecords);
        Guid second;
        var mark = _platform.Calls.Count;
        using (var runtime = await RuntimeAsync(tables, ledger, "names-2", "GRC"))
        {
            second = await DeliverAsync(runtime);
            Assert.Equal((logs.Count, logs.Count), Sent(mark));
            Assert.Contains("GRC", await ColumnsAsync(0));
            Assert.DoesNotContain("GAMMA", await ColumnsAsync(0));
            Assert.Contains("GRC", CurvesOf(0));
            var attempts = await ledger.ListAttemptsAsync(runtime.Flow.Id, SampleEstate.Key(0), 10);
            Assert.Equal(["""{"GR":"GRC"}""", Named], attempts.Select(a => a.BulkNames));

            // The bulk data sent again on its own goes under the names the record carries.
            mark = _platform.Calls.Count;
            _platform.Bulk.Clear();
            await runtime.RedeliverAsync([SampleEstate.Key(0)], RedeliverScope.Payload);
            await DeliverAsync(runtime);
            Assert.Equal((0, 1), Sent(mark));
            Assert.Contains("GRC", await ColumnsAsync(0));
            Assert.Equal("""{"GR":"GRC"}""", (await ledger.GetRecordAsync(runtime.Flow.Id, SampleEstate.Key(0)))!.BulkNames);

            // Reversing the run that renamed them puts back the record and its bulk link as they were, and the names with them.
            runtime.RunId = Guid.CreateVersion7();
            var reversed = await runtime.ReverseAsync(ReversalSource.Run(second));
            Assert.Equal(logs.Count - 1, reversed.Restored);
            Assert.Contains("GAMMA", CurvesOf(1));
            var back = (await ledger.GetRecordAsync(runtime.Flow.Id, SampleEstate.Key(1)))!;
            Assert.Equal((RecordStatus.Reverted, Named), (back.Status, back.BulkNames));
            Assert.Equal(BulkNames.PayloadHash(logs[1].GridHash(), Named), back.PayloadHash);
        }

        // No source file was written to.
        Assert.All(files, file => Assert.Equal(file.Value, File.ReadAllBytes(file.Key)));
    }

    [Fact]
    public async Task An_entry_that_names_no_curve_leaves_the_payload_what_it_always_was_and_losing_its_name_gives_the_curve_its_own_back()
    {
        var tables = await SampleEstate.BuildAsync(_root, Now.AddMinutes(-5), time: _clock);
        var logs = SampleEstate.Logs();
        var ledger = _db.Ledger(_clock);
        using (var plain = await RuntimeAsync(tables, ledger, "names-1", null))
        {
            await DeliverAsync(plain);
            var record = (await ledger.GetRecordAsync(plain.Flow.Id, SampleEstate.Key(0)))!;
            Assert.Equal((logs[0].GridHash(), (string?)null), (record.PayloadHash, record.BulkNames));

            // The bulk data is the file as it stands, byte for byte.
            var file = Assert.Single(Directory.GetFiles(SampleEstate.PayloadFolder(_root, logs[0]), "*.parquet"));
            Assert.Equal(await File.ReadAllBytesAsync(file), _platform.Bulk[TargetOf(0)]);
            Assert.Equal(logs[0].Columns(), CurvesOf(0));
        }

        await RefreshedAsync(ledger, null, "GAMMA", "names-1", "names-2");
        using (var named = await RuntimeAsync(tables, ledger, "names-2", "GAMMA"))
        {
            await DeliverAsync(named);
            Assert.Contains("GAMMA", await ColumnsAsync(0));
        }

        await RefreshedAsync(ledger, "GAMMA", null, "names-2", "names-3");
        var mark = _platform.Calls.Count;
        using (var without = await RuntimeAsync(tables, ledger, "names-3", null))
        {
            await DeliverAsync(without);
            Assert.Equal((logs.Count, logs.Count), Sent(mark));
            Assert.Equal(logs[0].Columns(), await ColumnsAsync(0));
            Assert.Equal(logs[0].Columns(), CurvesOf(0));
            var record = (await ledger.GetRecordAsync(without.Flow.Id, SampleEstate.Key(0)))!;
            Assert.Equal((logs[0].GridHash(), (string?)null), (record.PayloadHash, record.BulkNames));
        }
    }

    [Fact]
    public async Task A_preview_says_which_value_a_redirect_changed_and_the_name_the_curves_column_is_sent_under()
    {
        var tables = await SampleEstate.BuildAsync(_root, Now.AddMinutes(-5), time: _clock);
        var log = SampleEstate.Logs()[0];
        var position = log.Columns().ToList().IndexOf("GR") + 1;
        var key = System.Text.Json.JsonSerializer.Serialize(new[] { log.SourceProject, log.LogId });
        var ledger = _db.Ledger(_clock);
        using (var named = await RuntimeAsync(tables, ledger, "names-1", "GAMMA"))
        {
            var preview = await new RecordPreviewer(named).PreviewAsync(key);

            // The item, the value it had, the one it has, and the entry that gave it.
            var change = Assert.Single(preview.Document!.Redirects);
            Assert.Equal((position, "GR", "GAMMA"), (change.Item, change.From!.GetValue<string>(), change.To.GetValue<string>()));
            Assert.Equal(("LogCurveType", "dev:reference-data--LogCurveType:Acme-GR-OLD", "RedirectCurveID"), (change.Type, change.Record, change.Field));
            Assert.EndsWith("CurveID", change.Target, StringComparison.Ordinal);
            Assert.EndsWith("LogCurveTypeID", change.By, StringComparison.Ordinal);

            // The files are listed as they are stored, with the name the column goes under.
            var part = Assert.Single(preview.Payload);
            Assert.Equal(new PreviewRename("GR", "GAMMA"), Assert.Single(part.Renamed));
            Assert.Equal(log.Columns().Count, Assert.Single(part.Files).Parquet!.Columns);

            var text = new StringWriter();
            DeliveryPreviewVerbs.Show(text, [preview], json: false, null, maxDocumentChars: 100);
            Assert.Contains(
                $"redirected  {change.Target}, item {position}: \"GR\" to \"GAMMA\", the RedirectCurveID of the entry of {change.Record} that redirects {change.By}",
                text.ToString(), StringComparison.Ordinal);
            Assert.Contains("the curve GR is sent as GAMMA, the CurveID a redirect gave it; the files stay as they are", text.ToString(), StringComparison.Ordinal);
        }

        // An entry that names no curve changes nothing, and the preview says nothing of it.
        using var plain = await RuntimeAsync(tables, ledger, "names-2", null);
        var without = await new RecordPreviewer(plain).PreviewAsync(key);
        Assert.Empty(without.Document!.Redirects);
        Assert.Empty(Assert.Single(without.Payload).Renamed);
        Assert.Empty(_platform.Bulk);
    }

    [Fact]
    public async Task A_name_no_column_can_take_holds_the_log_with_nothing_sent()
    {
        var tables = await SampleEstate.BuildAsync(_root, Now.AddMinutes(-5), time: _clock);
        var ledger = _db.Ledger(_clock);

        // Every sample log has a curve RHOB or DT beside GR somewhere; MD, the index curve, is in all of them.
        using var runtime = await RuntimeAsync(tables, ledger, "names-1", "MD");
        await DeliverAsync(runtime);

        Assert.Equal((0, 0), Sent(0));
        Assert.Empty(_platform.Records);
        var record = (await ledger.GetRecordAsync(runtime.Flow.Id, SampleEstate.Key(0)))!;
        Assert.Equal(RecordStatus.Held, record.Status);
        Assert.Contains("the curves 'GR' and 'MD', which keeps its name would all be sent as 'MD'", record.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changed_name_whose_bulk_data_is_older_than_what_osdu_holds_holds_the_log_rather_than_part_the_two()
    {
        var tables = await SampleEstate.BuildAsync(_root, Now.AddMinutes(-5), time: _clock);
        var ledger = _db.Ledger(_clock);
        using (var first = await RuntimeAsync(tables, ledger, "names-1", "GAMMA", ChangeDetection.LastModified))
        {
            await DeliverAsync(first);
            Assert.Contains("GAMMA", await ColumnsAsync(0));
        }

        // The files of the first log are put back from a copy older than the one delivered, and the name changes.
        var file = Assert.Single(Directory.GetFiles(SampleEstate.PayloadFolder(_root, SampleEstate.Logs()[0]), "*.parquet"));
        File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(file).AddDays(-2));
        await RefreshedAsync(ledger, "GAMMA", "GRC", "names-1", "names-2");
        using var second = await RuntimeAsync(tables, ledger, "names-2", "GRC", ChangeDetection.LastModified);
        await DeliverAsync(second);

        var held = (await ledger.GetRecordAsync(second.Flow.Id, SampleEstate.Key(0)))!;
        Assert.Equal((RecordStatus.Held, Named), (held.Status, held.BulkNames));
        Assert.Contains("the record now names the curve(s) GR to GRC, and OSDU holds its bulk data with the curve(s) GR to GAMMA", held.LastError, StringComparison.Ordinal);
        Assert.Contains("GAMMA", CurvesOf(0));
        Assert.Contains("GAMMA", await ColumnsAsync(0));

        // The other logs' files are what OSDU holds, and take the name in both.
        Assert.Contains("GRC", CurvesOf(1));
        Assert.Contains("GRC", await ColumnsAsync(1));
    }
}
