namespace SqlFlow.Delivery.Http;

/// <summary>
/// A person's own token for an OSDU platform (osdu/docs/reference/concepts/user-rights.md): what a read a person asks for
/// sends in place of the target's credentials when the deployment reads OSDU with each person's own rights. Microsoft
/// Entra issued it to the GUI for the person; the control plane checked whose it is and that it is still current before
/// this was made, and OSDU checks the rest (its signature, its audience, and what the person's entitlements let them
/// read). The token itself never reaches a log, a message or an answer: <see cref="ToString"/> names whose it is.
/// </summary>
public sealed class OsduPersonToken
{
    /// <summary>How long before its expiry a token is no longer sent, so one is never refused for lapsing on its way.</summary>
    public static readonly TimeSpan ExpiryLeeway = TimeSpan.FromSeconds(30);

    /// <param name="accessToken">The token as Entra issued it, without the <c>Bearer</c> scheme.</param>
    /// <param name="subject">Whose token it is: the person's Entra object id (the token's <c>oid</c>).</param>
    /// <param name="expiresUtc">When the token stops being accepted (its <c>exp</c>).</param>
    public OsduPersonToken(string accessToken, string subject, DateTimeOffset expiresUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        if (accessToken.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException("An access token carries no white space; this one is not a token as Entra issues it.", nameof(accessToken));
        }

        AccessToken = accessToken;
        Subject = subject;
        ExpiresUtc = expiresUtc;
    }

    /// <summary>Whose token it is: the person's Entra object id.</summary>
    public string Subject { get; }

    /// <summary>When the token stops being accepted.</summary>
    public DateTimeOffset ExpiresUtc { get; }

    /// <summary>The token itself, which only a request's header is given.</summary>
    internal string AccessToken { get; }

    /// <summary>Whether the token is too close to its expiry, at <paramref name="now"/>, to be sent.</summary>
    public bool ExpiredAt(DateTimeOffset now) => now >= ExpiresUtc - ExpiryLeeway;

    /// <summary>
    /// The header a request to OSDU carries for the person at <paramref name="now"/>; refused as
    /// <see cref="OsduPersonRefusal.Expired"/> when the token is too close to its expiry to be sent.
    /// </summary>
    internal AppliedAuth Header(DateTimeOffset now)
    {
        if (ExpiredAt(now))
        {
            throw new OsduPersonRefusedException(
                OsduPersonRefusal.Expired,
                null,
                $"Your OSDU token expired at {ExpiresUtc:yyyy-MM-dd HH:mm:ss} UTC, before this read could send it. A fresh one is asked for and the read made again.");
        }

        return AppliedAuth.Header("Authorization", "Bearer " + AccessToken);
    }

    /// <summary>Whose token it is and until when; never the token.</summary>
    public override string ToString() => $"the OSDU token of {Subject}, until {ExpiresUtc:yyyy-MM-dd HH:mm:ss} UTC";
}

/// <summary>Why a read made with a person's own OSDU token did not go through.</summary>
public enum OsduPersonRefusal
{
    /// <summary>The token was too close to its expiry to send: a fresh one is the remedy.</summary>
    Expired,

    /// <summary>
    /// OSDU answered 401 to the token: it did not accept it (expired, revoked, for another audience), or, as OSDU's search
    /// answers, its entitlements do not let the person make the call at all.
    /// </summary>
    Refused,

    /// <summary>OSDU answered 403: it accepted the person, whose own entitlements do not let them read this.</summary>
    Forbidden,
}

/// <summary>
/// A read made with a person's own OSDU token that did not go through, and why (<see cref="Refusal"/>), with OSDU's own
/// answer as the inner exception where OSDU gave one. A person's read is never tried again with other credentials: the
/// person gets a fresh token, or is told what their entitlements do not let them read.
/// </summary>
public sealed class OsduPersonRefusedException : DeliveryException
{
    public OsduPersonRefusedException(OsduPersonRefusal refusal, int? statusCode, string message)
        : base(message)
    {
        Refusal = refusal;
        StatusCode = statusCode;
    }

    public OsduPersonRefusedException(OsduPersonRefusal refusal, int? statusCode, string message, Exception innerException)
        : base(message, innerException)
    {
        Refusal = refusal;
        StatusCode = statusCode;
    }

    /// <summary>Why the read did not go through.</summary>
    public OsduPersonRefusal Refusal { get; }

    /// <summary>The status OSDU answered with; null when the read was refused before it was sent.</summary>
    public int? StatusCode { get; }

    /// <summary>
    /// Whether <paramref name="exception"/> is a person's token not being accepted (expired, or refused by OSDU): what a read
    /// that notes a side read's failure rather than failing lets through, so the person is given a fresh token and the
    /// whole read is made again, rather than an answer missing what the token could not read.
    /// </summary>
    public static bool IsTokenRefusal(Exception exception)
        => exception is OsduPersonRefusedException { Refusal: OsduPersonRefusal.Expired or OsduPersonRefusal.Refused };
}
