import { DOCUMENT, DatePipe, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, AudienceLens, Cv } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { AVAILABILITY, PROFICIENCY, SOCIAL, employmentOf, label, period } from '../sections/labels';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';

const DEFAULT_PARTS = ['Summary', 'Experience', 'Projects', 'Education', 'Certificates', 'Skills', 'Languages', 'Awards'] as const;

const LENSES: readonly { lens: AudienceLens; name: string }[] = [
  { lens: 'Recruiter', name: 'For a recruiter' },
  { lens: 'Engineer', name: 'For an engineer' },
  { lens: 'Client', name: 'For a client' }
];

/**
 * The CV - ARCHITECTURE 02.5. The same history as About, ordered by a lens and a focus and set
 * to print: `?lens=Recruiter&focus=game`. The lens decides what leads and what is said about it;
 * the focus is the discipline the reader came for, which "changes the order and the emphasis,
 * not the membership" - nothing is hidden from a reader who chose differently.
 *
 * On screen the choices are chips above an A4-proportioned sheet, with the one action - print,
 * which is also where a PDF comes from (the API has no file of its own to download); on paper
 * they disappear with the rest of the site's chrome, and the sheet is all there is. The choice of lens here orders this sheet only:
 * the site neither adopts nor remembers a `?lens=` read on this page (`SiteStore.onCv`). "Print" opens the browser's own dialog, which is
 * also where a PDF comes from.
 *
 * The parts print in the order the owner set for this lens (`sections`); a part the owner
 * switched off is not sent and so not drawn. Awards are the ones the pieces on the sheet received.
 */
@Component({
  selector: 'folio-cv',
  imports: [RouterLink, DatePipe, PageState, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="toolbar no-print">
      <div class="toolbar__choices">
        <nav class="toolbar__group" [attr.aria-label]="'Who the CV is for' | t">
          @for (l of lenses; track l.lens) {
            <a class="folio-chip" [routerLink]="[]" [queryParams]="{ lens: l.lens }" queryParamsHandling="merge" [attr.aria-current]="lens() === l.lens ? 'true' : null">{{ l.name | t }}</a>
          }
        </nav>
        @if (disciplines().length > 1) {
          <nav class="toolbar__group" [attr.aria-label]="'The discipline it leads with' | t">
            <a class="folio-chip" [routerLink]="[]" [queryParams]="{ focus: 'all' }" queryParamsHandling="merge" [attr.aria-current]="!focusSlug() ? 'true' : null">{{ 'Everything' | t }}</a>
            @for (d of disciplines(); track d.id) {
              <a class="folio-chip" [routerLink]="[]" [queryParams]="{ focus: d.slug }" queryParamsHandling="merge" [attr.aria-current]="focusSlug() === d.slug ? 'true' : null">{{ d.name }}</a>
            }
          </nav>
        }
      </div>
      <div class="toolbar__actions">
        <button type="button" class="folio-button folio-button--primary" (click)="print()" [disabled]="!cv()"><folio-icon name="print" />{{ 'Print or save as PDF' | t }}</button>
      </div>
    </div>

    @if (cv(); as c) {
      <article class="sheet" [attr.lang]="c.language">
        <header class="sheet__head">
          <div class="sheet__who">
            <h1 class="sheet__name">{{ c.fullName }}</h1>
            @if (c.headline) { <p class="sheet__headline">{{ c.headline }}</p> }
            <p class="sheet__availability">{{ availability(c.availability) }}</p>
          </div>
          <p class="sheet__contact">
            <a [href]="'mailto:' + c.email">{{ c.email }}</a>
            @if (c.phone) { <a [href]="'tel:' + c.phone">{{ c.phone }}</a> }
            @if (c.location) { <span>{{ c.location }}</span> }
            @for (l of c.links; track l.url) { <a [href]="l.url" rel="noopener" [attr.aria-label]="l.label || null">{{ hostOf(l.url) }}</a> }
          </p>
        </header>

        <!-- The parts in the order the owner prints them for this lens; a part switched off is not sent. -->
        @for (part of parts(); track part) {
          @switch (part) {
            @case ('Summary') {
              @if (c.summary) { <section class="part" [attr.aria-label]="'Summary' | t"><p class="sheet__summary">{{ c.summary }}</p></section> }
            }
            @case ('Skills') {
              @if (c.skills.length) {
                <section class="part part--half" aria-labelledby="cv-skills">
                  <h2 class="part__title" id="cv-skills">{{ 'Skills' | t }}</h2>
                  <p class="part__text">{{ c.skills.join(', ') }}</p>
                </section>
              }
            }
            @case ('Projects') {
              @if (c.projects.length) {
                <section class="part" aria-labelledby="cv-work">
                  <h2 class="part__title" id="cv-work">{{ 'Selected work' | t }}</h2>
                  @for (p of c.projects; track p.title) {
                    <div class="entry">
                      <span class="entry__when">{{ span(p.period) }}</span>
                      <div class="entry__body">
                        <p><b>@if (p.link) { <a [href]="p.link">{{ p.title }}</a> } @else { {{ p.title }} }</b> — {{ p.summary }}@if (p.technologies.length) { <span class="entry__stack">{{ p.technologies.join(', ') }}</span> }</p>
                        <!-- The discipline is the lens itself when one leads the sheet; it is said only on the whole CV. -->
                        @if (p.client || (!focusSlug() && p.disciplines?.length)) {
                          <p class="entry__sub">@if (p.client) {{{ p.client }}}@if (p.client && !focusSlug() && p.disciplines?.length) { · }@if (!focusSlug() && p.disciplines?.length) {{{ p.disciplines!.join(', ') }}}</p>
                        }
                      </div>
                    </div>
                  }
                </section>
              }
            }
            @case ('Experience') {
              @if (c.experience.length) {
                <section class="part" aria-labelledby="cv-experience">
                  <h2 class="part__title" id="cv-experience">{{ 'Experience' | t }}</h2>
                  @for (e of c.experience; track e.role + e.company) {
                    <div class="entry">
                      <span class="entry__when">{{ years(e.start, e.end) }}</span>
                      <div class="entry__body">
                        <p><b>{{ e.role }} · @if (e.companyUrl) { <a [href]="e.companyUrl">{{ e.company }}</a> } @else { {{ e.company }} }</b>@if (employment(e.type, e.company); as t) { <span class="entry__kind">{{ t }}@if (e.location) { · {{ e.location }}}</span> } @else if (e.location) { <span class="entry__kind">{{ e.location }}</span> }</p>
                        @if (e.summary) { <p class="entry__text">{{ e.summary }}</p> }
                        @if (e.highlights.length) { <ul class="entry__list">@for (h of e.highlights; track h) { <li>{{ h }}</li> }</ul> }
                      </div>
                    </div>
                  }
                </section>
              }
            }
            @case ('Education') {
              @if (c.education.length) {
                <section class="part part--half" aria-labelledby="cv-education">
                  <h2 class="part__title" id="cv-education">{{ 'Education' | t }}</h2>
                  @for (e of c.education; track e.institution + e.program) {
                    <div class="entry">
                      <span class="entry__when">{{ years(e.start, e.end) }}</span>
                      <div class="entry__body">
                        <p><b>{{ e.program }}</b> — {{ e.institution }}</p>
                        @if (e.description) { <p class="entry__text">{{ e.description }}</p> }
                      </div>
                    </div>
                  }
                </section>
              }
            }
            @case ('Certificates') {
              @if (c.certificates.length) {
                <section class="part part--half" aria-labelledby="cv-certificates">
                  <h2 class="part__title" id="cv-certificates">{{ 'Certificates' | t }}</h2>
                  @for (x of c.certificates; track x.title) {
                    <div class="entry">
                      <span class="entry__when">{{ x.issuedOn | date: 'yyyy' }}</span>
                      <div class="entry__body"><p><b>@if (x.credentialUrl) { <a [href]="x.credentialUrl">{{ x.title }}</a> } @else { {{ x.title }} }</b> — {{ x.issuer }}@if (x.credentialId) { · {{ x.credentialId }}}</p></div>
                    </div>
                  }
                </section>
              }
            }
            @case ('Languages') {
              @if (c.languages.length) {
                <section class="part part--half" aria-labelledby="cv-languages">
                  <h2 class="part__title" id="cv-languages">{{ 'Languages' | t }}</h2>
                  <p class="part__text">@for (l of c.languages; track l.name; let last = $last) {{{ l.name }} ({{ proficiency(l.proficiency) }}){{ last ? '' : ' · ' }}}</p>
                </section>
              }
            }
            @case ('Awards') {
              @if (c.awards?.length) {
                <section class="part part--half" aria-labelledby="cv-awards">
                  <h2 class="part__title" id="cv-awards">{{ 'Awards' | t }}</h2>
                  @for (a of c.awards; track a.title + a.receivedOn) {
                    <div class="entry">
                      <span class="entry__when">{{ a.receivedOn | date: 'yyyy' }}</span>
                      <div class="entry__body">
                        <p><b>{{ a.title }}</b> — {{ a.issuer }}</p>
                        @if (a.workTitle) { <p class="entry__sub">{{ a.workTitle }}</p> }
                      </div>
                    </div>
                  }
                </section>
              }
            }
          }
        }

        <footer class="sheet__foot">
          <span>@if (host(); as h) {{{ 'Generated from {host}' | t: { host: h } }} · }{{ today | date: 'd MMMM yyyy' }}</span>
          <span>{{ lensTitle(c.lens) | t }}</span>
        </footer>
      </article>
    } @else {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Composing the CV" unreadable="The CV could not be read just now." shape="sheet" />
    }
  `,
  styles: `
    /* The print view of the sheet (section 13): A4 paper, 760 wide, on the site's ground; on a
       phone the paper is the page, 20 from its edges. */
    :host {
      display: block;
      padding: var(--folio-space-5) var(--folio-gutter) var(--folio-section);
      background: var(--folio-ground);
    }
    .toolbar, .sheet { max-inline-size: 760px; margin-inline: auto; }

    /* On screen: the choices and the one action, above the sheet; gone on paper. */
    .toolbar {
      display: flex;
      flex-wrap: wrap;
      align-items: flex-start;
      justify-content: space-between;
      gap: var(--folio-space-3) var(--folio-space-4);
      margin-block-end: var(--folio-space-4);
    }
    .toolbar__choices { display: grid; gap: var(--folio-space-2); min-inline-size: 0; }
    .toolbar__group { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .toolbar__actions { display: flex; gap: var(--folio-space-2); }

    .sheet {
      display: grid;
      gap: 22px;
      align-content: start;
      min-block-size: calc(760px * 297 / 210);
      padding: 44px;
      background: #FFFFFF;
      color: #23252B;
      border-radius: 4px;
      box-shadow: 0 1px 2px rgb(11 12 15 / 0.06), 0 20px 48px -16px rgb(11 12 15 / 0.18);
      font-size: 14px;
      line-height: 1.5;
    }
    /* The sheet's foot pairs the short parts two to a row - education and certificates beside
       skills and languages - so the CV keeps to one page; everything else spans the paper. */
    .sheet { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); column-gap: 40px; }
    .sheet > * { grid-column: 1 / -1; }
    .sheet > .part--half { grid-column: auto; }
    .sheet p { margin: 0; }
    .sheet a { color: inherit; text-decoration: none; }
    .sheet a:hover { color: var(--folio-accent); }

    .sheet__head { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 12px 32px; align-items: start; padding-block-end: 20px; border-block-end: 1px solid #E2E4E9; }
    .sheet__who { display: grid; gap: 4px; min-inline-size: 0; }
    .sheet__name { margin: 0; font-size: 30px; font-weight: 600; line-height: 1.05; letter-spacing: -0.025em; color: #0B0C0F; overflow-wrap: anywhere; }
    .sheet__headline { font-size: 14.5px; color: #575C68; }
    .sheet__availability { font-size: 12.5px; color: #6B707C; }
    .sheet__contact { display: grid; justify-items: end; gap: 2px; font-size: 12.5px; color: #575C68; text-align: end; overflow-wrap: anywhere; }
    .sheet__summary { line-height: 1.6; }

    .part { display: grid; gap: 10px; align-content: start; break-inside: avoid-page; }
    .part__title { margin: 0; font-family: var(--folio-font-mono); font-size: 11px; font-weight: 500; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: #6B707C; }
    /* Georgian has no capitals and no mono face: the labels read in the text face, a size up. */
    .sheet:lang(ka) .part__title, .sheet:lang(ka) .sheet__foot { font-family: var(--folio-font-text); font-size: 12.5px; }
    .part__text { line-height: 1.55; }

    .entry { display: grid; grid-template-columns: 12ch minmax(0, 1fr); gap: 2px 16px; break-inside: avoid; }
    .entry__when { padding-block-start: 1px; font-family: var(--folio-font-mono); font-size: 12px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: #6B707C; font-variant-numeric: tabular-nums; }
    .entry__body { display: grid; gap: 2px; min-inline-size: 0; }
    .entry__body b { font-weight: 600; color: #0B0C0F; }
    .entry__kind { margin-inline-start: 8px; font-size: 12.5px; color: #6B707C; }
    .entry__sub { font-size: 12.5px; color: #575C68; }
    .entry__stack { margin-inline-start: 0.35em; color: #6B707C; }
    .entry__when { white-space: nowrap; }
    .entry__text { color: #23252B; }
    .entry__list { margin: 2px 0 0; padding-inline-start: 1.1em; }

    .sheet__foot {
      display: flex; flex-wrap: wrap; justify-content: space-between; gap: 4px 16px;
      margin-block-start: auto; padding-block-start: 16px; border-block-start: 1px solid #E2E4E9;
      font-family: var(--folio-font-mono); font-size: 11px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: #6B707C;
    }

    @media (max-width: 599px) {
      :host { padding-inline: 0; background: #FFFFFF; }
      .toolbar { padding-inline: 20px; }
      .sheet { min-block-size: 0; padding: 20px; border-radius: 0; box-shadow: none; }
      .sheet__head { grid-template-columns: minmax(0, 1fr); }
      .sheet__contact { justify-items: start; text-align: start; }
      .entry { grid-template-columns: minmax(0, 1fr); }
      .sheet { grid-template-columns: minmax(0, 1fr); }
      .sheet > .part--half { grid-column: 1 / -1; }
    }

    /* On paper: the sheet alone, black on white, at the paper's own margins. */
    @page { size: A4; margin: 16mm 16mm 18mm; }
    @media print {
      :host { padding: 0; background: none; }
      .no-print { display: none !important; }
      .sheet { max-inline-size: none; min-block-size: 0; box-shadow: none; border-radius: 0; padding: 0; color: #000; gap: 10pt; font-size: 10pt; }
      .sheet__name { font-size: 22pt; color: #000; }
      .entry__body b, .part__title { color: #000; }
      .entry__when, .entry__sub, .entry__stack, .sheet__availability, .sheet__foot { color: #444; }
    }
  `
})
export class CvPage {
  private readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);
  private readonly document = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly lenses = LENSES;

  /** The parts in print order, from the server; the record's own order when an older server sends none. */
  readonly parts = computed<readonly string[]>(() => this.cv()?.sections ?? DEFAULT_PARTS);

  private readonly query = toSignal(this.route.queryParamMap, { initialValue: this.route.snapshot.queryParamMap });

  /** `?lens=`, else the site's lens. */
  readonly lens = computed<AudienceLens>(() => {
    const asked = this.query().get('lens');
    return LENSES.some(l => l.lens === asked) ? (asked as AudienceLens) : this.site.lens();
  });

  /** The disciplines a reader can lead the CV with. */
  readonly disciplines = computed(() => [...(this.site.vocabulary()?.disciplines ?? [])].sort((a, b) => a.order - b.order));

  /**
   * `?focus=` names a discipline by its slug; the API takes its id. Without one the CV leads with
   * the face the reader is viewing as - a Fullstack reader's CV is the backend one, as the sheet's
   * "Fullstack lens"; `?focus=all` is everything.
   */
  readonly focusSlug = computed(() => {
    const asked = this.query().get('focus');
    if (asked === 'all') return null;
    if (asked) return asked;
    const lead = this.site.disciplineIds()?.[0];
    return lead ? this.disciplines().find(d => d.id === lead)?.slug ?? null : null;
  });
  private readonly focusId = computed(() => {
    const slug = this.focusSlug();
    return slug ? this.disciplines().find(d => d.slug === slug)?.id ?? null : null;
  });

  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  private readonly loaded = toSignal(
    combineLatest([toObservable(computed(() => ({
      lens: this.lens(), focus: this.focusId(), lang: this.site.language(),
      // The face the reader is viewing as: the CV speaks as it, as About and a share link do.
      face: this.site.unfaced() ? null : this.site.profession()?.slug ?? null
    }))), toObservable(this.attempt)]).pipe(
      switchMap(([{ lens, focus, lang, face }]) =>
        this.api.cv(this.site.slug, lens, focus, lang, face).pipe(
          map(cv => ({ cv: cv as Cv | null, problem: null as ApiProblem | null })),
          catchError((problem: ApiProblem) => of({ cv: null as Cv | null, problem })),
          startWith({ cv: null as Cv | null, problem: null as ApiProblem | null })
        )
      )
    ),
    { initialValue: { cv: null as Cv | null, problem: null as ApiProblem | null } }
  );
  readonly cv = computed(() => this.loaded().cv);
  readonly problem = computed(() => this.loaded().problem);

  constructor() {
    effect(() => {
      const c = this.cv();
      if (c) this.seo.write(null, { title: `CV – ${c.fullName}`, description: c.headline }, this.site.media());
    });

    // `?print=1` - the admin's "Save as PDF" - opens the browser's own print dialog once the CV is
    // on the page and its fonts are in, so the PDF is the sheet and never the loading state. Once
    // per visit: reading another lens on the same page does not ask again.
    let printed = false;
    effect(() => {
      if (printed || !this.browser || !this.cv() || this.query().get('print') !== '1') return;
      printed = true;
      const view = this.document.defaultView;
      void this.document.fonts.ready.then(() => view?.requestAnimationFrame(() => view.print()));
    });
  }

  print(): void {
    this.document.defaultView?.print();
  }

  /** Today, for the sheet's foot: the day it was printed or read. */
  readonly today = new Date();

  /** Where the sheet came from, as its foot names it: the site's own address. */
  readonly host = signal(this.document.location?.host ?? '');

  /** A link by its host when the owner gave it no label: "github.com/onise" rather than the kind. */
  hostOf(url: string): string {
    try {
      const u = new URL(url);
      return (u.host.replace(/^www\./, '') + u.pathname).replace(/\/$/, '');
    } catch {
      return url;
    }
  }

  /** A piece's period as the sheet's date column says it: "2023 — 2024", "2026 — now", "2026". */
  span(period: string | null | undefined): string {
    const years = (period ?? '').match(/\d{4}/g) ?? [];
    const open = /present|now/i.test(period ?? '');
    const first = years[0];
    const last = years[years.length - 1];
    if (!first) return '';
    if (open) return `${first} — ${copy('now')}`;
    return first === last ? first : `${first} — ${last}`;
  }

  availability(a: string): string { return label(AVAILABILITY, a); }
  employment(t: string, company?: string | null): string | null { return employmentOf(t, company); }
  proficiency(p: string): string { return label(PROFICIENCY, p); }
  social(k: string): string { return label(SOCIAL, k); }
  years(start: string | null | undefined, end: string | null | undefined): string { return period(start, end); }
  /** The lens as its chip names it ("For a recruiter"), for the sheet's foot. */
  lensTitle(l: string): string { return LENSES.find(x => x.lens === l)?.name ?? l; }

  lensName(l: string): string { return LENSES.find(x => x.lens === l)?.name.replace('For ', '').toLowerCase() ?? l; }
}
