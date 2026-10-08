import { HttpErrorResponse } from '@angular/common/http';
import { copyLanguage } from '../../public/copy';

/**
 * A rate limiter's refusal in words a person can act on. The API answers 429 with a problem body
 * whose sentence is for a developer ("wait the number of seconds in Retry-After") and the wait
 * itself in the Retry-After header; this reads the header and says the wait, in the reader's
 * language on the public site and in English in the admin.
 */
export function retryAfterSeconds(error: HttpErrorResponse): number | null {
  const raw = error.headers?.get('Retry-After');
  const n = raw ? Number(raw) : NaN;
  return Number.isFinite(n) && n > 0 ? Math.ceil(n) : null;
}

export function waitSentence(seconds: number | null, language: string = 'en'): string {
  const ka = language === 'ka';
  if (!seconds) return ka ? 'ცოტა ხანში სცადეთ თავიდან.' : 'Try again in a moment.';
  if (seconds < 60) return ka ? `სცადეთ ${seconds} წამში.` : `Try again in ${seconds} second${seconds === 1 ? '' : 's'}.`;
  const m = Math.ceil(seconds / 60);
  return ka ? `სცადეთ ${m} წუთში.` : `Try again in ${m} minute${m === 1 ? '' : 's'}.`;
}

/** The public site's wording, in the language the visitor reads. */
export function tooManyForVisitor(error: HttpErrorResponse): { title: string; detail: string } {
  const lang = copyLanguage.current;
  return {
    title: lang === 'ka' ? 'ძალიან ბევრი მოთხოვნა ერთდროულად.' : 'Too many requests at once.',
    detail: waitSentence(retryAfterSeconds(error), lang)
  };
}

/** The admin's wording: sign-in, reset and the rest are refused for this connection for a while. */
export function tooManyForOwner(error: HttpErrorResponse): string {
  return `Too many tries from this connection. ${waitSentence(retryAfterSeconds(error))}`;
}
