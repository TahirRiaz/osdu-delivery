using SqlFlow.Core.Ingestion;

namespace SqlFlow.Delivery.Engine.Removals;

/// <summary>
/// What a removal says when the record table whose deleted marks it reads carries the note of a withheld key match
/// (<see cref="MatchKeyNote"/>, osdu/docs/reference/flow/removal-marks.md, SQLFlow's key match beside a removal): the rows the
/// key match left unmarked carry no mark the removal could read, so it found none of them removed. One sentence, for the run's
/// log, its outcome, the removal run's page and the command line alike.
/// </summary>
public static class WithheldMarks
{
    /// <summary>The note in a sentence, with what to do: let the key match through, or correct the source it read.</summary>
    public static string Sentence(MatchKeyNote note)
    {
        ArgumentNullException.ThrowIfNull(note);
        var remedy = note.Reason == MatchKeyWithheldReasons.EmptySource
            ? $"check what {note.Flow} reads, then run it and this removal again"
            : $"if the source did lose them, approve them (Approve removals, on the delivery flow's Delivery tab, this removal's page or run {note.RunId} of {note.Flow}), which runs {note.Flow} again letting through exactly these rows and this removal after it; or raise matchKeys.thresholdPercent of {note.Flow}";
        return $"{note.Describe()}, so this removal read no mark of them: {remedy}";
    }
}
