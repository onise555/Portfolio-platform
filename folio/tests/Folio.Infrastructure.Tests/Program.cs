using Folio.Infrastructure.Tests;
using Folio.TestKit;

Check.Suite("Folio.Infrastructure");

await MigrationTests.Run();
await PersistenceTests.Run();

return Check.Exit();
