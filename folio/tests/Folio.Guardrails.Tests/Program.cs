using Folio.Guardrails;
using Folio.TestKit;

Check.Suite("Folio.Guardrails");

// Reflection rules need no host: run them first so a structural break is reported before
// the slower work of booting the application.
ArchitectureRules.Run();

await using var app = new FolioAppFactory();

EfModelRules.Run(app);
VisitRules.Run(app);
ContainerRules.Run(app);
SentryRules.Run(app);
AuthorizationRules.Run(app);
AuthorizationRules.ErrorStatusMapping();
AuthorizationRules.EveryActorIsUsed();
DocumentationRules.Run(app);
DocumentationRules.ScratchRequestsStillResolve(app);
DocumentationRules.DesignDocumentMatchesTheTokens();
FrontendRules.FieldCoverageIsBuilt();
ReferenceRules.Run();
RoleRules.Run();
ReachabilityRules.Run();
MigrationRules.Run();
ReachabilityRules.NoStrandedState();
await AuthorizationRules.RunOverHttp(app);
await HttpContractTests.Run(app);
await ContractRules.AuthorizationMatrix(app);
ContractRules.EveryErrorCodeIsTested();
await RateLimitShapeTests.Run();
await DatabaseOutageTests.Run();
await FormGuardTests.Run();
await EdgeCacheTests.Run(app);
await OpenApiSnapshotRules.Run(app);

// Last: it reports what every rule above actually reached.
OpenApiSnapshotRules.ReportCoverage(app);

return Check.Exit();
