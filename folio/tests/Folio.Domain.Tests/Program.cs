using Folio.Domain.Tests;
using Folio.TestKit;

Check.Suite("Folio.Domain");

PrimitivesTests.Run();
ColorTests.Run();
MotionTests.Run();
LayoutCardTests.Run();
StyleTests.Run();
ThemeTests.Run();
WorkItemTests.Run();
BlockTests.Run();
FacetTests.Run();
PortfolioTests.Run();
SectionCompositionTests.Run();
AboutTests.Run();
TaxonomyTests.Run();
MediaTests.Run();
FeedbackTests.Run();
ShareLinkTests.Run();
UserTests.Run();

return Check.Exit();
