import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon, Brand } from 'design';
import { SiteStore } from '../../core/site/site';
import { SearchState } from '../search/search';
import { AVAILABILITY, SOCIAL_ICON, label, brandKey, socialName } from '../sections/labels';
import { LanguageSwitch } from './language-switch';

/**
 * The footer: the page's closing word, set at night (a dark band - tokens.css) whatever the
 * page's theme, so the reading above stays on paper and the site still ends on black.
 *
 * Top to bottom: one closing line in the owner's words - the availability note, else the
 * headline; never a sentence written here - then the email as the call to action, in the accent
 * and large, with a button that copies it; the social links as their real logos on 36px tiles;
 * where the owner is and whether they are open to work. Then one small line: the copyright, how
 * this site is built, the CV and the throughlines, the owner's own pages that asked for the
 * footer, search, the languages, and a quiet "For machines" that opens onto the files crawlers
 * and language models read (`llms.txt`, `llms-full.txt`, `sitemap.xml`, at the site's own origin,
 * where the proxy hands them to the API). No columns of links.
 *
 * Every link keeps the reader's face and language. With the API down and nothing known, the
 * parts that need data are left out rather than drawn empty.
 */
@Component({
  selector: 'folio-footer',
  imports: [RouterLink, Icon, Brand, LanguageSwitch],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'folio-band-dark' },
  template: `
    @let p = site.portfolio();
    <div class="footer__inner">
      @if (closing(); as line) {
        <p class="footer__line">{{ line }}</p>
      }

      @if (p?.contact?.email; as email) {
        <div class="footer__mail">
          <a class="footer__email" [href]="'mailto:' + email">{{ email }}</a>
          <button type="button" class="folio-button folio-button--ghost folio-button--icon footer__copy" (click)="copy(email)" [attr.aria-label]="copied() ? 'Email copied' : 'Copy email'">
            <folio-icon [name]="copied() ? 'check' : 'copy'" />
          </button>
          <span class="folio-visually-hidden" aria-live="polite">{{ copied() ? 'Email copied' : '' }}</span>
        </div>
      }

      @if (p?.contact?.socials?.length || p?.location || availability()) {
        <div class="footer__where">
          @if (p?.contact?.socials?.length) {
            <ul class="footer__socials" aria-label="Elsewhere">
              @for (s of p!.contact.socials; track s.url) {
                <li>
                  <a class="footer__social" [href]="s.url" rel="me noopener" [attr.aria-label]="s.label || socialName(s.kind, s.url)" [attr.title]="s.label || socialName(s.kind, s.url)">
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
          @if (p?.location || availability()) {
            <p class="footer__place">
              @if (p?.location) { <span>{{ p!.location }}</span> }
              @if (availability(); as a) {
                <span class="footer__availability" [class.footer__availability--open]="p?.availability !== 'Unavailable'">{{ a }}</span>
              }
            </p>
          }
        </div>
      }

      <div class="footer__small">
        @if (site.ownerName(); as name) { <span>© {{ year }} {{ name }}</span> }
        <a routerLink="/architecture" [queryParams]="site.carried()">How this site is built</a>
        <a routerLink="/cv" [queryParams]="site.carried()">CV</a>
        <a routerLink="/threads" [queryParams]="site.carried()">Throughlines</a>
        @for (page of site.linkedPages(); track page.id) {
          <a [routerLink]="['/', page.slug]" [queryParams]="site.carried()" [attr.lang]="page.language">{{ page.title }}</a>
        }
        <button type="button" class="footer__search" (click)="search.open.set(true)" aria-haspopup="dialog" aria-keyshortcuts="Control+K Meta+K">Search</button>
        <folio-language-switch />
        <details class="footer__machines">
          <summary>For machines</summary>
          <span class="footer__files">
            @for (f of machineFiles; track f) { <a [href]="'/' + f">{{ f }}</a> }
          </span>
        </details>
      </div>
    </div>
  `,
  styles: `
    :host {
      display: block;
      margin-block-start: var(--folio-section);
      padding-block: var(--folio-section) var(--folio-space-5);
    }

    .footer__inner {
      display: grid;
      gap: var(--folio-space-4);
      inline-size: 100%;
      max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter));
      margin-inline: auto;
      padding-inline: var(--folio-gutter);
    }

    /* The closing word, at a section title's size, in the owner's words. */
    .footer__line {
      margin: 0;
      max-inline-size: 28ch;
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-3);
      font-weight: 600;
      line-height: 1.2;
      letter-spacing: -0.015em;
      color: var(--folio-text-title);
      text-wrap: balance;
    }

    .footer__mail { display: flex; align-items: center; gap: var(--folio-space-2); flex-wrap: wrap; min-inline-size: 0; }
    .footer__email {
      min-inline-size: 0;
      color: var(--folio-accent);
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-2);
      font-weight: 500;
      letter-spacing: -0.01em;
      line-height: 1.2;
      text-decoration: none;
      overflow-wrap: anywhere;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .footer__email:hover { color: var(--folio-text-title); }
    .footer__email:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 4px; border-radius: var(--folio-radius-1); }
    .footer__copy { color: var(--folio-text-muted); }

    .footer__where {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: var(--folio-space-3) var(--folio-space-4);
      margin-block-start: var(--folio-space-3);
    }
    .footer__socials { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); margin: 0; padding: 0; list-style: none; --brand-size: 36px; }
    .footer__social { display: grid; place-items: center; min-inline-size: 44px; min-block-size: 44px; border-radius: var(--folio-radius-tile); }
    .footer__social:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 0; }
    .footer__social folio-brand, .footer__tile { transition: border-color var(--folio-duration-small) var(--folio-ease); }
    .footer__social:hover folio-brand, .footer__social:hover .footer__tile { border-color: var(--folio-control); }
    .footer__tile {
      display: grid;
      place-items: center;
      inline-size: 36px;
      block-size: 36px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-tile);
      background: var(--folio-raised);
      color: var(--folio-text);
    }
    .footer__tile folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; }

    .footer__place { display: flex; flex-wrap: wrap; align-items: center; gap: 0 8px; margin: 0; font-size: 0.875rem; color: var(--folio-text-muted); }
    .footer__place > * + *::before { content: '·'; margin-inline-end: 8px; color: var(--folio-text-faint); }
    /* Open to work: the one warm dot on the page's last line. */
    .footer__availability--open { display: inline-flex; align-items: center; }
    .footer__place > .footer__availability--open::before { order: -2; }
    .footer__availability--open::after {
      content: '';
      order: -1;
      inline-size: 6px;
      block-size: 6px;
      margin-inline-end: 8px;
      border-radius: 50%;
      background: var(--folio-horizon-glow);
    }

    /* The one small line. */
    .footer__small {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0 var(--folio-space-4);
      margin-block-start: var(--folio-space-5);
      padding-block-start: var(--folio-space-3);
      border-block-start: 1px solid var(--folio-border);
      font-size: 0.8125rem;
      color: var(--folio-text-faint);
    }
    .footer__small a, .footer__search, .footer__machines summary {
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      padding: 0;
      border: 0;
      background: none;
      color: var(--folio-text-muted);
      font: inherit;
      font-size: 0.8125rem;
      text-decoration: none;
      cursor: pointer;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .footer__small a:hover, .footer__search:hover, .footer__machines summary:hover { color: var(--folio-text-title); }
    .footer__small a:focus-visible, .footer__search:focus-visible, .footer__machines summary:focus-visible {
      outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1);
    }
    .footer__small folio-language-switch { font-size: 0.8125rem; }

    .footer__machines { display: inline-flex; align-items: center; gap: var(--folio-space-3); }
    .footer__machines summary { list-style: none; }
    .footer__machines summary::-webkit-details-marker { display: none; }
    .footer__machines[open] { display: inline-flex; }
    .footer__files { display: inline-flex; flex-wrap: wrap; gap: 0 var(--folio-space-3); font-family: var(--folio-font-mono); }
    .footer__files a { font-family: var(--folio-font-mono); font-size: 0.75rem; }
  `
})
export class Footer {
  readonly site = inject(SiteStore);
  readonly search = inject(SearchState);
  readonly year = new Date().getFullYear();
  readonly machineFiles = ['llms.txt', 'llms-full.txt', 'sitemap.xml'] as const;
  readonly copied = signal(false);
  private copiedTimer: ReturnType<typeof setTimeout> | undefined;

  brandKey = brandKey;
  socialName = socialName;

  /** The closing line: the owner's availability note, else their headline. Nothing written here. */
  readonly closing = computed(() => {
    const p = this.site.portfolio();
    return p?.availabilityNote?.trim() || p?.headline?.trim() || null;
  });

  readonly availability = computed(() => {
    const a = this.site.portfolio()?.availability;
    return a ? label(AVAILABILITY, a) : null;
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
