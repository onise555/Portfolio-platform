using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// A prize, placement or formal recognition the owner was given: what it was, who gave it, and
/// when it arrived.
///
/// <para>Deliberately not a <see cref="CertificateEntry"/>. A certificate says a course was
/// finished and is issued to everyone who finishes it; an award says someone was picked ahead of
/// other people, which makes the issuer the whole of the claim rather than a detail of it. Filing
/// the two together would let a completed course sit in the place a jury decision belongs.</para>
///
/// <para><see cref="Note"/> carries the one line that makes a placement legible outside its own
/// field - which category, out of how many entries - because a title on its own rarely says it.
/// </para>
/// </summary>
public sealed record AwardEntry
{
    public const int MaxTitle = 120;
    public const int MaxIssuer = 120;
    public const int MaxNote = 300;

    private AwardEntry(string title, string issuer, DateOnly receivedOn, string? note, WebUrl? url)
    {
        Title = title;
        Issuer = issuer;
        ReceivedOn = receivedOn;
        Note = note;
        Url = url;
    }

    public string Title { get; }
    public string Issuer { get; }
    public DateOnly ReceivedOn { get; }
    public string? Note { get; }
    public WebUrl? Url { get; }

    public static Result<AwardEntry> Create(
        string title, string issuer, DateOnly receivedOn, string? note = null, WebUrl? url = null)
    {
        // An award with no named issuer is an unverifiable claim, so the issuer is required on
        // the same terms as the title rather than treated as a nicety.
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitle ||
            string.IsNullOrWhiteSpace(issuer) || issuer.Trim().Length > MaxIssuer)
            return Result<AwardEntry>.Fail(new Error("award.fields",
                $"Title and issuer are required (max {MaxTitle} chars each)."));

        if (note is not null && note.Trim().Length > MaxNote)
            return Result<AwardEntry>.Fail(new Error("award.note_long",
                $"Award note exceeds {MaxNote} characters."));

        return Result<AwardEntry>.Ok(new AwardEntry(
            title.Trim(), issuer.Trim(), receivedOn,
            string.IsNullOrWhiteSpace(note) ? null : note.Trim(), url));
    }
}
