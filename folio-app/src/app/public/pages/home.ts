import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, PLATFORM_ID, computed, effect, inject, signal, viewChild
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon } from 'design';
import { Subscription } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { MediaRef, SectionKind, WorkItemSummary } from '../../core/api/models';
import { PROFESSION_PARAM, SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Media } from '../media/media';
import { cardCover } from '../media/cover';
import { AVAILABILITY, FACET, brandKey, label, socialName } from '../sections/labels';
import { forEngineers } from '../sections/hero';
import { PlatformSection } from '../sections/platform-section';
import { SectionHost } from '../sections/section-host';
import { PageState } from './page-state';

/** The bio's first sentence. */
function firstSentence(text: string | null | undefined): string | null {
  const t = text?.trim();
  if (!t) return null;
  return t.split(/(?<=[.!?…])\s+/)[0];
}

/**
 * Home, drawn 2026-10-08 from the reference the owner approved.
 *
 * The opening is a stair of two cards. Left: the portrait in a white card with a hairline edge,
 * and under it the owner's four places elsewhere as marks in their own colours. Right, one step
 * lower: the person in words - a mono line (name · face · city), the thesis at display size, the
 * bio's first sentence, two ways on and whether they are free - and under that card the faces as
 * chips, so a reader chooses who they are looking at where it changes what they see.
 *
 * Then the sections the owner left visible, in their order. Work: the lead piece wide, the next
 * four two to a row, each a cover with its meta, title and one line; and, when the face has a
 * film with a clip of its own, the film edge to edge. Skills: what the owner works with, as one
 * row of brand tiles. References: one, set large. Experience, education, certificates, awards,
 * languages: their teasers. About is not drawn twice - the bio is in the opening - and Contact is
 * the footer's. For the reader who builds things, how the site is built closes the page.
 */
@Component({
  selector: 'folio-home',
  imports: [RouterLink, Icon, Brand, Media, PageState, SectionHost, PlatformSection],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <!-- The opening: the portrait, and one step lower the words. -->
      <section class="intro folio-container" aria-labelledby="intro-title">
        <div class="intro__left">
          <div class="pcard" [style.view-transition-name]="'portrait'">
            <div class="pcard__img">
              @if (portrait(); as a) {
                <folio-media [ref]="a" sizes="(min-width: 960px) 380px, 72vw" [priority]="true" />
              } @else {
                <span class="pcard__initials" aria-hidden="true">{{ initials() }}</span>
              }
            </div>
          </div>
          @if (socials().length) {
            <ul class="intro__links" aria-label="Elsewhere">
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
            <p class="intro__who">
              <b>{{ p.fullName }}</b>
              @if (site.profession(); as f) { <span>{{ f.title }}</span> }
              @if (p.location) { <span>{{ p.location }}</span> }
            </p>
            <h1 class="intro__thesis" id="intro-title" [style.view-transition-name]="'profession-headline'">{{ thesis() }}</h1>
            @if (lede(); as l) { <p class="intro__lede">{{ l }}</p> }
            <div class="intro__actions">
              <a class="folio-button folio-button--primary" routerLink="/work" [queryParams]="site.carried()">See the work <folio-icon name="arrow" /></a>
              <a class="folio-button" routerLink="/contact" [queryParams]="site.carried()">Get in touch</a>
            </div>
            @if (free(); as note) {
              <p class="intro__free" [class.intro__free--closed]="!open()"><i class="intro__dot" aria-hidden="true"></i>{{ note }}</p>
            }
          </div>
          @if (site.professions().length > 1) {
            <nav class="intro__faces" aria-label="Viewing as">
              @for (f of site.professions(); track f.slug) {
                <a class="folio-chip" [routerLink]="[]" [queryParams]="faceQuery(f.slug)" queryParamsHandling="merge"
                   [attr.aria-current]="site.profession()?.slug === f.slug ? 'true' : null">{{ f.title }}</a>
              }
            </nav>
          }
        </div>
      </section>

      @for (b of blocks(); track b) {
        @switch (b) {
          @case ('Work') {
            <section class="work folio-container" aria-labelledby="work-title">
              <header class="head">
                <h2 class="head__title" id="work-title">Selected work</h2>
                @if (site.workTotal() > shown().length) {
                  <a class="folio-link" routerLink="/work" [queryParams]="site.carried()">All {{ site.workTotal() }} pieces <folio-icon name="arrow" /></a>
                }
              </header>

              @switch (site.workState()) {
                @case ('loading') {
                  <div class="grid" aria-hidden="true">
                    <div class="tile tile--lead"><span class="tile__cover folio-skeleton"></span></div>
                    <div class="tile"><span class="tile__cover folio-skeleton"></span><span class="sk folio-skeleton"></span></div>
                    <div class="tile"><span class="tile__cover folio-skeleton"></span><span class="sk folio-skeleton"></span></div>
                  </div>
                }
                @case ('failed') {
                  <div class="work__problem" role="alert">
                    <p>The work could not be read just now.</p>
                    <button type="button" class="folio-button" (click)="site.retry()">Try again</button>
                  </div>
                }
                @default {
                  @if (shown().length) {
                    <div class="grid">
                      @for (w of shown(); track w.item.id; let first = $first) {
                        <a class="tile" [class.tile--lead]="first" [routerLink]="['/work', w.item.slug]" [queryParams]="site.carried()">
                          <span class="tile__cover" [style.background-color]="w.cover?.color" [style.view-transition-name]="'work-' + w.item.id">
                            @if (w.cover; as c) {
                              <picture>
                                @for (s of c.sources; track s.type) { <source [type]="s.type" [srcset]="s.srcset" [attr.sizes]="first ? '(min-width: 1264px) 1200px, 100vw' : '(min-width: 1264px) 584px, (min-width: 760px) 50vw, 100vw'" /> }
                                <img [src]="c.url" [alt]="c.alt" [attr.width]="c.width" [attr.height]="c.height"
                                     [attr.loading]="first ? 'eager' : 'lazy'" [attr.fetchpriority]="first ? 'high' : null" decoding="async" />
                              </picture>
                            }
                          </span>
                          <span class="tile__text">
                            <span class="tile__meta">@for (m of w.meta; track $index) {<span>{{ m }}</span>}</span>
                            <span class="tile__title">{{ w.item.title }}</span>
                            <span class="tile__summary">{{ w.item.summary }}</span>
                            @if (first) { <span class="folio-link tile__go">Read the case study <folio-icon name="arrow" /></span> }
                          </span>
                        </a>
                      }
                    </div>
                  } @else {
                    <p class="work__empty">Nothing is published here yet.</p>
                  }
                }
              }
            </section>

            @if (film(); as f) {
              <section class="film folio-band-dark" data-band="dark" aria-label="Film: {{ f.title }}">
                <video #filmEl class="film__video" [src]="f.video.url" [attr.poster]="f.poster ?? null" muted loop playsinline preload="metadata"
                       [attr.aria-label]="f.video.altText ?? f.title" (loadedmetadata)="startFilm()"></video>
                <div class="film__shade" aria-hidden="true"></div>
                <div class="film__caption folio-container">
                  <p class="film__kind">Film@if (f.length) { · {{ f.length }}}</p>
                  <p class="film__title">{{ f.title }}</p>
                  <div class="film__actions">
                    <a class="folio-button folio-button--primary film__watch" [routerLink]="['/work', f.slug]" [queryParams]="site.carried()">Watch the case study <folio-icon name="arrow" /></a>
                    <button type="button" class="film__toggle" (click)="toggleFilm()" [attr.aria-label]="playing() ? 'Pause the film' : 'Play the film'">
                      <folio-icon [name]="playing() ? 'pause' : 'play'" />
                    </button>
                  </div>
                </div>
              </section>
            }
          }

          @case ('Skills') {
            @if (stack().length) {
              <section class="stack folio-container" aria-labelledby="stack-title">
                <header class="head"><h2 class="head__title head__title--small" id="stack-title">Works with</h2><a class="folio-link" routerLink="/about" [queryParams]="site.carried()" fragment="skills">Every skill <folio-icon name="arrow" /></a></header>
                <ul class="stack__list">
                  @for (s of stack(); track s.id) {
                    <li><a class="stack__item" routerLink="/about" [queryParams]="site.carried()" fragment="skills"><folio-brand [icon]="s.icon" [name]="s.name" />{{ s.name }}</a></li>
                  }
                </ul>
              </section>
            }
          }

          @case ('Testimonials') {
            @if (reference(); as r) {
              <section class="quote folio-container" aria-labelledby="quote-title">
                <h2 class="folio-visually-hidden" id="quote-title">A reference</h2>
                <figure class="quote__figure">
                  <blockquote class="quote__body"><p>{{ r.body }}</p></blockquote>
                  <figcaption class="quote__who">
                    <span class="quote__avatar" aria-hidden="true">{{ initialsOf(r.authorName) }}</span>
                    <span class="quote__name"><b>{{ r.authorName }}</b>@if (r.authorContext) {<span>{{ r.authorContext }}</span>}</span>
                    <a class="folio-link quote__more" routerLink="/about" [queryParams]="site.carried()" fragment="references">All references <folio-icon name="arrow" /></a>
                  </figcaption>
                </figure>
              </section>
            }
          }

          @default {
            <folio-section-host class="folio-container" [portfolio]="p" density="teaser" [only]="[b]" />
          }
        }
      }

      @if (engineer()) {
        <div class="folio-container"><folio-platform-section /></div>
      }
    } @else if (site.problem()) {
      <div class="folio-container"><folio-page-state [problem]="site.problem()" shape="home" /></div>
    } @else {
      <p class="folio-visually-hidden" role="status">Loading the portfolio</p>
      <div class="intro folio-container" aria-hidden="true">
        <div class="intro__left"><div class="pcard"><span class="pcard__img folio-skeleton"></span></div></div>
        <div class="intro__right"><div class="tcard tcard--sk">
          <span class="folio-skeleton" style="block-size: 12px; inline-size: 40%"></span>
          <span class="folio-skeleton" style="block-size: 52px; inline-size: 100%"></span>
          <span class="folio-skeleton" style="block-size: 52px; inline-size: 70%"></span>
          <span class="folio-skeleton" style="block-size: 48px; inline-size: 80%"></span>
          <span class="folio-skeleton" style="block-size: 44px; inline-size: 240px; border-radius: 10px"></span>
        </div></div>
      </div>
    }
  `,
  styles: `
    :host { display: block; overflow-x: clip; }

    /* ---- the opening: two cards on a stair --------------------------------------------- */
    .intro { display: grid; gap: 24px; padding-block: 12px 56px; align-items: start; }
    @media (min-width: 960px) {
      .intro { grid-template-columns: minmax(0, 4fr) minmax(0, 8fr); column-gap: 64px; padding-block: 40px 96px; }
    }
    .intro__left { display: grid; gap: 14px; justify-items: start; }
    .pcard {
      inline-size: 72%;
      padding: 8px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-card);
      background: var(--folio-surface);
      box-shadow: var(--folio-shadow-card);
    }
    @media (min-width: 960px) { .pcard { inline-size: 100%; } }
    .pcard__img { display: grid; aspect-ratio: 4 / 5; overflow: hidden; border-radius: 8px; background: var(--folio-raised); }
    .pcard__img folio-media { inline-size: 100%; block-size: 100%; }
    .pcard__img ::ng-deep img { inline-size: 100%; block-size: 100%; object-fit: cover; }
    .pcard__initials { place-self: center; font-size: 3rem; font-weight: 600; color: var(--folio-text-faint); }
    .intro__links { display: flex; gap: 8px; margin: 0; padding: 0; list-style: none; --brand-size: 40px; }
    .intro__link { display: block; border-radius: var(--folio-radius-tile); transition: translate var(--folio-duration-small) var(--folio-ease); }
    .intro__link:hover { translate: 0 -1px; }
    .intro__link:hover folio-brand, .intro__link:hover .intro__tile { border-color: var(--folio-control); }
    .intro__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .intro__tile { display: grid; place-items: center; inline-size: 40px; block-size: 40px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-tile); background: var(--folio-surface); color: var(--folio-text-title); }
    .intro__tile folio-icon { inline-size: 20px; block-size: 20px; vertical-align: 0; }

    .intro__right { display: grid; gap: 16px; justify-items: start; }
    @media (min-width: 960px) { .intro__right { margin-block-start: 104px; } }
    .tcard {
      display: grid;
      gap: 20px;
      justify-items: start;
      inline-size: 100%;
      padding: 20px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-card);
      background: var(--folio-surface);
    }
    @media (min-width: 600px) { .tcard { padding: 28px; } }
    .tcard--sk { gap: 16px; }
    .intro__who { margin: 0; display: flex; flex-wrap: wrap; gap: 2px 0; font-family: var(--folio-font-mono); font-size: 0.78125rem; letter-spacing: 0.06em; text-transform: uppercase; color: var(--folio-text-faint); }
    .intro__who b { color: var(--folio-text-title); font-weight: 500; }
    .intro__who > * + *::before { content: '·'; margin-inline: 8px; }
    .intro__thesis {
      margin: 0;
      font-size: clamp(2.125rem, 1.25rem + 2.6vw, 3.25rem);
      font-weight: 500;
      line-height: 1.02;
      letter-spacing: -0.04em;
      color: var(--folio-text-title);
      text-wrap: balance;
      max-inline-size: 15ch;
    }
    .intro__lede { margin: 0; max-inline-size: 48ch; font-size: 1.125rem; line-height: 1.55; color: var(--folio-text-muted); text-wrap: pretty; }
    .intro__actions { display: flex; flex-wrap: wrap; gap: 10px; margin-block-start: 4px; }
    .intro__free { margin: 0; display: flex; align-items: center; gap: 10px; max-inline-size: 52ch; font-size: 0.9375rem; line-height: 1.5; color: var(--folio-text-muted); }
    .intro__dot { flex: none; display: inline-block; inline-size: 8px; block-size: 8px; border-radius: 50%; background: var(--folio-signal); box-shadow: 0 0 0 3px color-mix(in oklab, var(--folio-signal) 22%, transparent); }
    .intro__free--closed .intro__dot { background: var(--folio-text-faint); box-shadow: none; }
    .intro__faces { display: flex; flex-wrap: wrap; gap: 8px; }

    /* ---- a block's heading, and the way onward at the other end ------------------------- */
    .head { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 8px 24px; margin-block-end: 28px; }
    .head__title { margin: 0; font-size: clamp(1.5rem, 1.25rem + 0.9vw, 2rem); font-weight: 600; letter-spacing: -0.03em; line-height: 1.1; color: var(--folio-text-title); }
    .head__title--small { font-size: 1.5rem; }

    /* ---- selected work ------------------------------------------------------------------ */
    .work { padding-block: 0 72px; }
    .grid { display: grid; gap: 32px; }
    @media (min-width: 760px) { .grid { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 40px 32px; } .tile--lead { grid-column: 1 / -1; } }

    .tile { display: grid; gap: 14px; align-content: start; color: inherit; text-decoration: none; min-inline-size: 0; }
    .tile__cover { position: relative; display: block; aspect-ratio: 3 / 2; overflow: hidden; border-radius: var(--folio-radius-media); background-color: var(--folio-raised); }
    .tile--lead .tile__cover { aspect-ratio: 4 / 3; border-radius: 12px; }
    @media (min-width: 760px) { .tile--lead .tile__cover { aspect-ratio: 21 / 9; } }
    .tile__cover picture { display: contents; }
    .tile__cover img { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; object-fit: cover; transition: scale 600ms var(--folio-ease); }
    .tile:hover .tile__cover img { scale: 1.03; }
    .tile__text { display: grid; gap: 6px; align-content: start; }
    .tile__meta { display: flex; flex-wrap: wrap; gap: 0; font-family: var(--folio-font-mono); font-size: 0.78125rem; letter-spacing: 0.06em; text-transform: uppercase; color: var(--folio-text-faint); }
    .tile__meta > span + span::before { content: '·'; margin-inline: 8px; }
    .tile__title { font-size: 1.25rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.25; color: var(--folio-text-title); transition: color var(--folio-duration-small) var(--folio-ease); }
    .tile:hover .tile__title { color: var(--folio-text-muted); }
    .tile__summary { color: var(--folio-text-muted); font-size: 0.9375rem; line-height: 1.5; max-inline-size: 56ch; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .tile__go { margin-block-start: 6px; }
    .tile:hover .tile__go folio-icon { translate: 3px 0; }
    @media (min-width: 960px) {
      .tile--lead .tile__text { grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); gap: 8px 48px; align-items: start; margin-block-start: 4px; }
      .tile--lead .tile__title { grid-row: 2; font-size: 1.875rem; letter-spacing: -0.03em; }
      .tile--lead .tile__summary { grid-column: 2; grid-row: 1 / span 3; font-size: 1.0625rem; -webkit-line-clamp: 3; max-inline-size: 46ch; }
      .tile--lead .tile__go { grid-row: 3; }
    }
    @media (max-width: 959px) { .tile--lead .tile__title { font-size: 1.5rem; } }
    .tile:focus-visible { outline: none; }
    .tile:focus-visible .tile__cover { outline: 2px solid var(--folio-focus); outline-offset: 3px; }
    .sk { display: block; block-size: 20px; inline-size: 50%; }
    .work__problem { display: grid; gap: 16px; justify-items: start; color: var(--folio-text-muted); }
    .work__problem p, .work__empty { margin: 0; color: var(--folio-text-muted); }

    /* ---- the film ------------------------------------------------------------------------- */
    .film { position: relative; display: grid; aspect-ratio: 21 / 9; min-block-size: 380px; max-block-size: 640px; margin-block: 0 72px; overflow: hidden; background: var(--folio-bg); }
    @media (max-width: 599px) { .film { aspect-ratio: 4 / 5; min-block-size: 0; } }
    .film__video { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; object-fit: cover; }
    .film__shade { position: absolute; inset: 0; background: linear-gradient(180deg, rgb(0 0 0 / 0) 40%, rgb(0 0 0 / 0.72) 100%); }
    .film__caption { position: relative; align-self: end; display: grid; gap: 10px; justify-items: start; padding-block: 0 32px; }
    @media (min-width: 960px) { .film__caption { padding-block-end: 48px; } }
    .film__kind { margin: 0; font-family: var(--folio-font-mono); font-size: 0.78125rem; letter-spacing: 0.06em; text-transform: uppercase; color: rgb(255 255 255 / 0.72); }
    .film__title { margin: 0; font-size: clamp(2rem, 1.3rem + 2.4vw, 3.25rem); font-weight: 600; letter-spacing: -0.035em; line-height: 1.05; color: #FFFFFF; }
    .film__actions { display: flex; gap: 10px; align-items: center; margin-block-start: 6px; }
    .film__watch { background: #FFFFFF; border-color: #FFFFFF; color: #0A0A0A; }
    .film__watch:hover { background: #E4E4E4 !important; border-color: #E4E4E4 !important; color: #0A0A0A !important; }
    .film__toggle {
      display: inline-grid; place-items: center;
      inline-size: 44px; block-size: 44px;
      border-radius: 50%;
      border: 1px solid rgb(255 255 255 / 0.35);
      background: rgb(255 255 255 / 0.1);
      color: #FFFFFF;
      cursor: pointer;
      backdrop-filter: blur(8px);
    }
    .film__toggle folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; }
    .film__toggle:hover { background: rgb(255 255 255 / 0.2); }
    .film__toggle:focus-visible { outline: 2px solid #FFFFFF; outline-offset: 2px; }

    /* ---- works with: one row of marks ---------------------------------------------------- */
    .stack { padding-block: 0 72px; }
    .stack .head { margin-block-end: 20px; }
    .stack__list { display: flex; flex-wrap: wrap; gap: 10px; margin: 0; padding: 0; list-style: none; --brand-size: 32px; --brand-radius: 8px; }
    .stack__item {
      display: inline-flex; align-items: center; gap: 10px;
      block-size: 44px; padding: 0 14px 0 6px;
      border: 1px solid var(--folio-border); border-radius: 12px;
      background: var(--folio-surface); color: var(--folio-text-title);
      font-size: 0.9375rem; font-weight: 500; text-decoration: none;
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .stack__item folio-brand { border: 0; background: var(--folio-raised); }
    .stack__item:hover { border-color: var(--folio-control); }
    .stack__item:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }

    /* ---- one reference -------------------------------------------------------------------- */
    .quote { padding-block: 0 72px; }
    .quote__figure { margin: 0; display: grid; gap: 24px; max-inline-size: 50rem; padding-block: 40px; border-block: 1px solid var(--folio-border); }
    .quote__body { margin: 0; }
    .quote__body p {
      margin: 0;
      max-inline-size: none;
      font-size: clamp(1.375rem, 1.05rem + 1.1vw, 1.875rem);
      font-weight: 500;
      line-height: 1.3;
      letter-spacing: -0.025em;
      color: var(--folio-text-title);
      text-wrap: pretty;
    }
    .quote__body p::before { content: '“'; }
    .quote__body p::after { content: '”'; }
    .quote__who { display: flex; align-items: center; flex-wrap: wrap; gap: 12px; }
    .quote__name b { display: block; color: var(--folio-text-title); font-weight: 600; font-size: 0.9375rem; }
    .quote__name span { display: block; color: var(--folio-text-muted); font-size: 0.875rem; }
    .quote__avatar {
      display: inline-grid; place-items: center;
      inline-size: 40px; block-size: 40px;
      border-radius: 50%;
      background: var(--folio-raised);
      color: var(--folio-text-title);
      font-weight: 600;
      font-size: 0.8125rem;
    }
    .quote__more { margin-inline-start: auto; }

    /* The owner's other sections, as teasers, each on the rhythm of the page. */
    folio-section-host { display: block; padding-block-end: 72px; }
  `
})
export class Home {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly seo = inject(SeoWriter);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly engineer = computed(() => forEngineers(this.site));

  readonly thesis = computed(() => {
    const p = this.site.portfolio();
    return this.site.profession()?.headline || p?.headline || p?.fullName || '';
  });

  /** The bio's first sentence, unless it is the thesis already. */
  readonly lede = computed(() => {
    const s = firstSentence(this.site.portfolio()?.bio);
    return s && s !== this.thesis() ? s : null;
  });

  readonly portrait = computed<MediaRef | null>(() => {
    const p = this.site.portfolio();
    const id = p?.avatarId;
    return id ? this.site.media().get(id) ?? p?.media.find(m => m.id === id) ?? null : null;
  });

  readonly initials = computed(() => this.initialsOf(this.site.portfolio()?.fullName));

  readonly open = computed(() => {
    const a = this.site.portfolio()?.availability;
    return !!a && a !== 'Unavailable';
  });

  /** The owner's own note on availability, else the status in words. */
  readonly free = computed(() => {
    const p = this.site.portfolio();
    return p?.availabilityNote?.trim() || label(AVAILABILITY, p?.availability) || null;
  });

  readonly socials = computed(() =>
    (this.site.portfolio()?.contact?.socials ?? []).slice(0, 5).map(s => ({
      url: s.url, name: s.label || socialName(s.kind, s.url), brand: brandKey(s.kind, s.url)
    })));

  /** The address of a face: the page stays, `?as=` changes. */
  faceQuery(slug: string): Record<string, string> {
    return { [PROFESSION_PARAM]: slug };
  }

  /**
   * The owner's visible sections for this face, in their order, one block per kind. About is
   * the opening's, Contact the footer's. With no sections made yet: the work and a reference.
   */
  readonly blocks = computed<SectionKind[]>(() => {
    const lens = this.site.lens();
    const kinds = this.site.sections()
      .filter(s => s.isVisible && (!s.lens?.visibleTo?.length || s.lens.visibleTo.includes(lens)))
      .map(s => s.kind as SectionKind)
      .filter(k => k !== 'Contact' && k !== 'About');
    const unique = [...new Set(kinds)];
    return unique.length ? unique : ['Work', 'Testimonials'];
  });

  /** The lead piece and the next four, each with what its tile shows. */
  readonly shown = computed(() =>
    this.site.workByLens().slice(0, 5).map(item => ({
      item,
      cover: cardCover(item.coverImage, this.inBrowser),
      meta: [
        item.facets.map(f => label(FACET, f)).join(' · ') || null,
        item.publishedAt?.slice(0, 4) ?? null,
        this.site.disciplineNames(item.disciplineIds)[0] ?? null
      ].filter((m): m is string => !!m)
    })));

  /** What the owner works with: the core skills this face shows, as marks, eight at most. */
  readonly stack = computed(() => {
    const p = this.site.portfolio();
    const tech = this.site.vocabulary()?.technologies ?? [];
    const skills = (p?.skills ?? []).filter(s => this.site.shows(s.disciplineIds));
    const core = skills.filter(s => s.tier === 'Primary');
    return [...core, ...skills.filter(s => s.tier !== 'Primary')].slice(0, 8).map(s => {
      const t = tech.find(x => x.id === s.technologyId);
      return { id: s.technologyId, name: s.technologyName ?? t?.name ?? '', icon: t?.icon ?? null };
    }).filter(s => s.name);
  });

  /** The first published reference in the owner's order. */
  readonly reference = computed(() => this.site.testimonials().find(f => !!f.body) ?? null);

  // ---- the film ---------------------------------------------------------------------------

  readonly film = signal<{ title: string; slug: string; video: MediaRef; poster: string | null; length: string | null } | null>(null);
  readonly playing = signal(true);
  private readonly filmEl = viewChild<ElementRef<HTMLVideoElement>>('filmEl');

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (p) this.seo.write(p.seo, { title: p.fullName, description: p.headline, home: true }, this.site.media());
    });

    // In the browser, when the reader allows motion and data: the first film piece with a clip
    // of its own plays edge to edge after the work.
    let read: Subscription | null = null;
    inject(DestroyRef).onDestroy(() => read?.unsubscribe());
    effect(() => {
      const piece = this.site.workByLens().find((w: WorkItemSummary) => w.facets.includes('Film'));
      const lang = this.site.language();
      read?.unsubscribe();
      this.film.set(null);
      if (!this.inBrowser || !piece || !this.motionAllowed()) return;
      read = this.api.workItem(this.site.slug, piece.slug, lang).subscribe({
        next: w => {
          const facet = w.facets.find(f => (f.type as string).toLowerCase() === 'film')?.film;
          const video = facet?.videoId ? w.media.find(m => m.id === facet.videoId) : w.media.find(m => m.kind === 'Video');
          const poster = facet?.posterId ? w.media.find(m => m.id === facet.posterId)?.url ?? null : null;
          const ms = (video as MediaRef & { durationMs?: number | null } | undefined)?.durationMs ?? null;
          const length = ms ? `${Math.floor(ms / 60000)}:${String(Math.round((ms % 60000) / 1000)).padStart(2, '0')}` : null;
          if (video) this.film.set({ title: w.title, slug: w.slug, video, poster, length });
        },
        error: () => this.film.set(null)
      });
    });
  }

  private motionAllowed(): boolean {
    const nav = globalThis.navigator as (Navigator & { connection?: { saveData?: boolean } }) | undefined;
    if (nav?.connection?.saveData) return false;
    return !globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  }

  startFilm(): void {
    const v = this.filmEl()?.nativeElement;
    if (!v) return;
    v.muted = true;
    void v.play().then(() => this.playing.set(true), () => this.playing.set(false));
  }

  toggleFilm(): void {
    const v = this.filmEl()?.nativeElement;
    if (!v) return;
    if (v.paused) { void v.play(); this.playing.set(true); } else { v.pause(); this.playing.set(false); }
  }

  initialsOf(name: string | null | undefined): string {
    return (name ?? '').split(/\s+/).map(w => w[0] ?? '').join('').slice(0, 2).toUpperCase() || '·';
  }
}
