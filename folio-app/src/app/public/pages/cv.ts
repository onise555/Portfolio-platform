import { DOCUMENT, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, AudienceLens, Cv } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { AVAILABILITY, EMPLOYMENT, PROFICIENCY, SOCIAL, label, period } from '../sections/labels';
import { PageState } from './page-state';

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
 * On screen the choices are links above the sheet; on paper they disappear with the rest of the
 * site's chrome, and the sheet is all there is. The choice of lens here orders this sheet only:
 * the site neither adopts nor remembers a `?lens=` read on this page (`SiteStore.onCv`). "Print" opens the browser's own dialog, which is
 * also where a PDF comes from.
 */
@Component({
  selector: 'folio-cv',
  imports: [RouterLink, DatePipe, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="cv__controls no-print">
      <nav class="cv__choice" aria-label="Who the CV is for">
        @for (l of lenses; track l.lens) {
          <a [routerLink]="[]" [queryParams]="{ lens: l.lens }" queryParamsHandling="merge" [attr.aria-current]="lens() === l.lens ? 'true' : null" [class.cv__on]="lens() === l.lens">{{ l.name }}</a>
        }
      </nav>
      @if (disciplines().length > 1) {
        <nav class="cv__choice" aria-label="The discipline it leads with">
          <a [routerLink]="[]" [queryParams]="{ focus: null }" queryParamsHandling="merge" [attr.aria-current]="!focusSlug() ? 'true' : null" [class.cv__on]="!focusSlug()">Everything</a>
          @for (d of disciplines(); track d.id) {
            <a [routerLink]="[]" [queryParams]="{ focus: d.slug }" queryParamsHandling="merge" [attr.aria-current]="focusSlug() === d.slug ? 'true' : null" [class.cv__on]="focusSlug() === d.slug">{{ d.name }}</a>
          }
        </nav>
      }
      <button type="button" class="folio-button folio-button--primary" (click)="print()">Print CV</button>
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

        @if (c.summary) { <section class="sheet__part"><p class="sheet__summary">{{ c.summary }}</p></section> }

        @if (c.skills.length) {
          <section class="sheet__part">
            <h2>Skills</h2>
            <p>{{ c.skills.join(', ') }}</p>
          </section>
        }

        @if (c.projects.length) {
          <section class="sheet__part">
            <h2>Selected work</h2>
            @for (p of c.projects; track p.title) {
              <div class="entry">
                <p class="entry__line"><b>@if (p.link) { <a [href]="p.link">{{ p.title }}</a> } @else { {{ p.title }} }</b><span>{{ p.period }}</span></p>
                @if (p.client || p.disciplines?.length) {
                  <p class="entry__sub">@if (p.client) {{{ p.client }}}@if (p.client && p.disciplines?.length) { · }@if (p.disciplines?.length) {{{ p.disciplines!.join(', ') }}}</p>
                }
                <p>{{ p.summary }}</p>
                @if (p.technologies.length) { <p class="entry__sub">{{ p.technologies.join(', ') }}</p> }
              </div>
            }
          </section>
        }

        @if (c.experience.length) {
          <section class="sheet__part">
            <h2>Experience</h2>
            @for (e of c.experience; track e.role + e.company) {
              <div class="entry">
                <p class="entry__line"><b>{{ e.role }}, @if (e.companyUrl) { <a [href]="e.companyUrl">{{ e.company }}</a> } @else { {{ e.company }} }</b><span>{{ years(e.start, e.end) }}</span></p>
                <p class="entry__sub">{{ employment(e.type) }}</p>
                @if (e.summary) { <p>{{ e.summary }}</p> }
                @if (e.highlights.length) { <ul>@for (h of e.highlights; track h) { <li>{{ h }}</li> }</ul> }
              </div>
            }
          </section>
        }

        @if (c.education.length) {
          <section class="sheet__part">
            <h2>Education</h2>
            @for (e of c.education; track e.institution + e.program) {
              <div class="entry">
                <p class="entry__line"><b>{{ e.program }}, {{ e.institution }}</b><span>{{ years(e.start, e.end) }}</span></p>
                @if (e.description) { <p>{{ e.description }}</p> }
              </div>
            }
          </section>
        }

        @if (c.certificates.length) {
          <section class="sheet__part">
            <h2>Certificates</h2>
            @for (x of c.certificates; track x.title) {
              <p class="entry__line"><b>@if (x.credentialUrl) { <a [href]="x.credentialUrl">{{ x.title }}</a> } @else { {{ x.title }} }</b><span>{{ x.issuer }}, {{ x.issuedOn | date: 'yyyy' }}</span></p>
            }
          </section>
        }

        @if (c.languages.length) {
          <section class="sheet__part">
            <h2>Languages</h2>
            <p>@for (l of c.languages; track l.name; let last = $last) {{{ l.name }} ({{ proficiency(l.proficiency) }}){{ last ? '' : ', ' }}}</p>
          </section>
        }

        <p class="sheet__lens">Ordered for {{ lensName(c.lens) }}.</p>
      </article>
    } @else {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Composing the CV…" shape="sheet" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: 52rem; margin-inline: auto; padding: var(--folio-space-5) var(--folio-space-4) var(--folio-space-6); }
    .cv__controls { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-3) var(--folio-space-5); margin-block-end: var(--folio-space-5); }
    .cv__choice { display: flex; flex-wrap: wrap; gap: var(--folio-space-1) var(--folio-space-3); font-size: var(--folio-step--1); }
    .cv__choice a { min-block-size: 44px; display: inline-flex; align-items: center; color: var(--folio-text-muted); text-decoration: none; }
    .cv__choice a:hover { color: var(--folio-text); }
    .cv__choice a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .cv__on { color: var(--folio-text) !important; font-weight: 600; text-decoration: underline !important; text-underline-offset: 0.25em; }

    .sheet { background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); padding: var(--folio-space-5); display: grid; gap: var(--folio-space-4); }
    .sheet p { margin: 0; }
    .sheet__head { display: grid; gap: var(--folio-space-1); }
    .sheet__name { font-size: var(--folio-step-4); }
    .sheet__headline { font-size: var(--folio-step-1); color: var(--folio-text-muted); }
    .sheet__contact { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-3); font-size: var(--folio-step--1); }
    .sheet__availability { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .sheet__part { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .sheet__part h2 { font-size: var(--folio-step-0); font-weight: 600; }
    .sheet__summary { line-height: 1.55; }
    .entry { display: grid; gap: 2px; margin-block-end: var(--folio-space-2); break-inside: avoid; }
    .entry__line { display: flex; justify-content: space-between; gap: var(--folio-space-3); }
    .entry__line span { color: var(--folio-text-muted); font-size: var(--folio-step--1); white-space: nowrap; }
    .entry__sub { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .entry ul { margin: var(--folio-space-1) 0 0; padding-inline-start: 1.2em; }
    .sheet__lens { font-size: var(--folio-step--1); color: var(--folio-text-muted); }

    /* On paper: the sheet alone, black on white, at the paper's own margins. */
    @media print {
      :host { max-inline-size: none; padding: 0; }
      .no-print { display: none !important; }
      .sheet { border: 0; padding: 0; background: none; color: #000; gap: 10pt; }
      .sheet a { color: inherit; text-decoration: none; }
      .sheet__name { font-size: 22pt; }
      .sheet__part { border-color: #bbb; }
    }
  `
})
export class CvPage {
  private readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);
  private readonly document = inject(DOCUMENT);

  readonly lenses = LENSES;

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
