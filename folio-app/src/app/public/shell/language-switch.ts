import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LANGUAGE_PARAM, SiteStore } from '../../core/site/site';

/**
 * The languages the portfolio is written in, as links: the owner's own at the plain address and
 * each translation at `?lang=`. Each name is written in its own language and marked as such, so
 * a screen reader says "ქართული" in Georgian and a Georgian reader recognises it without
 * knowing English. Absent when there is one language - a switch with one position is not one.
 *
 * A link rather than a select, for the same reason the faces are links: the choice is an
 * address, the back button undoes it, and the server renders the page already in it.
 */
@Component({
  selector: 'folio-language-switch',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (options().length > 1) {
      <nav class="langs" aria-label="Language">
        @for (o of options(); track o.code) {
          <a class="langs__link"
             [routerLink]="[]"
             [queryParams]="o.query"
             queryParamsHandling="merge"
             [state]="{ language: true }"
             [attr.hreflang]="o.code"
             [attr.lang]="o.code"
             [attr.aria-current]="o.current ? 'true' : null"
             [class.langs__link--on]="o.current">{{ o.name }}</a>
        }
      </nav>
    }
  `,
  styles: `
    :host { display: contents; }
    .langs { display: flex; gap: var(--folio-space-1); font-size: var(--folio-step--1); }
    .langs__link {
      display: inline-flex; align-items: center; min-block-size: 44px; padding-inline: var(--folio-space-2);
      border-radius: var(--folio-radius-2); color: var(--folio-text-muted); text-decoration: none;
    }
    .langs__link:hover { color: var(--folio-text); }
    .langs__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .langs__link--on { color: var(--folio-text); font-weight: 600; }
  `
})
export class LanguageSwitch {
  private readonly site = inject(SiteStore);

  readonly options = computed(() => {
    const all = this.site.languages();
    const own = all[0];
    const current = this.site.served()?.toLowerCase() ?? own;
    return all.map(code => ({
      code,
      name: nativeName(code),
      current: code === current,
      query: { [LANGUAGE_PARAM]: code === own ? null : code }
    }));
  });
}

/**
 * The supported languages' own names, written down: a browser without the locale's data (and
 * not every build carries Georgian) would otherwise say "Georgian" on the client where the
 * server said "ქართული", and the switch would change under the reader as it hydrated.
 */
const OWN_NAMES: Record<string, string> = { en: 'English', ka: 'ქართული' };

/** "ka" as "ქართული", "en" as "English": the language's name in itself. */
export function nativeName(code: string): string {
  if (OWN_NAMES[code]) return OWN_NAMES[code];
  try {
    const name = new Intl.DisplayNames([code], { type: 'language' }).of(code);
    return name ? name.charAt(0).toLocaleUpperCase(code) + name.slice(1) : code;
  } catch {
    return code;
  }
}
