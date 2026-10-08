/**
 * One place something is used, as the API's usage readers answer it (`UsageDto`): what kind of
 * thing holds it, which one, its title, and - for a file - the field that points at it.
 */
export interface UsageRef { kind: string; id: string; title: string; field?: string | null; }

const key = (kind: string) => kind.toLowerCase().replace(/[^a-z]/g, '');

/** Where in the admin a usage is edited, by the kind of thing the API says it is; null when there is no screen for it. */
export function usageLink(u: UsageRef): string[] | null {
  switch (key(u.kind)) {
    case 'work': case 'workitem': case 'piece': case 'facet': return ['/admin/work', u.id];
    case 'page': return ['/admin/pages', u.id];
    case 'thread': case 'throughline': return ['/admin/threads', u.id];
    case 'section': return ['/admin/site/sections'];
    case 'profession': case 'face': case 'portfolio': case 'skill': return ['/admin/profile'];
    case 'sharelink': return ['/admin/share-links', u.id];
    case 'experience': return ['/admin/history/experience'];
    case 'education': return ['/admin/history/education'];
    case 'certificate': return ['/admin/history/certificates'];
    case 'mediacollection': return ['/admin/media/collections'];
    case 'mediaasset': return ['/admin/media', u.id];
    case 'sitesettings': return ['/admin/site'];
    case 'technology': case 'tool': return ['/admin/taxonomy'];
    case 'user': return ['/admin/account'];
    default: return null;
  }
}

/** What a usage is, in a word the owner uses. */
export function usageKind(u: UsageRef): string {
  const words: Record<string, string> = {
    work: 'Piece', workitem: 'Piece', piece: 'Piece', facet: 'Piece', page: 'Page', thread: 'Throughline', throughline: 'Throughline',
    section: 'Section', profession: 'Face', face: 'Face', portfolio: 'Profile', skill: 'Skill', sharelink: 'Share link', experience: 'Experience',
    education: 'Education', certificate: 'Certificate', mediacollection: 'Collection', mediaasset: 'Video', sitesettings: 'Site',
    technology: 'Technology', tool: 'Tool', user: 'Account'
  };
  return words[key(u.kind)] ?? u.kind.replace(/([a-z])([A-Z])/g, '$1 $2');
}

/** Its title; a file the API could only name by its storage key reads as untitled instead. */
export function usageTitle(u: UsageRef): string {
  const t = (u.title ?? '').trim();
  if (!t || /^\d{4}\/\d{2}\/[0-9a-f]{16,}\.[a-z0-9]+$/i.test(t)) return 'A file without a title';
  return t;
}

/** Which part of it holds the file, as the owner would say it; empty when the API did not say. */
export function usageField(u: UsageRef): string {
  const f = (u.field ?? '').toLowerCase();
  const words: Record<string, string> = {
    coverimage: 'the cover', 'seo.ogimage': 'the share picture', blocks: 'the story', 'facets.film.video': 'the film',
    'facets.film.poster': 'the film’s poster', 'facets.game.trailer': 'the trailer', 'facets.game.systems': 'a system’s clip',
    'facets.gallery.items': 'the gallery', 'facets.boards.items': 'a board', 'facets.sequence.panels': 'a sequence panel',
    'facets.provenance.steps': 'the making-of', 'profile.avatar': 'the portrait', 'certificates.image': 'the certificate',
    'experience.logo': 'the logo', 'education.logo': 'the logo', items: 'the collection', favicon: 'the tab icon',
    defaultogimage: 'the default share picture', avatar: 'the account picture', mark: 'the mark', poster: 'the poster'
  };
  return words[f] ?? '';
}
