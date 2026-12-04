import { DOCUMENT, DatePipe, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, PLATFORM_ID, RESPONSE_INIT, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Brand, Icon, WorkCard } from 'design';
import { catchError, combineLatest, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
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
import { brandKey, facetKinds, FACET, label, paragraphs, socialName } from '../sections/labels';
import { LanguagesSection } from '../sections/languages-section';
import { SkillsSection } from '../sections/skills-section';
import { TestimonialsSection } from '../sections/testimonials-section';
import { NotFound } from './not-found';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';
import { LocalTime } from '../shell/local-time';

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
    LanguagesSection, TestimonialsSection, ContactSection, PageState, NotFound, Media, DatePipe, RouterLink, Icon, Brand, LocalTime, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (portfolio(); as p) {
      <article class="share">
        <!-- The sheet's banner (section 13): who sent it, what is highlighted, how long it holds and
             what an opening records - then the way to the highlighted. The owner's own label for the
             link is theirs and is never shown here. -->
        <aside class="banner" [attr.aria-label]="'About this link' | t">
          <div class="banner__words">
            @if (preview()) {
              <p class="banner__from">{{ 'Draft preview' | t }}</p>
              <p class="banner__line">{{ 'This is how the piece reads before it is published - only this link opens it.' | t }}</p>
              @if (daysLeft(); as d) { <p class="banner__small">{{ (d === 1 ? 'The link works for one more day.' : 'The link works for {n} more days.') | t: { n: d } }}</p> }
            } @else {
              <p class="banner__from">{{ 'Sent by {name}' | t: { name: firstName(p.fullName) } }}</p>
              @if (highlightedCount(); as n) { <p class="banner__line">{{ (n === 1 ? 'One piece is highlighted for you - start there.' : '{n} pieces are highlighted for you - start there.') | t: { n: n } }}</p> }
              <p class="banner__small">
                @if (daysLeft(); as d) {{{ (d === 1 ? 'The link works for one more day.' : 'The link works for {n} more days.') | t: { n: d } }} }{{ 'Each opening is counted - when, from which country, and which pieces were read. No cookies, and nothing that names you.' | t }}
              </p>
            }
          </div>
          @if (preview() && work().length) {
            <button type="button" class="folio-button folio-button--primary folio-button--small banner__go" (click)="toWork()">{{ 'Open the piece' | t }} <folio-icon name="arrow" /></button>
          } @else if (highlightedCount()) {
            <button type="button" class="folio-button folio-button--primary folio-button--small banner__go" (click)="toWork()">{{ 'Open the highlighted' | t }} <folio-icon name="arrow" /></button>
          }
        </aside>

        <!-- Then Home's head on the link's words (the sheet's frame, section 13): the portrait card
             a step down with the name and the local time, and the card with the line written for
             this reader, the letter and the two ways on. Home's own measures, so the two read as
             one site. -->
        <header class="intro" aria-labelledby="share-title">
          <div class="intro__left">
            <div class="pcard">
              <div class="pcard__img">
                @if (portrait(); as a) {
                  <folio-media [ref]="a" sizes="(min-width: 960px) 380px, 72vw" [priority]="true" />
                } @else {
                  <span class="pcard__initials" aria-hidden="true">{{ initials() }}</span>
                }
              </div>
              <div class="pcard__cap"><span class="pcard__name">{{ p.fullName }}</span><folio-local-time class="pcard__time" [offset]="false" /></div>
            </div>
            <!-- On a phone the name and the city stand beside the portrait; the card says them above 600px. -->
            <div class="intro__id">
              <p class="intro__who"><b>{{ p.fullName }}</b></p>
              @if (site.profession() || p.location) {
                <p class="intro__city">@if (site.profession(); as f) {<span>{{ f.title }}</span>}@if (p.location) {<span>{{ p.location }}</span>}</p>
              }
            </div>
            @if (socials().length) {
              <ul class="intro__links" [attr.aria-label]="'Elsewhere' | t">
                @for (s of socials(); track s.url) {
                  <li>
                    <a class="intro__link" [href]="s.url" rel="me noopener" target="_blank" [attr.aria-label]="s.name" [attr.title]="s.name">
                      @if (s.brand) { <folio-brand [icon]="s.brand" [name]="s.name" /> } @else { <span class="intro__tile"><folio-icon name="external" /></span> }
                    </a>
                  </li>
                }
              </ul>
            }
          </div>

          <div class="intro__right">
            <div class="tcard">
              <p class="intro__who intro__who--for">
                <b>{{ (preview() ? 'Draft preview' : lensTitle()) | t }}</b>
                @if (site.profession(); as f) { <span>{{ f.title }}</span> }
              </p>
              <h1 class="intro__thesis" id="share-title">{{ opened()?.headline || p.headline || p.fullName }}</h1>
              @if (opened()?.introMessage; as letter) {
                <div class="intro__lede">@for (para of paragraphs(letter); track $index) { <p>{{ para }}</p> }</div>
              }
              <div class="intro__actions">
                <button type="button" class="folio-button folio-button--primary" (click)="toWork()">{{ (highlightedCount() ? 'See the highlighted' : 'See the work') | t }} <folio-icon name="arrow" /></button>
                <button type="button" class="folio-button" (click)="toContact()">{{ 'Get in touch' | t }}</button>
              </div>
            </div>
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
                  [cta]="'Read the case study' | t"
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
          <folio-contact-section id="share-contact" [section]="section('Contact')" [contact]="p.contact" density="full" />
        </div>

        <footer class="share__foot">
          <folio-icon name="clock" />
          <p>
            @if (preview()) {{{ 'A draft preview, made from the editor. It is not listed anywhere' | t }}} @else {{{ 'Sent by {name}. This page was made for you and is not listed anywhere' | t: { name: p.fullName } }}}@if (opened()?.expiresAt; as until) {{{ '; it stays open until {date}' | t: { date: (until | date: 'd MMMM yyyy') } }}}.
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
          <folio-page-state [problem]="pr" [retry]="again" unreadable="The link could not be opened just now." />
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

    /* The banner (sheet .share): a note about the link on the accent's soft ground, before the page. */
    .banner {
      display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 16px;
      margin-block-start: 16px; padding: 16px 20px;
      border: 1px solid color-mix(in oklab, var(--folio-accent) 24%, transparent); border-radius: 14px;
      background: var(--folio-accent-soft);
    }
    .banner__words { display: grid; gap: 4px; min-inline-size: 0; flex: 1 1 28rem; }
    .banner p { margin: 0; }
    .banner__from { font-family: var(--folio-font-mono); font-size: 0.75rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-muted); }
    .banner__line { font-size: 1.03125rem; font-weight: 600; letter-spacing: -0.01em; line-height: 1.4; color: var(--folio-text-title); }
    .banner__small { font-size: 0.875rem; line-height: 1.5; color: var(--folio-text-muted); max-inline-size: 72ch; }
    @media (max-width: 599.98px) {
      .banner { padding: 14px 16px; }
      .banner__go { inline-size: 100%; }
    }

    /* ---- the head: Home's opening, two cards on a stair ---------------------------------- */
    .intro { display: grid; gap: 16px; padding-block: 24px 48px; align-items: start; }
    @media (min-width: 760px) {
      .intro { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); column-gap: 32px; padding-block: 24px 64px; }
      .intro__left { margin-block-start: 24px; }
    }
    @media (min-width: 960px) {
      .intro { column-gap: 56px; padding-block: 24px 80px; }
      .intro__left { margin-block-start: 32px; }
    }
    .intro__left { display: grid; gap: 14px; justify-items: start; }
    .intro__id { display: none; }
    .pcard { inline-size: 100%; padding: 8px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); box-shadow: var(--folio-shadow-card); }
    .pcard__img { position: relative; display: grid; aspect-ratio: 4 / 5; overflow: hidden; border-radius: 8px; background: var(--folio-raised); }
    .pcard__img::after { content: ''; position: absolute; inset: 0; border-radius: inherit; box-shadow: inset 0 0 0 1px rgb(10 10 10 / 0.08); pointer-events: none; }
    :host-context([data-theme='dark']) .pcard__img::after { box-shadow: inset 0 0 0 1px rgb(255 255 255 / 0.06); }
    .pcard__cap { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; padding: 12px 8px 4px; min-inline-size: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .pcard__name { color: var(--folio-text-title); font-weight: 500; min-inline-size: 0; overflow-wrap: anywhere; }
    .pcard__time { flex: none; font-size: inherit; }
    @media (max-width: 959.98px) { .pcard__time { display: none; } }
    .pcard__img folio-media { inline-size: 100%; block-size: 100%; }
    .pcard__img ::ng-deep img { inline-size: 100%; block-size: 100%; object-fit: cover; }
    .pcard__initials { place-self: center; font-size: 3rem; font-weight: 600; color: var(--folio-text-faint); }
    .intro__links { display: flex; flex-wrap: wrap; gap: 8px; margin: 0; padding: 0; list-style: none; --brand-size: 40px; }
    .intro__link { display: block; border-radius: 10px; transition: scale 120ms var(--folio-ease); }
    .intro__link:active { scale: 0.94; }
    .intro__link folio-brand, .intro__link .intro__tile { transition: background-color var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease); }
    .intro__link:hover folio-brand, .intro__link:hover .intro__tile, .intro__link:active folio-brand, .intro__link:active .intro__tile { border-color: var(--folio-control); background: var(--folio-raised); }
    .intro__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .intro__tile { display: grid; place-items: center; inline-size: 40px; block-size: 40px; border: 1px solid var(--folio-edge); border-radius: 10px; background: var(--folio-surface); color: var(--folio-text-title); }
    .intro__tile folio-icon { inline-size: 22px; block-size: 22px; vertical-align: 0; }

    .intro__right { display: grid; gap: 16px; justify-items: start; }
    @media (min-width: 760px) { .intro__right { margin-block-start: 64px; } }
    @media (min-width: 960px) { .intro__right { margin-block-start: 96px; } }
    .tcard { display: grid; gap: 16px; justify-items: start; inline-size: 100%; padding: 18px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-card); background: var(--folio-surface); }
    @media (min-width: 600px) { .tcard { padding: 24px; gap: 18px; } }
    .intro__who { margin: 0; display: flex; flex-wrap: wrap; gap: 2px 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .intro__who b { color: var(--folio-text-title); font-weight: 500; }
    .intro__who > * + *::before { content: '·'; margin-inline: 8px; }
    .intro__thesis { margin: 0; font-size: clamp(1.875rem, 1.1rem + 2.4vw, 3rem); font-weight: 500; line-height: 1.04; letter-spacing: -0.04em; color: var(--folio-text-title); text-wrap: balance; max-inline-size: 15ch; }
    .intro__lede { display: grid; gap: 10px; max-inline-size: 48ch; font-size: clamp(1rem, 0.95rem + 0.3vw, 1.125rem); line-height: 1.55; color: var(--folio-text-muted); text-wrap: pretty; }
    .intro__lede p { margin: 0; }
    .intro__actions { display: flex; flex-wrap: wrap; gap: 10px; margin-block-start: 4px; }
    .intro__city { margin: 0; font-size: 0.9375rem; color: var(--folio-text-muted); }
    .intro__city > * + *::before { content: '·'; margin-inline: 6px; }

    /* The phone, as Home's: the portrait a 96px tile beside the name and the city; the words on
       the paper, not in a card; two buttons share the width (one under the other in Georgian).
       The line for this reader stays - it is what this page is, where Home's repeats the name. */
    @media (max-width: 599.98px) {
      .intro { gap: 20px; padding-block: 20px 40px; }
      .intro__left { grid-template-columns: 96px minmax(0, 1fr); column-gap: 14px; align-items: center; }
      .pcard { inline-size: 96px; padding: 4px; border-radius: 12px; }
      .pcard__cap { display: none; }
      .intro__id { display: grid; gap: 6px; min-inline-size: 0; }
      /* The name and the face stand beside the portrait already; the card's line keeps who it is for. */
      .intro__who--for > span { display: none; }
      .intro__links { grid-column: 1 / -1; }
      .tcard { padding: 0; border: 0; background: transparent; gap: 14px; }
      .intro__thesis { font-size: 1.875rem; max-inline-size: none; }
      .intro__lede { font-size: 1.03125rem; max-inline-size: none; }
      .intro__actions { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); inline-size: 100%; gap: 10px; }
      .intro__actions .folio-button { inline-size: 100%; }
      :host-context([lang='ka']) .intro__actions { grid-template-columns: minmax(0, 1fr); }
    }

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
  /** "Onise" - the banner names the sender as a person signs a note, by the first name. */
  firstName(full: string | null | undefined): string { return (full ?? '').trim().split(/\s+/)[0] ?? ''; }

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

  /** The reader's language, which the person and the work are read in. */
  private readonly language$ = toObservable(this.site.language).pipe(distinctUntilChanged());

  /**
   * Opening records the view; the portfolio and the work follow once the link is known to open,
   * in the reader's language - and again in the other when they switch, without opening the link
   * a second time: the owner is told about views, and a change of language is not one. The page
   * stays on what it has while the other language arrives.
   */
  private readonly loaded = toSignal(
    combineLatest([toObservable(this.token), toObservable(this.attempt)]).pipe(
      switchMap(([token]) =>
        token
          ? this.api.shareOpen(token).pipe(
              switchMap(opened =>
                this.language$.pipe(
                  switchMap(language =>
                    combineLatest([
                      this.api.sharePortfolio(token, language),
                      this.api.shareWork(token, language).pipe(catchError(() => of([] as WorkItemSummary[])))
                    ])
                  ),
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

  /** A draft preview the owner opened from the editor, not a link anyone was sent. */
  readonly preview = computed(() => this.opened()?.isPreview === true);

  /** How many pieces the owner put first for this reader; null when none. */
  readonly highlightedCount = computed(() => this.opened()?.highlighted?.length || null);

  /** Whole days until the link stops working, counted from now; null when it does not end. */
  readonly daysLeft = computed(() => {
    const until = this.opened()?.expiresAt;
    if (!until) return null;
    const days = Math.ceil((new Date(until).getTime() - Date.now()) / 86_400_000);
    return days > 0 ? days : null;
  });

  /** The lens the owner chose for this reader, as the CV's chips name it. */
  readonly lensTitle = computed(() => ({ Recruiter: 'For a recruiter', Engineer: 'For an engineer', Client: 'For a client' } as Record<string, string>)[this.opened()?.lens ?? ''] ?? 'For you');

  /** To the work: the highlighted pieces come first in it. */
  toWork(): void {
    this.doc.getElementById('share-work')?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  /** To the way of reaching the owner, at the end of this page - the reader stays on it. */
  toContact(): void {
    this.doc.getElementById('share-contact')?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  /** The owner's places elsewhere, as Home's opening lists them. */
  readonly socials = computed(() =>
    (this.portfolio()?.contact?.socials ?? []).slice(0, 5).map(s => ({
      url: s.url, name: s.label || socialName(s.kind, s.url), brand: brandKey(s.kind, s.url)
    })));

  /** The letters that stand in for a portrait the owner has not added. */
  readonly initials = computed(() =>
    (this.portfolio()?.fullName ?? '').split(/\s+/).map(w => w[0] ?? '').join('').slice(0, 2).toUpperCase() || '·');

  private readonly doc = inject(DOCUMENT);

  cover(w: WorkItemSummary) {
    return cardCover(w.coverImage, this.inBrowser);
  }

  kinds(w: WorkItemSummary): string {
    return w.facets.map(f => label(FACET, f)).join(', ');
  }

  facetKinds = facetKinds;
  paragraphs = paragraphs;
}
