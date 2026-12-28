using System.Globalization;
using SqlFlow.Core;
using SqlFlow.Delivery.Engine.Protocols;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Storage;

namespace SqlFlow.Delivery.Engine.Assertions;

/// <summary>A record's curves written to a file: how many columns and rows it holds, and how many bytes it is.</summary>
public sealed record CurvesFile(int Columns, long Rows, long Bytes);

/// <summary>
/// Writes the curves the Wellbore DDMS holds for one version of a record to one Parquet file
/// (osdu/docs/reference/concepts/explorer-downloads.md). Curves the DDMS answers in one read are the file as
/// the DDMS wrote it, byte for byte; more are read a range of rows at a time, side by side, each range kept on disk, and
/// joined into one file whose row groups are the ranges in order (<see cref="ParquetJoin"/>).
/// </summary>
/// <remarks>
/// Always of a version, never of "the latest": the bulk data of a record version never changes, so ranges read one after
/// another are ranges of the same curves whatever is written to the record meanwhile.
/// </remarks>
public sealed class WellboreCurves
{
    /// <summary>
    /// The values one read asks for at most, its rows times its columns: inside the DDMS's own limit per read
    /// (<see cref="WellboreDdmsBulkLimits.MaxChunkValues"/>), and small enough that an answer of eight-byte values stays
    /// under the size a response is held to (<see cref="FlowReliability.MaxResponseBytes"/>).
    /// </summary>
    public const long ValuesPerRead = 4_000_000;

    /// <summary>The values one download holds at most: what is read while a person waits, and a browser takes as one file.</summary>
    public const long MaxValues = 50_000_000;

    /// <summary>How many ranges are read side by side.</summary>
    private const int ReadsAtOnce = 4;

    private readonly WellboreBulk _bulk;
    private readonly long _valuesPerRead;

    public WellboreCurves(WellboreBulk bulk)
        : this(bulk, ValuesPerRead)
    {
    }

    /// <summary>The same with reads of <paramref name="valuesPerRead"/> values (the tests).</summary>
    internal WellboreCurves(WellboreBulk bulk, long valuesPerRead)
    {
        ArgumentNullException.ThrowIfNull(bulk);
        ArgumentOutOfRangeException.ThrowIfLessThan(valuesPerRead, 1);
        _bulk = bulk;
        _valuesPerRead = valuesPerRead;
    }

    /// <summary>
    /// Writes the curves of <paramref name="version"/> of <paramref name="id"/> to <paramref name="file"/>, or answers null
    /// when the DDMS holds none for it.
    /// </summary>
    /// <exception cref="SqlFlowException">The curves are more than one download holds, or the DDMS did not answer all of them.</exception>
    public async Task<CurvesFile?> WriteAsync(string collection, string id, long version, Stream file, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (await _bulk.DescribeAsync(collection, id, version, ct).ConfigureAwait(false) is not { } shape)
        {
            return null;
        }

        var columns = shape.Columns.Count;
        if (Refused(id, shape) is { } refused)
        {
            throw new SqlFlowException(refused);
        }

        var rowsPerRead = Math.Max(1, _valuesPerRead / Math.Max(1, columns));
        if (shape.Rows <= rowsPerRead)
        {
            var whole = await _bulk.ReadParquetAsync(collection, id, version, null, ct).ConfigureAwait(false);
            await file.WriteAsync(whole, ct).ConfigureAwait(false);
            return new CurvesFile(columns, shape.Rows, whole.Length);
        }

        var ranges = new Stream?[(int)((shape.Rows + rowsPerRead - 1) / rowsPerRead)];
        try
        {
            await Parallel.ForEachAsync(
                Enumerable.Range(0, ranges.Length),
                new ParallelOptions { MaxDegreeOfParallelism = ReadsAtOnce, CancellationToken = ct },
                async (i, token) =>
                {
                    var offset = i * rowsPerRead;
                    var range = await _bulk.ReadParquetAsync(collection, id, version, (offset, Math.Min(rowsPerRead, shape.Rows - offset)), token).ConfigureAwait(false);
                    var kept = ranges[i] = ParquetFiles.Spill();
                    await kept.WriteAsync(range, token).ConfigureAwait(false);
                    kept.Position = 0;
                }).ConfigureAwait(false);

            // The join reads and writes at positions, which the stream a response is sent from has none of.
            await using var joined = ParquetFiles.Spill();
            var rows = await ParquetJoin.WriteAsync(joined, ranges.Select(r => r!).ToList(), ct).ConfigureAwait(false);
            if (rows != shape.Rows)
            {
                throw new SqlFlowException(
                    $"The Wellbore DDMS describes {Text(shape.Rows)} rows of curves for version {Text(version)} of {id} and answered {Text(rows)}, so the file would not be all of them.");
            }

            joined.Position = 0;
            await joined.CopyToAsync(file, ct).ConfigureAwait(false);
            return new CurvesFile(columns, rows, joined.Length);
        }
        finally
        {
            foreach (var range in ranges)
            {
                if (range is not null)
                {
                    await range.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>Why curves of <paramref name="shape"/> are not downloaded as one file, or null when they are.</summary>
    internal static string? Refused(string id, BulkShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        var columns = shape.Columns.Count;
        if (columns > WellboreDdmsBulkLimits.MaxChunkColumns)
        {
            return $"{id} holds {Text(columns)} columns of curves, more than the {Text(WellboreDdmsBulkLimits.MaxChunkColumns)} the Wellbore DDMS answers in one read, so they are not downloaded as one file.";
        }

        var values = WellboreDdmsBulkLimits.Values(shape.Rows, columns);
        return values > MaxValues
            ? $"{id} holds {Text(values)} curve values ({Text(shape.Rows)} rows by {Text(columns)} columns), more than the {Text(MaxValues)} one download holds. Read them from the Wellbore DDMS a range of rows at a time."
            : null;
    }

    private static string Text(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
