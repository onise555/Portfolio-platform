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
import { AVAILABILITY, EMPLOYMENT, PROFICIENCY, SOCIAL, label, period } from '../sections/labels';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';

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
            <a class="folio-chip" [routerLink]="[]" [queryParams]="{ lens: l.lens }" queryParamsHandling="merge" [attr.aria-current]="lens() === l.lens ? 'true' : null">{{ l.name }}</a>
          }
        </nav>
        @if (disciplines().length > 1) {
          <nav class="toolbar__group" [attr.aria-label]="'The discipline it leads with' | t">
            <a class="folio-chip" [routerLink]="[]" [queryParams]="{ focus: null }" queryParamsHandling="merge" [attr.aria-current]="!focusSlug() ? 'true' : null">{{ 'Everything' | t }}</a>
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
          <h1 class="sheet__name">{{ c.fullName }}</h1>
          @if (c.headline) { <p class="sheet__headline">{{ c.headline }}</p> }
          <p class="sheet__contact">
            @if (c.location) { <span>{{ c.location }}</span> }
            <a [href]="'mailto:' + c.email">{{ c.email }}</a>
            @if (c.phone) { <a [href]="'tel:' + c.phone">{{ c.phone }}</a> }
            @for (l of c.links; track l.url) { <a [href]="l.url" rel="noopener">{{ l.label || social(l.kind) }}</a> }
          </p>
          <p class="sheet__availability">{{ availability(c.availability) }}</p>
        </header>

        <!-- The parts in the order the owner prints them for this lens; a part switched off is not sent. -->
        @for (part of parts(); track part) {
          @switch (part) {
            @case ('Summary') {
              @if (c.summary) { <section class="part" [attr.aria-label]="'Summary' | t"><p class="sheet__summary">{{ c.summary }}</p></section> }
            }
            @case ('Skills') {
              @if (c.skills.length) {
                <section class="part" aria-labelledby="cv-skills">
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
                      <p class="entry__line"><b>@if (p.link) { <a [href]="p.link">{{ p.title }}</a> } @else { {{ p.title }} }</b><span class="entry__when">{{ p.period }}</span></p>
                      @if (p.client || p.disciplines?.length) {
                        <p class="entry__sub">@if (p.client) {{{ p.client }}}@if (p.client && p.disciplines?.length) { · }@if (p.disciplines?.length) {{{ p.disciplines!.join(', ') }}}</p>
                      }
                      <p class="entry__text">{{ p.summary }}</p>
                      @if (p.technologies.length) { <p class="entry__sub">{{ p.technologies.join(', ') }}</p> }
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
                      <p class="entry__line"><b>{{ e.role }}, @if (e.companyUrl) { <a [href]="e.companyUrl">{{ e.company }}</a> } @else { {{ e.company }} }</b><span class="entry__when">{{ years(e.start, e.end) }}</span></p>
                      @if (employment(e.type); as t) { <p class="entry__sub">{{ t }}</p> }
                      @if (e.summary) { <p class="entry__text">{{ e.summary }}</p> }
                      @if (e.highlights.length) { <ul class="entry__list">@for (h of e.highlights; track h) { <li>{{ h }}</li> }</ul> }
                    </div>
                  }
                </section>
              }
            }
            @case ('Education') {
              @if (c.education.length) {
                <section class="part" aria-labelledby="cv-education">
                  <h2 class="part__title" id="cv-education">{{ 'Education' | t }}</h2>
                  @for (e of c.education; track e.institution + e.program) {
                    <div class="entry">
                      <p class="entry__line"><b>{{ e.program }}, {{ e.institution }}</b><span class="entry__when">{{ years(e.start, e.end) }}</span></p>
                      @if (e.description) { <p class="entry__text">{{ e.description }}</p> }
                    </div>
                  }
                </section>
              }
            }
            @case ('Certificates') {
              @if (c.certificates.length) {
                <section class="part" aria-labelledby="cv-certificates">
                  <h2 class="part__title" id="cv-certificates">{{ 'Certificates' | t }}</h2>
                  @for (x of c.certificates; track x.title) {
                    <p class="entry__line entry__line--single"><b>@if (x.credentialUrl) { <a [href]="x.credentialUrl">{{ x.title }}</a> } @else { {{ x.title }} }</b><span class="entry__when">{{ x.issuer }}, {{ x.issuedOn | date: 'yyyy' }}</span></p>
                  }
                </section>
              }
            }
            @case ('Languages') {
              @if (c.languages.length) {
                <section class="part" aria-labelledby="cv-languages">
                  <h2 class="part__title" id="cv-languages">{{ 'Languages' | t }}</h2>
                  <p class="part__text">@for (l of c.languages; track l.name; let last = $last) {{{ l.name }} ({{ proficiency(l.proficiency) }}){{ last ? '' : ', ' }}}</p>
                </section>
              }
            }
            @case ('Awards') {
              @if (c.awards?.length) {
                <section class="part" aria-labelledby="cv-awards">
                  <h2 class="part__title" id="cv-awards">{{ 'Awards' | t }}</h2>
                  @for (a of c.awards; track a.title + a.receivedOn) {
                    <div class="entry">
                      <p class="entry__line"><b>{{ a.title }}</b><span class="entry__when">{{ a.issuer }}, {{ a.receivedOn | date: 'yyyy' }}</span></p>
                      @if (a.workTitle) { <p class="entry__sub">{{ a.workTitle }}</p> }
                    </div>
                  }
                </section>
              }
            }
          }
        }

        <p class="sheet__lens">{{ 'Ordered for {lens}.' | t: { lens: lensName(c.lens) } }}</p>
      </article>
    } @else {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Composing the CV" shape="sheet" />
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: calc(210mm + 2 * var(--folio-gutter));
      margin-inline: auto;
      padding: var(--folio-space-5) var(--folio-gutter) var(--folio-section);
    }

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

    /* The sheet: A4's proportions on screen - 210 wide, at least 297 tall - so what prints is
       what was seen. A hairline edge, the smallest corner, no shadow. */
    .sheet {
      display: grid;
      gap: var(--folio-space-4);
      align-content: start;
      inline-size: 100%;
      aspect-ratio: 210 / 297;
      padding: clamp(var(--folio-space-4), 7vw, 18mm);
      background: var(--folio-surface);
      color: var(--folio-text);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-1);
      font-size: 0.9375rem;
      line-height: 1.5;
    }
    .sheet p { margin: 0; }
    .sheet a { color: inherit; text-decoration: none; }
    .sheet__head { display: grid; gap: var(--folio-space-1); padding-block-end: var(--folio-space-2); }
    .sheet__name { margin: 0; font-size: var(--folio-step-4); line-height: 1.05; letter-spacing: -0.02em; color: var(--folio-text-title); }
    .sheet__headline { font-size: var(--folio-step-1); color: var(--folio-text-muted); line-height: 1.4; }
    .sheet__contact { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-3); margin-block-start: var(--folio-space-2) !important; font-size: var(--folio-step--1); color: var(--folio-text); }
    .sheet__contact a { font-weight: 600; }
    .sheet__contact a:hover { color: var(--folio-accent); }
    .sheet__availability { font-size: var(--folio-step--1); color: var(--folio-text-faint); }
    .sheet__summary { line-height: 1.6; max-inline-size: 70ch; }

    .part { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); break-inside: avoid-page; }
    .part__title { margin: 0; font-size: 0.8125rem; font-weight: 600; color: var(--folio-text-title); }
    .part__text { line-height: 1.55; }

    .entry { display: grid; gap: 2px; margin-block-end: var(--folio-space-2); break-inside: avoid; }
    .entry__line { display: flex; justify-content: space-between; align-items: baseline; gap: var(--folio-space-3); }
    .entry__line b { font-weight: 600; color: var(--folio-text-title); }
    .entry__line a:hover { color: var(--folio-accent); }
    .entry__line--single { margin-block-end: var(--folio-space-1) !important; }
    .entry__when { flex-shrink: 0; color: var(--folio-text-faint); font-size: var(--folio-step--1); white-space: nowrap; font-variant-numeric: tabular-nums; }
    .entry__sub { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .entry__text { max-inline-size: 72ch; }
    .entry__list { margin: var(--folio-space-1) 0 0; padding-inline-start: 1.1em; color: var(--folio-text); }
    .sheet__lens { margin-block-start: var(--folio-space-2) !important; font-size: var(--folio-step--1); color: var(--folio-text-faint); }

    @media (max-width: 599px) {
      .sheet { aspect-ratio: auto; }
      .entry__line { flex-direction: column; gap: 0; }
    }

    /* On paper: the sheet alone, black on white, at the paper's own margins. */
    @page { size: A4; margin: 16mm 16mm 18mm; }
    @media print {
      :host { max-inline-size: none; padding: 0; }
      .no-print { display: none !important; }
      .sheet { aspect-ratio: auto; border: 0; border-radius: 0; padding: 0; background: none; color: #000; gap: 10pt; font-size: 10pt; }
      .sheet__name { font-size: 22pt; color: #000; }
      .sheet__headline { font-size: 12pt; }
      .entry__line b, .part__title { color: #000; }
      .part { border-color: #bbb; }
      .entry__when, .entry__sub, .sheet__availability, .sheet__lens { color: #444; }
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

  /** `?focus=` names a discipline by its slug; the API takes its id. */
  readonly focusSlug = computed(() => this.query().get('focus'));
  private readonly focusId = computed(() => {
    const slug = this.focusSlug();
    return slug ? this.disciplines().find(d => d.slug === slug)?.id ?? null : null;
  });

  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  private readonly loaded = toSignal(
    combineLatest([toObservable(computed(() => ({ lens: this.lens(), focus: this.focusId(), lang: this.site.language() }))), toObservable(this.attempt)]).pipe(
      switchMap(([{ lens, focus, lang }]) =>
        this.api.cv(this.site.slug, lens, focus, lang).pipe(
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

  availability(a: string): string { return label(AVAILABILITY, a); }
  employment(t: string): string { return label(EMPLOYMENT, t); }
  proficiency(p: string): string { return label(PROFICIENCY, p); }
  social(k: string): string { return label(SOCIAL, k); }
  years(start: string | null | undefined, end: string | null | undefined): string { return period(start, end); }
  lensName(l: string): string { return LENSES.find(x => x.lens === l)?.name.replace('For ', '').toLowerCase() ?? l; }
}
