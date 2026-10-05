/**
 * The shapes the API actually returns - from the API, not from memory.
 *
 * Every type here is an alias onto `schema.ts`, which `npm run api:types` generates from
 * /swagger/v1/swagger.json. That is what makes a DTO that changes on the server break this build
 * rather than a page in front of a visitor.
 *
 * This file used to say "hand-written for now and replaced by generated ones as soon as the API
 * is running". The API ran for a long time before that happened, because the contract described
 * none of its responses - 197 operations, every error shape declared, and not one success body.
 * A client could not be generated from it, so this was transcribed from the C# instead, and a
 * transcription is how `/api/v1` went missing from the base path and every request answered 404.
 *
 * The names on the left are the ones the application uses; the names on the right are the
 * contract's. Keeping both is deliberate - a component says `PublicPortfolio`, not
 * `components["schemas"]["PortfolioPublicDto"]`, and when the server renames a DTO only this
 * file changes.
 *
 * Every schema a public route returns is aliased here, because FIELD-COVERAGE.md places every
 * field of every one of them, and a schema with no alias is a schema no component can render.
 */

import type { components } from './schema';

type Schemas = components['schemas'];

// Enumerations the contract carries as strings. Narrowed here because the generated file only
// knows they are strings, and a lens switch that could be set to anything is not a switch.
export type AudienceLens = 'Recruiter' | 'Engineer' | 'Client';
export type SectionKind =
  | 'About' | 'Skills' | 'Work' | 'Experience' | 'Education' | 'Testimonials' | 'Contact'
  | 'Languages' | 'Certificates' | 'Awards';

// --- the portfolio ---------------------------------------------------------------------------
export type PublicPortfolio = Schemas['PortfolioPublicDto'];
export type PortfolioSection = Schemas['SectionDto'];
export type WorkFilter = Schemas['WorkFilterDto'];
export type SocialLink = Schemas['SocialLinkDto'];
export type Contact = Schemas['ContactDto'];
export type Skill = Schemas['SkillDto'];
export type Language = Schemas['LanguageDto'];
export type ExperienceEntry = Schemas['ExperienceDto'];
export type EducationEntry = Schemas['EducationDto'];
export type CertificateEntry = Schemas['CertificateDto'];
export type Seo = Schemas['SeoDto'];
export type FeedbackSubmission = Schemas['SubmitFeedbackRequest'];
export type CvRequest = Schemas['CvRequestRequest'];
export type PortfolioAward = Schemas['PortfolioAwardDto'];
export type Profession = Schemas['ProfessionDto'];

// --- media -----------------------------------------------------------------------------------
export type MediaRef = Schemas['MediaRefDto'];
export type MediaVariantRef = Schemas['MediaVariantRefDto'];
export type CoverImage = Schemas['CoverImageDto'];

// --- work ------------------------------------------------------------------------------------
export type WorkItemSummary = Schemas['WorkItemSummaryDto'];
export type WorkItem = Schemas['WorkItemDto'];
export type Award = Schemas['AwardDto'];
export type Facet = Schemas['FacetDto'];
export type CodeFacet = Schemas['CodeFacetDto'];
export type RepoStats = Schemas['RepoStatsDto'];
export type GameFacet = Schemas['GameFacetDto'];
export type SystemNote = Schemas['SystemNoteDto'];
export type StorePage = Schemas['StorePageDto'];
export type Playable = Schemas['PlayableDto'];
export type FilmFacet = Schemas['FilmFacetDto'];
export type Credit = Schemas['CreditDto'];
export type Aspect = Schemas['AspectDto'];
export type SequenceFacet = Schemas['SequenceFacetDto'];
export type Panel = Schemas['PanelDto'];
export type GalleryFacet = Schemas['GalleryFacetDto'];
export type GalleryItem = Schemas['GalleryItemDto'];
export type DesignFacet = Schemas['DesignFacetDto'];
export type ProvenanceFacet = Schemas['ProvenanceFacetDto'];
export type GenerationStep = Schemas['GenerationStepDto'];
export type Block = Schemas['BlockDto'];
export type Metric = Schemas['MetricDto'];
export type RelatedWork = Schemas['RelatedWorkDto'];

// --- composition specs, applied by the hosts and never shown as text --------------------------
export type LayoutSpec = Schemas['LayoutSpecDto'];
export type StyleSpec = Schemas['StyleSpecDto'];
export type MotionSpec = Schemas['MotionSpecDto'];
export type LensSpec = Schemas['LensSpecDto'];
export type BlockStyle = Schemas['BlockStyleDto'];

// --- feedback, threads, pages, cv, search, vocabulary, architecture ---------------------------
export type Feedback = Schemas['FeedbackPublicDto'];
export type OwnerReply = Schemas['OwnerReplyDto'];
export type Thread = Schemas['ThreadDto'];
export type ThreadEvidence = Schemas['ThreadEvidenceDto'];
export type PageSummary = Schemas['PageSummaryDto'];
export type OwnerPage = Schemas['PageDto'];
export type Cv = Schemas['CvDto'];
export type CvProject = Schemas['CvProjectDto'];
export type SearchHit = Schemas['SearchHitDto'];
export type Vocabulary = Schemas['VocabularyDto'];
export type Discipline = Schemas['DisciplineDto'];
export type Technology = Schemas['TechnologyDto'];
export type Tool = Schemas['ToolDto'];
export type Tag = Schemas['TagDto'];
export type Architecture = Schemas['ArchitectureDto'];
export type ShareLinkOpened = Schemas['ShareLinkOpenedDto'];
export type Redirect = Schemas['RedirectDto'];
export type PublicSite = Schemas['PublicSiteDto'];
export type Theme = Schemas['ThemeDto'];
export type Enums = Schemas['EnumsDto'];

/** The server's paged shape. Generic over the row for the callers. */
export type Page<T> = Omit<Schemas['WorkItemSummaryDtoPage'], 'items'> & { items: T[] };
export type CursorPage<T> = Omit<Schemas['WorkItemSummaryDtoCursorPage'], 'items'> & { items: T[] };

/** Every failure carries a stable code; the message is ours to translate. */
export interface ApiProblem {
  status: number;
  title: string;
  detail: string | null;
  code: string;
  traceId?: string;
}
