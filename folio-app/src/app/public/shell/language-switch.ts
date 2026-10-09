import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LANGUAGE_PARAM, SiteStore } from '../../core/site/site';
import { TPipe } from '../copy-pipe';

/**
 * The languages the portfolio is written in, as links: the owner's own at the plain address and
 * each translation at `?lang=`. Each name is written in its own language and marked as such, so
 * a screen reader says "ქართული" in Georgian and a Georgian reader recognises it without
 * knowing English. Absent when there is one language - a switch with one position is not one.
 *
 * `compact` is the header's form: the codes, "EN · KA", in the small mono, the current one on
 * the raised ground. The footer and the phone menu use the names.
 *
 * A link rather than a select, for the same reason the faces are links: the choice is an
 * address, the back button undoes it, and the server renders the page already in it.
 */
@Component({
  selector: 'folio-language-switch',
  imports: [RouterLink, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.langs--compact]': 'compact()', '[class.langs--small]': 'small()' },
  template: `
    @if (options().length > 1) {
      <nav class="langs" [attr.aria-label]="'Language' | t">
        @for (o of options(); track o.code) {
          <a class="langs__link"
             [routerLink]="[]"
             [queryParams]="o.query"
             queryParamsHandling="merge"
             [state]="{ language: true }"
             [attr.hreflang]="o.code"
             [attr.lang]="o.code"
             [attr.aria-current]="o.current ? 'true' : null"
             [attr.aria-label]="compact() ? o.name : null"
             [class.langs__link--on]="o.current">{{ compact() ? o.code.toUpperCase() : o.name }}</a>
        }
      </nav>
    }
  `,
  styles: `
    :host { display: contents; }
    .langs { display: flex; gap: 2px; font-size: 0.9375rem; }
    .langs__link {
      display: inline-flex; align-items: center; min-block-size: 44px; padding-inline: 8px;
      border-radius: 8px; color: var(--folio-text-muted); font-weight: 500; text-decoration: none;
      transition: color var(--folio-duration-small) var(--folio-ease), background-color var(--folio-duration-small) var(--folio-ease);
    }
    .langs__link:hover { color: var(--folio-text-title); }
    .langs__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .langs__link--on { color: var(--folio-text-title); font-weight: 600; }

    /* The header's form: two codes in the mono, the current one on the raised ground. */
    :host(.langs--compact) .langs { gap: 2px; padding: 3px; border-radius: 10px; background: var(--folio-raised); }
    :host(.langs--compact) .langs__link {
      min-block-size: 30px; padding-inline: 9px; border-radius: 8px;
      font-family: var(--folio-font-mono); font-size: 0.75rem; font-weight: 500; letter-spacing: 0.04em;
    }
    :host(.langs--compact) .langs__link--on { background: var(--folio-surface); color: var(--folio-text-title); box-shadow: 0 1px 2px rgb(0 0 0 / 0.08); }
    :host(.langs--small) .langs { padding: 2px; }
    :host(.langs--small) .langs__link { min-block-size: 26px; }
  `
})
export class LanguageSwitch {
  private readonly site = inject(SiteStore);
  /** The header's small form: codes, not names. */
  readonly compact = input(false);
  /** The footer's form: the same two codes, smaller - the sheet's .langs--s. */
  readonly small = input(false);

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
