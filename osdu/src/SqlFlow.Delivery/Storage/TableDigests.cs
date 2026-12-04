using System.Text.Json;
using Parquet;
using Parquet.Schema;
using SqlFlow.Delivery.Hashing;

namespace SqlFlow.Delivery.Storage;

/// <summary>
/// Reads a table in each form a DDMS takes or returns, value by value, into a <see cref="TableDigestBuilder"/>: a parquet
/// file, pandas' split JSON (<c>{"columns": [...], "index": [...], "data": [[...], ...]}</c>) and a JSON array of row
/// objects. The same table digests the same in every form (osdu/docs/reference/concepts/content-verification.md).
/// </summary>
public static class TableDigests
{
    /// <summary>
    /// Appends every column of the parquet file in <paramref name="stream"/>, row group by row group. A column that repeats
    /// its values within a row has no value per row and is refused; pandas' own index columns (<c>__index_level_0__</c>)
    /// are left out, since a reader of the table never sees them as data.
    /// </summary>
    public static async Task AppendParquetAsync(TableDigestBuilder builder, Stream stream, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(stream);
        var seekable = await ParquetFiles.EnsureSeekableAsync(stream, ct).ConfigureAwait(false);
        await using (seekable.ConfigureAwait(false))
        {
            await using var reader = await ParquetReader.CreateAsync(seekable, leaveStreamOpen: true, cancellationToken: ct).ConfigureAwait(false);
            var fields = reader.Schema.GetDataFields().Where(f => !IsPandasIndex(f.Name)).ToList();
            for (var group = 0; group < reader.RowGroupCount; group++)
            {
                ct.ThrowIfCancellationRequested();
                using var rowGroup = reader.OpenRowGroupReader(group);
                foreach (var field in fields)
                {
                    builder.Append(field.Name, await ParquetFiles.ReadColumnValuesAsync(rowGroup, field, ct).ConfigureAwait(false));
                }
            }
        }
    }

    /// <summary>
    /// Appends a table in pandas' split JSON form: each name of <c>columns</c> takes the value at its position in every row
    /// of <c>data</c>. The <c>index</c> is a reader's row labels, not data, and is left out.
    /// </summary>
    public static void AppendSplitJson(TableDigestBuilder builder, JsonElement table)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (table.ValueKind != JsonValueKind.Object
            || !table.TryGetProperty("columns", out var columns) || columns.ValueKind != JsonValueKind.Array
            || !table.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("a split JSON table is an object holding a columns array and a data array");
        }

        var names = columns.EnumerateArray().Select(c => c.ValueKind == JsonValueKind.String ? c.GetString()! : c.GetRawText()).ToList();
        var row = 0;
        foreach (var values in data.EnumerateArray())
        {
            if (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() != names.Count)
            {
                throw new InvalidDataException($"row {row} of the split JSON table does not hold one value for each of its {names.Count} column(s)");
            }

            var at = 0;
            foreach (var value in values.EnumerateArray())
            {
                builder.AppendValue(names[at++], value);
            }

            row++;
        }
    }

    /// <summary>
    /// Appends a table written as a JSON array of row objects: its columns are every name any row holds, and a row without
    /// one holds nothing there, as a data frame read from it does.
    /// </summary>
    public static void AppendRecordsJson(TableDigestBuilder builder, JsonElement rows)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (rows.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("a records JSON table is an array of row objects");
        }

        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("a records JSON table holds a row that is not an object");
            }

            foreach (var property in row.EnumerateObject())
            {
                names.Add(property.Name);
            }
        }

        foreach (var row in rows.EnumerateArray())
        {
            foreach (var name in names)
            {
                builder.AppendValue(name, row.TryGetProperty(name, out var value) ? (object?)value : null);
            }
        }
    }

    /// <summary>Appends a JSON table in either form, told apart by its shape.</summary>
    public static void AppendJson(TableDigestBuilder builder, JsonElement table)
    {
        if (table.ValueKind == JsonValueKind.Array)
        {
            AppendRecordsJson(builder, table);
        }
        else
        {
            AppendSplitJson(builder, table);
        }
    }

    private static bool IsPandasIndex(string name) => name.StartsWith("__index_level_", StringComparison.Ordinal) && name.EndsWith("__", StringComparison.Ordinal);
}
