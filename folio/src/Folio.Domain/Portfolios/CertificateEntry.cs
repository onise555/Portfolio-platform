using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record CertificateEntry
{
    private CertificateEntry(string title, string issuer, DateOnly issuedOn, WebUrl? credentialUrl, MediaId? image)
    {
        Title = title;
        Issuer = issuer;
        IssuedOn = issuedOn;
        CredentialUrl = credentialUrl;
        Image = image;
    }

    public string Title { get; }
    public string Issuer { get; }
    public DateOnly IssuedOn { get; }
    public WebUrl? CredentialUrl { get; }
    public MediaId? Image { get; }

    public static Result<CertificateEntry> Create(
        string title, string issuer, DateOnly issuedOn, WebUrl? credentialUrl = null, MediaId? image = null)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 120 ||
            string.IsNullOrWhiteSpace(issuer) || issuer.Trim().Length > 120)
            return Result<CertificateEntry>.Fail(new Error("certificate.fields",
                "Title and issuer are required (max 120 chars each)."));
        return Result<CertificateEntry>.Ok(new CertificateEntry(
            title.Trim(), issuer.Trim(), issuedOn, credentialUrl, image));
    }
}
