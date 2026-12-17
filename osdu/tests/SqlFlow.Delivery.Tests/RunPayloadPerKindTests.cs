using SqlFlow.Core;
using SqlFlow.Core.Runs;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Engine;
using SqlFlow.Delivery.Engine.Planning;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Yaml;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// What a run of each of the module's kinds takes in its payload, and what a delivery flow mints its ids with: every kind
/// refuses every payload property it does not take, in the one message shape the delivery kind refuses with; the partition
/// a flow is bound to, however it is bound, is the partition its ids are minted in; and the hold a record whose id moved
/// meets names what can move an id.
/// </summary>
public sealed class RunPayloadPerKindTests
{
    private static readonly DeliveryDocumentLoader Loader = new();

    /// <summary>One payload per property a run asks something by, each with a value its parsing accepts.</summary>
    private static readonly IReadOnlyDictionary<string, string> Payloads = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [DeliveryRunPayload.ForceProperty] = """{"force":true}""",
        [DeliveryRunPayload.SubmissionIdProperty] = """{"submissionId":"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f70"}""",
        [DeliveryRunPayload.RunIdProperty] = """{"runId":"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f71"}""",
        [DeliveryRunPayload.RecordKeysProperty] = """{"recordKeys":["0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f72"]}""",
        [DeliveryRunPayload.MaxRecordsProperty] = """{"maxRecords":100}""",
        [DeliveryRunPayload.RedeliverProperty] = """{"redeliver":"all"}""",
        [DeliveryRunPayload.RerenderProperty] = """{"rerender":true}""",
        [DeliveryRunPayload.SlicesProperty] = """{"slices":[0]}""",
        [DeliveryRunPayload.RateShareProperty] = """{"rateShare":3}""",
        [DeliveryRunPayload.InterfaceProperty] = """{"interface":"logs"}""",
        [DeliveryRunPayload.InterfacesProperty] = """{"interfaces":["logs"]}""",
        [DeliveryRunPayload.ConfirmProperty] = """{"confirm":"dev"}""",
        [DeliveryRunPayload.ScopeProperty] = """{"scope":"record"}""",
        [DeliveryRunPayload.FilterProperty] = """{"filter":{"status":"failed"}}""",
        [DeliveryRunPayload.PurgeLedgerProperty] = """{"purgeLedger":true}""",
        [DeliveryRunPayload.LeaveInOsduProperty] = """{"leaveInOsdu":true}""",
        [DeliveryRunPayload.TestsProperty] = """{"tests":["wellbores"]}""",
        [DeliveryRunPayload.TagsProperty] = """{"tags":["smoke"]}""",
        [DeliveryRunPayload.DimensionsProperty] = """{"dimensions":["Field"]}""",
        [DeliveryRunPayload.InventoriesProperty] = """{"inventories":["WellLogs"]}""",
        [DeliveryRunPayload.RemovalProperty] = """{"removal":{"finding":"orphan","scope":"record","expected":1}}""",
        [DeliveryRunPayload.SelectionProperty] = """{"selection":42}""",
        [DeliveryRunPayload.EntriesProperty] = """{"entries":["wellbores"]}""",
        [DeliveryRunPayload.ApproveProperty] = """{"approve":{"expected":3}}""",
        [DeliveryRunPayload.GuardPercentProperty] = """{"guardPercent":100}""",
        [DeliveryRunPayload.GuardRecordsProperty] = """{"guardRecords":5000}""",
        [DeliveryRunPayload.DownloadsProperty] = """{"downloads":["Logs"]}""",
    };

    /// <summary>What each kind's runs take besides the central configuration, as its documentation lists them.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> Takes = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [FlowDefinition.FlowTypeName] =
        [
            DeliveryRunPayload.ForceProperty, DeliveryRunPayload.SubmissionIdProperty, DeliveryRunPayload.RunIdProperty, DeliveryRunPayload.RecordKeysProperty,
            DeliveryRunPayload.MaxRecordsProperty, DeliveryRunPayload.RedeliverProperty, DeliveryRunPayload.RerenderProperty, DeliveryRunPayload.SlicesProperty, DeliveryRunPayload.RateShareProperty,
            DeliveryRunPayload.InterfaceProperty, DeliveryRunPayload.InterfacesProperty, DeliveryRunPayload.ConfirmProperty,
            DeliveryRunPayload.ScopeProperty, DeliveryRunPayload.FilterProperty, DeliveryRunPayload.PurgeLedgerProperty, DeliveryRunPayload.LeaveInOsduProperty,
        ],
        [RetrievalDefinition.FlowTypeName] = [DeliveryRunPayload.ForceProperty],
        [CacheDefinition.FlowTypeName] = [],
        [AssertionFlowDefinition.FlowTypeName] = [DeliveryRunPayload.TestsProperty, DeliveryRunPayload.TagsProperty],
        [DimensionFlowDefinition.FlowTypeName] = [DeliveryRunPayload.DimensionsProperty, DeliveryRunPayload.RateShareProperty],
        [InventoryFlowDefinition.FlowTypeName] =
            [DeliveryRunPayload.InventoriesProperty, DeliveryRunPayload.RemovalProperty, DeliveryRunPayload.ConfirmProperty, DeliveryRunPayload.SelectionProperty],
        [RemovalFlowDefinition.FlowTypeName] =
        [
            DeliveryRunPayload.EntriesProperty, DeliveryRunPayload.ApproveProperty, DeliveryRunPayload.ConfirmProperty,
            DeliveryRunPayload.GuardPercentProperty, DeliveryRunPayload.GuardRecordsProperty,
        ],
        [DownloadFlowDefinition.FlowTypeName] = [DeliveryRunPayload.DownloadsProperty, DeliveryRunPayload.ForceProperty],
    };

    private const string Configuration = """
        "references":{"OSDU_URL":"https://osdu.example.test"},"partitionReferences":{"test":{"OSDU_LEGAL_TAG":"test-legal"}}
        """;

    private static IFlowDocumentKind Kind(string flowType) => flowType switch
    {
        FlowDefinition.FlowTypeName => new DeliveryFlowKind(Loader),
        RetrievalDefinition.FlowTypeName => new RetrievalFlowKind(Loader),
        CacheDefinition.FlowTypeName => new CacheFlowKind(Loader),
        AssertionFlowDefinition.FlowTypeName => new AssertionFlowKind(Loader),
        DimensionFlowDefinition.FlowTypeName => new DimensionFlowKind(Loader),
        InventoryFlowDefinition.FlowTypeName => new InventoryFlowKind(Loader),
        RemovalFlowDefinition.FlowTypeName => new RemovalFlowKind(Loader),
        DownloadFlowDefinition.FlowTypeName => new DownloadFlowKind(Loader),
        _ => throw new ArgumentOutOfRangeException(nameof(flowType), flowType, "not one of the module's kinds"),
    };

    /// <summary>Every kind of the module with every payload property it does not take.</summary>
    public static TheoryData<string, string> Refused()
    {
        var data = new TheoryData<string, string>();
        foreach (var (flowType, takes) in Takes)
        {
            foreach (var property in Payloads.Keys.Where(p => !takes.Contains(p, StringComparer.Ordinal)))
            {
                data.Add(flowType, property);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void Every_kind_refuses_every_payload_property_it_does_not_take_in_the_delivery_kinds_message_shape(string flowType, string property)
    {
        var refused = Assert.Throws<SqlFlowException>(() => Kind(flowType).ValidateParameters(new RunParameters { Payload = Payloads[property] }));

        // The property, the kind, the runs that do take it, and what the kind's payload names: one shape for every kind.
        var kind = $"{(flowType is AssertionFlowDefinition.FlowTypeName or InventoryFlowDefinition.FlowTypeName ? "an" : "a")} {flowType} flow";
        Assert.StartsWith($"payload {property} does not apply to {kind}: only ", refused.Message, StringComparison.Ordinal);
        Assert.Contains($"; {kind}'s payload ", refused.Message, StringComparison.Ordinal);
        Assert.EndsWith(".", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_keys_each_kind_once_accepted_silently_are_refused_and_name_what_the_kind_takes()
    {
        static string Refusal(IFlowDocumentKind kind, string payload)
            => Assert.Throws<SqlFlowException>(() => kind.ValidateParameters(new RunParameters { Payload = payload })).Message;

        var retrieval = new RetrievalFlowKind(Loader);
        Assert.Equal(
            "payload interface does not apply to a retrieval flow: only a delivery flow's runs name an interface; a retrieval flow's payload names only force.",
            Refusal(retrieval, Payloads[DeliveryRunPayload.InterfaceProperty]));
        Assert.StartsWith("payload interfaces does not apply to a retrieval flow", Refusal(retrieval, Payloads[DeliveryRunPayload.InterfacesProperty]), StringComparison.Ordinal);
        Assert.StartsWith("payload runId does not apply to a retrieval flow", Refusal(retrieval, Payloads[DeliveryRunPayload.RunIdProperty]), StringComparison.Ordinal);
        Assert.StartsWith("payload confirm does not apply to a retrieval flow", Refusal(retrieval, Payloads[DeliveryRunPayload.ConfirmProperty]), StringComparison.Ordinal);

        var assertion = new AssertionFlowKind(Loader);
        Assert.Equal(
            "payload runId does not apply to an assertion flow: only a delivery flow's reverse run names the run it reverses; an assertion flow's payload names only tests and tags.",
            Refusal(assertion, Payloads[DeliveryRunPayload.RunIdProperty]));
        Assert.StartsWith("payload confirm does not apply to an assertion flow", Refusal(assertion, Payloads[DeliveryRunPayload.ConfirmProperty]), StringComparison.Ordinal);

        var dimension = new DimensionFlowKind(Loader);
        Assert.StartsWith("payload runId does not apply to a dimension flow", Refusal(dimension, Payloads[DeliveryRunPayload.RunIdProperty]), StringComparison.Ordinal);
        Assert.Equal(
            "payload confirm does not apply to a dimension flow: only a delivery flow's run deleting the ledger, an inventory flow's remove and restore runs and a removal flow's approved run name the partition they act in; a dimension flow's payload names only dimensions and rateShare.",
            Refusal(dimension, Payloads[DeliveryRunPayload.ConfirmProperty]));

        Assert.Equal(
            "payload runId does not apply to an inventory flow: only a delivery flow's reverse run names the run it reverses; an inventory flow's payload names only inventories, removal, restore, confirm, selection and duplicateCheck.",
            Refusal(new InventoryFlowKind(Loader), Payloads[DeliveryRunPayload.RunIdProperty]));

        Assert.Equal(
            "payload submissionId does not apply to a cache flow: only a delivery flow's runs name a submission; a cache flow's payload names only types.",
            Refusal(new CacheFlowKind(Loader), Payloads[DeliveryRunPayload.SubmissionIdProperty]));

        Assert.Equal(
            "payload inventories does not apply to a removal flow: only an inventory flow's runs select inventories; a removal flow's payload names only entries, approve, confirm, guardPercent and guardRecords.",
            Refusal(new RemovalFlowKind(Loader), Payloads[DeliveryRunPayload.InventoriesProperty]));
        Assert.Equal(
            "payload inventories does not apply to a download flow: only an inventory flow's runs select inventories; a download flow's payload names only downloads and force.",
            Refusal(new DownloadFlowKind(Loader), Payloads[DeliveryRunPayload.InventoriesProperty]));
        Assert.Equal(
            "payload downloads does not apply to a retrieval flow: only a download flow's runs select downloads; a retrieval flow's payload names only force.",
            Refusal(retrieval, Payloads[DeliveryRunPayload.DownloadsProperty]));
        Assert.Equal(
            "payload force does not apply to the plan operation: a plan writes no file, and only a download run writes every record again.",
            Assert.Throws<SqlFlowException>(() => new DownloadFlowKind(Loader).ValidateParameters(
                new RunParameters { Operation = DeliveryOperations.Plan, Payload = Payloads[DeliveryRunPayload.ForceProperty] })).Message);
        Assert.Equal(
            "payload entries does not apply to a delivery flow: only a removal flow's runs select removals; a delivery flow's payload names only force, submissionId, runId, recordKeys, maxRecords, redeliver, rerender, content, slices, rateShare, interface, interfaces, confirm, scope, restriction, filter, purgeLedger and leaveInOsdu.",
            Refusal(new DeliveryFlowKind(Loader), Payloads[DeliveryRunPayload.EntriesProperty]));
    }

    [Fact]
    public void Every_kind_takes_what_it_names_beside_the_central_configuration()
    {
        static RunParameters With(string? operation, string named)
            => new() { Operation = operation, Payload = "{" + string.Join(",", new[] { named, Configuration.Trim() }.Where(p => p.Length > 0)) + "}" };

        new DeliveryFlowKind(Loader).ValidateParameters(With(null, "\"force\":true,\"interfaces\":[\"logs\"]"));
        new DeliveryFlowKind(Loader).ValidateParameters(With(DeliveryOperations.Reverse, "\"runId\":\"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f71\",\"interface\":\"logs\""));
        new DeliveryFlowKind(Loader).ValidateParameters(With(DeliveryOperations.DeleteLedger, "\"confirm\":\"dev\""));
        new DeliveryFlowKind(Loader).ValidateParameters(With(DeliveryOperations.DeleteLedger, "\"confirm\":\"dev\",\"leaveInOsdu\":true"));
        new DeliveryFlowKind(Loader).ValidateParameters(With(
            DeliveryOperations.Remove, "\"interface\":\"logs\",\"recordKeys\":[\"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f72\"],\"scope\":\"record\",\"purgeLedger\":true"));
        new DeliveryFlowKind(Loader).ValidateParameters(With(DeliveryOperations.Remove, "\"filter\":{\"status\":\"failed\"},\"scope\":\"everything\""));
        new RetrievalFlowKind(Loader).ValidateParameters(With(null, "\"force\":true"));
        new CacheFlowKind(Loader).ValidateParameters(With(null, string.Empty));
        new CacheFlowKind(Loader).ValidateParameters(With(DeliveryOperations.Plan, "\"types\":[\"UnitOfMeasure\"]"));
        new AssertionFlowKind(Loader).ValidateParameters(With(null, "\"tests\":[\"wellbores\"],\"tags\":[\"smoke\"]"));
        new DimensionFlowKind(Loader).ValidateParameters(With(DeliveryOperations.Plan, "\"dimensions\":[\"Field\"]"));
        new InventoryFlowKind(Loader).ValidateParameters(With(DeliveryOperations.Reconcile, "\"inventories\":[\"WellLogs\"]"));
        new InventoryFlowKind(Loader).ValidateParameters(With(
            DeliveryOperations.Remove, "\"inventories\":[\"WellLogs\"],\"removal\":{\"finding\":\"orphan\",\"scope\":\"record\",\"expected\":1},\"confirm\":\"dev\""));
        new InventoryFlowKind(Loader).ValidateParameters(With(DeliveryOperations.Match, "\"inventories\":[\"WellLogs\"],\"selection\":7"));
        new RemovalFlowKind(Loader).ValidateParameters(With(null, "\"entries\":[\"wellbores\"]"));
        new RemovalFlowKind(Loader).ValidateParameters(With(DeliveryOperations.Plan, "\"entries\":[\"wellbores\"]"));
        new RemovalFlowKind(Loader).ValidateParameters(With(
            DeliveryOperations.Remove, "\"entries\":[\"wellbores\"],\"approve\":{\"expected\":3},\"confirm\":\"dev\""));
        new DownloadFlowKind(Loader).ValidateParameters(With(null, "\"downloads\":[\"Logs\"],\"force\":true"));
        new DownloadFlowKind(Loader).ValidateParameters(With(DeliveryOperations.Plan, "\"downloads\":[\"Logs\"]"));

        // A property written as false or empty asks for nothing, so no kind refuses it, as the delivery kind never has.
        new CacheFlowKind(Loader).ValidateParameters(new RunParameters { Payload = """{"force":false,"recordKeys":[],"tests":[]}""" });
    }

    /// <summary>
    /// What a remove run takes (osdu/docs/reference/concepts/removal-and-reversal.md, Removing records from OSDU): how much of
    /// each record goes, its records by key or by the listing filter, every part of that filter, and the ledger step only with
    /// a scope that takes the records out of OSDU; nothing a removal does not do, and none of it on another operation.
    /// </summary>
    [Fact]
    public void A_remove_run_names_how_much_goes_and_its_records_and_nothing_a_removal_does_not_do()
    {
        static string Refusal(string payload, string operation)
            => Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse(payload).Validate(operation)).Message;

        const string Key = "\"recordKeys\":[\"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f72\"]";
        var byKey = DeliveryRunPayload.Parse("{\"interface\":\"logs\"," + Key + ",\"scope\":\"record\",\"purgeLedger\":true}");
        byKey.Validate(DeliveryOperations.Remove);
        Assert.Equal((RemovalChoice.Record, true), (byKey.Scope, byKey.PurgeLedger));
        Assert.Equal("{" + Key + ",\"interface\":\"logs\",\"scope\":\"record\",\"purgeLedger\":true}", byKey.ToJson());

        // The filter travels whole, the issue the listing was narrowed to included, and reads back as the listing it was.
        var issue = ProblemSignature.Of("Unit 'ft' is not in the reference cache");
        var listing = new RecordQuery
        {
            Status = RecordStatus.Failed,
            Problem = issue,
            Search = "NO_15",
            DeliveredBySubmissionId = Guid.Parse("0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f70"),
        };
        var byFilter = new DeliveryRunPayload { Filter = listing, Scope = RemovalChoice.Everything };
        var back = DeliveryRunPayload.Parse(byFilter.ToJson());
        back.Validate(DeliveryOperations.Remove);
        Assert.Equal(listing, back.Filter);
        Assert.Contains($"\"issue\":\"{ProblemSignature.Format(issue)}\"", byFilter.ToJson(), StringComparison.Ordinal);

        // So do the Step held and access filters, a set of missing values, and the parts a run split its delivery into, which a
        // node cannot read again: left out, the run would remove more records, or fewer, than the operator was shown.
        var missing = ProblemSignature.Of("data.Curves[].CurveUnit");
        var narrowed = new RecordQuery
        {
            RunId = Guid.Parse("0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f73"),
            RunParts = [Guid.Parse("0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f74"), Guid.Parse("0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f75")],
            StepHeld = true,
            Restricted = true,
            AccessRestricted = true,
            Incomplete = true,
            Missing = missing,
        };
        var narrowedBack = DeliveryRunPayload.Parse(new DeliveryRunPayload { Filter = narrowed, Scope = RemovalChoice.Record }.ToJson()).Filter!;
        Assert.Equal(narrowed.RunParts, narrowedBack.RunParts);
        Assert.Equal(narrowed, narrowedBack with { RunParts = narrowed.RunParts });
        foreach (var part in new[] { "incomplete", "restricted" })
        {
            var only = DeliveryRunPayload.Parse($$"""{"filter":{"{{part}}":true},"scope":"record"}""").Filter!;
            Assert.Equal((part == "incomplete", part == "restricted"), (only.Incomplete, only.Restricted));
        }

        Assert.Contains(
            "runParts names the parts of a run, and the filter names no runId",
            Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse("""{"filter":{"runParts":["0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f74"]},"scope":"record"}""")).Message,
            StringComparison.Ordinal);
        Assert.Contains(
            "payload filter missing 'unit' is not a set of missing values",
            Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse("""{"filter":{"missing":"unit"},"scope":"record"}""")).Message,
            StringComparison.Ordinal);

        // A removal takes as many keys as one removal may, past the thousand any other run is scoped to.
        var keys = Enumerable.Range(0, DeliveryRunPayload.MaxRecordKeys + 1).Select(_ => Guid.NewGuid()).ToList();
        DeliveryRunPayload.Parse(new DeliveryRunPayload { RecordKeys = keys, Scope = RemovalChoice.Record }.ToJson()).Validate(DeliveryOperations.Remove);
        Assert.Contains(
            "one run is scoped to at most 1000 records",
            Refusal(new DeliveryRunPayload { RecordKeys = keys }.ToJson()!, DeliveryOperations.Deliver),
            StringComparison.Ordinal);

        Assert.Equal(
            "payload scope is required by the remove operation: name how much of each record goes, record, previous, history or everything, or restrict or unrestrict its access.",
            Refusal("{" + Key + "}", DeliveryOperations.Remove));
        Assert.StartsWith("payload names no records for the remove operation", Refusal("""{"scope":"record"}""", DeliveryOperations.Remove), StringComparison.Ordinal);
        foreach (var (json, why) in new[]
        {
            ("{" + Key + ",\"filter\":{},\"scope\":\"record\"}", "by recordKeys or by filter, not both"),
            ("{" + Key + ",\"scope\":\"history\",\"purgeLedger\":true}", "not with history"),
            ("{" + Key + ",\"scope\":\"previous\",\"purgeLedger\":true}", "not with previous"),
            ("{" + Key + ",\"scope\":\"record\",\"force\":true}", "passes no gate"),
            ("{" + Key + ",\"scope\":\"record\",\"redeliver\":\"all\"}", "sends nothing"),
            ("""{"filter":{},"scope":"record","interfaces":["logs"]}""", "one interface's ledger"),
            ("""{"filter":{},"scope":"record","submissionId":"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f70"}""", "which can name a submission"),
        })
        {
            Assert.Contains(why, Refusal(json, DeliveryOperations.Remove), StringComparison.Ordinal);
        }

        // None of it applies to another operation, and what it names is read as strictly as the rest of the payload.
        Assert.StartsWith("payload scope does not apply to the deliver operation", Refusal("""{"scope":"record"}""", DeliveryOperations.Deliver), StringComparison.Ordinal);
        Assert.StartsWith("payload filter does not apply to the sync operation", Refusal("""{"filter":{}}""", DeliveryOperations.Sync), StringComparison.Ordinal);
        Assert.StartsWith(
            "payload purgeLedger does not apply to the delete-ledger operation",
            Refusal("""{"confirm":"dev","purgeLedger":true}""", DeliveryOperations.DeleteLedger),
            StringComparison.Ordinal);

        // Leaving every record in OSDU is the run deleting the ledger's alone, and travels with its confirmation.
        Assert.StartsWith(
            "payload leaveInOsdu does not apply to the remove operation: only a run deleting the ledger leaves every record in OSDU",
            Refusal("{" + Key + ",\"scope\":\"record\",\"leaveInOsdu\":true}", DeliveryOperations.Remove),
            StringComparison.Ordinal);
        var leaving = DeliveryRunPayload.Parse("""{"confirm":"dev","leaveInOsdu":true}""");
        leaving.Validate(DeliveryOperations.DeleteLedger);
        Assert.Equal(("dev", true), (leaving.Confirm, leaving.LeaveInOsdu));
        Assert.Equal("""{"confirm":"dev","leaveInOsdu":true}""", leaving.ToJson());

        // A run of a whole source asks each interface it runs all of it, as a run of that interface alone takes it.
        var source = DeliveryRunPayload.Parse("""{"interfaces":["wellbores","welllogs"],"confirm":"dev","leaveInOsdu":true}""");
        source.Validate(DeliveryOperations.DeleteLedger);
        var own = source.ForInterface("welllogs");
        own.Validate(DeliveryOperations.DeleteLedger);
        Assert.Equal(("welllogs", "dev", true), (own.Interface, own.Confirm, own.LeaveInOsdu));
        Assert.Empty(own.Interfaces);
        Assert.Contains(
            "payload scope must be one of record, previous, history, everything, restrict or unrestrict",
            Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse("""{"scope":"purge"}""")).Message,
            StringComparison.Ordinal);
        Assert.Contains(
            "payload filter must be a JSON object",
            Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse("""{"filter":"failed"}""")).Message,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// What a run of the first records of its scope takes (osdu/docs/reference/cli/run.md, A delivery flow's payload): a deliver,
    /// plan, intake or replan run reads 1 to 1,000 of them, as a run of the scope, so never beside the records it names, a
    /// submission or slices; a deliver run does not send records again or bring them up to date beside it, which would reach
    /// every delivered record, while a plan may render every one of its first records. 0 reads the scope whole, whatever the
    /// flow's own source.record.maxRecords says, and so stands beside all of them.
    /// </summary>
    [Fact]
    public void A_run_of_the_first_records_of_its_scope_reads_one_to_a_thousand_of_them_and_nothing_a_run_of_named_records_does()
    {
        static string Refusal(string payload, string operation)
            => Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse(payload).Validate(operation)).Message;

        var first = DeliveryRunPayload.Parse("""{"maxRecords":100,"force":true,"interfaces":["logs"]}""");
        first.Validate(DeliveryOperations.Deliver);
        Assert.Equal(100, first.MaxRecords);
        Assert.Equal("""{"force":true,"maxRecords":100,"interfaces":["logs"]}""", first.ToJson());
        DeliveryRunPayload.Parse("""{"maxRecords":1}""").Validate(DeliveryOperations.Intake);
        DeliveryRunPayload.Parse("""{"maxRecords":1000,"rerender":true}""").Validate(DeliveryOperations.Plan);
        DeliveryRunPayload.Parse("""{"maxRecords":5}""").Validate(DeliveryOperations.Replan);
        Assert.Null(DeliveryRunPayload.Parse("""{"force":true}""").MaxRecords);

        // 0 reads the whole scope: it asks nothing of what else the run names.
        var whole = DeliveryRunPayload.Parse("""{"maxRecords":0}""");
        whole.Validate(DeliveryOperations.Deliver);
        Assert.Equal(0, whole.MaxRecords);
        Assert.Equal("""{"maxRecords":0}""", whole.ToJson());
        DeliveryRunPayload.Parse("""{"maxRecords":0,"recordKeys":["0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f72"]}""").Validate(DeliveryOperations.Deliver);
        DeliveryRunPayload.Parse("""{"maxRecords":0,"submissionId":"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f70"}""").Validate(DeliveryOperations.Intake);
        DeliveryRunPayload.Parse("""{"maxRecords":0,"redeliver":"all"}""").Validate(DeliveryOperations.Deliver);

        Assert.Equal(
            "payload maxRecords is -1; a run reads the first 1 to 1,000 records of its scope, or 0 reads the scope whole.",
            Refusal("""{"maxRecords":-1}""", DeliveryOperations.Deliver));
        Assert.StartsWith("payload maxRecords is 1001;", Refusal("""{"maxRecords":1001}""", DeliveryOperations.Plan), StringComparison.Ordinal);
        Assert.Equal(
            "payload maxRecords must be a whole number: how many of the first records of its scope the run reads.",
            Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse("""{"maxRecords":"100"}""")).Message);
        Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse("""{"maxRecords":2.5}"""));

        foreach (var operation in new[]
        {
            DeliveryOperations.Drain, DeliveryOperations.Verify, DeliveryOperations.Sync, DeliveryOperations.Undo,
        })
        {
            Assert.Equal(
                $"payload maxRecords does not apply to the {operation} operation: only a deliver, plan, intake or replan run reads the first records of its scope.",
                Refusal("""{"maxRecords":10}""", operation));
        }

        Assert.Equal(
            "payload names both recordKeys and maxRecords; a run reads the records it names or the first records of its scope, not both.",
            Refusal("""{"maxRecords":10,"recordKeys":["0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f72"]}""", DeliveryOperations.Deliver));
        Assert.Equal(
            "payload names both maxRecords and submissionId; a run on a submission reads the rows that submission recorded, so only a run of the scope reads its first records.",
            Refusal("""{"maxRecords":10,"submissionId":"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f70"}""", DeliveryOperations.Intake));
        Assert.StartsWith(
            "payload names both maxRecords and slices;",
            Refusal("""{"maxRecords":10,"slices":[0]}""", DeliveryOperations.Plan),
            StringComparison.Ordinal);
        Assert.Equal(
            "payload redeliver does not apply to the deliver operation: a run of the first records of its scope sends what they render; send records again by naming them in recordKeys.",
            Refusal("""{"maxRecords":10,"redeliver":"all"}""", DeliveryOperations.Deliver));
        Assert.StartsWith(
            "payload rerender does not apply to the deliver operation: a run of the first records of its scope renders them",
            Refusal("""{"maxRecords":10,"rerender":true}""", DeliveryOperations.Deliver),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// How many runs of a fan-out share the flow's rate limit travels with each of its runs: only a slice run (or an intake or
    /// drain of the coordinating run's submission) carries it, and it counts the coordinating run and at most every run a
    /// flow allows.
    /// </summary>
    [Fact]
    public void A_rate_share_travels_with_a_fan_out_member_and_counts_the_runs_that_share_the_rate()
    {
        const string Submission = "\"submissionId\":\"0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f70\"";
        static string Refusal(string payload, string operation)
            => Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse(payload).Validate(operation)).Message;

        var drain = DeliveryRunPayload.Parse("{" + Submission + ",\"rateShare\":9}");
        drain.Validate(DeliveryOperations.Drain);
        Assert.Equal(9, drain.RateShare);
        Assert.Equal("{" + Submission + ",\"rateShare\":9}", drain.ToJson());
        DeliveryRunPayload.Parse("{" + Submission + ",\"slices\":[1],\"rateShare\":65}").Validate(DeliveryOperations.Intake);
        Assert.Null(DeliveryRunPayload.Parse("{" + Submission + "}").RateShare);

        DeliveryRunPayload.Parse("{" + Submission + ",\"slices\":[2,3],\"rateShare\":3}").Validate(DeliveryOperations.Deliver);
        Assert.Equal(
            "payload rateShare does not apply to the deliver operation: only a part of a split delivery shares the delivery's rate limit.",
            Refusal("""{"rateShare":2}""", DeliveryOperations.Deliver));
        Assert.Equal(
            "payload rateShare does not apply to the verify operation: only a part of a split delivery shares the delivery's rate limit.",
            Refusal("""{"rateShare":2}""", DeliveryOperations.Verify));
        Assert.Equal(
            "payload rateShare does not apply to the drain operation: a part shares the rate of the delivery whose submission it works on, which submissionId names.",
            Refusal("""{"rateShare":2}""", DeliveryOperations.Drain));
        Assert.Equal(
            "payload rateShare is 1; the runs a split delivery shares its rate limit between number 2 to 65.",
            Refusal("{" + Submission + ",\"rateShare\":1}", DeliveryOperations.Drain));
        Assert.StartsWith("payload rateShare is 66;", Refusal("{" + Submission + ",\"rateShare\":66}", DeliveryOperations.Intake), StringComparison.Ordinal);
        Assert.Equal(
            "payload rateShare must be a whole number: how many runs of the fan-out share the rate limit.",
            Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse("""{"rateShare":"two"}""")).Message);
    }

    /// <summary>
    /// A removal flow's run may give itself a guard (osdu/docs/reference/flow/removal.md, A run's own guard): a share from 0 to
    /// 100 and a count of 0 or more, each standing in for the document's on that run, on a remove or a plan run, with or without
    /// an approval; what it leaves out keeps the document's.
    /// </summary>
    [Fact]
    public void A_removal_run_gives_itself_a_guard_of_a_share_from_0_to_100_and_a_count_of_0_or_more()
    {
        static string Refusal(string payload)
            => Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse(payload)).Message;

        var both = DeliveryRunPayload.Parse("""{"guardPercent":0,"guardRecords":0}""");
        Assert.Equal<(int?, long?)>((0, 0L), (both.GuardPercent, both.GuardRecords));
        Assert.Equal(new RemovalRunGuard { MaxPercent = 0, MaxRecords = 0 }, both.RunGuard);
        Assert.Equal(new RemovalRunGuard { MaxPercent = 100 }, DeliveryRunPayload.Parse("""{"guardPercent":100}""").RunGuard);
        Assert.Null(DeliveryRunPayload.Parse("""{"entries":["logs"]}""").RunGuard);

        var guard = new RemovalGuard { MaxPercent = 20, MaxRecords = 500 };
        Assert.Equal(new RemovalGuard { MaxPercent = 100, MaxRecords = 500 }, guard.For(new RemovalRunGuard { MaxPercent = 100 }));
        Assert.Equal(new RemovalGuard { MaxPercent = 20, MaxRecords = 9000 }, guard.For(new RemovalRunGuard { MaxRecords = 9000 }));
        Assert.Same(guard, guard.For(null));

        var kind = new RemovalFlowKind(Loader);
        kind.ValidateParameters(new RunParameters { Payload = """{"guardPercent":100,"guardRecords":5000}""" });
        kind.ValidateParameters(new RunParameters { Operation = DeliveryOperations.Plan, Payload = """{"entries":["logs"],"guardPercent":60}""" });
        kind.ValidateParameters(new RunParameters { Payload = """{"entries":["logs"],"approve":{"expected":3},"confirm":"dev","guardPercent":60}""" });

        Assert.Equal(
            "payload guardPercent is 101; it is the share of the keys a removal compares that the run may take out without an approval, a whole number from 0 to 100.",
            Refusal("""{"guardPercent":101}"""));
        Assert.StartsWith("payload guardPercent is -1;", Refusal("""{"guardPercent":-1}"""), StringComparison.Ordinal);
        Assert.StartsWith("payload guardPercent is 12.5;", Refusal("""{"guardPercent":12.5}"""), StringComparison.Ordinal);
        Assert.StartsWith("payload guardPercent is \"all\";", Refusal("""{"guardPercent":"all"}"""), StringComparison.Ordinal);
        Assert.Equal(
            "payload guardRecords is -5; it is how many keys one removal of the run may take out without an approval, a whole number of 0 or more.",
            Refusal("""{"guardRecords":-5}"""));
        Assert.StartsWith("payload guardRecords is true;", Refusal("""{"guardRecords":true}"""), StringComparison.Ordinal);

        Assert.Equal(
            "payload guardPercent does not apply to a delivery flow: only a removal flow's runs give themselves a guard of their own; a delivery flow's payload names only force, submissionId, runId, recordKeys, maxRecords, redeliver, rerender, content, slices, rateShare, interface, interfaces, confirm, scope, restriction, filter, purgeLedger and leaveInOsdu.",
            Assert.Throws<SqlFlowException>(() => new DeliveryFlowKind(Loader).ValidateParameters(new RunParameters { Payload = """{"guardPercent":50}""" })).Message);
    }

    [Fact]
    public void A_payload_names_every_property_it_asks_by_once_and_the_central_configuration_never()
    {
        foreach (var (property, json) in Payloads)
        {
            var payload = DeliveryRunPayload.Parse(json);
            Assert.Equal([property], payload.Named());
            Assert.False(payload.CarriesOnlyConfiguration, property);
            Assert.False(payload.IsEmpty, property);
            Assert.Equal(json, payload.ToJson());
        }

        var configured = DeliveryRunPayload.Parse("{" + Configuration.Trim() + "}");
        Assert.Empty(configured.Named());
        Assert.True(configured.CarriesOnlyConfiguration);
        Assert.False(configured.IsEmpty);
        Assert.True(DeliveryRunPayload.Parse("""{"force":false,"slices":[]}""").IsEmpty);
        Assert.True(DeliveryRunPayload.None.IsEmpty);
    }

    [Fact]
    public void A_run_of_a_whole_source_asks_each_interface_everything_it_asked_naming_the_interface_and_selecting_none()
    {
        foreach (var (property, json) in Payloads)
        {
            var own = DeliveryRunPayload.Parse(json).ForInterface("logs");
            Assert.Equal("logs", own.Interface);
            Assert.Empty(own.Interfaces);
            if (property is DeliveryRunPayload.InterfaceProperty or DeliveryRunPayload.InterfacesProperty)
            {
                Assert.Equal([DeliveryRunPayload.InterfaceProperty], own.Named());
                continue;
            }

            // What the run asked passes on whole, so a property added later reaches every interface without being named.
            Assert.Equal(new[] { property, DeliveryRunPayload.InterfaceProperty }.Order(StringComparer.Ordinal), own.Named().Order(StringComparer.Ordinal));
            Assert.Contains(json[1..^1], own.ToJson(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_flow_bound_by_its_header_mints_its_ids_in_the_partition_its_header_names()
    {
        static FlowDefinition HeaderBound(string partition) => Samples.Targeting(new FlowTarget
        {
            Endpoint = "https://osdu.example.test",
            Protocol = DeliveryProtocol.Storage,
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [CacheScope.PartitionHeader] = partition },
        });

        // A literal header is the partition, as written; a reference is resolved like every other reference the flow names,
        // so the ids and the requests read the same value. The partition never comes from OSDU_DATA_PARTITION instead.
        var literal = DeliveryDestination.Supplied(HeaderBound(" opendes "), [DeliveryDestination.DataPartitionParameter, DeliveryDestination.LegalTagParameter]);
        Assert.Equal("opendes", literal[DeliveryDestination.DataPartitionParameter]);
        Assert.Equal("${env:OSDU_LEGAL_TAG}", literal[DeliveryDestination.LegalTagParameter]);
        Assert.Equal("${env:TARGET_PARTITION}", DeliveryDestination.Supplied(HeaderBound("${env:TARGET_PARTITION}"), [DeliveryDestination.DataPartitionParameter])[DeliveryDestination.DataPartitionParameter]);
        Assert.Equal("opendes", DeliveryDestination.BoundPartition(HeaderBound("opendes")));

        // A value the flow supplies still wins.
        var pinned = HeaderBound("opendes") with
        {
            Render = new FlowRender
            {
                Mapping = "Thing@1.0.0",
                Parameters = new Dictionary<string, string>(StringComparer.Ordinal) { [DeliveryDestination.DataPartitionParameter] = "elsewhere" },
            },
        };
        Assert.Equal("elsewhere", DeliveryDestination.Supplied(pinned, [DeliveryDestination.DataPartitionParameter])[DeliveryDestination.DataPartitionParameter]);
    }

    [Fact]
    public void A_flow_that_works_in_partitions_mints_in_the_one_it_is_bound_to_and_one_bound_to_none_falls_back_to_the_reference()
    {
        var named = Samples.Targeting(new FlowTarget { Endpoint = "https://osdu.example.test", Protocol = DeliveryProtocol.Storage }) with
        {
            Partitions = [new DeclaredPartition("dev"), new DeclaredPartition("test")],
        };

        var bound = named.ForPartition("test");
        Assert.Equal("test", DeliveryDestination.BoundPartition(bound));
        Assert.Equal("test", DeliveryDestination.Supplied(bound, DeliveryDestination.Parameters)[DeliveryDestination.DataPartitionParameter]);

        Assert.Null(DeliveryDestination.BoundPartition(named));
        Assert.Equal("${env:OSDU_DATA_PARTITION}", DeliveryDestination.Supplied(named, [DeliveryDestination.DataPartitionParameter])[DeliveryDestination.DataPartitionParameter]);
    }

    [Fact]
    public void A_record_whose_id_moved_is_told_what_moves_an_id_and_not_what_makes_another_record()
    {
        var reason = Planner.ChangedTargetId("dev:master-data--Wellbore:a", "test:master-data--Wellbore:a");

        Assert.StartsWith("the mapping now gives this record the OSDU id test:master-data--Wellbore:a, and the record claimed dev:master-data--Wellbore:a", reason, StringComparison.Ordinal);
        Assert.EndsWith(
            "or put back what moved the id: the mapping's dataset.idFrom, the entity type of the kind it renders, or the partition the flow mints ids in (dataPartition)",
            reason, StringComparison.Ordinal);

        // A changed system or key derives another delivery key, so another record: it never meets this hold, and the hold
        // never sends anyone to put them back.
        Assert.DoesNotContain("system", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("and key", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_verify_reads_content_back_when_asked_and_no_other_run_takes_content()
    {
        static string Refusal(string payload, string operation)
            => Assert.Throws<SqlFlowException>(() => DeliveryRunPayload.Parse(payload).Validate(operation)).Message;

        var verify = DeliveryRunPayload.Parse("""{"content":true,"recordKeys":["0d1e6f3c-9a4b-4c1e-8e7a-2b3c4d5e6f72"],"force":true}""");
        verify.Validate(DeliveryOperations.Verify);
        Assert.True(verify.Content);
        Assert.Contains(DeliveryRunPayload.ContentProperty, verify.Named());
        Assert.True(DeliveryRunPayload.Parse(verify.ToJson()!).Content);
        Assert.False(DeliveryRunPayload.Parse("{}").Content);
        Assert.DoesNotContain("content", DeliveryRunPayload.Parse("""{"content":false}""").ToJson() ?? string.Empty, StringComparison.Ordinal);

        foreach (var operation in new[] { DeliveryOperations.Deliver, DeliveryOperations.Plan, DeliveryOperations.Intake, DeliveryOperations.Drain, DeliveryOperations.Undo })
        {
            Assert.Equal(
                $"payload content does not apply to the {operation} operation: only a verify reads content back; every other run sends or reads records, not what OSDU holds of them.",
                Refusal("""{"content":true}""", operation));
        }
    }
}
