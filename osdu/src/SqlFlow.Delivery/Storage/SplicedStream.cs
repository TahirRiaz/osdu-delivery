namespace SqlFlow.Delivery.Storage;

/// <summary>
/// The first bytes of a file followed by an end of its own: a parquet file sent with other column names than it stores
/// (<see cref="ParquetFooter"/>), read from the file as it is sent and never held in memory. It closes the file with it.
/// </summary>
internal sealed class SplicedStream : Stream
{
    private readonly Stream _file;
    private readonly long _kept;
    private readonly byte[] _end;
    private long _position;

    /// <param name="file">The file, which can seek.</param>
    /// <param name="kept">How many of its first bytes are read.</param>
    /// <param name="end">What follows them.</param>
    public SplicedStream(Stream file, long kept, byte[] end)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(end);
        ArgumentOutOfRangeException.ThrowIfNegative(kept);
        if (!file.CanSeek)
        {
            throw new ArgumentException("the file has to be one that can seek", nameof(file));
        }

        _file = file;
        _kept = kept;
        _end = end;
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _kept + _end.Length;

    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        if (_position >= _kept)
        {
            return FromEnd(buffer);
        }

        var wanted = Place(buffer.Length);
        return Advance(_file.Read(buffer[..wanted]), wanted);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_position >= _kept)
        {
            return FromEnd(buffer.Span);
        }

        var wanted = Place(buffer.Length);
        return Advance(await _file.ReadAsync(buffer[..wanted], cancellationToken).ConfigureAwait(false), wanted);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "not a place to seek from"),
        };
        return _position;
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException("a file sent with other column names is only read");

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("a file sent with other column names is only read");

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _file.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await _file.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Puts the file where the next read starts, and says how many bytes of it that read may take.</summary>
    private int Place(int count)
    {
        if (_file.Position != _position)
        {
            _file.Position = _position;
        }

        return (int)Math.Min(count, _kept - _position);
    }

    private int Advance(int read, int wanted)
    {
        if (read == 0 && wanted > 0)
        {
            // The file is shorter than it was when its footer was read: what follows would stand in the wrong place.
            throw new EndOfStreamException("the file became shorter while it was read");
        }

        _position += read;
        return read;
    }

    private int FromEnd(Span<byte> buffer)
    {
        var at = _position - _kept;
        if (at >= _end.Length)
        {
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, _end.Length - at);
        _end.AsSpan((int)at, count).CopyTo(buffer);
        _position += count;
        return count;
    }
}
