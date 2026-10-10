using Folio.Application.Tests;
using Folio.TestKit;

Check.Suite("Folio.Application");

var world = new TestWorld();

var (owner, portfolio) = await PortfolioUseCaseTests.Run(world);
var (project, design) = await WorkUseCaseTests.Run(world, owner, portfolio);

await ThreadUseCaseTests.Run(world, owner, portfolio, project);
await CatalogUseCaseTests.Run(world, owner);
await PresentationUseCaseTests.Run(world, owner, portfolio, project);
await CvSettingsUseCaseTests.Run(world, owner, portfolio, project);
await ErrorCodeTests.Run(world, owner, portfolio);
await IntegrationUseCaseTests.Run(world);
await AdministrationUseCaseTests.Run(world);

// The slug is read rather than assumed: an earlier suite renames the portfolio, and a public
// route that is asked for the wrong slug answers not-found for the wrong reason.
var slug = world.Portfolios.Items[new Folio.Domain.Common.PortfolioId(portfolio)].Slug.Value;
await ManagementUseCaseTests.Run(world, owner, portfolio, slug);
// The slug is read again for the same reason it was read once: the management suite may have
// renamed the portfolio, and a visit batch names the portfolio by its slug.
await VisitUseCaseTests.Run(world, owner, portfolio,
    world.Portfolios.Items[new Folio.Domain.Common.PortfolioId(portfolio)].Slug.Value);

// Runs last: it ends by deleting the portfolio and asserting the cascade.
await ReachabilityUseCaseTests.Run(world, owner);
// Before Engagement, which ends by deleting the portfolio the assistant talks about.
await AssistantUseCaseTests.Run(world, owner, portfolio, project);
await CvImportUseCaseTests.Run(world, owner, portfolio);
await RepositoryDraftUseCaseTests.Run(world, owner, portfolio);
await CopilotUseCaseTests.Run(world, owner, portfolio);
await EngagementUseCaseTests.Run(world, owner, portfolio, project, design);

// No world of its own: it subscribes a MeterListener and drives the real decorator directly.
await MetricsTests.Run();

// A world of its own: it counts the people who left feedback, and a shared queue would make the
// count whatever the other suites happened to submit.
await MessagingUseCaseTests.Run();
await ReadsUseCaseTests.Run();
await OwnerCountsUseCaseTests.Run();
await TaxonomyMaintenanceUseCaseTests.Run();
await SharingGapUseCaseTests.Run();
await ContactNoteUseCaseTests.Run();
await WorkCopiesUseCaseTests.Run();
await MediaAndFacesUseCaseTests.Run();
await MediaUploadUseCaseTests.Run();
await CollaboratorUseCaseTests.Run();
await SkillSuggestionUseCaseTests.Run();
await MediaSummaryUseCaseTests.Run();
await SectionFacesUseCaseTests.Run();
await SignInSessionUseCaseTests.Run();
await EmailConfirmationUseCaseTests.Run();

return Check.Exit();
