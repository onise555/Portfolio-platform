using Folio.Application.Tests;
using Folio.TestKit;

Check.Suite("Folio.Application");

var world = new TestWorld();

var (owner, portfolio) = await PortfolioUseCaseTests.Run(world);
var (project, design) = await WorkUseCaseTests.Run(world, owner, portfolio);

await ThreadUseCaseTests.Run(world, owner, portfolio, project);
await CatalogUseCaseTests.Run(world, owner);
await PresentationUseCaseTests.Run(world, owner, portfolio, project);

// Runs last: it ends by deleting the portfolio and asserting the cascade.
await ReachabilityUseCaseTests.Run(world, owner);
await EngagementUseCaseTests.Run(world, owner, portfolio, project, design);

return Check.Exit();
