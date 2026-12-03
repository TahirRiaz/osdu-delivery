using System.Text.Json;
using System.Text.Json.Serialization;
using SqlFlow.Delivery.Data;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Validation;

namespace SqlFlow.Delivery.Ledger;

/// <summary>
/// One thing a check of a record's document found wrong with it, as the ledger keeps it (<see cref="DeliveryRecordFinding"/>):
/// the issue it names, what found it, the property every record shares, the rule broken or the assertion failed, and what
/// is wrong as this record says it.
/// </summary>
/// <param name="Hash">The issue: what the finding says with every part that names the record replaced, hashed as a blocked record's error is (<see cref="ProblemSignature"/>).</param>
/// <param name="Kind"><see cref="VerdictFindings.Invalid"/> or <see cref="VerdictFindings.Assertion"/>.</param>
/// <param name="Property">The property every record shares (<c>data.Curves[].CurveUnit</c>); empty for the document as a whole.</param>
/// <param name="Rule">The rule broken (a JSON Schema keyword, <c>reference</c>, <c>relationship</c>) or the assertion failed.</param>
/// <param name="Message">What is wrong, as this record says it.</param>
public sealed record VerdictFinding(
    [property: JsonPropertyName("hash")] long Hash,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("property")] string Property,
    [property: JsonPropertyName("rule")] string Rule,
    [property: JsonPropertyName("message")] string Message);

/// <summary>
/// What a check of a record's document found, one finding per issue (osdu/docs/reference/concepts/record-lifecycle.md,
/// Findings): every rule of its schema it breaks and every assertion of its mapping a value of it fails, whether or not that
/// held the record. A delivery in the <c>report</c> mode sends a document that breaks its schema, and an assertion whose
/// failure is reported or left out sends it too, so these are what a flow's Issues lists of the records it delivered.
/// </summary>
public static class VerdictFindings
{
    /// <summary>A rule of the record's schema its document breaks, or a record it refers to that is not found.</summary>
    public const string Invalid = "invalid";

    /// <summary>An assertion of the record's mapping a value of its document fails.</summary>
    public const string Assertion = "assertion";

    /// <summary>
    /// The most findings a record keeps: the problems a verdict lists, and the assertion failures it lists
    /// (<see cref="AssertionFindings.MaxListed"/>), each issue once. A verdict counts every problem; it lists the first ones.
    /// </summary>
    public const int MaxPerRecord = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The findings of <paramref name="verdict"/>: its problems, then its assertions' failures, in the order it found them,
    /// each issue once (the first record of it said), at most <see cref="MaxPerRecord"/>. None for a verdict that found nothing
    /// wrong, or that checked nothing.
    /// </summary>
    public static IReadOnlyList<VerdictFinding> Of(ValidationVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        if (verdict.Outcome == ValidationOutcome.NotValidated)
        {
            return [];
        }

        var found = new List<VerdictFinding>();
        var seen = new HashSet<long>();
        foreach (var problem in verdict.Problems)
        {
            Add(Invalid, problem.At, problem.Rule, problem.Message);
        }

        foreach (var failure in verdict.Assertions?.Failures ?? [])
        {
            Add(Assertion, failure.At, failure.Assertion, failure.Message);
        }

        return found;

        void Add(string kind, string property, string rule, string message)
        {
            if (found.Count >= MaxPerRecord)
            {
                return;
            }

            var finding = Make(kind, property, rule, message);
            if (seen.Add(finding.Hash))
            {
                found.Add(finding);
            }
        }
    }

    /// <summary>
    /// One finding, its parts clipped to what the ledger keeps and its message redacted as a stored error is. Its issue is made
    /// from all of it, so the same message about two properties, or broken by two rules, is two issues.
    /// </summary>
    public static VerdictFinding Make(string kind, string? property, string? rule, string? message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        var at = Clip(property, DeliveryRecordFinding.MaxPropertyLength);
        var by = Clip(rule, DeliveryRecordFinding.MaxRuleLength);
        var said = Clip(HeaderRedaction.RedactMessage(message), DeliveryRecordFinding.MaxMessageLength);
        return new VerdictFinding(ProblemSignature.Of(Clip(Text(kind, at, by, said), ProblemSignature.MaxPatternLength)), kind, at, by, said);
    }

    /// <summary>What a finding says in one line, the way its issue is made from it: <c>data.Curves[].CurveUnit pattern: ...</c>.</summary>
    public static string Text(string kind, string property, string rule, string message)
    {
        var where = property.Length > 0 ? property : "the record";
        return kind == Assertion ? $"{where} assertion {rule}: {message}" : $"{where} {rule}: {message}";
    }

    /// <summary>The findings as a completion event carries them.</summary>
    public static string ToJson(IReadOnlyList<VerdictFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        return JsonSerializer.Serialize(findings, Json);
    }

    private static string Clip(string? text, int max)
    {
        var value = text ?? string.Empty;
        return value.Length <= max ? value : value[..max];
    }
}
