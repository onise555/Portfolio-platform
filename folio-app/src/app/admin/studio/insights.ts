/**
 * How a copilot insight is said and where it leads, shared by the Overview and the Copilot.
 *
 * The API names each insight with a short code and a path: an admin path for something to do
 * here (`/admin/visits?day=…`, `/admin/feedback`), or a page of the public site. An admin path
 * becomes an in-app link with a label that says what it opens; a public page opens in a new tab,
 * because it is the site as a visitor sees it.
 */

const KINDS: Record<string, string> = {
  quiet: 'Quiet',
  anomaly: 'Jump in visits',
  conversion: 'Read, not acted on',
  queue: 'Waiting for you'
};

/** "anomaly" reads as "Jump in visits"; an unknown code is shown capitalised, never raw. */
export function insightKind(kind: string): string {
  return KINDS[kind] ?? (kind ? kind.charAt(0).toUpperCase() + kind.slice(1) : '');
}

export interface InsightLink {
  inApp: boolean;
  path: string;
  query: Record<string, string> | null;
  label: string;
}

export function insightLink(path: string | null | undefined): InsightLink | null {
  if (!path) return null;
  let url: URL;
  try { url = new URL(path, 'http://folio.invalid'); } catch { return null; }
  if (!url.pathname.startsWith('/admin')) {
    return { inApp: false, path, query: null, label: 'Open the page' };
  }
  const query = Object.fromEntries(url.searchParams.entries());
  const label = url.pathname.startsWith('/admin/visits') ? (query['day'] ? 'See that day' : 'See the visits')
    : url.pathname.startsWith('/admin/share-links') ? 'Open share links'
    : url.pathname.startsWith('/admin/feedback') ? 'Open the queue'
    : 'Open';
  if (url.pathname === '/admin/feedback' && !query['status']) query['status'] = 'Pending';
  return { inApp: true, path: url.pathname, query: Object.keys(query).length ? query : null, label };
}
