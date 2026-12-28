using System.Buffers.Binary;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SqlFlow.Delivery.Storage;

/// <summary>
/// The footer of a parquet file, read as the bytes it is, and written again with other column names
/// (osdu/docs/reference/guides/bulk-data.md, Curves a redirect renames). A parquet file names its columns in its footer
/// alone: the schema, the path of every column chunk, and the entries pandas and Arrow leave for their readers. The pages
/// before it hold values and no names, so a file with other names is the same bytes up to the footer, and a footer that says
/// them. Nothing but the footer is read or held in memory, whatever the file holds.
/// </summary>
internal sealed class ParquetFooter
{
    /// <summary>The key-value metadata entry Arrow writers leave: the file's Arrow schema, in base64.</summary>
    internal const string ArrowSchemaKey = "ARROW:schema";

    /// <summary>The footer's own length and the magic after it.</summary>
    private const int TailLength = 8;

    /// <summary>How much of a file's end is read at once: most footers fit, so one read of the store answers.</summary>
    private const int ReadAhead = 64 * 1024;

    // The fields of parquet's FileMetaData the names are at (parquet-format, parquet.thrift).
    private const int SchemaField = 2;
    private const int SchemaNameField = 4;
    private const int SchemaChildrenField = 5;
    private const int RowGroupsField = 4;
    private const int RowGroupColumnsField = 1;
    private const int ColumnMetadataField = 3;
    private const int ColumnPathField = 3;
    private const int KeyValueField = 5;
    private const int KeyField = 1;
    private const int ValueField = 2;

    private static readonly byte[] Magic = "PAR1"u8.ToArray();

    private static readonly byte[] EncryptedMagic = "PARE"u8.ToArray();

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly byte[] _metadata;
    private readonly HashSet<int> _topLevel;
    private readonly HashSet<string> _index;

    private ParquetFooter(long dataLength, byte[] metadata)
    {
        DataLength = dataLength;
        _metadata = metadata;

        // The schema lists its elements depth first, each saying how many children follow it: the columns are the children of
        // the first, and a field inside a column is no column of the file, whatever it is called.
        var elements = new SortedDictionary<int, (string Name, int Children)>();
        string? key = null;
        string? pandas = null;
        ThriftCompact.Walk(
            metadata,
            (path, raw) =>
            {
                if (IsSchemaName(path))
                {
                    var known = elements.GetValueOrDefault(path[1]);
                    elements[path[1]] = (Utf8.GetString(raw), known.Children);
                }
                else if (IsKeyValue(path, KeyField))
                {
                    key = Utf8.GetString(raw);
                }
                else if (IsKeyValue(path, ValueField) && key == ParquetFiles.PandasMetadataKey)
                {
                    pandas = Utf8.GetString(raw);
                }

                return null;
            },
            (path, value) =>
            {
                if (path.Count == 3 && path[0] == SchemaField && path[2] == SchemaChildrenField)
                {
                    var known = elements.GetValueOrDefault(path[1]);
                    elements[path[1]] = (known.Name ?? string.Empty, checked((int)value));
                }
            });

        _topLevel = [];
        var columns = new List<string>();
        var next = 1;
        for (var child = 0; child < elements.GetValueOrDefault(0).Children; child++)
        {
            if (!elements.TryGetValue(next, out var column))
            {
                throw new InvalidDataException("its schema names fewer columns than it says it has");
            }

            _topLevel.Add(next);
            columns.Add(column.Name);
            next = After(elements, next, 0);
        }

        Columns = columns;
        _index = IndexColumns(pandas);
    }

    /// <summary>How many bytes stand before the footer: the values, which no name changes.</summary>
    public long DataLength { get; }

    /// <summary>The columns of the file in its order, a stored row index among them.</summary>
    public IReadOnlyList<string> Columns { get; }

    /// <summary>The columns the pandas entry says are the rows' labels, which are never renamed.</summary>
    public IReadOnlySet<string> Index => _index;

    /// <summary>
    /// Reads the footer of <paramref name="seekable"/>, which is left open. A file that is no parquet file, or whose footer is
    /// encrypted, throws <see cref="InvalidDataException"/>, saying which.
    /// </summary>
    public static async Task<ParquetFooter> ReadAsync(Stream seekable, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(seekable);
        var length = seekable.Length;
        if (length < TailLength + Magic.Length)
        {
            throw new InvalidDataException("it is too short to be a parquet file");
        }

        var end = await ReadEndAsync(seekable, length, (int)Math.Min(length, ReadAhead), ct).ConfigureAwait(false);
        var magic = end.AsSpan(end.Length - Magic.Length);
        if (magic.SequenceEqual(EncryptedMagic))
        {
            throw new InvalidDataException("its footer is encrypted, so its columns cannot be read");
        }

        if (!magic.SequenceEqual(Magic))
        {
            throw new InvalidDataException("it does not end as a parquet file does");
        }

        var size = BinaryPrimitives.ReadUInt32LittleEndian(end.AsSpan(end.Length - TailLength));
        if (size == 0 || size > length - TailLength - Magic.Length || size > int.MaxValue - TailLength)
        {
            throw new InvalidDataException("its footer's length does not fit the file");
        }

        if (size + TailLength > end.Length)
        {
            end = await ReadEndAsync(seekable, length, (int)size + TailLength, ct).ConfigureAwait(false);
        }

        return new ParquetFooter(length - TailLength - size, end[(end.Length - TailLength - (int)size)..^TailLength]);
    }

    /// <summary>
    /// The end of the file with every column but the row index named by <paramref name="name"/>: the footer, its length and the
    /// magic, to stand after the first <see cref="DataLength"/> bytes of the file. All names change at once, so two columns can
    /// swap theirs. The same names give the same bytes every time.
    /// </summary>
    public byte[] Renamed(Func<string, string> name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string Named(string column) => _index.Contains(column) ? column : name(column);

        string? key = null;
        var metadata = ThriftCompact.Walk(_metadata, (path, raw) =>
        {
            if ((IsSchemaName(path) && _topLevel.Contains(path[1])) || IsColumnPath(path))
            {
                return Changed(Utf8.GetString(raw), Named);
            }

            if (IsKeyValue(path, KeyField))
            {
                key = Utf8.GetString(raw);
                return null;
            }

            return IsKeyValue(path, ValueField)
                ? key switch
                {
                    ParquetFiles.PandasMetadataKey => Changed(Utf8.GetString(raw), text => PandasEntry(text, Named)),
                    ArrowSchemaKey => Changed(Utf8.GetString(raw), text => ArrowSchema.Renamed(text, Named, entry => PandasEntry(entry, Named))),
                    _ => null,
                }
                : null;
        });

        var tail = new byte[metadata.Length + TailLength];
        metadata.CopyTo(tail, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(metadata.Length), (uint)metadata.Length);
        Magic.CopyTo(tail, metadata.Length + sizeof(uint));
        return tail;
    }

    private static async Task<byte[]> ReadEndAsync(Stream seekable, long length, int count, CancellationToken ct)
    {
        var end = new byte[count];
        seekable.Position = length - count;
        await seekable.ReadExactlyAsync(end, ct).ConfigureAwait(false);
        return end;
    }

    private static byte[]? Changed(string text, Func<string, string> change)
    {
        var changed = change(text);
        return string.Equals(changed, text, StringComparison.Ordinal) ? null : Utf8.GetBytes(changed);
    }

    /// <summary>The element after <paramref name="at"/> and everything below it.</summary>
    private static int After(SortedDictionary<int, (string Name, int Children)> elements, int at, int depth)
    {
        if (depth > ThriftCompact.MaxDepth)
        {
            throw new InvalidDataException("its schema is nested too deep to read");
        }

        var next = at + 1;
        for (var child = 0; child < elements.GetValueOrDefault(at).Children; child++)
        {
            next = After(elements, next, depth + 1);
        }

        return next;
    }

    /// <summary><c>schema[i].name</c>.</summary>
    private static bool IsSchemaName(IReadOnlyList<int> path)
        => path.Count == 3 && path[0] == SchemaField && path[2] == SchemaNameField;

    /// <summary><c>row_groups[g].columns[c].meta_data.path_in_schema[0]</c>: the column a chunk is of.</summary>
    private static bool IsColumnPath(IReadOnlyList<int> path)
        => path.Count == 7 && path[0] == RowGroupsField && path[2] == RowGroupColumnsField
            && path[4] == ColumnMetadataField && path[5] == ColumnPathField && path[6] == 0;

    /// <summary><c>key_value_metadata[i].key</c> or <c>.value</c>.</summary>
    private static bool IsKeyValue(IReadOnlyList<int> path, int field)
        => path.Count == 3 && path[0] == KeyValueField && path[2] == field;

    /// <summary>The stored columns the pandas entry names as the index; none for a range, or for no entry that reads.</summary>
    private static HashSet<string> IndexColumns(string? pandas)
    {
        var index = new HashSet<string>(StringComparer.Ordinal);
        if (Entry(pandas)?["index_columns"] is JsonArray named)
        {
            index.UnionWith(named.Select(Text).OfType<string>());
        }

        return index;
    }

    /// <summary>
    /// The pandas entry with its column descriptors renamed: the name a dataframe reader gives the column, and the name of the
    /// stored column it describes. The row index's descriptor, and an entry that does not read, stay as they are.
    /// </summary>
    private static string PandasEntry(string text, Func<string, string> name)
    {
        if (Entry(text) is not { } entry || entry["columns"] is not JsonArray columns)
        {
            return text;
        }

        var index = IndexColumns(text);
        var changed = false;
        foreach (var column in columns.OfType<JsonObject>().Where(c => Text(c["field_name"]) is not { } stored || !index.Contains(stored)))
        {
            foreach (var key in new[] { "name", "field_name" })
            {
                if (Text(column[key]) is { } before && name(before) is var after && !string.Equals(before, after, StringComparison.Ordinal))
                {
                    column[key] = after;
                    changed = true;
                }
            }
        }

        return changed ? entry.ToJsonString(Compact) : text;
    }

    private static JsonObject? Entry(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            // An entry that is not JSON names nothing: a dataframe reader refuses the file, and the check of its shape says so.
            return null;
        }
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}

/// <summary>
/// Thrift's compact protocol, walked without a definition of what it holds: every value keeps its bytes, and a text the
/// walk's caller replaces is written with its new length in its place. Fields this module does not know, of a later parquet
/// version among them, pass through as they are.
/// </summary>
internal static class ThriftCompact
{
    /// <summary>How deep structures may nest before the bytes are taken as damaged.</summary>
    internal const int MaxDepth = 64;

    /// <summary>What a walk is told of each text: where it is, as field ids and list places from the root, and its bytes; the answer replaces it, null keeps it.</summary>
    internal delegate byte[]? TextAt(IReadOnlyList<int> path, ReadOnlySpan<byte> text);

    /// <summary>Walks the structure <paramref name="bytes"/> hold and returns them with the texts <paramref name="text"/> replaced.</summary>
    /// <exception cref="InvalidDataException">The bytes are not one structure of the compact protocol.</exception>
    public static byte[] Walk(byte[] bytes, TextAt text, Action<IReadOnlyList<int>, long>? integer = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(text);
        var walk = new Walker(bytes, text, integer);
        return walk.Run();
    }

    private sealed class Walker(byte[] bytes, TextAt text, Action<IReadOnlyList<int>, long>? integer)
    {
        private readonly List<int> _path = [];
        private MemoryStream? _output;
        private int _at;
        private int _copied;

        public byte[] Run()
        {
            Structure(0);
            if (_at != bytes.Length)
            {
                throw Damaged("it ends before its last byte");
            }

            if (_output is null)
            {
                return bytes;
            }

            _output.Write(bytes, _copied, bytes.Length - _copied);
            return _output.ToArray();
        }

        private void Structure(int depth)
        {
            if (depth > MaxDepth)
            {
                throw Damaged("it is nested too deep");
            }

            var last = 0;
            while (true)
            {
                var header = Byte();
                if (header == 0)
                {
                    return;
                }

                var delta = header >> 4;
                last = delta != 0 ? last + delta : checked((int)Zigzag(Varint()));
                _path.Add(last);

                // A true or a false is its field's type, with no byte of its own.
                if ((header & 15) is not (1 or 2))
                {
                    Value(header & 15, depth);
                }

                _path.RemoveAt(_path.Count - 1);
            }
        }

        private void Value(int type, int depth)
        {
            switch (type)
            {
                case 1 or 2 or 3:
                    Skip(1);
                    break;
                case 4 or 5 or 6:
                    var value = Zigzag(Varint());
                    integer?.Invoke(_path, value);
                    break;
                case 7:
                    Skip(8);
                    break;
                case 8:
                    Text();
                    break;
                case 9 or 10:
                    List(depth);
                    break;
                case 11:
                    Map(depth);
                    break;
                case 12:
                    Structure(depth + 1);
                    break;
                case 13:
                    Skip(16);
                    break;
                default:
                    throw Damaged($"it holds a value of the unknown type {type}");
            }
        }

        private void Text()
        {
            var start = _at;
            var length = Length();
            if (text(_path, bytes.AsSpan(_at, length)) is { } replacement)
            {
                _output ??= new MemoryStream(bytes.Length + 256);
                _output.Write(bytes, _copied, start - _copied);
                WriteVarint(_output, (uint)replacement.Length);
                _output.Write(replacement);
                _copied = _at + length;
            }

            _at += length;
        }

        private void List(int depth)
        {
            var header = Byte();
            var count = header >> 4 == 15 ? Length() : header >> 4;
            for (var i = 0; i < count; i++)
            {
                _path.Add(i);
                Value(header & 15, depth + 1);
                _path.RemoveAt(_path.Count - 1);
            }
        }

        private void Map(int depth)
        {
            var count = Length();
            if (count == 0)
            {
                return;
            }

            var types = Byte();
            for (var i = 0; i < count; i++)
            {
                _path.Add(i);
                Value(types >> 4, depth + 1);
                Value(types & 15, depth + 1);
                _path.RemoveAt(_path.Count - 1);
            }
        }

        private int Byte() => _at < bytes.Length ? bytes[_at++] : throw Damaged("it is cut short");

        private void Skip(int count)
        {
            if (count > bytes.Length - _at)
            {
                throw Damaged("it is cut short");
            }

            _at += count;
        }

        /// <summary>A length or a count: never more than the bytes left, since each element takes at least one.</summary>
        private int Length()
        {
            var length = Varint();
            return length <= (ulong)(bytes.Length - _at) ? (int)length : throw Damaged("it is cut short");
        }

        private ulong Varint()
        {
            ulong value = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                var next = Byte();
                value |= (ulong)(next & 127) << shift;
                if (next < 128)
                {
                    return value;
                }
            }

            throw Damaged("it holds a number too long to read");
        }

        private static long Zigzag(ulong value) => (long)(value >> 1) ^ -(long)(value & 1);

        private static void WriteVarint(MemoryStream output, uint value)
        {
            while (value > 127)
            {
                output.WriteByte((byte)((value & 127) | 128));
                value >>= 7;
            }

            output.WriteByte((byte)value);
        }

        private static InvalidDataException Damaged(string why) => new($"its footer does not read: {why}");
    }
}

/// <summary>
/// The Arrow schema an Arrow writer leaves in a parquet footer (<c>ARROW:schema</c>): an encapsulated IPC message in base64,
/// a flatbuffer. An Arrow reader takes a column's timezone and dictionary, and the pandas entry it hands on, from here, so
/// its names have to be the file's.
/// </summary>
internal static class ArrowSchema
{
    // The fields of Arrow's Message, Schema, Field and KeyValue tables (arrow, format/Message.fbs and Schema.fbs).
    private const int MessageHeaderType = 1;
    private const int MessageHeader = 2;
    private const byte SchemaHeader = 1;
    private const int SchemaFields = 1;
    private const int SchemaMetadata = 2;
    private const int FieldName = 0;
    private const int EntryKey = 0;
    private const int EntryValue = 1;

    private const uint Continuation = 0xFFFFFFFF;

    /// <summary>
    /// The entry with its columns named by <paramref name="name"/> and its own copy of the pandas entry rewritten by
    /// <paramref name="pandas"/>. A changed text is added after the buffer and the place that named the old one points at it,
    /// so nothing else in the buffer moves.
    /// </summary>
    /// <exception cref="InvalidDataException">The entry is not an Arrow schema.</exception>
    public static string Renamed(string encoded, Func<string, string> name, Func<string, string> pandas)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(pandas);
        try
        {
            var message = Convert.FromBase64String(encoded);

            // A message starts with a marker and its length; writers before Arrow 0.15 wrote the length alone.
            var prefix = BinaryPrimitives.ReadUInt32LittleEndian(message) == Continuation ? 8 : 4;
            var length = BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(prefix - 4));
            var buffer = new FlatBuffer(message.AsSpan(prefix, length));
            Rename(buffer, name, pandas);
            if (!buffer.Changed)
            {
                return encoded;
            }

            var body = buffer.ToArray();
            var rest = message.AsSpan(prefix + length);
            var written = new byte[prefix + body.Length + rest.Length];
            message.AsSpan(0, prefix).CopyTo(written);
            BinaryPrimitives.WriteInt32LittleEndian(written.AsSpan(prefix - 4), body.Length);
            body.CopyTo(written, prefix);
            rest.CopyTo(written.AsSpan(prefix + body.Length));
            return Convert.ToBase64String(written);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException($"its {ParquetFooter.ArrowSchemaKey} entry does not read as an Arrow schema, so its columns cannot be renamed there", ex);
        }
    }

    private static void Rename(FlatBuffer buffer, Func<string, string> name, Func<string, string> pandas)
    {
        var message = buffer.Follow(0);
        if (buffer.Field(message, MessageHeaderType) is not { } type || buffer.Byte(type) != SchemaHeader || buffer.Field(message, MessageHeader) is not { } header)
        {
            throw new FormatException("the message is no schema");
        }

        var schema = buffer.Follow(header);
        foreach (var field in buffer.Tables(schema, SchemaFields))
        {
            buffer.Replace(field, FieldName, name);
        }

        foreach (var entry in buffer.Tables(schema, SchemaMetadata))
        {
            if (buffer.Text(entry, EntryKey) == ParquetFiles.PandasMetadataKey)
            {
                buffer.Replace(entry, EntryValue, pandas);
            }
        }
    }

    /// <summary>A flatbuffer read by the offsets it holds, whose texts can be replaced.</summary>
    private sealed class FlatBuffer(ReadOnlySpan<byte> bytes)
    {
        private readonly List<byte> _bytes = [.. bytes];

        public bool Changed { get; private set; }

        public byte Byte(int at) => _bytes[at];

        /// <summary>What the offset at <paramref name="at"/> points to.</summary>
        public int Follow(int at) => checked(at + (int)UInt32(at));

        /// <summary>Where the table at <paramref name="table"/> keeps its field <paramref name="field"/>; null when it holds none.</summary>
        public int? Field(int table, int field)
        {
            // A table names its layout by a signed distance back, so a layout may stand after it.
            var layout = table - unchecked((int)UInt32(table));
            var entry = 4 + (2 * field);
            if (entry >= UInt16(layout))
            {
                return null;
            }

            var offset = UInt16(layout + entry);
            return offset == 0 ? null : table + offset;
        }

        /// <summary>The tables a field of <paramref name="table"/> lists.</summary>
        public IEnumerable<int> Tables(int table, int field)
        {
            if (Field(table, field) is not { } at)
            {
                yield break;
            }

            var list = Follow(at);
            var count = checked((int)UInt32(list));
            for (var i = 0; i < count; i++)
            {
                yield return Follow(list + 4 + (4 * i));
            }
        }

        public string? Text(int table, int field)
        {
            if (Field(table, field) is not { } at)
            {
                return null;
            }

            var text = Follow(at);
            return Encoding.UTF8.GetString([.. _bytes.GetRange(text + 4, checked((int)UInt32(text)))]);
        }

        public void Replace(int table, int field, Func<string, string> change)
        {
            if (Text(table, field) is not { } before || change(before) is var after && string.Equals(before, after, StringComparison.Ordinal))
            {
                return;
            }

            Pad(4);
            var place = Field(table, field)!.Value;
            var text = Encoding.UTF8.GetBytes(after);
            Write(place, checked((uint)(_bytes.Count - place)));
            var size = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)text.Length);
            _bytes.AddRange(size);
            _bytes.AddRange(text);
            _bytes.Add(0);
            Changed = true;
        }

        /// <summary>The buffer, padded to the eight bytes a message's metadata ends on.</summary>
        public byte[] ToArray()
        {
            Pad(8);
            return [.. _bytes];
        }

        private void Pad(int to)
        {
            while (_bytes.Count % to != 0)
            {
                _bytes.Add(0);
            }
        }

        private uint UInt32(int at) => (uint)(_bytes[at] | (_bytes[at + 1] << 8) | (_bytes[at + 2] << 16) | (_bytes[at + 3] << 24));

        private int UInt16(int at) => _bytes[at] | (_bytes[at + 1] << 8);

        private void Write(int at, uint value)
        {
            for (var i = 0; i < 4; i++)
            {
                _bytes[at + i] = (byte)(value >> (8 * i));
            }
        }
    }
}
