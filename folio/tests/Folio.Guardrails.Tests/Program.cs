using Folio.Guardrails;
using Folio.TestKit;

Check.Suite("Folio.Guardrails");

// Reflection rules need no host: run them first so a structural break is reported before
// the slower work of booting the application.
ArchitectureRules.Run();

await using var app = new FolioAppFactory();

EfModelRules.Run(app);
ContainerRules.Run(app);
AuthorizationRules.Run(app);
AuthorizationRules.ErrorStatusMapping();
DocumentationRules.Run(app);
ReferenceRules.Run();
ReachabilityRules.Run();
await AuthorizationRules.RunOverHttp(app);
await HttpContractTests.Run(app);

return Check.Exit();
