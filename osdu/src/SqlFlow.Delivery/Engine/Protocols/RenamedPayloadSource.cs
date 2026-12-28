using System.Globalization;
using System.Text;
using SqlFlow.Delivery.Http;
using SqlFlow.Delivery.Protocols;
using SqlFlow.Delivery.Storage;

namespace SqlFlow.Delivery.Engine.Protocols;

/// <summary>
/// A record's bulk data with the columns of its renamed curves under their new names
/// (osdu/docs/reference/guides/bulk-data.md, Curves a redirect renames). It is the one place a name changes, so everything a
/// route does with the bulk data (the checks before sending, both ways of sending it, the digest a content check compares
/// with) sees the names OSDU gets. The files stay as they are: each is streamed as it stands up to its footer, and a footer
/// with the new names follows (<see cref="ParquetFooter"/>), so the values, their types, the rows and their labels are the
/// file's own bytes.
/// <para>
/// Names the columns cannot take hold the record when its chunks are listed, which a route does before it sends anything.
/// </para>
/// </summary>
internal sealed class RenamedPayloadSource : IPayloadSource
{
    private readonly IPayloadSource _files;
    private readonly BulkNames _names;
    private readonly bool _parquet;
    private Dictionary<int, Chunk>? _chunks;
    private IReadOnlyList<PayloadFile>? _listed;

    /// <param name="files">The record's bulk data as its files hold it.</param>
    /// <param name="names">The curves to rename.</param>
    /// <param name="contentType">The content type the flow sends the bulk data as.</param>
    public RenamedPayloadSource(IPayloadSource files, BulkNames names, string contentType)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(contentType);
        _files = files;
        _names = names;
        _parquet = contentType.Contains("parquet", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The chunks, each with the size it is sent at, which is the one a ceiling on a request is held against.</summary>
    public async Task<IReadOnlyList<PayloadFile>> ListChunksAsync(CancellationToken ct = default)
    {
        if (_listed is not null)
        {
            return _listed;
        }

        var files = await _files.ListChunksAsync(ct).ConfigureAwait(false);
        if (files.Count > 0 && !_parquet)
        {
            throw new RecordHeldException(
                $"the record renames curves of its bulk data ({BulkNames.Describe(_names.Encode())}), and columns are renamed in parquet files alone; send the bulk data as parquet (target.protocolOptions.payloadContentType)");
        }

        var chunks = new Dictionary<int, Chunk>(files.Count);
        var columns = new HashSet<string>(StringComparer.Ordinal);
        var index = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var (stream, footer) = await FooterAsync(file, ct).ConfigureAwait(false);
            await stream.DisposeAsync().ConfigureAwait(false);
            columns.UnionWith(footer.Columns.Where(column => !footer.Index.Contains(column)));
            index.UnionWith(footer.Index);
            chunks[file.Index] = new Chunk(file, footer.DataLength, Renamed(file, footer));
        }

        if (files.Count > 0 && _names.Problem(columns, index) is { } problem)
        {
            throw new RecordHeldException(problem);
        }

        _chunks = chunks;
        return _listed = files.Select(file => file with { Size = chunks[file.Index].DataLength + chunks[file.Index].End.Length }).ToList();
    }

    /// <summary>
    /// The chunk as it is sent. Its footer is read again from the stream it comes from: a file written over since it was
    /// listed would otherwise be sent with the footer of the one before it.
    /// </summary>
    public async Task<Stream> OpenAsync(PayloadFile file, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        await ListChunksAsync(ct).ConfigureAwait(false);
        if (!_chunks!.TryGetValue(file.Index, out var chunk))
        {
            throw new ArgumentException($"{file.Path} is not one of the record's payload files", nameof(file));
        }

        var (stream, footer) = await FooterAsync(chunk.File, ct).ConfigureAwait(false);
        try
        {
            if (footer.DataLength != chunk.DataLength || !Renamed(chunk.File, footer).AsSpan().SequenceEqual(chunk.End))
            {
                throw new DeliveryException($"{Named(chunk.File)} changed after the delivery read its columns, so it was not sent; the next try reads it as it is now");
            }

            stream.Position = 0;
            return new SplicedStream(stream, chunk.DataLength, chunk.End);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    // CopySourceAsync stays the interface's own answer, none: a store copying the file itself would copy its old names.

    private byte[] Renamed(PayloadFile file, ParquetFooter footer)
    {
        try
        {
            return footer.Renamed(_names.Column);
        }
        catch (InvalidDataException ex)
        {
            throw Unreadable(file, ex);
        }
    }

    private async Task<(Stream Stream, ParquetFooter Footer)> FooterAsync(PayloadFile file, CancellationToken ct)
    {
        var stream = await ParquetFiles.EnsureSeekableAsync(await _files.OpenAsync(file, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        try
        {
            return (stream, await ParquetFooter.ReadAsync(stream, ct).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            if (ex is InvalidDataException or DecoderFallbackException)
            {
                throw Unreadable(file, ex);
            }

            throw;
        }
    }

    private RecordHeldException Unreadable(PayloadFile file, Exception ex)
        => new($"the record renames curves of its bulk data ({BulkNames.Describe(_names.Encode())}), and the columns of {Named(file)} cannot be renamed: {HeaderRedaction.RedactMessage(ex.Message)}", ex);

    private static string Named(PayloadFile file)
        => $"payload chunk {file.Index.ToString(CultureInfo.InvariantCulture)} ({Path.GetFileName(file.Path)})";

    /// <summary>One file as it is sent: how many of its own bytes, and what follows them.</summary>
    private sealed record Chunk(PayloadFile File, long DataLength, byte[] End);
}
