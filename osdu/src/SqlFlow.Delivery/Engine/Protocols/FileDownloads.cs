using System.Text.Json;

namespace SqlFlow.Delivery.Engine.Protocols;

/// <summary>
/// Asks the File service for a link to download the file of a dataset record (openapi file v2,
/// <c>GET /v2/files/{id}/downloadURL</c>; osdu/specs/core/INTEGRATION.md section 2.4). It reads a record the Dataset service
/// registered as well as one of its own, since both keep the file's place in the same property.
/// </summary>
/// <remarks>
/// The link carries its own authorisation to read the one file, so it is made to end soon (<see cref="LinkLifetime"/>), is
/// handed to whoever asked for it and nobody else, and is never logged or stored.
/// </remarks>
public sealed class FileDownloads
{
    public const string DefaultDownloadUrlPath = "/api/file/v2/files/{id}/downloadURL";

    /// <summary>How long a link reads the file, as the File service takes it: five minutes, against its own default of an hour.</summary>
    public const string LinkLifetime = "5M";

    /// <summary><see cref="LinkLifetime"/> as a length of time.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private const string FileGroup = "dataset--File.";

    private readonly OsduHttpClient _client;

    public FileDownloads(OsduHttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        _client = client;
    }

    /// <summary>
    /// Whether the record <paramref name="id"/> names is a dataset of one file (<c>dataset--File.Generic</c> and its kin),
    /// which the File service links to. A file collection is many files under one directory, and has no one link.
    /// </summary>
    public static bool IsFile(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var parts = id.Split(':', 3);
        return parts.Length == 3
            && parts[1].StartsWith(FileGroup, StringComparison.OrdinalIgnoreCase)
            && parts[1].Length > FileGroup.Length;
    }

    /// <summary>The link that downloads the file of the dataset record <paramref name="id"/>, or null when the File service holds no such record.</summary>
    /// <exception cref="DeliveryException">The service answered without a link a browser can open.</exception>
    public async Task<Uri?> LinkAsync(string id, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var url = OsduHttpClient.WithQuery(_client.Url(DefaultDownloadUrlPath, id), "expiryTime", LinkLifetime);
        var result = await _client.SendJsonAsync(HttpMethod.Get, url, null, new HashSet<int> { 404 }, ct).ConfigureAwait(false);
        if ((int)result.Status == 404)
        {
            return null;
        }

        // The link is a credential, so what is wrong with it is said without quoting it.
        var signed = OsduHttpClient.ParseJson(result, url).TryGetProperty("SignedUrl", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
        return Uri.TryCreate(signed, UriKind.Absolute, out var link) && (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp)
            ? link
            : throw new DeliveryException($"{url.AbsolutePath} answered without a link to the file of {id}.");
    }
}
