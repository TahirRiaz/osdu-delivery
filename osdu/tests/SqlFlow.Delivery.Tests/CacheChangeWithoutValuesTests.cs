using SqlFlow.Delivery.Ledger;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// A cache change as an AI client reads it (<see cref="UpdateTag.DescribeWithoutValues"/>): the cached type, the record, the
/// path and how it moved, for every kind of change, and never the values before and after, which
/// <see cref="UpdateTag.Describe"/> gives a person.
/// </summary>
public sealed class CacheChangeWithoutValuesTests
{
    private const string Old = "secret-old-value";
    private const string New = "secret-new-value";

    [Theory]
    [InlineData("changed", Old, New, "Units 'GAPI': osdu_unit changed")]
    [InlineData("changed", null, New, "Units 'GAPI': osdu_unit gave no value and now gives one")]
    [InlineData("removed", Old, null, "Units 'GAPI' is no longer in the cache (it held a value at osdu_unit)")]
    [InlineData("unmatched", Old, null, "Units 'GAPI' no longer matches by osdu_unit")]
    [InlineData("listed", Old, New, "Units now lists 'GAPI' by osdu_unit, which delivered records found no row for")]
    [InlineData("listed", Old, null, "Units now lists 'GAPI' by osdu_unit, which delivered records found no row for")]
    [InlineData("relisted", Old, New, "Units rows whose osdu_unit holds 'GAPI' are now other rows")]
    [InlineData("found", null, null, "Units now holds 'GAPI', which delivered records reference as an unverified id")]
    public void A_change_is_said_without_the_values_that_moved(string change, string? oldValue, string? newValue, string expected)
    {
        var tag = new UpdateTag
        {
            Scope = "dev", TypeName = "Units", ItemId = "GAPI", Path = "osdu_unit", Change = change, OldValue = oldValue, NewValue = newValue,
            ToVersion = "v2", Mode = "approve",
        };

        var said = tag.DescribeWithoutValues();

        Assert.Equal(expected, said);
        Assert.DoesNotContain(Old, said, StringComparison.Ordinal);
        Assert.DoesNotContain(New, said, StringComparison.Ordinal);
        // A person's description says the same change with its values, where it has any to say.
        if (oldValue is not null || newValue is not null)
        {
            Assert.True(tag.Describe().Contains(Old, StringComparison.Ordinal) || tag.Describe().Contains(New, StringComparison.Ordinal), tag.Describe());
        }
    }
}
