using Folio.Domain.Portfolios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Folio.Infrastructure.Persistence.Configurations;

public sealed class PortfolioConfiguration : IEntityTypeConfiguration<Portfolio>
{
    public void Configure(EntityTypeBuilder<Portfolio> b)
    {
        b.ToTable("Portfolios");
        b.HasKey(x => x.Id);

        b.Property(x => x.Slug).HasConversion(Persist.Slug).HasMaxLength(80);
        b.HasIndex(x => x.Slug).IsUnique();
        b.HasIndex(x => x.OwnerId);

        // A language code, not free text: the domain holds it to Translation.Supported, and the
        // column is sized so a wider list later is a migration rather than a truncation.
        b.Property(x => x.DefaultLocale).HasMaxLength(8);

        b.Property(x => x.Profile).HasConversion(Persist.Profile).HasColumnName("ProfileJson");
        b.Property(x => x.Contact).HasConversion(Persist.Contact).HasColumnName("ContactJson");
        b.Property(x => x.Seo).HasConversion(Persist.Seo).HasColumnName("SeoJson");
        b.Property(x => x.FeedbackPolicy).HasConversion(Persist.Policy).HasColumnName("FeedbackPolicyJson");
        b.Property(x => x.CvSettings).HasConversion(Persist.CvSettings).HasColumnName("CvSettingsJson");

        Persisted<PortfolioSection>(b, "_sections", "SectionsJson", Persist.Sections);
        Persisted<Domain.Common.WorkItemId>(b, "_showcase", "ShowcaseJson", Persist.WorkIds);
        Persisted<ExperienceEntry>(b, "_experience", "ExperienceJson", Persist.Experience);
        Persisted<EducationEntry>(b, "_education", "EducationJson", Persist.Education);
        Persisted<CertificateEntry>(b, "_certificates", "CertificatesJson", Persist.Certificates);
        Persisted<AwardEntry>(b, "_awards", "AwardsJson", Persist.Awards);
        Persisted<LanguageSkill>(b, "_languages", "LanguagesJson", Persist.Languages);
        Persisted<SkillEmphasis>(b, "_skills", "SkillsJson", Persist.Skills);
        Persisted<Profession>(b, "_professions", "ProfessionsJson", Persist.Professions);
        Persisted<ProfileTranslation>(b, "_profileTranslations", "ProfileTranslationsJson", Persist.ProfileTranslations);
        Persisted<Collaborator>(b, "_collaborators", "CollaboratorsJson", Persist.Collaborators);
        b.Ignore(x => x.ProfileTranslations);
        b.Ignore(x => x.Collaborators);
        b.Ignore(x => x.TranslationLanguages);

        b.Ignore(x => x.Sections);
        b.Ignore(x => x.Showcase);
        b.Ignore(x => x.Experience);
        b.Ignore(x => x.Education);
        b.Ignore(x => x.Certificates);
        b.Ignore(x => x.Awards);
        b.Ignore(x => x.Professions);
        b.Ignore(x => x.DefaultProfession);
        b.Ignore(x => x.Languages);
        b.Ignore(x => x.Skills);
        b.Ignore(x => x.DomainEvents);
    }

    /// <summary>Maps a private collection field to a single JSON column.</summary>
    private static void Persisted<T>(
        EntityTypeBuilder<Portfolio> b, string field, string column,
        ValueConverter<List<T>, string> converter) =>
        b.Property<List<T>>(field)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName(column)
            .HasConversion(converter, Persist.ListComparer<T>());
}
