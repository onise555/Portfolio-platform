import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon } from 'design';
import { MediaRef, SectionKind } from '../../core/api/models';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Media } from '../media/media';
import {
  AVAILABILITY, EMPLOYMENT, PROFICIENCY, SECTION_TITLES, SKILL_LEVEL, brandKey, label, paragraphs, period, socialName
} from '../sections/labels';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';

type Kind = Exclude<SectionKind, 'Work' | 'About'>;

/** The profile's natural order, which places a part the owner never made a section for. */
const ORDER: readonly SectionKind[] = ['Experience', 'Education', 'Certificates', 'Awards', 'Skills', 'Languages', 'Testimonials', 'Contact'];
function rank(kind: string): number {
  const i = ORDER.indexOf(kind as SectionKind);
  return i < 0 ? -1 : i;
}

/** A date as "Mar 2024". */
function month(iso: string | null | undefined): string {
  if (!iso) return '';
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? iso : d.toLocaleDateString('en', { month: 'short', year: 'numeric' });
}

/**
 * About - the whole person, in full, on one page. Left, from 960px, a sticky column: the same
 * portrait card as Home and the facts (where, since when, what now, whether free). Right: the bio
 * as a lead, then the sections in the owner's order - and, after them, every part the owner
 * filled in but never made a section for. Experience, education, certificates and awards are
 * rows on a timeline: the dates in the mono at the left, a 40px mark, the words. Skills are
 * tiles in their brand colours in two groups, Core and Also, each with its level and the pieces
 * that prove it. Languages are chips. References are cards, three to a row. Contact closes.
 *
 * Every row carries the face's filter: the reader on the film face sees the film's history.
 */
@Component({
  selector: 'folio-about',
  imports: [RouterLink, Icon, Brand, Media, PageState, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <header class="head folio-container">
        <h1 class="head__title">About</h1>
        <a class="folio-button folio-button--small" routerLink="/cv" [queryParams]="site.carried()">{{ 'Print CV' | t }} <folio-icon name="print" /></a>
      </header>

      <div class="about folio-container">
        <aside class="side">
          <div class="pcard" [style.view-transition-name]="'portrait'">
            <div class="pcard__img">
              @if (portrait(); as a) {
                <folio-media [ref]="a" sizes="(min-width: 960px) 320px, 64vw" [priority]="true" />
              } @else {
                <span class="pcard__initials" aria-hidden="true">{{ initials(p.fullName) }}</span>
              }
            </div>
          </div>
          <dl class="facts">
            @if (p.location) { <div class="facts__where"><dt>{{ 'Based in' | t }}</dt><dd>{{ p.location }}</dd></div> }
            @if (since(); as y) { <div class="facts__since"><dt>{{ 'Working since' | t }}</dt><dd>{{ y }}</dd></div> }
            @if (now(); as n) { <div class="facts__now"><dt>{{ 'Now' | t }}</dt><dd>{{ n }}</dd></div> }
            @if (free(); as f) { <div class="facts__state"><dt>{{ 'Status' | t }}</dt><dd class="facts__status" [class.facts__status--closed]="!open()"><i class="dot" aria-hidden="true"></i>{{ f }}</dd></div> }
          </dl>
        </aside>

        <div class="main">
          @if (bio().length) {
            <div class="bio">
              @for (para of bio(); track $index) { <p>{{ para }}</p> }
            </div>
          }

          @for (s of sections(); track s.kind) {
            <section class="sec" [id]="s.id" [attr.aria-labelledby]="s.id + '-title'">
              <h2 class="sec__title" [id]="s.id + '-title'">{{ s.title }}</h2>

              @switch (s.kind) {
                @case ('Experience') {
                  <ol class="tl">
                    @for (e of experience(); track $index) {
                      <li class="tl__row">
                        <span class="tl__date">{{ period(e.start, e.end) }}</span>
                        @if (e.logo) { <span class="tile tile--img"><folio-media [ref]="e.logo" sizes="40px" /></span> } @else { <span class="tile" aria-hidden="true">{{ letter(e.company) }}</span> }
                        <div class="tl__body">
                          <b>{{ e.role }}</b>
                          <span class="tl__co">
                            @if (e.companyUrl) { <a [href]="e.companyUrl" rel="noopener" target="_blank">{{ e.company }}</a> } @else { {{ e.company }} }
                            @if (e.kind) { <span>{{ e.kind }}</span> }
                          </span>
                          @if (e.summary) { <p>{{ e.summary }}</p> }
                          @if (e.highlights.length) {
                            <ul class="tl__points">@for (h of e.highlights; track $index) { <li>{{ h }}</li> }</ul>
                          }
                        </div>
                      </li>
                    }
                  </ol>
                }
                @case ('Education') {
                  <ol class="tl">
                    @for (e of education(); track $index) {
                      <li class="tl__row">
                        <span class="tl__date">{{ period(e.start, e.end) }}</span>
                        @if (e.logo) { <span class="tile tile--img"><folio-media [ref]="e.logo" sizes="40px" /></span> } @else { <span class="tile" aria-hidden="true">{{ letter(e.institution) }}</span> }
                        <div class="tl__body"><b>{{ e.program }}</b><span class="tl__co">{{ e.institution }}</span>@if (e.description) { <p>{{ e.description }}</p> }</div>
                      </li>
                    }
                  </ol>
                }
                @case ('Certificates') {
                  <ol class="tl">
                    @for (c of certificates(); track $index) {
                      <li class="tl__row">
                        <span class="tl__date">{{ month(c.issuedOn) }}</span>
                        @if (c.image) { <span class="tile tile--img"><folio-media [ref]="c.image" sizes="40px" /></span> } @else { <span class="tile" aria-hidden="true">{{ letter(c.issuer) }}</span> }
                        <div class="tl__body">
                          <b>@if (c.credentialUrl) { <a [href]="c.credentialUrl" rel="noopener" target="_blank">{{ c.title }} <folio-icon class="ext" name="external" /></a> } @else { {{ c.title }} }</b>
                          <span class="tl__co">{{ c.issuer }}</span>
                        </div>
                      </li>
                    }
                  </ol>
                }
                @case ('Awards') {
                  <ol class="tl">
                    @for (a of site.awards(); track $index) {
                      <li class="tl__row">
                        <span class="tl__date">{{ month(a.receivedOn) }}</span>
                        <span class="tile tile--icon" aria-hidden="true"><folio-icon name="award" /></span>
                        <div class="tl__body">
                          <b>@if (a.url) { <a [href]="a.url" rel="noopener" target="_blank">{{ a.title }} <folio-icon class="ext" name="external" /></a> } @else { {{ a.title }} }</b>
                          <span class="tl__co">{{ a.issuer }}@if (a.workTitle) { <span>{{ 'for' | t }} <a [routerLink]="['/work', a.workSlug]" [queryParams]="site.carried()">{{ a.workTitle }}</a></span> }</span>
                          @if (a.note) { <p>{{ a.note }}</p> }
                        </div>
                      </li>
                    }
                  </ol>
                }
                @case ('Skills') {
                  <div class="skills">
                    @for (g of skillGroups(); track g.label) {
                      <div class="skills__group">
                        <span class="meta">{{ g.label }}</span>
                        <ul class="skills__grid">
                          @for (s of g.items; track s.id) {
                            <li class="skill">
                              <folio-brand [icon]="s.icon" [mark]="s.mark" [name]="s.name" />
                              <span class="skill__words">
                                <b>{{ s.name }}</b>
                                <span class="meta">{{ s.level }}@if (s.proof.length) { · @for (w of s.proof; track w.slug; let last = $last) {<a [routerLink]="['/work', w.slug]" [queryParams]="site.carried()">{{ w.title }}</a>@if (!last) {, }} }</span>
                              </span>
                            </li>
                          }
                        </ul>
                      </div>
                    }
                  </div>
                }
                @case ('Languages') {
                  <ul class="langs">
                    @for (l of p.languages; track l.name) { <li><b>{{ l.name }}</b><span class="meta">{{ proficiency(l.proficiency) }}</span></li> }
                  </ul>
                }
                @case ('Testimonials') {
                  <div class="refs">
                    @for (r of site.testimonials(); track r.id) {
                      <figure class="ref">
                        <blockquote><p>{{ r.body }}</p></blockquote>
                        <figcaption class="who">
                          <span class="who__avatar" aria-hidden="true">{{ initials(r.authorName) }}</span>
                          <span class="who__name"><b>{{ r.authorName }}</b><span>{{ r.authorContext }}@if (about(r.workItemId); as w) { · {{ 'about' | t }} <a [routerLink]="['/work', w.slug]" [queryParams]="site.carried()">{{ w.title }}</a> }</span></span>
                        </figcaption>
                      </figure>
                    }
                  </div>
                  <a class="folio-link" routerLink="/contact" [queryParams]="site.carried()">{{ 'Leave a reference' | t }} <folio-icon name="arrow" /></a>
                }
                @case ('Contact') {
                  <div class="contact">
                    @if (p.contact.email; as email) { <a class="contact__mail" [href]="'mailto:' + email">{{ email }}</a> }
                    @if (socials().length) {
                      <ul class="contact__social" [attr.aria-label]="'Elsewhere' | t">
                        @for (s of socials(); track s.url) {
                          <li><a class="contact__tile" [href]="s.url" rel="me noopener" target="_blank" [attr.aria-label]="s.name" [attr.title]="s.name">
                            @if (s.brand) { <folio-brand [icon]="s.brand" [name]="s.name" /> } @else { <span class="tile tile--icon"><folio-icon name="external" /></span> }
                          </a></li>
                        }
                      </ul>
                    }
                    <a class="folio-button folio-button--primary" routerLink="/contact" [queryParams]="site.carried()">{{ 'Get in touch' | t }} <folio-icon name="arrow" /></a>
                  </div>
                }
              }
            </section>
          }
        </div>
      </div>
    } @else {
      <div class="folio-container"><folio-page-state [problem]="site.problem()" loading="Loading the profile…" unreadable="The profile could not be read just now." shape="profile" /></div>
    }
  `,
  styles: `
    :host { display: block; padding-block-end: 24px; }

    .head { display: flex; align-items: center; justify-content: space-between; gap: 16px; padding-block: 12px 20px; }
    @media (min-width: 960px) { .head { padding-block: 32px 24px; } }
    .head__title { margin: 0; font-size: clamp(2rem, 1.5rem + 1.6vw, 2.75rem); font-weight: 600; letter-spacing: -0.035em; line-height: 1.05; color: var(--folio-text-title); }

    .about { display: grid; gap: 24px; align-items: start; }
    @media (min-width: 960px) { .about { grid-template-columns: 320px minmax(0, 1fr); gap: 56px; } }

    /* ---- the side: the portrait card and the facts card ------------------------------------- */
    .side { display: grid; gap: 16px; align-items: start; }
    /* A phone: one identity card - the portrait beside what you do now and whether you are open,
       where and since when under them in two equal halves (the second column is whatever makes
       portrait + it half the card). Equal edges, one border, nothing taller than its partner. */
    @media (max-width: 599.98px) {
      .side {
        grid-template-columns: 104px minmax(0, calc(50% - 125px)) minmax(0, 1fr);
        grid-template-areas: 'pic now now' 'pic state state' 'where where since';
        gap: 10px 14px; padding: 14px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface);
      }
    }
    @media (min-width: 960px) { .side { position: sticky; inset-block-start: calc(var(--folio-header-height) + 24px); } }
    .pcard { inline-size: 100%; max-inline-size: 320px; padding: 8px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); box-shadow: var(--folio-shadow-card); }
    @media (max-width: 599.98px) { .pcard { grid-area: pic; padding: 0; border: 0; border-radius: 0; background: none; box-shadow: none; } .pcard__img { border-radius: 10px; } }
    .pcard__img { position: relative; display: grid; aspect-ratio: 4 / 5; overflow: hidden; border-radius: 8px; background: var(--folio-raised); }
    .pcard__img::after { content: ''; position: absolute; inset: 0; border-radius: inherit; box-shadow: inset 0 0 0 1px rgb(10 10 10 / 0.08); pointer-events: none; }
    :host-context([data-theme='dark']) .pcard__img::after { box-shadow: inset 0 0 0 1px rgb(255 255 255 / 0.06); }
    .pcard__img folio-media { inline-size: 100%; block-size: 100%; }
    .pcard__img ::ng-deep img { inline-size: 100%; block-size: 100%; object-fit: cover; }
    .pcard__initials { place-self: center; font-size: 3rem; font-weight: 600; color: var(--folio-text-faint); }
    /* The facts card: label and value, one row each. */
    .facts { display: grid; gap: 10px; margin: 0; padding: 16px 18px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface); min-inline-size: 0; }
    @media (min-width: 600px) { .facts { padding: 20px 22px; } }
    .facts div { display: grid; grid-template-columns: minmax(0, 6.5rem) minmax(0, 1fr); gap: 10px; font-size: 0.9375rem; }
    @media (max-width: 599.98px) {
      .facts { display: contents; }
      .facts div { grid-template-columns: minmax(0, 1fr); gap: 2px; font-size: 0.875rem; }
      .facts__now { grid-area: now; } .facts__state { grid-area: state; }
      .facts__where { grid-area: where; padding-top: 6px; }
      .facts__since { grid-area: since; padding-top: 6px; }
      /* One hairline across the card above where and since, unbroken by the column gap. */
      .side::after { content: ''; grid-area: 3 / 1 / 4 / -1; border-top: 1px solid var(--folio-border); margin-top: -5px; pointer-events: none; }
    }
    /* The third level of the sheet's hierarchy: mono meta, the same as the case study's facts. */
    .facts dt { font-family: var(--folio-font-mono); font-size: 0.75rem; line-height: 1.5; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .facts dd { margin: 0; color: var(--folio-text-title); font-weight: 500; }
    .facts__status { display: flex; align-items: baseline; gap: 8px; }
    .facts__status .dot { flex: none; transform: translateY(-1px); }
    .dot { flex: none; display: inline-block; inline-size: 8px; block-size: 8px; border-radius: 50%; background: var(--folio-signal); box-shadow: 0 0 0 3px color-mix(in oklab, var(--folio-signal) 22%, transparent); }
    .facts__status--closed .dot { background: var(--folio-text-faint); box-shadow: none; }

    /* ---- the main column ------------------------------------------------------------------- */
    /* The main column: the bio as a lead on the paper, then every section a card, 20px apart. */
    .main { display: grid; gap: 20px; min-inline-size: 0; }
    .bio { display: grid; gap: 14px; padding-block: 4px 12px; }
    .bio p { margin: 0; max-inline-size: 58ch; font-size: clamp(1.125rem, 1rem + 0.5vw, 1.375rem); line-height: 1.5; color: var(--folio-text); text-wrap: pretty; }
    .sec { display: grid; gap: 18px; padding: 20px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface); scroll-margin-block-start: calc(var(--folio-header-height) + 16px); min-inline-size: 0; }
    @media (min-width: 600px) { .sec { padding: 24px 28px; gap: 20px; border-radius: 16px; } }
    .sec__title { margin: 0; font-size: 1.5rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); }
    .meta { font-family: var(--folio-font-mono); font-size: 0.75rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .meta a { color: var(--folio-text-muted); text-decoration: none; text-transform: none; letter-spacing: 0; font-family: var(--folio-font-text); font-size: 0.8125rem; font-weight: 500; }
    .meta a:hover { color: var(--folio-text-title); }

    /* ---- the timeline: dates, a mark, the words ------------------------------------------- */
    .tl { display: grid; margin: 0; padding: 0; list-style: none; }
    .tl__row { display: grid; grid-template-columns: 40px minmax(0, 1fr); gap: 4px 14px; padding: 16px 0; border-block-start: 1px solid var(--folio-border); align-items: start; }
    .tl__row:first-child { border-block-start: 0; padding-block-start: 0; }
    @media (min-width: 700px) { .tl__row { grid-template-columns: 7.5rem 40px minmax(0, 1fr); gap: 16px; padding: 18px 0; } }
    .tl__date { grid-column: 2; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: 0.04em; color: var(--folio-text-faint); white-space: nowrap; padding-block-start: 2px; }
    @media (min-width: 700px) { .tl__date { grid-column: 1; grid-row: 1; padding-block-start: 11px; } }
    .tile { grid-column: 1; grid-row: 1 / span 2; display: inline-grid; place-items: center; inline-size: 40px; block-size: 40px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-tile); background: var(--folio-surface); color: var(--folio-text-muted); font-weight: 600; font-size: 0.9375rem; overflow: hidden; }
    @media (min-width: 700px) { .tile { grid-column: 2; grid-row: 1; } }
    .tile--img folio-media { inline-size: 100%; block-size: 100%; } .tile--img ::ng-deep img { inline-size: 100%; block-size: 100%; object-fit: cover; }
    .tile--icon folio-icon { inline-size: 18px; block-size: 18px; color: var(--folio-text-title); }
    .tl__body { grid-column: 2; display: grid; gap: 4px; min-inline-size: 0; }
    @media (min-width: 700px) { .tl__body { grid-column: 3; grid-row: 1; } }
    .tl__body > b { font-size: 1.0625rem; font-weight: 600; color: var(--folio-text-title); line-height: 1.3; }
    .tl__body > b a { color: inherit; text-decoration: none; } .tl__body > b a:hover { color: var(--folio-accent); }
    .ext { inline-size: 14px; block-size: 14px; vertical-align: -1px; color: var(--folio-text-faint); }
    .tl__co { font-size: 0.9375rem; color: var(--folio-text-muted); }
    .tl__co a { color: var(--folio-text-muted); font-weight: 500; text-decoration: none; } .tl__co a:hover { color: var(--folio-text-title); }
    .tl__co > span::before { content: '·'; margin-inline: 8px; color: var(--folio-text-faint); }
    .tl__body p { margin: 4px 0 0; max-inline-size: 60ch; font-size: 0.9375rem; line-height: 1.55; color: var(--folio-text); }
    .tl__points { margin: 6px 0 0; padding-inline-start: 1.1em; display: grid; gap: 4px; font-size: 0.9375rem; line-height: 1.5; color: var(--folio-text-muted); max-inline-size: 60ch; }
    .tl__points li::marker { color: var(--folio-text-faint); }

    /* ---- skills: tiles in two groups ------------------------------------------------------- */
    .skills { display: grid; gap: 24px; }
    .skills__group { display: grid; gap: 12px; }
    .skills__grid { display: grid; grid-template-columns: minmax(0, 1fr); gap: 10px; margin: 0; padding: 0; list-style: none; }
    @media (min-width: 600px) { .skills__grid { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    @media (min-width: 1100px) { .skills__grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
    .skill { display: flex; align-items: center; gap: 12px; padding: 10px 12px; border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-surface); min-inline-size: 0; --brand-size: 36px; --brand-radius: 9px; }
    .skill folio-brand { border: 0; background: var(--folio-raised); }
    .skill__words { display: grid; gap: 2px; min-inline-size: 0; }
    .skill__words b { font-size: 0.9375rem; font-weight: 600; color: var(--folio-text-title); }
    .skill__words .meta { font-size: 0.6875rem; overflow-wrap: anywhere; }

    .langs { display: flex; flex-wrap: wrap; gap: 10px; margin: 0; padding: 0; list-style: none; }
    .langs li { display: inline-flex; align-items: center; gap: 8px; block-size: 40px; padding: 0 14px; border: 1px solid var(--folio-border); border-radius: 10px; background: var(--folio-surface); }
    .langs b { font-size: 0.9375rem; font-weight: 500; color: var(--folio-text-title); }
    .langs .meta { font-size: 0.6875rem; }

    /* ---- references: cards ----------------------------------------------------------------- */
    .refs { display: grid; gap: 14px; }
    @media (min-width: 700px) { .refs { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    @media (min-width: 1100px) { .refs { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
    .ref { display: grid; gap: 16px; align-content: space-between; margin: 0; padding: 20px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-card); background: var(--folio-surface); }
    .ref blockquote { margin: 0; } .ref blockquote p { margin: 0; font-size: 1.0625rem; font-weight: 500; line-height: 1.45; letter-spacing: -0.01em; color: var(--folio-text-title); text-wrap: pretty; }
    .ref blockquote p::before { content: '“'; } .ref blockquote p::after { content: '”'; }
    .who { display: flex; align-items: center; gap: 12px; }
    .who__avatar { display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px; border-radius: 50%; background: var(--folio-raised); color: var(--folio-text-title); font-weight: 600; font-size: 0.75rem; flex: none; }
    .who__name { display: grid; gap: 1px; min-inline-size: 0; }
    .who__name b { font-size: 0.9375rem; font-weight: 600; color: var(--folio-text-title); }
    .who__name span { font-size: 0.8125rem; color: var(--folio-text-muted); }
    .who__name a { color: var(--folio-text-muted); font-weight: 500; text-decoration: none; } .who__name a:hover { color: var(--folio-text-title); }

    /* ---- contact --------------------------------------------------------------------------- */
    .contact { display: grid; gap: 16px; justify-items: start; }
    .contact__mail { font-size: clamp(1.375rem, 1.1rem + 1vw, 1.875rem); font-weight: 500; letter-spacing: -0.02em; color: var(--folio-text-title); text-decoration: none; overflow-wrap: anywhere; }
    .contact__mail:hover { color: var(--folio-accent); }
    .contact__social { display: flex; flex-wrap: wrap; gap: 8px; margin: 0; padding: 0; list-style: none; --brand-size: 40px; }
    .contact__tile { display: block; border-radius: var(--folio-radius-tile); }
    .contact__tile:hover folio-brand, .contact__tile:hover .tile { border-color: var(--folio-control); }
    .contact__tile:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
  `
})
export class About {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly seo = inject(SeoWriter);

  period = period;
  month = month;

  readonly portrait = computed<MediaRef | null>(() => {
    const p = this.site.portfolio();
    const id = p?.avatarId;
    return id ? this.site.media().get(id) ?? p?.media.find(m => m.id === id) ?? null : null;
  });

  /** The face's own About when it has one, else the profile's. */
  readonly bio = computed(() => paragraphs(this.site.bio()));

  readonly since = computed(() => {
    const starts = (this.site.portfolio()?.experience ?? []).map(e => e.start).filter(Boolean).sort();
    return starts[0]?.slice(0, 4) ?? null;
  });

  /** The position held now that this face shows: "Backend Engineer, Lumen Studio". */
  readonly now = computed(() => {
    const e = this.site.portfolio()?.experience.find(x => !x.end && this.site.shows(x.disciplineIds));
    return e ? (e.company ? `${e.role}, ${e.company}` : e.role) : null;
  });

  readonly open = computed(() => {
    const a = this.site.portfolio()?.availability;
    return !!a && a !== 'Unavailable';
  });
  readonly free = computed(() => label(AVAILABILITY, this.site.portfolio()?.availability) || null);

  readonly socials = computed(() =>
    (this.site.portfolio()?.contact?.socials ?? []).map(s => ({
      url: s.url, name: s.label || socialName(s.kind, s.url), brand: brandKey(s.kind, s.url)
    })));

  private media(id: string | null | undefined): MediaRef | null {
    if (!id) return null;
    return this.site.media().get(id) ?? this.site.portfolio()?.media.find(m => m.id === id) ?? null;
  }

  readonly experience = computed(() =>
    (this.site.portfolio()?.experience ?? []).filter(e => this.site.shows(e.disciplineIds)).map(e => ({
      ...e, kind: label(EMPLOYMENT, e.type), logo: this.media(e.logoId), highlights: e.highlights ?? []
    })));

  readonly education = computed(() =>
    (this.site.portfolio()?.education ?? []).filter(e => this.site.shows(e.disciplineIds)).map(e => ({ ...e, logo: this.media(e.logoId) })));

  readonly certificates = computed(() =>
    (this.site.portfolio()?.certificates ?? []).filter(c => this.site.shows(c.disciplineIds)).map(c => ({ ...c, image: this.media(c.imageId) })));

  /** Core, then Also: each skill with its mark, level and the pieces that prove it. */
  readonly skillGroups = computed(() => {
    const tech = this.site.vocabulary()?.technologies ?? [];
    const skills = (this.site.portfolio()?.skills ?? []).filter(s => this.site.shows(s.disciplineIds));
    const shape = (s: (typeof skills)[number]) => {
      const t = tech.find(x => x.id === s.technologyId);
      return {
        id: s.technologyId, name: s.technologyName ?? t?.name ?? '', icon: t?.icon ?? null,
        mark: t?.markUrl ? this.api.mediaUrl(t.markUrl) : null,
        level: label(SKILL_LEVEL, s.level), proof: (s.evidenceWork ?? []).slice(0, 2)
      };
    };
    const core = skills.filter(s => s.tier === 'Primary').map(shape).filter(s => s.name);
    const also = skills.filter(s => s.tier !== 'Primary').map(shape).filter(s => s.name);
    return [{ label: copy('Core'), items: core }, { label: copy('Also'), items: also }].filter(g => g.items.length);
  });

  proficiency(code: string | null | undefined): string {
    return label(PROFICIENCY, code);
  }

  about(workItemId: string | null | undefined) {
    return this.site.pieceById(workItemId);
  }

  /**
   * The sections of the person, in the owner's order, then the parts the owner filled in but never
   * made a section for - each only when it has something for this reader. Work is the index's and
   * Home's; About is this page's opening.
   */
  readonly sections = computed(() => {
    const p = this.site.portfolio();
    if (!p) return [];
    const lens = this.site.lens();
    const owned = this.site.sections();
    const made = new Set(owned.map(s => s.kind));
    const kinds = owned
      .filter(s => s.isVisible && (!s.lens?.visibleTo?.length || s.lens.visibleTo.includes(lens)))
      .map(s => s.kind as SectionKind);
    // A part the owner never made a section for takes its usual place among the ones they did:
    // after the last owned section that comes before it in the profile's natural order.
    const list: SectionKind[] = [...new Set(kinds)];
    for (const kind of ORDER) {
      if (made.has(kind)) continue;
      const at = list.reduce((last, k, i) => (rank(k) < rank(kind) ? i : last), -1);
      list.splice(at + 1, 0, kind);
    }
    const all = list.filter((k): k is Kind => k !== 'Work' && k !== 'About');
    return all.filter(k => this.has(k)).map(kind => ({
      kind,
      id: kind === 'Testimonials' ? 'references' : kind.toLowerCase(),
      title: owned.find(s => s.kind === kind)?.title?.trim() || copy(SECTION_TITLES[kind])
    }));
  });

  private has(kind: Kind): boolean {
    const p = this.site.portfolio();
    if (!p) return false;
    switch (kind) {
      case 'Experience': return this.experience().length > 0;
      case 'Education': return this.education().length > 0;
      case 'Certificates': return this.certificates().length > 0;
      case 'Awards': return this.site.awards().length > 0;
      case 'Skills': return this.skillGroups().length > 0;
      case 'Languages': return p.languages.length > 0;
      case 'Testimonials': return this.site.testimonials().length > 0;
      case 'Contact': return !!p.contact?.email || (p.contact?.socials?.length ?? 0) > 0;
    }
  }

  initials(name: string | null | undefined): string {
    return (name ?? '').split(/\s+/).map(w => w[0] ?? '').join('').slice(0, 2).toUpperCase() || '·';
  }

  letter(name: string | null | undefined): string {
    return (name ?? '').trim().charAt(0).toUpperCase() || '·';
  }

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      this.seo.write(null, { title: `About – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }
}
