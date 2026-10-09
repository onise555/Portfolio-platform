import { DatePipe, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, PLATFORM_ID, RESPONSE_INIT, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon, WorkCard } from 'design';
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
import { TPipe } from '../copy-pipe';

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
    LanguagesSection, TestimonialsSection, ContactSection, PageState, NotFound, Media, DatePipe, RouterLink, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (portfolio(); as p) {
      <article class="share">
        <header class="letter folio-band-dark" aria-labelledby="share-title">
          <div class="letter__inner">
            <div class="letter__from">
              @if (portrait(); as a) { <folio-media class="letter__portrait" [ref]="a" sizes="48px" crop="1 / 1" [priority]="true" /> }
              <h1 class="letter__title" id="share-title">{{ 'Sent by {name}' | t: { name: p.fullName } }}</h1>
            </div>
            @if (opened()?.headline || p.headline; as line) { <p class="letter__headline">{{ line }}</p> }
            @if (opened()?.introMessage; as letter) {
              <div class="letter__body">
                @for (para of paragraphs(letter); track $index) { <p>{{ para }}</p> }
              </div>
            }
            <p class="letter__facts">
              @if (p.location) { <span>{{ p.location }}</span> }
              @if (p.contact.email) { <a [href]="'mailto:' + p.contact.email">{{ p.contact.email }}</a> }
            </p>
          </div>
        </header>

        @if (work().length) {
          <section class="share__work" aria-labelledby="share-work">
            <h2 class="share__heading" id="share-work">{{ opened()?.highlighted?.length ? ('What I would show you first' | t) : ('The work' | t) }}</h2>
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
                  [award]="awardFor(w)"
                  [lead]="first && work().length > 1"
                  [size]="first && work().length > 1 ? 'wide' : 'standard'"
                  [style.view-transition-name]="'work-' + w.id" />
              }
            </div>
          </section>
        }

        <div class="share__person">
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
        </div>

        <footer class="share__foot">
          <folio-icon name="clock" />
          <p>
            {{ 'Sent by {name}. This page was made for you and is not listed anywhere' | t: { name: p.fullName } }}@if (opened()?.expiresAt; as until) {{{ '; it stays open until {date}' | t: { date: (until | date: 'd MMMM yyyy') } }}}.
          </p>
        </footer>
      </article>
    } @else if (problem(); as pr) {
      @switch (kind(pr)) {
        @case ('missing') {
          <folio-not-found />
        }
        @case ('gone') {
          <section class="gone" aria-labelledby="gone-title">
            <p class="gone__code">410</p>
            <h1 class="gone__title" id="gone-title">{{ 'This link has expired.' | t }}</h1>
            <p class="gone__text">{{ 'Links are sent for a while, not forever. Ask for a new one, or read the public site.' | t }}</p>
            <a class="folio-link" routerLink="/">{{ 'The public site' | t }} <folio-icon name="arrow" /></a>
          </section>
        }
        @default {
          <folio-page-state [problem]="pr" [retry]="again" />
        }
      }
    } @else {
      <folio-page-state loading="Opening the link" shape="home" />
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter));
      margin-inline: auto;
      padding-inline: var(--folio-gutter);
    }

    /* The letter: the owner's words to this reader, before anything else - the page's one dark
       band (the rest stays on paper), its ground carried out to both edges of the window by a
       border image, which paints past the box without widening the page. */
    .letter {
      border-image: conic-gradient(var(--folio-bg) 0 0) fill 0 // 0 100vmax;
      padding-block: var(--folio-space-6);
    }
    .letter__inner { display: grid; gap: var(--folio-space-3); max-inline-size: 46rem; }
    .letter__from { display: flex; align-items: center; gap: var(--folio-space-3); }
    .letter__portrait { inline-size: 48px; flex-shrink: 0; border-radius: 50%; box-shadow: 0 0 0 1px var(--folio-border); }
    .letter__title { margin: 0; font-size: var(--folio-step-4); line-height: 1.1; letter-spacing: -0.02em; color: var(--folio-text-title); text-wrap: balance; }
    .letter__headline { margin: 0; font-size: var(--folio-step-1); line-height: 1.45; color: var(--folio-text-muted); max-inline-size: 52ch; }
    .letter__body { display: grid; gap: var(--folio-space-3); margin-block-start: var(--folio-space-3); padding-block-start: var(--folio-space-4); border-block-start: 1px solid var(--folio-border); }
    .letter__body p { margin: 0; font-family: var(--folio-font-display); font-size: var(--folio-step-2); line-height: 1.4; letter-spacing: -0.01em; color: var(--folio-text-title); max-inline-size: 40ch; text-wrap: pretty; }
    .letter__facts { display: flex; flex-wrap: wrap; gap: var(--folio-space-1) var(--folio-space-4); margin: var(--folio-space-3) 0 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .letter__facts a { color: var(--folio-accent); font-weight: 600; text-decoration: none; }

    .share__work { padding-block: var(--folio-section) calc(var(--folio-section) / 2); }
    .share__heading { margin: 0 0 var(--folio-space-4); font-size: var(--folio-step-2); line-height: 1.2; letter-spacing: -0.01em; color: var(--folio-text-title); }
    .share__grid { display: grid; grid-template-columns: minmax(0, 1fr); gap: var(--folio-space-5) var(--folio-space-4); }
    @media (min-width: 768px) {
      .share__grid { grid-template-columns: repeat(2, minmax(0, 1fr)); align-items: start; }
      .share__grid > .lead { grid-column: 1 / -1; }
    }
    @media (min-width: 1100px) {
      .share__grid { grid-template-columns: repeat(3, minmax(0, 1fr)); }
      .share__grid > .lead { grid-column: span 2; grid-row: span 2; }
    }

    .share__person { display: block; }
    /* The person opens under a rule here: the work comes before it, not a page title. */
    .share__person > folio-about-section { border-block-start: 1px solid var(--folio-border); padding-block-start: calc(var(--folio-section) / 2); }

    .share__foot {
      display: flex;
      gap: var(--folio-space-2);
      align-items: flex-start;
      padding-block: var(--folio-space-4) var(--folio-section);
      border-block-start: 1px solid var(--folio-border);
      color: var(--folio-text-faint);
      font-size: var(--folio-step--1);
    }
    .share__foot folio-icon { inline-size: 16px; block-size: 16px; flex-shrink: 0; margin-block-start: 0.15em; }
    .share__foot p { margin: 0; max-inline-size: 60ch; }

    .gone { display: grid; gap: var(--folio-space-3); justify-items: start; padding-block: var(--folio-space-7) var(--folio-section); max-inline-size: 40rem; }
    .gone__code { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); color: var(--folio-text-faint); }
    .gone__title { margin: 0; font-size: var(--folio-step-5); line-height: 1.05; letter-spacing: -0.025em; color: var(--folio-text-title); }
    .gone__text { margin: 0; font-size: var(--folio-step-1); color: var(--folio-text-muted); line-height: 1.5; }
    .gone a { min-block-size: 44px; }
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

  /** The award a piece carries, for the card's chip: the first the site lists for it. */
  awardFor(w: WorkItemSummary): string | null {
    return this.site.awards().find(a => a.workSlug === w.slug)?.title ?? null;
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
