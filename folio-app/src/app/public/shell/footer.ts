import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon, Brand } from 'design';
import { SiteStore } from '../../core/site/site';
import { SOCIAL, SOCIAL_ICON, label, brandKey, socialName } from '../sections/labels';

/**
 * The footer - FRONTEND-DESIGN §3. The email as text, the socials as their kind's name, the
 * owner's pages in their order, and one quiet line, "For machines", for the files crawlers and
 * language models read: `llms.txt`, the whole corpus in `llms-full.txt`, and `sitemap.xml`. Each is at the site's own origin, where a
 * crawler looks for it; the reverse proxy hands them to the API (DEPLOYMENT.md §2). No sitemap
 * page, no newsletter. Every link keeps the reader's face and language. With the API down and no
 * name known, the person's column and the copyright line are left out rather than drawn empty.
 */
@Component({
  selector: 'folio-footer',
  imports: [RouterLink, Icon, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = site.portfolio();
    <div class="footer__inner">
      <div class="footer__col footer__col--lead">
        @if (site.ownerName(); as name) { <p class="footer__name">{{ name }}</p> }
        @if (p?.headline) {
          <p class="footer__headline">{{ p!.headline }}</p>
        }
        @if (p?.contact?.email; as email) {
          <a class="footer__email" [href]="'mailto:' + email">{{ email }}</a>
        }
        @if (p?.location) {
          <p class="footer__muted"><folio-icon name="pin" />{{ p!.location }}</p>
        }
      </div>

      <div class="footer__col">
        <p class="footer__label">Elsewhere</p>
        <ul class="footer__list" aria-label="Elsewhere">
          @for (s of p?.contact?.socials ?? []; track s.url) {
            <li>
              <a [href]="s.url" rel="me noopener">
                @if (brandKey(s.kind, s.url); as key) { <folio-brand [icon]="key" [name]="socialName(s.kind, s.url)" /> } @else { <folio-icon [name]="icon(s.kind)" /> }
                {{ s.label || socialName(s.kind, s.url) }}
              </a>
            </li>
          }
        </ul>
      </div>

      <div class="footer__col">
        <p class="footer__label">Pages</p>
        <ul class="footer__list" aria-label="Pages">
          <li><a routerLink="/work" [queryParams]="site.carried()">Work</a></li>
          <li><a routerLink="/about" [queryParams]="site.carried()">About</a></li>
          <li><a routerLink="/contact" [queryParams]="site.carried()">Contact</a></li>
          <li><a routerLink="/cv" [queryParams]="site.carried()">CV</a></li>
          <li><a routerLink="/threads" [queryParams]="site.carried()">Throughlines</a></li>
          <li><a routerLink="/architecture" [queryParams]="site.carried()">How this site is built</a></li>
          @for (page of site.linkedPages(); track page.id) {
            <li><a [routerLink]="['/', page.slug]" [queryParams]="site.carried()" [attr.lang]="page.language">{{ page.title }}</a></li>
          }
        </ul>
      </div>
    </div>

    <div class="footer__colophon">
      @if (site.ownerName(); as name) { <p class="footer__copy">© {{ year }} {{ name }}</p> }
      <p class="footer__files">
        <span>For machines:</span>
        @for (f of machineFiles; track f) { <a [href]="'/' + f">{{ f }}</a> }
      </p>
    </div>
  `,
  styles: `
    :host {
      display: block;
      border-block-start: 1px solid var(--folio-border);
      margin-block-start: var(--folio-space-5);
      padding-block: var(--folio-space-5) var(--folio-space-4);
      font-size: var(--folio-step--1);
    }

    .footer__inner, .footer__colophon {
      max-inline-size: var(--folio-page);
      margin-inline: auto;
      padding-inline: var(--folio-space-4);
    }

    .footer__inner {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: var(--folio-space-5);
    }

    /* The person takes half; the two lists share the rest, so the middle is never empty. */
    @media (min-width: 768px) { .footer__inner { grid-template-columns: minmax(0, 2fr) minmax(0, 1fr) minmax(0, 1fr); gap: var(--folio-space-6); } }

    .footer__col--lead { display: grid; gap: var(--folio-space-2); align-content: start; }
    .footer__name { font-family: var(--folio-font-display); font-weight: 600; font-size: var(--folio-step-1); margin: 0; line-height: 1.2; }
    .footer__headline { margin: 0; color: var(--folio-text-muted); max-inline-size: 36ch; }
    .footer__email {
      font-size: var(--folio-step-0);
      overflow-wrap: anywhere;
      margin-block-start: var(--folio-space-2);
      justify-self: start;
    }
    .footer__muted { display: inline-flex; align-items: center; gap: 0.4em; color: var(--folio-text-muted); margin: 0; }
    .footer__muted folio-icon { color: var(--folio-text-muted); }
    .footer__label { margin: 0 0 var(--folio-space-3); font-weight: 500; color: var(--folio-text); }
    .footer__list { display: grid; gap: var(--folio-space-2); padding: 0; margin: 0; list-style: none; font-size: var(--folio-step-0); }
    .footer__list a { text-decoration: none; color: var(--folio-text-muted); display: inline-flex; align-items: center; gap: 0.5em; --brand-size: 22px; }
    .footer__list folio-brand { font-size: 10px; }
    .footer__list a:hover { color: var(--folio-text); }

    .footer__colophon {
      display: flex;
      justify-content: space-between;
      gap: var(--folio-space-4);
      margin-block: var(--folio-space-5) 0;
      color: var(--folio-text-muted);
    }
    .footer__colophon { flex-wrap: wrap; align-items: center; }
    .footer__colophon p { margin: 0; }
    .footer__colophon a { color: inherit; }
    /* The files crawlers and language models read: one quiet line, named for whom it is. */
    .footer__files { display: flex; flex-wrap: wrap; align-items: center; gap: 0 var(--folio-space-3); font-size: var(--folio-step--1); }
    .footer__files a { display: inline-flex; align-items: center; min-block-size: 44px; }
    .footer__list a { min-block-size: 44px; }
  `
})
export class Footer {
  readonly site = inject(SiteStore);
  readonly year = new Date().getFullYear();
  readonly machineFiles = ['llms.txt', 'llms-full.txt', 'sitemap.xml'] as const;

  brandKey = brandKey;
  socialName = socialName;

  kind(kind: string): string {
    return label(SOCIAL, kind);
  }

  icon(kind: string) {
    return SOCIAL_ICON[kind] ?? 'link';
  }
}
