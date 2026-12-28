using System.Globalization;
using Parquet;
using Parquet.Schema;
using SqlFlow.Core;

namespace SqlFlow.Delivery.Storage;

/// <summary>
/// Joins Parquet files that hold consecutive rows of the same columns into one: a row group per row group read, in order, so
/// no more than one column of one row group is in memory at a time.
/// </summary>
/// <remarks>
/// The files hold the same columns, but not always the same types: a dataframe writer gives a column of whole numbers one
/// type where a range has a gap and another where it has none, and a range with no value at all a type that says nothing. A
/// column therefore takes the type of the files that hold a value of it, whole numbers and decimals together being decimals,
/// and every value is written exactly or the join fails, naming the column. The rows' labels a dataframe writer keeps as a
/// column stay; the ones it keeps as a range are left out, since a reader numbers the joined rows from zero.
/// </remarks>
internal static class ParquetJoin
{
    /// <summary>The whole numbers a <see cref="double"/> holds exactly, either side of zero.</summary>
    private const long ExactInDouble = 1L << 53;

    /// <summary>Writes the rows of <paramref name="files"/>, in order, to <paramref name="target"/>; answers how many.</summary>
    /// <exception cref="SqlFlowException">A file does not hold the columns of the first, or a value has no place in its column's type.</exception>
    public static async Task<long> WriteAsync(Stream target, IReadOnlyList<Stream> files, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentOutOfRangeException.ThrowIfZero(files.Count);
        var readers = new List<ParquetReader>(files.Count);
        try
        {
            foreach (var file in files)
            {
                readers.Add(await ParquetReader.CreateAsync(file, leaveStreamOpen: true, cancellationToken: ct).ConfigureAwait(false));
            }

            var read = readers.ConvertAll(Columns);
            var names = read[0].Select(f => f.Name).ToList();
            for (var i = 1; i < read.Count; i++)
            {
                if (!read[i].Select(f => f.Name).SequenceEqual(names, StringComparer.Ordinal))
                {
                    throw new SqlFlowException($"Part {i + 1} of {read.Count} of the data holds other columns than the first, so the parts are not joined into one file.");
                }
            }

            var written = new DataField[names.Count];
            for (var c = 0; c < written.Length; c++)
            {
                written[c] = await FieldAsync(readers, read.ConvertAll(fields => fields[c]), ct).ConfigureAwait(false);
            }

            return await WriteRowsAsync(target, readers, read, written, ct).ConfigureAwait(false);
        }
        finally
        {
            foreach (var reader in readers)
            {
                await reader.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static async Task<long> WriteRowsAsync(Stream target, List<ParquetReader> readers, List<DataField[]> read, DataField[] written, CancellationToken ct)
    {
        long rows = 0;
        await using var writer = await ParquetWriter.CreateAsync(new ParquetSchema(written.Cast<Field>().ToArray()), target, ParquetFiles.WriteOptions(), cancellationToken: ct).ConfigureAwait(false);
        if (ParquetFiles.PandasIndexColumn(readers[0].CustomMetadata) is not null)
        {
            writer.CustomMetadata = readers[0].CustomMetadata;
        }

        for (var file = 0; file < readers.Count; file++)
        {
            for (var group = 0; group < readers[file].RowGroupCount; group++)
            {
                using var from = readers[file].OpenRowGroupReader(group);
                if (from.RowCount == 0)
                {
                    continue;
                }

                using var to = writer.CreateRowGroup();
                for (var c = 0; c < written.Length; c++)
                {
                    var values = await ParquetFiles.ReadColumnValuesAsync(from, read[file][c], ct).ConfigureAwait(false);
                    await ParquetFiles.WriteColumnValuesAsync(to, written[c], As(values, written[c]), ct).ConfigureAwait(false);
                }

                rows += from.RowCount;
            }
        }

        return rows;
    }

    /// <summary>The columns of a file, each a single value a row.</summary>
    private static DataField[] Columns(ParquetReader reader)
        => reader.Schema.Fields
            .Select(f => f is DataField { IsArray: false } field
                ? field
                : throw new SqlFlowException($"The column {f.Name} holds more than one value a row, so the parts of the data are not joined into one file."))
            .ToArray();

    /// <summary>The column the joined file holds for <paramref name="fields"/>, one of each file: as they all say it, or as the values in them need it.</summary>
    private static async Task<DataField> FieldAsync(List<ParquetReader> readers, List<DataField> fields, CancellationToken ct)
    {
        var optional = fields.Exists(f => f.IsNullable);
        var holding = fields;
        if (fields.DistinctBy(f => f.ClrType).Skip(1).Any())
        {
            holding = [];
            for (var i = 0; i < fields.Count; i++)
            {
                if (await HoldsValueAsync(readers[i], fields[i], ct).ConfigureAwait(false))
                {
                    holding.Add(fields[i]);
                }
                else
                {
                    optional = true;
                }
            }
        }

        var types = holding.Select(f => f.ClrType).Distinct().ToList();
        var type = types switch
        {
            [] => fields[0].ClrType,
            [var one] => one,
            _ when types.TrueForAll(IsWhole) => typeof(long),
            _ when types.TrueForAll(t => IsWhole(t) || IsDecimal(t)) => typeof(double),
            _ => throw new SqlFlowException($"The column {fields[0].Name} holds {string.Join(" and ", types.Select(t => t.Name))} values in different parts of the data, so the parts are not joined into one file."),
        };

        // A column every file says the same way keeps what its own field says beyond the type (a timestamp's unit and zone).
        return fields.Find(f => f.ClrType == type && f.IsNullable == optional)
            ?? new DataField(fields[0].Name, optional ? ParquetFiles.MakeNullable(type) : type);
    }

    private static async Task<bool> HoldsValueAsync(ParquetReader reader, DataField field, CancellationToken ct)
    {
        for (var group = 0; group < reader.RowGroupCount; group++)
        {
            using var rows = reader.OpenRowGroupReader(group);
            var values = await ParquetFiles.ReadColumnValuesAsync(rows, field, ct).ConfigureAwait(false);
            foreach (var value in values)
            {
                if (value is not (null or double.NaN or float.NaN))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary><paramref name="values"/> as an array of <paramref name="field"/>'s type, the same array where it is one already.</summary>
    private static Array As(Array values, DataField field)
    {
        // Text and bytes are read as strings and byte arrays whatever the field calls them.
        if (values is string?[] or byte[]?[] && !field.ClrType.IsPrimitive)
        {
            return values;
        }

        var element = field.IsNullable ? ParquetFiles.MakeNullable(field.ClrType) : field.ClrType;
        if (values.GetType().GetElementType() == element)
        {
            return values;
        }

        var converted = Array.CreateInstance(element, values.Length);
        for (var i = 0; i < values.Length; i++)
        {
            converted.SetValue(Exactly(values.GetValue(i), field), i);
        }

        return converted;
    }

    private static object? Exactly(object? value, DataField field)
    {
        var type = field.ClrType;
        if (value is null || value.GetType() == type)
        {
            return value;
        }

        if (value is double.NaN or float.NaN)
        {
            return type == typeof(double) ? double.NaN : null;
        }

        if (type == typeof(double) && value is float single)
        {
            return (double)single;
        }

        if (type == typeof(double) && IsWhole(value.GetType()) && Convert.ToDecimal(value, CultureInfo.InvariantCulture) is >= -ExactInDouble and <= ExactInDouble)
        {
            return Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }

        if (type == typeof(long) && IsWhole(value.GetType()) && value is not ulong and { } whole)
        {
            return Convert.ToInt64(whole, CultureInfo.InvariantCulture);
        }

        throw new SqlFlowException($"The column {field.Name} holds a value that is not written exactly as {type.Name}, the type the other parts of the data give it, so the parts are not joined into one file.");
    }

    private static bool IsWhole(Type type)
        => type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);

    private static bool IsDecimal(Type type) => type == typeof(float) || type == typeof(double);
}
