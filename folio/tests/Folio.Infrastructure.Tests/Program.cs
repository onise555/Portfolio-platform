using Folio.Infrastructure.Tests;
using Folio.TestKit;

Check.Suite("Folio.Infrastructure");

await MigrationTests.Run();
MetadataStripperTests.Run();
await PdfTextTests.Run();
await GitHubReaderTests.Run();
await ImageVariantTests.Run();
await MediaStorageErrorTests.Run();
await UploadStagingTests.Run();
await VideoProbeTests.Run();
await CacheTests.Run();
await TurnstileTests.Run();
await ModelCallTests.Run();
await CloudflarePurgerTests.Run();
await PersistenceTests.Run();

// On a file of its own, with two connections: one shared in-memory connection cannot be two
// dispatchers reaching for the same rows at once.
await OutboxConcurrencyTests.Run(new FixedClock());

// Last, and on its own harness: a real SQL Server database, created from the migrations.
await SqlServerTests.Run(new FixedClock());

// And after it, because it needs what nothing above needs: a container runtime. Skips without one.
await FaultInjectionTests.Run();

return Check.Exit();
