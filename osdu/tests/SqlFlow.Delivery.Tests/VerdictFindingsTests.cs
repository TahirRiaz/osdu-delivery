using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Validation;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// What a check of a record's document found wrong with it, as the ledger keeps it (<see cref="VerdictFindings"/>,
/// osdu/docs/reference/concepts/record-lifecycle.md, Findings): one finding per issue, each issue made from what the finding
/// says as a blocked record's issue is made from its error, so records wrong the same way share it whatever their values;
/// a schema's rules and a mapping's assertions apart; what a stored error is redacted of, redacted; and the backfill reading
/// the check a record kept from the attempts that carry checks.
/// </summary>
public sealed class VerdictFindingsTests
{
    private static readonly DateTime At = new(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);

    private static SchemaFinding Problem(string at, string rule, string value)
        => new(at, at.Replace("[]", "[0]", StringComparison.Ordinal), rule, $"'{value}' does not match the pattern ^[A-Z]+$", value);

    private static ValidationVerdict Invalid(params SchemaFinding[] problems) => new()
    {
        Outcome = ValidationOutcome.Invalid,
        Problems = problems,
        ProblemCount = problems.Length,
        CheckedUtc = At,
    };

    [Fact]
    public void Problems_of_one_property_and_rule_are_one_issue_whatever_their_values()
    {
        var findings = VerdictFindings.Of(Invalid(
            Problem("data.Curves[].CurveUnit", "pattern", "m"),
            Problem("data.Curves[].CurveUnit", "pattern", "ft"),
            Problem("data.Curves[].Mnemonic", "pattern", "gr"),
            Problem("data.Curves[].CurveUnit", "enum", "m")));

        Assert.Equal(3, findings.Count);
        var unit = findings[0];
        Assert.Equal((VerdictFindings.Invalid, "data.Curves[].CurveUnit", "pattern"), (unit.Kind, unit.Property, unit.Rule));
        Assert.Equal("'m' does not match the pattern ^[A-Z]+$", unit.Message);

        // Two records whose units differ are the same issue; the same words about another property, or broken by another
        // rule, are another.
        var other = VerdictFindings.Of(Invalid(Problem("data.Curves[].CurveUnit", "pattern", "km")));
        Assert.Equal(unit.Hash, Assert.Single(other).Hash);
        Assert.Equal(3, findings.Select(f => f.Hash).Distinct().Count());
    }

    [Fact]
    public void A_finding_s_issue_is_made_as_a_blocked_record_s_is_from_its_one_line()
    {
        var finding = Assert.Single(VerdictFindings.Of(Invalid(Problem("data.Status", "enum", "Planned"))));

        Assert.Equal("data.Status enum: 'Planned' does not match the pattern ^[A-Z]+$", VerdictFindings.Text(finding.Kind, finding.Property, finding.Rule, finding.Message));
        Assert.Equal(ProblemSignature.Of("data.Status enum: 'Planned' does not match the pattern ^[A-Z]+$"), finding.Hash);
        Assert.Equal("the record required: kind is missing", VerdictFindings.Text(VerdictFindings.Invalid, string.Empty, "required", "kind is missing"));
    }

    [Fact]
    public void A_failed_assertion_is_a_finding_of_its_own_kind_named_by_the_assertion()
    {
        var verdict = Invalid(Problem("data.Curves[].Mnemonic", "pattern", "gr")) with
        {
            Assertions = new AssertionFindings
            {
                Mapping = "WellLog@1.4.0",
                Checked = 4,
                Failed = 2,
                Reported = 2,
                Failures =
                [
                    new AssertionFailure("data.Curves[].Mnemonic", "data.Curves[0].Mnemonic", "known-mnemonic", "record", "report", "'GR' is not a known mnemonic", "GR"),
                    new AssertionFailure("data.Curves[].Mnemonic", "data.Curves[1].Mnemonic", "known-mnemonic", "record", "report", "'XX' is not a known mnemonic", "XX"),
                ],
            },
        };

        var findings = VerdictFindings.Of(verdict);

        Assert.Equal(2, findings.Count);
        var asserted = findings[1];
        Assert.Equal((VerdictFindings.Assertion, "data.Curves[].Mnemonic", "known-mnemonic"), (asserted.Kind, asserted.Property, asserted.Rule));
        Assert.Equal("data.Curves[].Mnemonic assertion known-mnemonic: 'GR' is not a known mnemonic", VerdictFindings.Text(asserted.Kind, asserted.Property, asserted.Rule, asserted.Message));
        Assert.NotEqual(findings[0].Hash, asserted.Hash);
    }

    [Fact]
    public void A_verdict_that_found_nothing_or_checked_nothing_has_no_finding()
    {
        Assert.Empty(VerdictFindings.Of(new ValidationVerdict { Outcome = ValidationOutcome.Valid, CheckedUtc = At }));
        Assert.Empty(VerdictFindings.Of(ValidationVerdict.NotChecked("nothing of the document was sent", At)));
    }

    [Fact]
    public void A_finding_is_redacted_as_a_stored_error_is_and_a_record_keeps_a_bounded_number()
    {
        var leaked = new SchemaFinding("data.Source", "data.Source", "format", "'https://x/?sig=abc123' is not a URI the partition reaches", "https://x/?sig=abc123");
        var finding = Assert.Single(VerdictFindings.Of(Invalid(leaked)));
        Assert.DoesNotContain("abc123", finding.Message, StringComparison.Ordinal);

        var many = Enumerable.Range(0, VerdictFindings.MaxPerRecord + 10).Select(i => Problem($"data.Field{i}", "pattern", "x")).ToArray();
        Assert.Equal(VerdictFindings.MaxPerRecord, VerdictFindings.Of(Invalid(many)).Count);
    }

    [Fact]
    public void The_backfill_reads_the_check_the_record_kept_else_the_newest_and_none_when_no_attempt_carries_one()
    {
        var kept = Invalid(Problem("data.Status", "enum", "Planned"));
        var later = Invalid(Problem("data.Name", "maxLength", "a very long name")) with { CheckedUtc = At.AddMinutes(5) };
        string Result(ValidationVerdict verdict) => AttemptResult.WithValidation("{}", verdict)!;

        var record = new SqlServerLedgerBulk.UnsortedFindingRecord(1, Guid.NewGuid(), Guid.NewGuid(), At, [Result(later), "{}", Result(kept)]);
        Assert.Equal("data.Status", Assert.Single(OsduLedger.FindingsOf(record)).Property);

        var unmatched = record with { ValidatedUtc = At.AddHours(1) };
        Assert.Equal("data.Name", Assert.Single(OsduLedger.FindingsOf(unmatched)).Property);

        Assert.Empty(OsduLedger.FindingsOf(record with { Results = ["{}", "{\"steps\":[]}"] }));
    }
}
