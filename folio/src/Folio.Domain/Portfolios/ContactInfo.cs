using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record ContactInfo
{
    private ContactInfo(EmailAddress email, IReadOnlyList<SocialLink> links, PhoneNumber? phone, WebUrl? bookingUrl)
    {
        Email = email;
        Links = links;
        Phone = phone;
        BookingUrl = bookingUrl;
    }

    public EmailAddress Email { get; }
    public IReadOnlyList<SocialLink> Links { get; }
    public PhoneNumber? Phone { get; }
    public WebUrl? BookingUrl { get; }

    public static Result<ContactInfo> Create(
        EmailAddress email, IReadOnlyList<SocialLink>? links = null,
        PhoneNumber? phone = null, WebUrl? bookingUrl = null)
    {
        var list = links ?? Array.Empty<SocialLink>();
        if (list.Select(l => l.Url.Value).Distinct().Count() != list.Count)
            return Result<ContactInfo>.Fail(new Error("contact.links_duplicate", "Social links must be unique."));
        return Result<ContactInfo>.Ok(new ContactInfo(email, list.ToList(), phone, bookingUrl));
    }
}
