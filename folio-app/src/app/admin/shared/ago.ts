import { count } from './plural';

type When = string | number | Date;

const ms = (at: When): number => (at instanceof Date ? at.getTime() : typeof at === 'number' ? at : Date.parse(at));

/** "now", "12 min", "3 h", "4 d", else "12 Oct" - the age of a row, short enough for its column. */
export function agoShort(at: When, now = Date.now()): string {
  const s = Math.max(0, (now - ms(at)) / 1000);
  if (s < 60) return 'now';
  if (s < 3600) return `${Math.floor(s / 60)} min`;
  if (s < 86400) return `${Math.floor(s / 3600)} h`;
  if (s < 86400 * 30) return `${Math.floor(s / 86400)} d`;
  return new Date(ms(at)).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
}

/** "just now", "12 minutes ago", "yesterday", "3 days ago", "on 12 October" - the age in a sentence. */
export function agoWords(at: When, now = Date.now()): string {
  const s = Math.max(0, (now - ms(at)) / 1000);
  if (s < 60) return 'just now';
  if (s < 3600) return `${count(Math.floor(s / 60), 'minute')} ago`;
  if (s < 86400) return `${count(Math.floor(s / 3600), 'hour')} ago`;
  if (s < 86400 * 2) return 'yesterday';
  if (s < 86400 * 30) return `${Math.floor(s / 86400)} days ago`;
  return `on ${new Date(ms(at)).toLocaleDateString('en-GB', { day: 'numeric', month: 'long' })}`;
}

/**
 * "today", "yesterday", "3 days ago", "on 2 Sep" - by the calendar rather than the clock, for
 * things that happen once a day at most ("last used today").
 */
export function dayWords(at: When, now = Date.now()): string {
  const day = (t: number) => { const d = new Date(t); return Date.UTC(d.getFullYear(), d.getMonth(), d.getDate()) / 864e5; };
  const days = Math.max(0, day(now) - day(ms(at)));
  if (days === 0) return 'today';
  if (days === 1) return 'yesterday';
  if (days < 30) return `${days} days ago`;
  return `on ${new Date(ms(at)).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })}`;
}

/** "3 months ago", "a year ago" - for when something was last changed, which can be long ago. */
export function sinceWords(at: When, now = Date.now()): string {
  const days = Math.max(0, Math.floor((now - ms(at)) / 864e5));
  if (days === 0) return 'today';
  if (days === 1) return 'yesterday';
  if (days < 30) return `${days} days ago`;
  const months = Math.floor(days / 30.44);
  if (months < 12) return months === 1 ? 'a month ago' : `${months} months ago`;
  const years = Math.floor(days / 365.25);
  return years === 1 ? 'a year ago' : `${years} years ago`;
}
