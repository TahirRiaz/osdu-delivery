// Vendored from SQLFlow (https://github.com/TahirRiaz/sqlflow-v3, commit ddd4ea12160bda044f75dcad2bbec5099c3a7263)
// src/SqlFlow.Acquire/Runtime/HeaderRedaction.cs, plus a message redactor on SecretHygiene's patterns and the URL a
// message names without its credentials.
using SqlFlow.Core.Secrets;

namespace SqlFlow.Delivery.Http;

/// <summary>
/// Redacts credentials so they never reach a log, an exception or the ledger: sensitive header values, the query string
/// and user info of a URL a message names, and the secrets a free-text message quotes. Whether a name holds a secret, and
/// which credentials a message quotes, is decided by SQLFlow's <see cref="SecretHygiene"/>, the one redaction a stored
/// error and a log line go through; this class reads a message as <see cref="RedactionScope.Message"/>, with its own
/// <c>***</c> marker, for the redactor and for the document loader, which refuses a literal secret.
/// </summary>
public static class HeaderRedaction
{
    private static readonly HashSet<string> Sensitive = new(StringComparer.OrdinalIgnoreCase)
    {
        "authorization", "cookie", "set-cookie", "proxy-authorization", "x-api-key", "x-auth-token", "ocp-apim-subscription-key",
    };

    /// <summary>Whether a header with <paramref name="name"/> carries a credential: an auth or cookie header, any <c>x-api-*</c> header, or a header named as a secret is.</summary>
    public static bool IsSensitive(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Sensitive.Contains(name) || name.StartsWith("x-api-", StringComparison.OrdinalIgnoreCase) || IsSecretName(name);
    }

    /// <summary>
    /// Whether a field, parameter or header named <paramref name="name"/> holds a secret: a value that grants access by
    /// itself (<see cref="SecretHygiene.IsSecretName"/>): a password, a secret, a token, an assertion, a signature, an
    /// authorization or cookie, or a key such as an API or storage account key, compared on the name's letters and digits
    /// alone, without case. An identifier (<c>client_id</c>, <c>username</c>) or a setting (<c>scope</c>, <c>token_type</c>)
    /// is not one.
    /// </summary>
    public static bool IsSecretName(string name) => SecretHygiene.IsSecretName(name);

    /// <summary>
    /// A URL as a message, a log line or a stored error names it: its scheme, host, port and path, without the user info,
    /// query string and fragment, where a signed URL or a URL with a password carries its credential. A relative URL
    /// keeps what comes before its query.
    /// </summary>
    public static string DescribeUrl(Uri? url)
    {
        if (url is null)
        {
            return string.Empty;
        }

        // A scheme whose parser knows no query (ftp, say) keeps '?...' in the path, escaped, so the path is cut there too.
        return url.IsAbsoluteUri
            ? Unqueried(url.GetComponents(UriComponents.Scheme | UriComponents.Host | UriComponents.Port | UriComponents.Path, UriFormat.UriEscaped))
            : Unqueried(url.OriginalString);
    }

    /// <summary>
    /// A URL written as text, named as <see cref="DescribeUrl(Uri?)"/> names it. Text that is not an absolute URL (a
    /// relative path, a reference) and a local path keep what comes before a query.
    /// </summary>
    public static string DescribeUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return string.Empty;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var absolute) && !absolute.IsFile
            ? DescribeUrl(absolute)
            : Unqueried(url);
    }

    /// <summary>What comes before a query or a fragment, written as is or escaped (<c>%3F</c>, <c>%23</c>).</summary>
    private static string Unqueried(string text)
    {
        var end = text.IndexOfAny(['?', '#']);
        foreach (var escaped in (ReadOnlySpan<string>)["%3F", "%23"])
        {
            var at = text.IndexOf(escaped, StringComparison.OrdinalIgnoreCase);
            if (at >= 0 && (end < 0 || at < end))
            {
                end = at;
            }
        }

        return end < 0 ? text : text[..end];
    }

    public static IReadOnlyDictionary<string, string> Redact(IReadOnlyDictionary<string, string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in headers)
        {
            result[name] = IsSensitive(name) ? "***" : value;
        }

        return result;
    }

    /// <summary>
    /// Redacts the credentials a free-text message (an exception message, a response preview) may quote before it is
    /// logged or stored as a record's last error: bearer tokens and the other schemes of an Authorization header, the
    /// password in a URL's user info, every query parameter or <c>name=value</c> pair named as a secret (Azure's
    /// <c>sig</c> and the rest of a shared access signature, S3's <c>X-Amz-Signature</c>, <c>X-Amz-Credential</c> and
    /// <c>X-Amz-Security-Token</c>, Google Cloud Storage's <c>X-Goog-Signature</c> and <c>X-Goog-Credential</c>, API keys,
    /// passwords), and every JSON field named as one.
    /// </summary>
    public static string RedactMessage(string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return string.Empty;
        }

        var text = RedactAll(message);
        return text.Length <= 2000 ? text : text[..2000] + "...";
    }

    /// <summary>
    /// Whether <paramref name="text"/> quotes a credential <see cref="RedactMessage"/> would redact: a password in a URL's
    /// user info, a query parameter named as a secret or a signer, a bearer token. The document loader asks it of a URL a
    /// flow writes literally.
    /// </summary>
    public static bool QuotesCredential(string? text)
        => !string.IsNullOrEmpty(text) && !string.Equals(RedactAll(text), text, StringComparison.Ordinal);

    /// <summary>The credentials <see cref="SecretHygiene.RedactCredentials"/> finds in a message, each replaced with <c>***</c>.</summary>
    private static string RedactAll(string message) => SecretHygiene.RedactCredentials(message, "***", RedactionScope.Message);
}
