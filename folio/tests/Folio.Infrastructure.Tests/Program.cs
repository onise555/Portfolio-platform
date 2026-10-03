using Folio.Infrastructure.Tests;
using Folio.TestKit;

Check.Suite("Folio.Infrastructure");

await MigrationTests.Run();
MetadataStripperTests.Run();
await ImageVariantTests.Run();
await CacheTests.Run();
await TurnstileTests.Run();
await CloudflarePurgerTests.Run();
await PersistenceTests.Run();

// Last, and on its own harness: a real SQL Server database, created from the migrations.
await SqlServerTests.Run(new FixedClock());

// And after it, because it needs what nothing above needs: a container runtime. Skips without one.
await FaultInjectionTests.Run();

return Check.Exit();
