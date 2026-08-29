/**
 * The shapes the API actually returns.
 *
 * Hand-written for now and replaced by generated ones as soon as the API is running:
 * `npm run api:types` reads /swagger/v1/swagger.json and emits them. Generating rather than
 * transcribing matters because a DTO that changes on the server should break this build — not a
 * page in front of a visitor.
 */

export type WorkKind = 'Software' | 'Media' | 'Design';
export type AudienceLens = 'Recruiter' | 'Engineer' | 'Client';

export interface SocialLink { kind: string; label: string | null; url: string; }

export interface Contact {
  email: string;
  phone: string | null;
  bookingUrl: string | null;
  socials: SocialLink[];
}

export interface Skill {
  technologyId: string;
  technologyName: string | null;
  tier: 'Primary' | 'Secondary';
  level: string | null;
  note: string | null;
}

export interface ExperienceEntry {
  role: string; company: string; start: string; end: string | null;
  type: string; summary: string | null; highlights: string[]; companyUrl: string | null;
}

export interface EducationEntry {
  institution: string; program: string; start: string; end: string | null; description: string | null;
}

export interface CertificateEntry {
  title: string; issuer: string; issuedOn: string;
  credentialUrl: string | null; imageId: string | null;
}

export interface PortfolioSection {
  kind: string; order: number; isVisible: boolean; title: string | null; filter: string;
}

export interface PublicPortfolio {
  id: string;
  slug: string;
  fullName: string;
  headline: string | null;
  bio: string | null;
  location: string | null;
  avatarId: string | null;
  availability: string;
  availabilityNote: string | null;
  themeId: string | null;
  contact: Contact;
  sections: PortfolioSection[];
  showcase: string[];
  skills: Skill[];
  languages: { name: string; proficiency: string }[];
  certificates: CertificateEntry[];
  experience: ExperienceEntry[];
  education: EducationEntry[];
}

export interface WorkItemSummary {
  id: string; kind: WorkKind; title: string; summary: string; slug: string;
  coverImageId: string | null; state: string; publishedAt: string | null;
  start: string; end: string | null;
}

export interface Page<T> {
  items: T[]; totalCount: number; pageNumber: number; pageSize: number;
  totalPages: number; hasNext: boolean; hasPrevious: boolean;
}

/** Every failure carries a stable code; the message is ours to translate. */
export interface ApiProblem {
  status: number; title: string; detail: string | null; code: string; traceId?: string;
}
