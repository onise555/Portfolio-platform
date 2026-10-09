import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon, Brand } from 'design';
import { SiteStore } from '../../core/site/site';
import { SOCIAL_ICON, brandKey, socialName } from '../sections/labels';
import { LanguageSwitch } from './language-switch';
import { LocalTime } from './local-time';
import { TPipe } from '../copy-pipe';

/**
 * The footer: the page's closing word, on the same paper as the page, a hairline above it.
 *
 * Left: one closing line in the owner's words - the availability note, else the headline; never
 * a sentence written here - and under it the email, with a button that copies it. Right: the
 * social links as their real marks on 40px tiles, and where the owner is and what time it is
 * there. Then one small line: the copyright, the CV, the throughlines, how this site is built,
 * the owner's own pages that asked for the footer, and the languages. No columns of links, no
 * search, nothing for machines - the files crawlers read are linked from the document head.
 *
 * Every link keeps the reader's face and language. With the API down and nothing known, the
 * parts that need data are left out rather than drawn empty.
 */
@Component({
  selector: 'folio-footer',
  imports: [RouterLink, Icon, Brand, LanguageSwitch, LocalTime, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = site.portfolio();
    <div class="footer__inner">
      <div class="footer__top">
        <div class="footer__word">
          @if (closing(); as line) {
            <p class="footer__line">{{ line }}</p>
          }
          @if (p?.contact?.email; as email) {
            <div class="footer__mail">
              <a class="footer__email" [href]="'mailto:' + email">{{ email }}</a>
              <button type="button" class="footer__copy" (click)="copy(email)" [attr.aria-label]="copied() ? ('Email copied' | t) : ('Copy email' | t)">
                <folio-icon [name]="copied() ? 'check' : 'copy'" />
              </button>
              <span class="folio-visually-hidden" aria-live="polite">{{ copied() ? ('Email copied' | t) : '' }}</span>
            </div>
          }
        </div>

        <div class="footer__side">
          @if (p?.contact?.socials?.length) {
            <ul class="footer__socials" [attr.aria-label]="'Elsewhere' | t">
              @for (s of p!.contact.socials; track s.url) {
                <li>
                  <a class="footer__social" [href]="s.url" rel="me noopener" target="_blank" [attr.aria-label]="s.label || socialName(s.kind, s.url)" [attr.title]="s.label || socialName(s.kind, s.url)">
                    @if (brandKey(s.kind, s.url); as key) {
                      <folio-brand [icon]="key" [name]="socialName(s.kind, s.url)" />
                    } @else {
                      <span class="footer__tile"><folio-icon [name]="icon(s.kind)" /></span>
                    }
                  </a>
                </li>
              }
            </ul>
          }
          <folio-local-time class="footer__time" />
        </div>
      </div>

      <div class="footer__small">
        @if (site.ownerName(); as name) { <span class="footer__copyright">© {{ year }} {{ name }}</span> }
        <div class="footer__links">
          <a routerLink="/cv" [queryParams]="site.carried()">CV</a>
          <a routerLink="/threads" [queryParams]="site.carried()">Throughlines</a>
          <a routerLink="/architecture" [queryParams]="site.carried()">{{ 'How this site is built' | t }}</a>
          @for (page of site.linkedPages(); track page.id) {
            <a [routerLink]="['/', page.slug]" [queryParams]="site.carried()" [attr.lang]="page.language">{{ page.title }}</a>
          }
          <folio-language-switch class="footer__langs" [compact]="true" [small]="true" />
        </div>
      </div>
    </div>
  `,
  styles: `
    /* The sheet's footer (.ftb / .ft): on the panel ground under a hairline, 48 above and 24
       below (36 / 76 on a phone, where the assistant's button sits), 32 between its two rows. */
    :host { display: block; border-block-start: 1px solid var(--folio-border); background: var(--folio-ground); }

    .footer__inner {
      display: grid;
      gap: 32px;
      inline-size: 100%;
      max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter));
      margin-inline: auto;
      padding: 48px var(--folio-gutter) 24px;
    }

    .footer__top { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 40px; align-items: end; }

    /* The closing word, in the owner's words: 26px, 24 characters. */
    .footer__word { display: grid; justify-items: start; min-inline-size: 0; }
    .footer__line { margin: 0; max-inline-size: 24ch; font-size: 1.625rem; font-weight: 500; line-height: 1.2; letter-spacing: -0.025em; color: var(--folio-text-title); text-wrap: balance; }

    /* The email as a control: 44 high, a hairline, the surface, the copy mark inside it. */
    .footer__mail {
      display: inline-flex; align-items: center; gap: 2px; margin-block-start: 18px; block-size: 44px; max-inline-size: 100%;
      padding: 0 4px 0 16px; border: 1px solid var(--folio-border); border-radius: 10px; background: var(--folio-surface);
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .footer__mail:hover { border-color: var(--folio-control); }
    .footer__email { min-inline-size: 0; color: var(--folio-text-title); font-size: 0.96875rem; font-weight: 500; line-height: 1.2; text-decoration: none; overflow-wrap: anywhere; }
    .footer__email:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 4px; border-radius: 4px; }
    .footer__copy { display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px; padding: 0; border: 0; border-radius: 8px; background: transparent; color: var(--folio-text-muted); cursor: pointer; transition: background-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease); }
    .footer__copy folio-icon { inline-size: 16px; block-size: 16px; vertical-align: 0; }
    .footer__copy:hover { background: var(--folio-raised); color: var(--folio-text-title); }
    .footer__copy:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }

    .footer__side { display: grid; gap: 14px; justify-items: end; }
    .footer__socials { display: flex; flex-wrap: wrap; gap: 8px; margin: 0; padding: 0; list-style: none; --brand-size: 40px; }
    .footer__social { display: block; border-radius: 10px; transition: scale 120ms var(--folio-ease); }
    .footer__social:active { scale: 0.94; }
    .footer__social folio-brand, .footer__social .footer__tile { transition: background-color var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease); }
    .footer__social:hover folio-brand, .footer__social:hover .footer__tile, .footer__social:active folio-brand, .footer__social:active .footer__tile { border-color: var(--folio-control); background: var(--folio-raised); }
    .footer__social:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .footer__tile { display: grid; place-items: center; inline-size: 40px; block-size: 40px; border: 1px solid var(--folio-edge); border-radius: 10px; background: var(--folio-surface); color: var(--folio-text-title); }
    .footer__tile folio-icon { inline-size: 22px; block-size: 22px; vertical-align: 0; }
    .footer__time { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }

    /* The small line: 13.5px in the faint ink; its right end kept clear for the assistant's pill. */
    .footer__small {
      display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px 16px;
      padding: 20px 184px 0 0; border-block-start: 1px solid var(--folio-border);
      font-size: 0.84375rem; color: var(--folio-text-faint);
    }
    .footer__links { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 20px; }
    .footer__links a { display: inline-flex; align-items: center; min-block-size: 24px; color: inherit; font-weight: 400; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .footer__links a:hover { color: var(--folio-text-title); }
    .footer__links a:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 4px; }

    @media (max-width: 600px) {
      .footer__inner { gap: 24px; padding-block: 36px 76px; }
      .footer__top { grid-template-columns: minmax(0, 1fr); gap: 20px; }
      .footer__line { font-size: 1.3125rem; }
      .footer__side { justify-items: start; }
      .footer__small { padding-inline-end: 0; }
    }
  `
})
export class Footer {
  readonly site = inject(SiteStore);
  readonly year = new Date().getFullYear();
  readonly copied = signal(false);
  private copiedTimer: ReturnType<typeof setTimeout> | undefined;

  brandKey = brandKey;
  socialName = socialName;

  /** The closing line: the owner's availability note, else their headline. Nothing written here. */
  readonly closing = computed(() => {
    const p = this.site.portfolio();
    return p?.availabilityNote?.trim() || p?.headline?.trim() || null;
  });

  icon(kind: string) {
    return SOCIAL_ICON[kind] ?? 'link';
  }

  async copy(email: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(email);
      this.copied.set(true);
      clearTimeout(this.copiedTimer);
      this.copiedTimer = setTimeout(() => this.copied.set(false), 2000);
    } catch {
      // No clipboard (an insecure origin, a refused permission): the address is on screen to select.
    }
  }
}
