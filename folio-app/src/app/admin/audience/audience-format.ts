import { firstValueFrom } from 'rxjs';
import { ApiProblem, WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';

/**
 * Small readings shared by the audience screens: a country code as a name, a dwell time as
 * words, an expiry between the API's ISO string and the browser's local date-time input, and a
 * failure as one line. Kept apart so the three screens say these things the same way.
 */

let regions: Intl.DisplayNames | null | undefined;

/** "GE" -> "Georgia (GE)". The edge sends two letters or nothing; anything unknown stays as sent. */
export function countryName(code: string | null | undefined): string {
  if (!code) return '—';
  if (regions === undefined) {
    try { regions = new Intl.DisplayNames(['en'], { type: 'region' }); } catch { regions = null; }
  }
  try {
    const name = regions?.of(code.toUpperCase());
    return name && name !== code ? `${name} (${code})` : code;
  } catch {
    return code;
  }
}

/** Milliseconds as "42 s" or "3 min 5 s". */
export function dwell(ms: number | null | undefined): string {
  if (!ms || ms < 0) return '0 s';
  const s = Math.round(ms / 1000);
  if (s < 60) return `${s} s`;
  const m = Math.floor(s / 60);
  const r = s % 60;
  return r ? `${m} min ${r} s` : `${m} min`;
}

/** An ISO instant as the value a `datetime-local` input takes, in the browser's own zone. */
export function toLocalInput(iso: string | Date): string {
  const d = typeof iso === 'string' ? new Date(iso) : iso;
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/** The input's local value back to an ISO instant; null when it does not parse. */
export function fromLocalInput(value: string): string | null {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

/** `n` days from now, as a `datetime-local` value. */
export function daysFromNow(n: number): string {
  return toLocalInput(new Date(Date.now() + n * 86_400_000));
}

export function problemText(e: unknown): string {
  const p = e as Partial<ApiProblem>;
  return p?.detail || p?.title || 'That did not go through.';
}

/**
 * Every piece the owner has, drafts included - the API pages it, and a link may highlight or be
 * scoped to any of them. Stops at twenty pages, which is a thousand pieces.
 */
export async function allWork(api: AdminApi, portfolioId: string): Promise<WorkItemSummary[]> {
  const out: WorkItemSummary[] = [];
  for (let page = 1; page <= 20; page++) {
    const p = await firstValueFrom(api.work(portfolioId, page, 50));
    out.push(...p.items);
    if (!p.hasNext) break;
  }
  return out;
}

/**
 * A path the server answers for a public page (a share link's `/s/…`) as the address to send:
 * on the site's canonical host when Site settings name one, otherwise on the origin the admin
 * itself is served from. An address that is already absolute is kept.
 */
export function publicUrl(path: string, canonicalHost: string | null, origin: string): string {
  if (/^https?:\/\//i.test(path)) return path;
  const base = canonicalHost ? `${/^(localhost|127\.0\.0\.1)(:|$)/.test(canonicalHost) ? 'http' : 'https'}://${canonicalHost}` : origin;
  return new URL(path, base).href;
}
