import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { WorkCard } from 'design';
import { catchError, combineLatest, map, of, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import {
  ApiProblem, AudienceLens, PortfolioSection, PublicPortfolio, SectionKind, ShareLinkOpened, WorkItemSummary
} from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { AboutSection } from '../sections/about-section';
import { ContactSection } from '../sections/contact-section';
import { EducationSection } from '../sections/education-section';
import { ExperienceSection } from '../sections/experience-section';
import { facetKinds, FACET, label, paragraphs, SKILL_TIER } from '../sections/labels';
import { SkillsSection } from '../sections/skills-section';
import { PageState } from './page-state';

/**
 * The share link - FRONTEND-DESIGN §14. `/s/{token}`: the whole portfolio, tailored for the
 * one person it was sent to.
 *
 * Opening the link records a view and says which lens the owner chose and which pieces to lead
 * with; the portfolio arrives already narrowed - the link's headline and bio in place of the
 * owner's, skills and history trimmed to the practices the link is about - and the work is
 * what the link may reach, drafts included only when it says so. So this is Home's parts on a
 * different data source: the intro message as a short letter above the name, the pieces the
 * owner highlighted first, then the person. No face switch - the owner chose - and `noindex`,
 * because a page sent to one person is not for the index. A link that has expired or been
 * revoked answers 410 and the page says so, without pretending there is nothing here.
 */
@Component({
  selector: 'folio-share',
  imports: [WorkCard, AboutSection, SkillsSection, ExperienceSection, EducationSection, ContactSection, PageState, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (portfolio(); as p) {
      <article class="share">
        @if (opened()?.introMessage; as letter) {
          <section class="share__letter">
            @for (para of paragraphs(letter); track $index) { <p>{{ para }}</p> }
            <p class="share__from">— {{ p.fullName }}</p>
          </section>
        }

        <header class="share__head">
          <h1 class="share__name">{{ p.fullName }}</h1>
          @if (opened()?.headline || p.headline; as line) { <p class="share__headline">{{ line }}</p> }
          <p class="share__facts">
            @if (p.location) { <span>{{ p.location }}</span> }
            @if (p.contact.email) { <a [href]="'mailto:' + p.contact.email">{{ p.contact.email }}</a> }
          </p>
        </header>

        @if (work().length) {
          <section class="share__work">
            <h2 class="share__title">{{ opened()?.highlighted?.length ? 'What I would show you first' : 'The work' }}</h2>
            <div class="share__grid">
              @for (w of work(); track w.id; let first = $first) {
                <folio-work-card
                  [title]="w.title"
                  [summary]="w.summary"
                  [kind]="kinds(w)"
                  [kinds]="facetKinds(w.facets)"
                  [href]="'/s/' + token() + '/work/' + w.slug"
                  [coverUrl]="w.coverImage?.url ?? null"
                  [coverAlt]="w.coverImage?.altText ?? ''"
                  [publishedAt]="w.publishedAt ?? null"
                  [language]="w.primaryLanguage"
                  [lead]="first && work().length > 1"
                  [style.view-transition-name]="'work-' + w.id" />
              }
            </div>
          </section>
        }

        <folio-about-section [section]="section('About')" [portfolio]="p" density="full" />
        @if (p.skills.length) { <folio-skills-section [section]="section('Skills')" [skills]="p.skills" density="full" /> }
        @if (p.experience.length) { <folio-experience-section [section]="section('Experience')" [entries]="p.experience" density="full" /> }
        @if (p.education.length) { <folio-education-section [section]="section('Education')" [entries]="p.education" density="full" /> }
        <folio-contact-section [section]="section('Contact')" [contact]="p.contact" density="full" />

        <footer class="share__foot">
          <p>
            Sent by {{ p.fullName }}@if (opened()?.label; as label) { for {{ label }}}.
            This page was made for you and is not listed anywhere@if (opened()?.expiresAt; as until) {; it stays open until {{ until | date: 'd MMMM yyyy' }}}.
          </p>
        </footer>
      </article>
    } @else if (problem(); as pr) {
      <div class="share__gone">
        <h1>{{ pr.status === 410 ? 'This link has expired.' : 'This link does not open.' }}</h1>
        <p>{{ pr.status === 410 ? 'Links are sent for a while, not forever. Ask for a new one, or read the public site.' : (pr.detail || pr.title) }}</p>
        <p><a href="/">The public site</a></p>
      </div>
    } @else {
      <folio-page-state loading="Opening the link…" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding-inline: var(--folio-space-4); }

    /* The letter: the owner's words to this reader, before anything else. */
    .share__letter { max-inline-size: 52ch; padding-block: var(--folio-space-6) 0; }
    .share__letter p { margin: 0 0 var(--folio-space-3); font-size: var(--folio-step-1); line-height: 1.5; }
    .share__from { color: var(--folio-text-muted); font-size: var(--folio-step-0); }

    .share__head { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-6) var(--folio-space-5); max-inline-size: 60ch; }
    .share__name { font-size: var(--folio-step-4); }
    .share__headline { margin: 0; font-size: var(--folio-step-1); line-height: 1.45; color: var(--folio-text-muted); }
    .share__facts { display: flex; flex-wrap: wrap; gap: var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }

    .share__work { padding-block: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .share__title { font-size: var(--folio-step-2); margin-block-end: var(--folio-space-4); }
    .share__grid { display: grid; grid-template-columns: minmax(0, 1fr); gap: var(--folio-space-5) var(--folio-space-4); }
    @media (min-width: 768px) {
      .share__grid { grid-template-columns: repeat(3, minmax(0, 1fr)); align-items: start; }
      .share__grid > .lead { grid-column: span 2; grid-row: span 2; }
    }

    .share__foot { padding-block: var(--folio-space-6); border-block-start: 1px solid var(--folio-border); color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .share__foot p { margin: 0; }

    .share__gone { padding-block: var(--folio-space-7); max-inline-size: 48ch; display: grid; gap: var(--folio-space-3); }
    .share__gone h1 { font-size: var(--folio-step-3); }
    .share__gone p { margin: 0; color: var(--folio-text-muted); }
  `
})
export class SharePage {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);
  private readonly destroy = inject(DestroyRef);

  readonly token = toSignal(this.route.paramMap.pipe(map(p => p.get('token') ?? '')), { initialValue: '' });

  /** Opening records the view; the portfolio and the work follow once the link is known to open. */
  private readonly loaded = toSignal(
    toObservable(this.token).pipe(
      switchMap(token =>
        token
          ? this.api.shareOpen(token).pipe(
              switchMap(opened =>
                combineLatest([this.api.sharePortfolio(token), this.api.shareWork(token).pipe(catchError(() => of([] as WorkItemSummary[])))]).pipe(
                  map(([portfolio, work]) => ({ opened, portfolio, work, problem: null as ApiProblem | null }))
                )
              ),
              catchError((problem: ApiProblem) => of({ opened: null as ShareLinkOpened | null, portfolio: null as PublicPortfolio | null, work: [] as WorkItemSummary[], problem }))
            )
          : of({ opened: null as ShareLinkOpened | null, portfolio: null as PublicPortfolio | null, work: [] as WorkItemSummary[], problem: null as ApiProblem | null })
      )
    ),
    { initialValue: { opened: null as ShareLinkOpened | null, portfolio: null as PublicPortfolio | null, work: [] as WorkItemSummary[], problem: null as ApiProblem | null } }
  );

  readonly opened = computed(() => this.loaded().opened);
  readonly portfolio = computed(() => this.loaded().portfolio);
  readonly problem = computed(() => this.loaded().problem);

  /** The pieces the owner highlighted first, in the owner's order, then the rest. */
  readonly work = computed(() => {
    const all = this.loaded().work;
    const lead = this.opened()?.highlighted ?? [];
    const rank = (w: WorkItemSummary) => { const i = lead.indexOf(w.id); return i < 0 ? lead.length : i; };
    return [...all].sort((a, b) => rank(a) - rank(b));
  });

  constructor() {
    // The data arrived tailored: the face stays off while this page is up, and the lens is the owner's choice.
    this.site.unfaced.set(true);
    this.destroy.onDestroy(() => this.site.unfaced.set(false));

    effect(() => {
      const o = this.opened();
      if (o?.lens) this.site.lens.set(o.lens as AudienceLens);
    });

    effect(() => {
      const p = this.portfolio();
      if (!p) return;
      this.seo.write(p.seo, { title: `${p.fullName} – for you`, description: p.headline }, this.site.media());
      this.seo.noindex(true);
    });
    this.destroy.onDestroy(() => this.seo.noindex(false));
  }

  /** The sections on this page are the page's, not the owner's `sections[]`: one each, in this order. */
  section(kind: SectionKind): PortfolioSection {
    return { kind, key: `share-${kind.toLowerCase()}`, order: 0, isVisible: true };
  }

  kinds(w: WorkItemSummary): string {
    return w.facets.map(f => label(FACET, f)).join(', ');
  }

  facetKinds = facetKinds;
  paragraphs = paragraphs;
  tier = (t: string) => label(SKILL_TIER, t);
}
