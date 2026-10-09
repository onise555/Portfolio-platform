using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record CertificateEntry
{
    public const int MaxDisciplines = 5;
    public const int MaxCredentialId = 80;

    private CertificateEntry(string title, string issuer, DateOnly issuedOn, WebUrl? credentialUrl,
        MediaId? image, IReadOnlyList<DisciplineId> disciplines, string? credentialId)
    {
        Title = title;
        Issuer = issuer;
        IssuedOn = issuedOn;
        CredentialUrl = credentialUrl;
        Image = image;
        Disciplines = disciplines;
        CredentialId = credentialId;
    }

    public string Title { get; }
    public string Issuer { get; }
    public DateOnly IssuedOn { get; }
    public WebUrl? CredentialUrl { get; }
    public MediaId? Image { get; }

    /// <summary>The issuer's number for it - "AZ-204" - said beside the issuer, so a reader can
    /// check it where the issuer keeps its records. Optional.</summary>
    public string? CredentialId { get; private init; }

    /// <summary>The practices this certifies. Empty means unattributed, not universal -
    /// the same reading a skill's and a job's carry.</summary>
    public IReadOnlyList<DisciplineId> Disciplines { get; private init; }

    /// <summary>The same entry with one discipline swapped for another, for a taxonomy merge.</summary>
    public CertificateEntry WithDiscipline(DisciplineId from, DisciplineId into) =>
        Disciplines.Contains(from) ? this with { Disciplines = Repoint.Ids(Disciplines, from, into) } : this;


    public static Result<CertificateEntry> Create(
        string title, string issuer, DateOnly issuedOn, WebUrl? credentialUrl = null, MediaId? image = null,
        IReadOnlyList<DisciplineId>? disciplines = null, string? credentialId = null)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 120 ||
            string.IsNullOrWhiteSpace(issuer) || issuer.Trim().Length > 120)
            return Result<CertificateEntry>.Fail(new Error("certificate.fields",
                "Title and issuer are required (max 120 chars each)."));
        var fields = disciplines ?? Array.Empty<DisciplineId>();
        if (fields.Count > MaxDisciplines)
            return Result<CertificateEntry>.Fail(new Error("certificate.disciplines_limit",
                $"At most {MaxDisciplines} disciplines can be named."));
        if (fields.Distinct().Count() != fields.Count)
            return Result<CertificateEntry>.Fail(new Error("certificate.disciplines_duplicate",
                "Disciplines must be unique."));

        var number = string.IsNullOrWhiteSpace(credentialId) ? null : credentialId.Trim();
        if (number is { Length: > MaxCredentialId })
            return Result<CertificateEntry>.Fail(new Error("certificate.credential_id",
                $"The credential id is at most {MaxCredentialId} characters."));

        return Result<CertificateEntry>.Ok(new CertificateEntry(
            title.Trim(), issuer.Trim(), issuedOn, credentialUrl, image, fields.ToList(), number));
    }
}
