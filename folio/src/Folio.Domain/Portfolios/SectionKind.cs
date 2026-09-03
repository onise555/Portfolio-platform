
namespace Folio.Domain.Portfolios;

/// <summary>
/// Languages and Certificates were missing: the data exists and appears in the CV, but there was
/// no section a visitor could be shown it in. Awards joins them for the same reason - work items
/// carry them now, and a page needs somewhere to gather them.
/// </summary>
public enum SectionKind
{
    About, Skills, Work, Experience, Education, Testimonials, Contact,
    Languages, Certificates, Awards
}
