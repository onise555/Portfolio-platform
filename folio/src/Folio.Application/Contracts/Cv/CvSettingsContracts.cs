using Folio.Domain.Portfolios;

namespace Folio.Application.Contracts;

/// <summary>One part of a CV: its name, and whether this lens prints it.</summary>
public sealed record CvSectionSettingDto(string Section, bool Visible);

/// <summary>
/// How one lens's CV is shaped: a headline for this reader (null means the profile's), the parts
/// in the order they print, the pieces put forward (empty means the lens makes its own cut), and
/// whether the PDF rides along with the first answer to a request.
/// </summary>
public sealed record CvLensSettingsDto(
    string Lens, string? Headline, IReadOnlyList<CvSectionSettingDto> Sections,
    IReadOnlyList<Guid> Projects, bool AttachPdfToFirstAnswer);

/// <summary>Every lens, shaped or default, so the owner's screen never has an empty tab.</summary>
public sealed record CvSettingsDto(IReadOnlyList<CvLensSettingsDto> Lenses);

public static class CvSettingsMapper
{
    /// <summary>Every lens, defaults filled in - the owner's read and the admin DTO say the same thing.</summary>
    public static CvSettingsDto ToDto(CvSettings settings) => new(
        Enum.GetValues<CvLens>().Select(lens => ToDto(lens, settings.For(lens))).ToList());

    public static CvLensSettingsDto ToDto(CvLens lens, CvLensSettings s) => new(
        lens.ToString(), s.Headline,
        s.Sections.Select(p => new CvSectionSettingDto(p.Section.ToString(), p.Visible)).ToList(),
        s.Projects.Select(w => w.Value).ToList(),
        s.AttachPdfToFirstAnswer);
}
