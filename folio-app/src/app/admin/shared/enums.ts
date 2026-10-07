import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';

type EnumsDto = components['schemas']['EnumsDto'];

/**
 * Every enum the domain declares, read once from `/public/enums`, and the languages a
 * translation may be written in.
 *
 * Until the API listed them, every select in the admin carried its own copy of the values it
 * offered, and a value added to the domain reached the screen only when somebody remembered to
 * add it there too. Now a select asks here: `values('FeedbackKind', FEEDBACK_KINDS)` answers the
 * domain's list in its declaration order. The constant passed beside it is what the build knows,
 * kept for the type a value narrows to and shown only until the read has answered - a select
 * should not be empty for the first hundred milliseconds.
 */
@Injectable({ providedIn: 'root' })
export class AdminEnums {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');

  private readonly data = toSignal(
    this.http.get<EnumsDto>(`${this.origin}/api/v1/public/enums`).pipe(catchError(() => of(null))),
    { initialValue: null as EnumsDto | null }
  );

  /** Whether the domain's lists have arrived. */
  readonly loaded = computed(() => this.data() !== null);

  /** The values of a domain enum, in declaration order. */
  values<T extends string>(name: string, fallback: readonly T[]): readonly T[] {
    return (this.data()?.enums[name] as T[] | undefined) ?? fallback;
  }

  /** The languages a translation may be written in, the default first. */
  readonly languages = computed<readonly string[]>(() => {
    const d = this.data();
    if (!d) return ['en', 'ka'];
    return [d.defaultLanguage, ...d.languages.filter(l => l !== d.defaultLanguage)];
  });

  readonly defaultLanguage = computed(() => this.data()?.defaultLanguage ?? 'en');
}

/** What the build knows of the supported languages, for a browser without their locale data. */
const NAMES: Record<string, string> = { en: 'English', ka: 'Georgian (ქართული)' };

/** A language's name in English and in itself: "Georgian (ქართული)". */
export function languageName(code: string): string {
  if (NAMES[code]) return NAMES[code];
  try {
    const english = new Intl.DisplayNames(['en'], { type: 'language' }).of(code) ?? code;
    const own = new Intl.DisplayNames([code], { type: 'language' }).of(code) ?? code;
    return english === own ? english : `${english} (${own})`;
  } catch {
    return code;
  }
}
