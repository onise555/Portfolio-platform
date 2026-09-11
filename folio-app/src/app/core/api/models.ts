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
 */

import type { components } from './schema';

type Schemas = components['schemas'];

// Enumerations the contract carries as strings. Narrowed here because the generated file only
// knows they are strings, and a lens switch that could be set to anything is not a switch.
export type WorkKind = 'Software' | 'Media' | 'Design';
export type AudienceLens = 'Recruiter' | 'Engineer' | 'Client';

export type SocialLink = Schemas['SocialLinkDto'];
export type Contact = Schemas['ContactDto'];
export type Skill = Schemas['SkillDto'];
export type ExperienceEntry = Schemas['ExperienceDto'];
export type EducationEntry = Schemas['EducationDto'];
export type CertificateEntry = Schemas['CertificateDto'];
export type PortfolioSection = Schemas['SectionDto'];
export type PublicPortfolio = Schemas['PortfolioPublicDto'];
export type WorkItemSummary = Schemas['WorkItemSummaryDto'];

/** The server's paged shape, as it pages work items. Generic over the row for the callers. */
export type Page<T> = Omit<Schemas['WorkItemSummaryDtoPage'], 'items'> & { items: T[] };

/** Every failure carries a stable code; the message is ours to translate. */
export interface ApiProblem {
  status: number;
  title: string;
  detail: string | null;
  code: string;
  traceId?: string;
}
