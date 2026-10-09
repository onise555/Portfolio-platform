import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, ElementRef, PLATFORM_ID, afterNextRender, computed, effect, inject, signal, viewChild
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon, Ring, RingItem } from 'design';
import { MediaRef, SectionKind, WorkItemSummary } from '../../core/api/models';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { PROFESSION_PARAM, SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Media } from '../media/media';
import { cardCover } from '../media/cover';
import { AVAILABILITY, FACET, brandKey, label, socialName } from '../sections/labels';
import { forEngineers } from '../sections/hero';
import { PlatformSection } from '../sections/platform-section';
import { SectionHost } from '../sections/section-host';
import { PageState } from './page-state';
import { LocalTime } from '../shell/local-time';
import { TPipe } from '../copy-pipe';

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
  imports: [RouterLink, Icon, Brand, Ring, Media, PageState, SectionHost, PlatformSection, LocalTime, TPipe],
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
            <div class="pcard__cap"><span class="pcard__name">{{ p.fullName }}</span><folio-local-time class="pcard__time" /></div>
          </div>
          <!-- On a phone the name, the face and the availability stand beside the portrait; the card says them above 600px. -->
          <div class="intro__id">
            <p class="intro__who"><b>{{ p.fullName }}</b></p>
            @if (site.profession() || p.location) {
              <p class="intro__city">@if (site.profession(); as f) {<span>{{ f.title }}</span>}@if (p.location) {<span>{{ p.location }}</span>}</p>
            }
            <p class="intro__free intro__free--short" [class.intro__free--closed]="!open()"><i class="intro__dot" aria-hidden="true"></i>{{ open() ? ('Open to work' | t) : ('Not available' | t) }}</p>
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
            <!-- The sheet's line over the words: the face, the role its headline opens with, the city.
                 The name is the portrait's caption already. -->
            <p class="intro__who">
              <b>{{ site.profession()?.title || p.fullName }}</b>
              @if (role(); as r) { <span>{{ r }}</span> }
              @if (p.location) { <span>{{ p.location }}</span> }
            </p>
            <h1 class="intro__thesis" id="intro-title" [style.view-transition-name]="'profession-headline'">{{ thesis() }}</h1>
            @if (lede(); as l) { <p class="intro__lede">{{ l }}</p> }
            <div class="intro__actions">
              <a class="folio-button folio-button--primary" routerLink="/work" [queryParams]="site.carried()">{{ 'See the work' | t }} <folio-icon name="arrow" /></a>
              <a class="folio-button" routerLink="/contact" [queryParams]="site.carried()">{{ 'Get in touch' | t }}</a>
            </div>
            @if (free(); as note) {
              <p class="intro__free" [class.intro__free--closed]="!open()"><i class="intro__dot" aria-hidden="true"></i>{{ note }}</p>
            }
          </div>
          @if (site.professions().length > 1) {
            <nav class="intro__faces" [attr.aria-label]="'Viewing as' | t">
              <span class="intro__faces-label">{{ 'Viewing as' | t }}</span>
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
                <h2 class="head__title" id="work-title">{{ 'Selected work' | t }}</h2>
                @if (site.workTotal() > 0) {
                  <a class="folio-link" routerLink="/work" [queryParams]="site.carried()">{{ 'All' | t }} {{ site.workTotal() }} {{ site.workTotal() === 1 ? ('piece' | t) : ('pieces' | t) }} <folio-icon name="arrow" /></a>
                }
              </header>

              @switch (site.workState()) {
                @case ('loading') {
                  <div class="ring-sk" aria-hidden="true">
                    <div class="ring-sk__cap"><span class="folio-skeleton" style="block-size: 12px; inline-size: 40%"></span><span class="folio-skeleton" style="block-size: 34px; inline-size: 60%"></span><span class="folio-skeleton" style="block-size: 44px; inline-size: 90%"></span></div>
                    <span class="folio-skeleton ring-sk__stage"></span>
                  </div>
                }
                @case ('failed') {
                  <div class="work__problem" role="alert">
                    <p>{{ 'The work could not be read just now.' | t }}</p>
                    <button type="button" class="folio-button" (click)="site.retry()">{{ 'Try again' | t }}</button>
                  </div>
                }
                @default {
                  @if (ringItems().length) {
                    <folio-ring [items]="ringItems()" [label]="'Selected work' | t" [open]="'Read the case study' | t" [previous]="'Previous piece' | t" [next]="'Next piece' | t" />
                  } @else {
                    <p class="work__empty">{{ 'Nothing is published here yet.' | t }}</p>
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
                  <p class="film__kind">{{ 'Film' | t }}@if (f.length) { · {{ f.length }}}</p>
                  <p class="film__title">{{ f.title }}</p>
                  <div class="film__actions">
                    <a class="folio-button folio-button--primary film__watch" [routerLink]="['/work', f.slug]" [queryParams]="site.carried()">{{ 'Watch the case study' | t }} <folio-icon name="arrow" /></a>
                    <button type="button" class="film__toggle" (click)="toggleFilm()" [attr.aria-label]="playing() ? ('Pause the film' | t) : ('Play the film' | t)">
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
                <header class="head"><h2 class="head__title head__title--small" id="stack-title">{{ 'Works with' | t }}</h2><a class="folio-link" routerLink="/about" [queryParams]="site.carried()" fragment="skills">{{ 'Every skill' | t }} <folio-icon name="arrow" /></a></header>
                <ul class="stack__list">
                  @for (s of stack(); track s.id) {
                    <li><a class="stack__item" routerLink="/about" [queryParams]="site.carried()" fragment="skills"><folio-brand [icon]="s.icon" [mark]="s.mark" [name]="s.name" />{{ s.name }}</a></li>
                  }
                </ul>
              </section>
            }
          }

          @case ('Testimonials') {
            @if (reference(); as r) {
              <section class="quote folio-container" aria-labelledby="quote-title">
                <h2 class="folio-visually-hidden" id="quote-title">{{ 'A reference' | t }}</h2>
                <figure class="quote__figure">
                  <blockquote class="quote__body"><p>{{ r.body }}</p></blockquote>
                  <figcaption class="quote__who">
                    <span class="quote__avatar" aria-hidden="true">{{ initialsOf(r.authorName) }}</span>
                    <span class="quote__name"><b>{{ r.authorName }}</b>@if (r.authorContext) {<span>{{ r.authorContext }}</span>}</span>
                    <a class="folio-link quote__more" routerLink="/about" [queryParams]="site.carried()" fragment="references">{{ 'All references' | t }} <folio-icon name="arrow" /></a>
                  </figcaption>
                </figure>
              </section>
            }
          }

          @default {
            <folio-section-host class="folio-container" [portfolio]="p" density="teaser" [defaults]="true" [only]="[b]" />
          }
        }
      }

      @if (engineer()) {
        <div class="folio-container"><folio-platform-section /></div>
      }
    } @else if (site.problem()) {
      <div class="folio-container"><folio-page-state [problem]="site.problem()" unreadable="The portfolio could not be read just now." shape="home" /></div>
    } @else {
      <p class="folio-visually-hidden" role="status">{{ 'Loading the portfolio' | t }}</p>
      <div class="intro folio-container" aria-hidden="true">
        <div class="intro__left"><div class="pcard"><span class="pcard__img folio-skeleton"></span></div></div>
        <div class="intro__right"><div class="tcard tcard--sk">
          <span class="folio-skeleton" style="block-size: 12px; inline-size: 40%"></span>
          <span class="folio-skeleton" style="block-size: 46px; inline-size: 100%"></span>
          <span class="folio-skeleton" style="block-size: 46px; inline-size: 70%"></span>
          <span class="folio-skeleton" style="block-size: 44px; inline-size: 80%"></span>
          <span class="intro__actions">
            <span class="folio-skeleton" style="block-size: 44px; inline-size: 140px; border-radius: 10px"></span>
            <span class="folio-skeleton" style="block-size: 44px; inline-size: 120px; border-radius: 10px"></span>
          </span>
        </div></div>
      </div>
    }
  `,
  styles: `
    :host { display: block; overflow-x: clip; }

    /* ---- the opening: two cards on a stair - the v13 sheet's .hero, value for value -----------
       Desktop (>900): 5/7 and 56 apart, 32 above and 80 below; the portrait a step down (32), the
       words a bigger one (96). Tablet (601-900): the stair stays, 32 apart at 24/64, and the
       portrait's caption goes. Phone (<=600): one screen, below. */
    .intro { display: grid; grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); gap: 56px; padding-block: 32px 80px; align-items: start; }
    .intro__left { display: grid; gap: 12px; justify-items: start; min-inline-size: 0; margin-block-start: 32px; }
    .intro__id { display: none; }
    .pcard {
      inline-size: 100%;
      padding: 8px;
      border: 1px solid var(--folio-border);
      border-radius: 16px;
      background: var(--folio-surface);
      box-shadow: var(--folio-shadow-card);
    }
    .pcard__img { position: relative; display: grid; aspect-ratio: 4 / 5; overflow: hidden; border-radius: 8px; background: var(--folio-raised); }
    /* A hairline inside the picture, so a light photograph does not melt into the card. */
    .pcard__img::after { content: ''; position: absolute; inset: 0; border-radius: inherit; box-shadow: inset 0 0 0 1px rgb(11 12 15 / 0.08); pointer-events: none; }
    :host-context([data-theme='dark']) .pcard__img::after { box-shadow: inset 0 0 0 1px rgb(255 255 255 / 0.06); }
    .pcard__cap { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; padding: 12px 8px 4px; min-inline-size: 0; font-family: var(--folio-font-mono); font-size: 0.78125rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .pcard__name { color: var(--folio-text-title); font-weight: 500; min-inline-size: 0; overflow-wrap: anywhere; }
    .pcard__time { flex: none; font-size: inherit; }
    .pcard__img folio-media { inline-size: 100%; block-size: 100%; }
    .pcard__img ::ng-deep img { inline-size: 100%; block-size: 100%; object-fit: cover; }
    .pcard__initials { place-self: center; font-size: 3rem; font-weight: 600; color: var(--folio-text-faint); }
    .intro__links { display: flex; gap: 8px; margin: 0; padding: 0; list-style: none; --brand-size: 40px; }
    .intro__link { display: block; border-radius: 10px; transition: translate var(--folio-duration-small) var(--folio-ease), scale 120ms var(--folio-ease); }
    .intro__link:hover { translate: 0 var(--folio-hover-lift); }
    .intro__link:active { scale: 0.94; }
    .intro__link:hover folio-brand, .intro__link:hover .intro__tile { border-color: var(--folio-control); }
    .intro__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .intro__tile { display: grid; place-items: center; inline-size: 40px; block-size: 40px; border: 1px solid var(--folio-edge); border-radius: 10px; background: var(--folio-surface); color: var(--folio-text-title); }
    .intro__tile folio-icon { inline-size: 22px; block-size: 22px; vertical-align: 0; }

    .intro__right { display: grid; gap: 14px; justify-items: start; min-inline-size: 0; margin-block-start: 96px; }
    .tcard {
      display: grid;
      gap: 18px;
      justify-items: start;
      inline-size: 100%;
      padding: 32px;
      border: 1px solid var(--folio-border);
      border-radius: 16px;
      background: var(--folio-surface);
    }
    .tcard--sk { gap: 16px; }
    .intro__who { margin: 0; display: flex; flex-wrap: wrap; gap: 2px 0; font-family: var(--folio-font-mono); font-size: 0.78125rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .intro__who b { color: var(--folio-text-title); font-weight: 500; }
    .intro__who > * + *::before { content: '·'; margin-inline: 8px; }
    .intro__thesis {
      margin: 0;
      font-size: 2.875rem;
      font-weight: 500;
      line-height: 1.04;
      letter-spacing: -0.04em;
      color: var(--folio-text-title);
      text-wrap: balance;
      max-inline-size: 15ch;
    }
    .intro__lede { margin: 0; max-inline-size: 44ch; font-size: 1.09375rem; line-height: 1.5; color: var(--folio-text-muted); text-wrap: pretty; }
    .intro__actions { display: flex; flex-wrap: wrap; gap: 10px; }
    .intro__free { margin: 0; display: flex; align-items: flex-start; gap: 10px; max-inline-size: 52ch; font-size: 0.90625rem; line-height: 1.5; color: var(--folio-text-muted); }
    .intro__dot { flex: none; display: inline-block; inline-size: 8px; block-size: 8px; margin-block-start: 6px; border-radius: 50%; background: var(--folio-signal); box-shadow: 0 0 0 3px color-mix(in oklab, var(--folio-signal) 22%, transparent); }
    .intro__free--closed .intro__dot { background: var(--folio-text-faint); box-shadow: none; }
    .intro__faces { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
    .intro__faces-label { margin-inline-end: 4px; font-family: var(--folio-font-mono); font-size: 0.78125rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .intro__city { margin: 0; font-size: 0.9375rem; color: var(--folio-text-muted); }
    /* The sheet's phone line under the name: the face, then the city - "Fullstack · Tbilisi, Georgia". */
    .intro__city > * + *::before { content: '·'; margin-inline: 6px; }

    /* ---- the tablet (601-900): the same stair, smaller steps ---------------------------------- */
    @media (max-width: 900px) {
      .intro { gap: 32px; padding-block: 24px 64px; }
      .intro__left { margin-block-start: 24px; }
      .intro__right { margin-block-start: 64px; }
      .pcard__cap { display: none; }
      .tcard { padding: 24px; gap: 14px; }
      .intro__thesis { font-size: 2rem; }
      .intro__lede { font-size: 1.03125rem; }
      /* "Viewing as" over its chips, as the sheet's one-column .hero__faces. */
      .intro__faces-label { flex-basis: 100%; margin-inline-end: 0; }
    }

    /* ---- the phone (<=600): one screen -----------------------------------------------------------
       The portrait a 96px tile beside the name, the face and the availability; the words on the
       paper, not in a card; two buttons share the width (one under the other in Georgian, and
       under 360). */
    @media (max-width: 600px) {
      .intro { grid-template-columns: minmax(0, 1fr); gap: 20px; padding-block: 8px 48px; }
      .intro__left { grid-template-columns: 96px minmax(0, 1fr); gap: 16px; align-items: center; margin-block-start: 0; }
      .pcard { inline-size: 96px; padding: 4px; border-radius: 14px; }
      .pcard__img { border-radius: 10px; }
      .intro__id { display: grid; gap: 5px; min-inline-size: 0; }
      .intro__id .intro__who { gap: 2px 0; }
      .intro__links { grid-column: 1 / -1; }
      .intro__right { margin-block-start: 0; gap: 16px; }
      .tcard { padding: 0; border: 0; background: transparent; gap: 12px; }
      .tcard > .intro__who, .tcard > .intro__free { display: none; }
      .intro__thesis { font-size: 1.875rem; max-inline-size: none; }
      .intro__lede { font-size: 1rem; max-inline-size: none; }
      .intro__actions { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); inline-size: 100%; gap: 10px; }
      .intro__actions .folio-button { inline-size: 100%; min-inline-size: 0; padding-inline: 12px; }
      :host-context([lang='ka']) .intro__actions { grid-template-columns: minmax(0, 1fr); }
      .intro__free--short { font-size: 0.875rem; }
    }
    @media (max-width: 359px) { .intro__actions { grid-template-columns: minmax(0, 1fr); } }

    /* ---- a block's heading, and the way onward at the other end ------------------------- */
    .head { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 8px 24px; margin-block-end: 20px; }
    @media (min-width: 960px) { .head { margin-block-end: 28px; } }
    .head__title { margin: 0; font-size: clamp(1.5rem, 1.25rem + 0.9vw, 2rem); font-weight: 600; letter-spacing: -0.03em; line-height: 1.1; color: var(--folio-text-title); }
    .head__title--small { font-size: 1.5rem; }

    /* ---- selected work: the ring ---------------------------------------------------------- */
    .work { padding-block: 0 56px; }
    @media (min-width: 960px) { .work { padding-block-end: 72px; } }
    .ring-sk { display: grid; gap: 16px; }
    .ring-sk__cap { display: grid; gap: 10px; }
    .ring-sk__stage { display: block; block-size: 300px; border-radius: 12px; }
    @media (min-width: 960px) { .ring-sk { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); gap: 32px; align-items: center; } .ring-sk__stage { block-size: 420px; } }
    .work__problem { display: grid; gap: 16px; justify-items: start; color: var(--folio-text-muted); }
    .work__problem p, .work__empty { margin: 0; color: var(--folio-text-muted); }

    /* ---- the film ------------------------------------------------------------------------- */
    .film { position: relative; display: grid; aspect-ratio: 21 / 9; min-block-size: 380px; max-block-size: 640px; margin-block: 0 72px; overflow: hidden; background: var(--folio-bg); }
    @media (max-width: 599px) { .film { aspect-ratio: 4 / 5; min-block-size: 0; } }
    .film__video { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; object-fit: cover; }
    .film__shade { position: absolute; inset: 0; background: linear-gradient(180deg, rgb(0 0 0 / 0) 40%, rgb(0 0 0 / 0.72) 100%); }
    .film__caption { position: relative; align-self: end; display: grid; gap: 10px; justify-items: start; padding-block: 0 32px; }
    @media (min-width: 960px) { .film__caption { padding-block-end: 48px; } }
    .film__kind { margin: 0; font-family: var(--folio-font-mono); font-size: 0.78125rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: rgb(255 255 255 / 0.72); }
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
    .stack { padding-block: 0 56px; }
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
    .quote { padding-block: 0 56px; }
    .quote__figure { margin: 0; display: grid; gap: 20px; max-inline-size: 50rem; padding-block: 32px; border-block: 1px solid var(--folio-border); }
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
    folio-section-host { display: block; padding-block-end: 56px; }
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

  /**
   * The role, as the headline opens with it - "Backend engineer. Systems that stay up..." - for
   * the line over the words. Only a short first sentence with more after it is a role; a headline
   * that is one long sentence has none to give, and the line goes without.
   */
  readonly role = computed(() => {
    const m = /^([^.!?]{2,40})[.!?]\s+\S/.exec(this.thesis().trim());
    return m ? m[1].trim() : null;
  });

  /** The bio's first sentence, unless it is the thesis already. */
  readonly lede = computed(() => {
    const s = firstSentence(this.site.bio());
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
   * The owner's visible sections for this face, in their order, one block per kind - and, after
   * them, every part of the person the owner filled in but never made a section for (experience,
   * education, certificates, awards, languages), so nothing the profile holds is missing from
   * Home. About is the opening's, Contact the footer's. A kind the owner made and hid stays hidden.
   */
  readonly blocks = computed<SectionKind[]>(() => {
    const lens = this.site.lens();
    const owned = this.site.sections();
    const made = new Set(owned.map(s => s.kind as SectionKind));
    const kinds = owned
      .filter(s => s.isVisible && (!s.lens?.visibleTo?.length || s.lens.visibleTo.includes(lens)))
      .map(s => s.kind as SectionKind);
    const order: SectionKind[] = ['Work', 'Experience', 'Education', 'Certificates', 'Awards', 'Skills', 'Languages', 'Testimonials'];
    const rank = (k: string) => order.indexOf(k as SectionKind);
    // A part the owner never made a section for takes its usual place among the ones they did.
    const list: SectionKind[] = [...new Set(kinds)];
    for (const kind of order) {
      if (made.has(kind)) continue;
      const at = list.reduce((last, k, i) => (rank(k) < rank(kind) ? i : last), -1);
      list.splice(at + 1, 0, kind);
    }
    return list.filter(k => k !== 'Contact' && k !== 'About').filter(k => this.hasContent(k));
  });

  /** Whether a kind has anything for this reader, after the face's filter - an empty block is not drawn. */
  private hasContent(kind: SectionKind): boolean {
    const p = this.site.portfolio();
    if (!p) return false;
    switch (kind) {
      case 'Experience': return p.experience.some(e => this.site.shows(e.disciplineIds));
      case 'Education': return p.education.some(e => this.site.shows(e.disciplineIds));
      case 'Certificates': return p.certificates.some(c => this.site.shows(c.disciplineIds));
      case 'Awards': return this.site.awards().length > 0;
      case 'Languages': return p.languages.length > 0;
      case 'Skills': return this.stack().length > 0;
      case 'Testimonials': return !!this.reference();
      default: return true;
    }
  }

  /** The face's pieces on the ring, nine at most, each with its cover and its mono line. */
  readonly ringItems = computed<RingItem[]>(() =>
    this.site.workByLens().slice(0, 9).map(item => {
      const c = cardCover(item.coverImage, this.inBrowser);
      return {
        id: item.id,
        title: item.title,
        summary: item.summary,
        href: this.hrefOf(item.slug),
        meta: [
          item.facets.map(f => label(FACET, f)).join(' · ') || null,
          item.publishedAt?.slice(0, 4) ?? null,
          this.site.disciplineNames(item.disciplineIds)[0] ?? null
        ].filter((m): m is string => !!m).join(' · '),
        coverUrl: c?.url ?? null,
        coverAlt: c?.alt ?? '',
        coverWidth: c?.width ?? null,
        coverHeight: c?.height ?? null,
        coverSources: c?.sources ?? [],
        color: c?.color ?? null
      };
    }));

  /** A piece's address, carrying the face and the language. */
  private hrefOf(slug: string): string {
    const q = Object.entries(this.site.carried()).filter((e): e is [string, string] => !!e[1]);
    return `/work/${slug}` + (q.length ? '?' + new URLSearchParams(q).toString() : '');
  }

  /** What the owner works with: the core skills this face shows, as marks, eight at most. */
  readonly stack = computed(() => {
    const p = this.site.portfolio();
    const tech = this.site.vocabulary()?.technologies ?? [];
    const skills = (p?.skills ?? []).filter(s => this.site.shows(s.disciplineIds));
    const core = skills.filter(s => s.tier === 'Primary');
    return [...core, ...skills.filter(s => s.tier !== 'Primary')].slice(0, 8).map(s => {
      const t = tech.find(x => x.id === s.technologyId);
      return { id: s.technologyId, name: s.technologyName ?? t?.name ?? '', icon: t?.icon ?? null, mark: t?.markUrl ? this.api.mediaUrl(t.markUrl) : null };
    }).filter(s => s.name);
  });

  /** The first published reference in the owner's order. */
  readonly reference = computed(() => this.site.testimonials().find(f => !!f.body) ?? null);

  // ---- the film ---------------------------------------------------------------------------

  /** True after the first paint, in a browser whose reader allows motion and data. */
  private readonly motionAllowed = signal(false);
  readonly playing = signal(true);
  private readonly filmEl = viewChild<ElementRef<HTMLVideoElement>>('filmEl');

  /**
   * The first film piece whose summary carries its clip (`leadMedia`), for the band after the
   * work - only in the browser, only when the reader allows motion and data, so the server
   * renders the page without the video and nothing is fetched that will not play.
   */
  readonly film = computed(() => {
    if (!this.motionAllowed()) return null;
    const piece = this.site.workByLens().find((w: WorkItemSummary) => w.leadMedia?.kind === 'Video');
    const lead = piece?.leadMedia;
    if (!piece || !lead) return null;
    const ms = (lead.media as MediaRef & { durationMs?: number | null }).durationMs ?? null;
    const length = ms ? `${Math.floor(ms / 60000)}:${String(Math.round((ms % 60000) / 1000)).padStart(2, '0')}` : null;
    return { title: piece.title, slug: piece.slug, video: lead.media, poster: lead.poster?.url ?? null, length };
  });

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (p) this.seo.write(p.seo, { title: p.fullName, description: p.headline, home: true }, this.site.media());
    });

    afterNextRender(() => {
      const nav = globalThis.navigator as (Navigator & { connection?: { saveData?: boolean } }) | undefined;
      if (nav?.connection?.saveData) return;
      if (globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;
      this.motionAllowed.set(true);
    });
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
