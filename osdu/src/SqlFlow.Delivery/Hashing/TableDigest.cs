using System.Buffers.Binary;
using System.Globalization;
using System.IO.Hashing;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SqlFlow.Delivery.Hashing;

/// <summary>
/// One column of a <see cref="TableDigest"/>: its name, how many rows it holds, and the hash of its values in row order.
/// </summary>
public sealed record ColumnDigest(string Name, long Rows, ulong Hash);

/// <summary>
/// What a table holds, column by column, without a value of it: each column's name, its row count and a 64-bit hash of its
/// values in row order (osdu/docs/reference/concepts/content-verification.md). A delivery records the digest of the bulk
/// data it sent, and a verify that reads the content back digests what the target holds the same way, so the two compare
/// equal exactly when every column holds the same values in the same order, whatever file format each side stored them in:
/// a value is hashed as what it is (a number, a text, a time, a flag, nothing), never as the bytes a format wrote it in. A
/// number is hashed as the double it is, so a value a target widens (an int32 kept as an int64, a float32 as a float64) is
/// the same value, and one it narrows or rounds is not. The ledger keeps the digest and never a value, so a restricted
/// record's content cannot leak from it.
/// </summary>
/// <remarks>
/// XXH3's 64 bits name a difference and guard nothing, as the ledger's render paths do: two columns of different values
/// share a hash with a chance of about one in 2^64, and a difference is never claimed that is not there.
/// </remarks>
public sealed class TableDigest
{
    /// <summary>The format of the encoded form; a digest in another is not read.</summary>
    public const string Format = "t1";

    /// <summary>The most columns a comparison names; the rest are counted.</summary>
    public const int MaxListed = 20;

    private readonly ColumnDigest[] _columns;

    private TableDigest(ColumnDigest[] columns) => _columns = columns;

    /// <summary>The columns, in ordinal order of their names.</summary>
    public IReadOnlyList<ColumnDigest> Columns => _columns;

    /// <summary>The digest of <paramref name="columns"/>; two columns of one name are refused.</summary>
    public static TableDigest Of(IEnumerable<ColumnDigest> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var sorted = columns.OrderBy(c => c.Name, StringComparer.Ordinal).ToArray();
        for (var i = 1; i < sorted.Length; i++)
        {
            if (string.Equals(sorted[i - 1].Name, sorted[i].Name, StringComparison.Ordinal))
            {
                throw new ArgumentException($"A table digest holds one column named {sorted[i].Name}, not two.", nameof(columns));
            }
        }

        return new TableDigest(sorted);
    }

    /// <summary>The digest with only the columns <paramref name="keep"/> names.</summary>
    public TableDigest Only(IEnumerable<string> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        var names = new HashSet<string>(keep, StringComparer.Ordinal);
        return new TableDigest(_columns.Where(c => names.Contains(c.Name)).ToArray());
    }

    /// <summary>
    /// The compact form a record's target state keeps: <c>t1</c>, then for each column its name, rows and hash, as one JSON
    /// array (<c>["t1",["GR",10,"9f3c..."],...]</c>), about thirty bytes a column.
    /// </summary>
    public string Encode()
    {
        var array = new JsonArray(Format);
        foreach (var column in _columns)
        {
            array.Add(new JsonArray(column.Name, column.Rows, column.Hash.ToString("x16", CultureInfo.InvariantCulture)));
        }

        return array.ToJsonString();
    }

    /// <summary>The digest <see cref="Encode"/> wrote, or null with <paramref name="problem"/> saying why it cannot be read.</summary>
    public static TableDigest? Decode(string? text, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            problem = "no content digest was recorded";
            return null;
        }

        try
        {
            if (JsonNode.Parse(text) is not JsonArray array || array.Count == 0 || array[0]?.GetValue<string>() != Format)
            {
                problem = $"the content digest is not in format {Format}";
                return null;
            }

            var columns = new List<ColumnDigest>(array.Count - 1);
            foreach (var item in array.Skip(1))
            {
                if (item is not JsonArray { Count: 3 } entry)
                {
                    problem = "the content digest holds an entry that is not a column";
                    return null;
                }

                columns.Add(new ColumnDigest(
                    entry[0]!.GetValue<string>(),
                    entry[1]!.GetValue<long>(),
                    ulong.Parse(entry[2]!.GetValue<string>(), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
            }

            return Of(columns);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or ArgumentException or OverflowException)
        {
            problem = $"the content digest cannot be read ({ex.Message})";
            return null;
        }
    }

    /// <summary>
    /// How what the target holds (<paramref name="held"/>) differs from what was sent (<paramref name="sent"/>), one line for
    /// each column that differs, naming the column and never a value; empty when they hold the same. A column the target
    /// holds beyond those sent is named too: a target that adds one (an index it keeps as a column) is told apart by the
    /// caller, which compares only the columns it sent when it knows the target adds some.
    /// </summary>
    public static IReadOnlyList<string> Compare(TableDigest sent, TableDigest held)
    {
        ArgumentNullException.ThrowIfNull(sent);
        ArgumentNullException.ThrowIfNull(held);
        var found = new List<string>();
        var heldByName = held._columns.ToDictionary(c => c.Name, StringComparer.Ordinal);
        foreach (var column in sent._columns)
        {
            if (!heldByName.Remove(column.Name, out var other))
            {
                found.Add($"column {column.Name}: sent, not held");
            }
            else if (other.Rows != column.Rows)
            {
                found.Add($"column {column.Name}: {column.Rows.ToString(CultureInfo.InvariantCulture)} row(s) sent, {other.Rows.ToString(CultureInfo.InvariantCulture)} held");
            }
            else if (other.Hash != column.Hash)
            {
                found.Add($"column {column.Name}: its {column.Rows.ToString(CultureInfo.InvariantCulture)} value(s) differ from those sent");
            }
        }

        found.AddRange(heldByName.Keys.Order(StringComparer.Ordinal).Select(name => $"column {name}: held, not sent"));
        return found.Count <= MaxListed
            ? found
            : [.. found.Take(MaxListed), $"and {(found.Count - MaxListed).ToString(CultureInfo.InvariantCulture)} more column(s)"];
    }
}

/// <summary>Builds a <see cref="TableDigest"/> from columns read in pieces (a file's row groups, a session's chunks), in row order.</summary>
public sealed class TableDigestBuilder
{
    private readonly Dictionary<string, ColumnDigestBuilder> _columns = new(StringComparer.Ordinal);

    /// <summary>Appends the next <paramref name="values"/> of <paramref name="column"/>.</summary>
    public void Append(string column, Array values)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(values);
        Column(column).Append(values);
    }

    /// <summary>Appends the next value of <paramref name="column"/>.</summary>
    public void AppendValue(string column, object? value)
    {
        ArgumentNullException.ThrowIfNull(column);
        Column(column).AppendValue(value);
    }

    /// <summary>The digest of every column appended so far.</summary>
    public TableDigest Build() => TableDigest.Of(_columns.Select(c => c.Value.Build(c.Key)));

    private ColumnDigestBuilder Column(string name)
    {
        if (!_columns.TryGetValue(name, out var builder))
        {
            builder = new ColumnDigestBuilder();
            _columns[name] = builder;
        }

        return builder;
    }
}

/// <summary>
/// Hashes one column's values in order, each as what it is: nothing; a number, as the double it is (minus zero as zero, every
/// NaN as one); a flag; a text, as its UTF-8; a time, as its UTC ticks; a duration, as its ticks; bytes, as they are; a JSON
/// value, as the value it holds. Each value is tagged with its kind and a text or bytes with its length, so no two sequences
/// of values hash the same bytes.
/// </summary>
public sealed class ColumnDigestBuilder
{
    private const byte Null = 0;
    private const byte Number = 1;
    private const byte Flag = 2;
    private const byte Text = 3;
    private const byte Time = 4;
    private const byte Duration = 5;
    private const byte Bytes = 6;

    private readonly XxHash3 _hash = new();
    private readonly byte[] _buffer = new byte[9];
    private long _rows;

    /// <summary>Appends each of <paramref name="values"/>.</summary>
    public void Append(Array values)
    {
        ArgumentNullException.ThrowIfNull(values);
        switch (values)
        {
            case double[] doubles:
                foreach (var value in doubles)
                {
                    AppendNumber(value);
                }

                return;
            case double?[] doubles:
                foreach (var value in doubles)
                {
                    if (value is { } number)
                    {
                        AppendNumber(number);
                    }
                    else
                    {
                        AppendTag(Null);
                    }
                }

                return;
            default:
                foreach (var value in values)
                {
                    AppendValue(value);
                }

                return;
        }
    }

    /// <summary>Appends one value.</summary>
    public void AppendValue(object? value)
    {
        switch (value)
        {
            case null:
                AppendTag(Null);
                break;
            case JsonElement element:
                AppendJson(element);
                break;
            case JsonNode json:
                using (var parsed = JsonDocument.Parse(json.ToJsonString()))
                {
                    AppendJson(parsed.RootElement);
                }

                break;
            case bool flag:
                _buffer[0] = Flag;
                _buffer[1] = flag ? (byte)1 : (byte)0;
                _hash.Append(_buffer.AsSpan(0, 2));
                _rows++;
                break;
            case string text:
                AppendText(text);
                break;
            case DateTime time:
                AppendLong(Time, (time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : time).Ticks);
                break;
            case DateTimeOffset time:
                AppendLong(Time, time.UtcTicks);
                break;
            case TimeSpan span:
                AppendLong(Duration, span.Ticks);
                break;
            case byte[] bytes:
                AppendHeader(Bytes, bytes.Length);
                _hash.Append(bytes);
                _rows++;
                break;
            case IConvertible number when IsNumber(number):
                AppendNumber(number.ToDouble(CultureInfo.InvariantCulture));
                break;
            default:
                AppendText(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
                break;
        }
    }

    /// <summary>The column's digest under <paramref name="name"/>.</summary>
    public ColumnDigest Build(string name) => new(name, _rows, _hash.GetCurrentHashAsUInt64());

    private static bool IsNumber(IConvertible value) => value.GetTypeCode() is TypeCode.SByte or TypeCode.Byte or TypeCode.Int16 or TypeCode.UInt16
        or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal;

    private void AppendJson(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Null or JsonValueKind.Undefined:
                AppendTag(Null);
                break;
            case JsonValueKind.True or JsonValueKind.False:
                AppendValue(element.GetBoolean());
                break;
            case JsonValueKind.Number:
                AppendNumber(element.GetDouble());
                break;
            case JsonValueKind.String:
                AppendText(element.GetString()!);
                break;
            default:
                // An object or an array in a cell (a RAFS row's unit descriptors) is hashed as its canonical JSON text.
                AppendText(Json.CanonicalJson.Canonicalize(element.GetRawText()));
                break;
        }
    }

    private void AppendNumber(double value)
    {
        var canonical = double.IsNaN(value) ? double.NaN : value == 0d ? 0d : value;
        _buffer[0] = Number;
        BinaryPrimitives.WriteInt64LittleEndian(_buffer.AsSpan(1), BitConverter.DoubleToInt64Bits(canonical));
        _hash.Append(_buffer);
        _rows++;
    }

    private void AppendText(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        AppendHeader(Text, bytes.Length);
        _hash.Append(bytes);
        _rows++;
    }

    private void AppendLong(byte tag, long value)
    {
        AppendHeader(tag, value);
        _rows++;
    }

    /// <summary>A tag and a 64-bit value: a time's ticks, or the length of the text or bytes that follow.</summary>
    private void AppendHeader(byte tag, long value)
    {
        _buffer[0] = tag;
        BinaryPrimitives.WriteInt64LittleEndian(_buffer.AsSpan(1), value);
        _hash.Append(_buffer);
    }

    private void AppendTag(byte tag)
    {
        _buffer[0] = tag;
        _hash.Append(_buffer.AsSpan(0, 1));
        _rows++;
    }
}
