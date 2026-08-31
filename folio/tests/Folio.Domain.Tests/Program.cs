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
FilmFacetTests.Run();
SequenceFacetTests.Run();
GalleryFacetTests.Run();
DesignFacetTests.Run();
ProvenanceFacetTests.Run();
PortfolioTests.Run();
SectionCompositionTests.Run();
AboutTests.Run();
TaxonomyTests.Run();
TaxonomySlugTests.Run();
ThreadTests.Run();
ContentSnapshotTests.Run();
MediaAssetDetailTests.Run();
FieldAdditionTests.Run();
MediaTests.Run();
FeedbackTests.Run();
ShareLinkTests.Run();
UserTests.Run();

return Check.Exit();
