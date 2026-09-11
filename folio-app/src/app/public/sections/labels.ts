import { AudienceLens, SectionKind } from '../../core/api/models';

/**
 * The words for the contract's enumerations, in one place.
 *
 * The API sends `OpenToBoth` and `FullTime`; a page says "Open to work and freelance" and
 * "Full-time". Kept as tables rather than pipes so the translation files, when they come, key
 * off the same strings the server sends and nothing else.
 */

export const SECTION_TITLES: Record<SectionKind, string> = {
  About: 'About',
  Skills: 'Skills',
  Work: 'Selected work',
  Experience: 'Experience',
  Education: 'Education',
  Testimonials: 'What people say',
  Contact: 'Contact',
  Languages: 'Languages',
  Certificates: 'Certificates',
  Awards: 'Awards'
};

/** The work section's heading changes with the lens - FRONTEND-DESIGN §7. */
export const WORK_HEADINGS: Record<AudienceLens, string> = {
  Recruiter: 'Selected work',
  Engineer: 'How it was built',
  Client: 'What it looked like'
};

export const AVAILABILITY: Record<string, string> = {
  OpenToWork: 'Open to work',
  OpenToFreelance: 'Open to freelance',
  OpenToBoth: 'Open to work and freelance',
  Unavailable: 'Not available at the moment'
};

export const EMPLOYMENT: Record<string, string> = {
  FullTime: 'Full-time',
  PartTime: 'Part-time',
  Freelance: 'Freelance',
  Contract: 'Contract',
  Internship: 'Internship',
  SelfEmployed: 'Self-employed'
};

export const PROFICIENCY: Record<string, string> = {
  Basic: 'Basic',
  Conversational: 'Conversational',
  Professional: 'Professional',
  Fluent: 'Fluent',
  Native: 'Native'
};

export const SKILL_LEVEL: Record<string, string> = {
  Learning: 'Learning',
  Familiar: 'Familiar',
  Proficient: 'Proficient',
  Advanced: 'Advanced',
  Expert: 'Expert'
};

export const SKILL_TIER: Record<string, string> = {
  Primary: 'Core',
  Secondary: 'Also'
};

export const FACET: Record<string, string> = {
  Code: 'Code',
  Game: 'Game',
  Film: 'Film',
  Sequence: 'Storyboard',
  Gallery: 'Gallery',
  Design: 'Design',
  Provenance: 'Provenance'
};

export const SOCIAL: Record<string, string> = {
  GitHub: 'GitHub',
  LinkedIn: 'LinkedIn',
  Upwork: 'Upwork',
  Behance: 'Behance',
  YouTube: 'YouTube',
  Telegram: 'Telegram',
  X: 'X',
  Website: 'Website',
  Other: 'Link'
};

export function label(table: Record<string, string>, key: string | null | undefined): string {
  if (!key) return '';
  return table[key] ?? key;
}

/** "2023 – 2025", "2024 – now", or "2024" when the end is the start. */
export function period(start: string | null | undefined, end: string | null | undefined): string {
  const from = start ? start.slice(0, 4) : '';
  const to = end ? end.slice(0, 4) : 'now';
  if (!from) return '';
  return from === to ? from : `${from} – ${to}`;
}

/** Paragraphs from plain text with blank lines between them. */
export function paragraphs(text: string | null | undefined): string[] {
  return (text ?? '')
    .split(/\n\s*\n/)
    .map(p => p.trim())
    .filter(p => p.length > 0);
}
