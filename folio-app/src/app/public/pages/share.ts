import { DatePipe, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, PLATFORM_ID, RESPONSE_INIT, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { WorkCard } from 'design';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import {
  ApiProblem, AudienceLens, PortfolioSection, PublicPortfolio, SectionKind, ShareLinkOpened, WorkItemSummary
} from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Media } from '../media/media';
import { cardCover } from '../media/cover';
import { AboutSection } from '../sections/about-section';
import { AwardsSection } from '../sections/awards-section';
import { CertificatesSection } from '../sections/certificates-section';
import { ContactSection } from '../sections/contact-section';
import { EducationSection } from '../sections/education-section';
import { ExperienceSection } from '../sections/experience-section';
import { facetKinds, FACET, label, paragraphs } from '../sections/labels';
import { LanguagesSection } from '../sections/languages-section';
import { SkillsSection } from '../sections/skills-section';
import { TestimonialsSection } from '../sections/testimonials-section';
import { NotFound } from './not-found';
import { PageState } from './page-state';

interface Opened {
  opened: ShareLinkOpened | null;
  portfolio: PublicPortfolio | null;
  work: WorkItemSummary[];
  problem: ApiProblem | null;
}

const NOTHING: Opened = { opened: null, portfolio: null, work: [], problem: null };

/**
 * The share link - FRONTEND-DESIGN §14. `/s/{token}`: the whole portfolio, tailored for the
 * one person it was sent to.
 *
 * Opening the link records a view and says which lens the owner chose and which pieces to lead
 * with; the portfolio arrives already narrowed - the link's headline and bio in place of the
 * owner's, skills and history trimmed to the practices the link is about - and the work is
 * what the link may reach, drafts included only when it says so. So this is Home's parts on a
 * different data source: the intro message as a short letter above the name, the portrait, the
 * pieces the owner highlighted first with their facts, then the whole person - history,
 * certificates, awards, languages, skills and references. No face switch - the owner chose - and
 * `noindex` from the first moment, a link that does not open included, because a page sent to
 * one person is not for the index. The lens the link chose holds while the page is up and goes
 * when the reader leaves; it is the owner's choice for this page, not the reader's for the site.
 *
 * The answer is read by its code: a token nothing answers to is the 404 page with a 404 status;
 * an expired or withdrawn one says so with 410; a failure to reach the API offers to try again.
 * The owner's own label for the link ("for Acme's recruiter") is never shown to its reader.
 */
@Component({
  selector: 'folio-share',
  imports: [
    WorkCard, AboutSection, SkillsSection, ExperienceSection, EducationSection, CertificatesSection, AwardsSection,
    LanguagesSection, TestimonialsSection, ContactSection, PageState, NotFound, Media, DatePipe, RouterLink
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (portfolio(); as p) {
      <article class="share">
        @if (opened()?.introMessage; as letter) {
          <section class="share__letter" aria-label="A note for you">
            @for (para of paragraphs(letter); track $index) { <p>{{ para }}</p> }
            <p class="share__from">{{ p.fullName }}</p>
          </section>
        }

        <header class="share__head">
          <div class="share__who">
            @if (portrait(); as a) { <folio-media class="share__portrait" [ref]="a" sizes="72px" crop="1 / 1" [priority]="true" /> }
            <h1 class="share__name">{{ p.fullName }}</h1>
          </div>
          @if (opened()?.headline || p.headline; as line) { <p class="share__headline">{{ line }}</p> }
          <p class="share__facts">
            @if (p.location) { <span>{{ p.location }}</span> }
            @if (p.contact.email) { <a [href]="'mailto:' + p.contact.email">{{ p.contact.email }}</a> }
          </p>
        </header>

        @if (work().length) {
          <section class="share__work" aria-labelledby="share-work">
            <h2 class="share__title" id="share-work">{{ opened()?.highlighted?.length ? 'What I would show you first' : 'The work' }}</h2>
            <div class="share__grid">
              @for (w of work(); track w.id; let first = $first) {
                @let c = cover(w);
                <folio-work-card
                  [title]="w.title"
                  [summary]="w.summary"
                  [kind]="kinds(w)"
                  [kinds]="facetKinds(w.facets)"
                  [facts]="w.facts ?? []"
                  [href]="'/s/' + token() + '/work/' + w.slug"
                  [coverUrl]="c?.url ?? null"
                  [coverAlt]="c?.alt ?? ''"
                  [coverWidth]="c?.width ?? null"
                  [coverHeight]="c?.height ?? null"
                  [coverSources]="c?.sources ?? []"
                  [coverColor]="c?.color ?? null"
                  [coverBlur]="c?.blur ?? null"
                  [eager]="first"
                  [publishedAt]="w.publishedAt ?? null"
                  [language]="w.primaryLanguage"
                  [lead]="first && work().length > 1"
                  [style.view-transition-name]="'work-' + w.id" />
              }
            </div>
          </section>
        }

        <folio-about-section [section]="section('About')" [portfolio]="p" density="full" />
        @if (p.experience.length) { <folio-experience-section [section]="section('Experience')" [entries]="p.experience" density="full" /> }
        @if (p.education.length) { <folio-education-section [section]="section('Education')" [entries]="p.education" density="full" /> }
        @if (p.certificates.length) { <folio-certificates-section [section]="section('Certificates')" [entries]="p.certificates" density="full" /> }
        @if (site.awards().length) { <folio-awards-section [section]="section('Awards')" [awards]="site.awards()" density="full" /> }
        @if (p.languages.length) { <folio-languages-section [section]="section('Languages')" [languages]="p.languages" density="full" /> }
        @if (p.skills.length) { <folio-skills-section [section]="section('Skills')" [skills]="p.skills" density="full" /> }
        @if (site.testimonials().length) {
          <folio-testimonials-section [section]="section('Testimonials')" [feedback]="site.testimonials()" [state]="site.feedbackState()" density="full" />
        }
        <folio-contact-section [section]="section('Contact')" [contact]="p.contact" density="full" />

        <footer class="share__foot">
          <p>
            Sent by {{ p.fullName }}. This page was made for you and is not listed anywhere@if (opened()?.expiresAt; as until) {; it stays open until {{ until | date: 'd MMMM yyyy' }}}.
          </p>
        </footer>
      </article>
    } @else if (problem(); as pr) {
      @switch (kind(pr)) {
        @case ('missing') {
          <folio-not-found />
        }
        @case ('gone') {
          <div class="share__gone">
            <h1>This link has expired.</h1>
            <p>Links are sent for a while, not forever. Ask for a new one, or read the public site.</p>
            <p><a routerLink="/">The public site</a></p>
          </div>
        }
        @default {
          <folio-page-state [problem]="pr" [retry]="again" />
        }
      }
    } @else {
      <folio-page-state loading="Opening the link…" shape="home" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding-inline: var(--folio-space-4); }

    /* The letter: the owner's words to this reader, before anything else. */
    .share__letter { max-inline-size: 52ch; padding-block: var(--folio-space-5) 0; }
    .share__letter p { margin: 0 0 var(--folio-space-3); font-size: var(--folio-step-1); line-height: 1.5; }
    .share__from { color: var(--folio-text-muted); font-size: var(--folio-step-0); }

    .share__head { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-5) var(--folio-space-5); max-inline-size: 60ch; }
    .share__who { display: flex; align-items: center; gap: var(--folio-space-3); }
    .share__portrait { inline-size: 72px; border-radius: 50%; box-shadow: 0 0 0 1px var(--folio-border); flex-shrink: 0; }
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

    .share__foot { padding-block: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .share__foot p { margin: 0; }

    .share__gone { padding-block: var(--folio-space-7); max-inline-size: 48ch; display: grid; gap: var(--folio-space-3); }
    .share__gone h1 { font-size: var(--folio-step-3); }
    .share__gone p { margin: 0; color: var(--folio-text-muted); }
    .share__gone a { display: inline-flex; align-items: center; min-block-size: 44px; color: var(--folio-text); }
  `
})
export class SharePage {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);
  private readonly destroy = inject(DestroyRef);
  /** Present only under the server render: the status the response will carry. */
  private readonly response = inject(RESPONSE_INIT, { optional: true });
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly token = toSignal(this.route.paramMap.pipe(map(p => p.get('token') ?? '')), { initialValue: '' });

  /** "Try again" after the API could not be reached opens the link again. */
  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  /** Opening records the view; the portfolio and the work follow once the link is known to open. */
  private readonly loaded = toSignal(
    combineLatest([toObservable(this.token), toObservable(this.attempt)]).pipe(
      switchMap(([token]) =>
        token
          ? this.api.shareOpen(token).pipe(
              switchMap(opened =>
                combineLatest([this.api.sharePortfolio(token), this.api.shareWork(token).pipe(catchError(() => of([] as WorkItemSummary[])))]).pipe(
                  map(([portfolio, work]) => ({ opened, portfolio, work, problem: null }) as Opened)
                )
              ),
              catchError((problem: ApiProblem) => of({ ...NOTHING, problem } as Opened)),
              startWith(NOTHING)
            )
          : of(NOTHING)
      )
    ),
    { initialValue: NOTHING }
  );

  readonly opened = computed(() => this.loaded().opened);
  readonly portfolio = computed(() => this.loaded().portfolio);
  readonly problem = computed(() => this.loaded().problem);

  /** The portrait, from the link's own read of the portfolio. */
  readonly portrait = computed(() => {
    const p = this.portfolio();
    return p?.avatarId ? p.media.find(m => m.id === p.avatarId) ?? null : null;
  });

  /** The pieces the owner highlighted first, in the owner's order, then the rest. */
  readonly work = computed(() => {
    const all = this.loaded().work;
    const lead = this.opened()?.highlighted ?? [];
    const rank = (w: WorkItemSummary) => { const i = lead.indexOf(w.id); return i < 0 ? lead.length : i; };
    return [...all].sort((a, b) => rank(a) - rank(b));
  });

  constructor() {
    // The data arrived tailored: the face stays off while this page is up, and the lens is the
    // owner's choice for this page - the reader's own comes back when they leave it.
    this.site.unfaced.set(true);
    const lensBefore = this.site.lens();
    this.destroy.onDestroy(() => {
      this.site.unfaced.set(false);
      this.site.lens.set(lensBefore);
    });

    // Closed to the index from the start: a token that does not open is no more for a crawler
    // than one that does.
    this.seo.noindex(true);
    this.destroy.onDestroy(() => this.seo.noindex(false));

    effect(() => {
      const o = this.opened();
      if (o?.lens) this.site.lens.set(o.lens as AudienceLens);
    });

    effect(() => {
      const p = this.portfolio();
      if (!p) return;
      this.seo.write(p.seo, { title: `${p.fullName} – for you`, description: p.headline, image: this.portrait() }, this.site.media());
    });

    effect(() => {
      const pr = this.problem();
      if (!pr) return;
      if (this.kind(pr) === 'gone' && this.response) this.response.status = 410;
      if (this.kind(pr) !== 'missing') this.seo.write(null, { title: 'This link does not open' });
    });
  }

  /** What the refusal means for the reader, by the API's code rather than its status alone. */
  kind(p: ApiProblem): 'missing' | 'gone' | 'other' {
    if (p.code === 'sharelink.inactive' || p.code === 'sharelink.revoked' || p.code === 'sharelink.expired' || p.status === 410) return 'gone';
    if (p.code === 'sharelink.not_found' || p.code === 'sharelink.token' || p.status === 404) return 'missing';
    return 'other';
  }

  /** The sections on this page are the page's, not the owner's `sections[]`: one each, in this order. */
  section(kind: SectionKind): PortfolioSection {
    return { kind, key: `share-${kind.toLowerCase()}`, order: 0, isVisible: true };
  }

  cover(w: WorkItemSummary) {
    return cardCover(w.coverImage, this.inBrowser);
  }

  kinds(w: WorkItemSummary): string {
    return w.facets.map(f => label(FACET, f)).join(', ');
  }

  facetKinds = facetKinds;
  paragraphs = paragraphs;
}
