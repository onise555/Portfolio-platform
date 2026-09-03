namespace Folio.Infrastructure.Idempotency;

/// <summary>
/// One remembered answer, so a client that retries a create gets the first answer back instead
/// of making a second thing.
///
/// <para>Deliberately not a domain type. Whether a request has been seen before is a fact about
/// the transport, not about a portfolio - the domain has no opinion on how many times somebody
/// pressed a button.</para>
/// </summary>
public sealed class IdempotencyRecord
{
    private IdempotencyRecord() { }

    public IdempotencyRecord(
        string key, Guid actorId, string endpoint, string requestHash,
        int statusCode, string? location, string body, DateTimeOffset createdAt)
    {
        Key = key;
        ActorId = actorId;
        Endpoint = endpoint;
        RequestHash = requestHash;
        StatusCode = statusCode;
        Location = location;
        Body = body;
        CreatedAt = createdAt;
    }

    public string Key { get; private set; } = string.Empty;

    /// <summary>
    /// Part of the identity, not just a column. Two people may pick the same key - a client is
    /// free to use a counter - and one must never be handed the other's answer.
    /// </summary>
    public Guid ActorId { get; private set; }

    /// <summary>
    /// Method and path. A key reused across two different endpoints is a client bug, and
    /// replaying one endpoint's answer for another would turn that bug into wrong data.
    /// </summary>
    public string Endpoint { get; private set; } = string.Empty;

    /// <summary>
    /// A hash of the body, so the same key with a different payload is refused rather than
    /// silently answered with the first result. Hashed rather than stored: the request may
    /// contain anything the owner typed, and this table is not where it should live.
    /// </summary>
    public string RequestHash { get; private set; } = string.Empty;

    public int StatusCode { get; private set; }

    /// <summary>The created resource's URL, replayed with the answer so a retry sees the same one.</summary>
    public string? Location { get; private set; }

    public string Body { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
}
