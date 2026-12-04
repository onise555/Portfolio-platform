import { DOCUMENT, DatePipe, ViewportScroller, formatDate } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon, IconName } from 'design';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, Feedback, MediaRef, Playable, RelatedWork, SystemNote, WorkItem, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Media } from '../media/media';
import { FACET, FACET_ICON, label, period, workKind, workKindKey } from '../sections/labels';
import { BlockHost } from '../work/blocks';
import {
  FILM_FORMAT, FacetFilm, FacetGallery, FacetPanel, FacetProvenance, PRODUCTION_ROLE, STORE, Storyboard, Systems, TaxonomyChip,
  codeStack, facetKind, firstModel, toolChips
} from '../work/facets';
import { BoardsFacetDto, FacetBoards } from '../work/boards';
import { Neighbours, Related } from '../work/related';
import { NotFound } from './not-found';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';

/** A link the facts strip offers: where the work lives, plays or can be read. */
interface FactLink { label: string; url: string; icon: IconName; primary: boolean }

/** Two addresses for one page: the scheme's case, a "www." and a closing slash do not count. */
function sameUrl(a: string, b: string): boolean {
  const bare = (u: string) => u.trim().toLowerCase().replace(/^https?:\/\/(www\.)?/, '').replace(/\/+$/, '');
  return bare(a) === bare(b);
}

/** One fact under the work: a word, a row of chips, or the links. */
interface Fact { label: string; value?: string; chips?: string[]; links?: FactLink[] }

/** A stage of the page, as "On this page" lists it. */
interface Stage { id: string; title: string; detail: string | null }

/**
 * The case study - FRONTEND-DESIGN §9, the page that matters. `/work/{slug}`.
 *
 * An editorial story, not a form. The opening sits on the paper: the meta line in the mono (kind,
 * practice, years, when it was published), the title at display size, the summary as a lead, and
 * the work itself - the film playing in place, or the cover cropped about its focal point -
 * carrying the card's view-transition name, so the cover a reader pressed opens into this
 * picture. Under it the facts in one strip between two hairlines: the role, the team, the
 * timeline, the stack in its real marks, and where the work lives (Play, Watch, Live, Source).
 *
 * Then the body on paper: the blocks at the measure, and beside them on a desktop a sticky rail
 * with what each facet knows beyond the strip - the engine and the build, the repository, the
 * format and the credits - the awards, the tags, and "On this page". On a phone the rail folds
 * into "About this piece" above the story. Then the stages (the storyboard, the systems, the
 * gallery, how it was made), what people said about this piece, a way to add to it, three
 * related pieces, and the newer and the older piece in the index's order.
 *
 * One read brings the piece with its blocks, its facets, its awards and every picture they
 * mention, so nothing above the fold waits on a second request. A slug nothing answers to is the
 * 404 page, redirects first. Read in the visitor's language: the title and summary come back
 * translated when the owner wrote one, the blocks stay in the language they were written in,
 * and each is marked with its own `lang`.
 */
@Component({
  selector: 'folio-case-study',
  imports: [
    RouterLink, DatePipe, Icon, Media, PageState, NotFound, BlockHost, FacetPanel, FacetFilm, FacetGallery, FacetProvenance,
    Storyboard, Systems, Related, Neighbours, FacetBoards, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (item(); as w) {
      <article class="study">
        <!-- The opening: the work in the dark band, the way a film's title card sits on black. -->
        <div class="study__band">
          <div class="folio-container study__open">
            <header class="study__head">
              <p class="study__meta">
                <a class="study__crumb" routerLink="/work" [queryParams]="site.carried()">Work</a><span class="study__slash" aria-hidden="true">/</span>
                <a class="study__kind" routerLink="/work" [queryParams]="withCarried({ facet: leadKind() ?? '' })">{{ kindWord(w) }}</a>
                <!-- The sheet: code says when it was published, a film or a game the year it was made. -->
                @if (leadKind() === 'Code' && w.publishedAt) {
                  <span class="study__dot">{{ 'Published' | t }} <time [attr.datetime]="w.publishedAt">{{ w.publishedAt | date: 'MMMM yyyy' }}</time></span>
                } @else {
                  <span class="study__dot">{{ years(w) }}</span>
                }
              </p>
              <!-- The piece's own words carry their language; the line above is the interface's. -->
              <h1 class="study__title" [attr.lang]="w.language ?? w.primaryLanguage">{{ w.title }}</h1>
              <p class="study__lead" [attr.lang]="w.language ?? w.primaryLanguage">{{ w.summary }}</p>
            </header>

            @if (film(); as f) {
              <folio-facet-film class="study__hero" [facet]="f" [media]="mediaById()" [stage]="true" [style.view-transition-name]="'work-' + w.id" />
            } @else if (trailer(); as tr) {
              <!-- A game opens on its trailer: moving, muted, looping, with the way to play on its bar. -->
              <div class="study__hero study__trailer" [style.view-transition-name]="'work-' + w.id">
                <folio-media [ref]="tr" [posterUrl]="tr.posterUrl ?? null" crop="16 / 9" sizes="(min-width: 1264px) 1200px, 100vw" [priority]="true" [loop]="true" />
                <div class="stage__bar">
                  <span class="stage__time">{{ 'Trailer' | t }}@if (tr.durationMs) { · {{ clock(tr.durationMs) }}}</span>
                  @if (playUrl(); as url) { <a class="stage__go" [href]="url" rel="noopener" target="_blank">{{ 'Play in the browser' | t }} <folio-icon name="arrow" /></a> }
                </div>
              </div>
            } @else if (cover(); as c) {
              <folio-media class="study__hero" [ref]="c" crop="16 / 9" sizes="(min-width: 1264px) 1200px, 100vw" [priority]="true" [style.view-transition-name]="'work-' + w.id" />
            }

            <!-- The facts under the work, on the soft panel: a game's role, engine, platform and where
                 it was made; a film's role, format, tools and where it was shown; code's role, team,
                 timeline, stack and links. -->
            <section class="facts" [attr.aria-label]="'At a glance' | t">
              <dl class="facts__list">
                @for (f of facts(); track f.label) {
                  <div class="fact" [class.fact--chips]="!!f.chips" [class.fact--lone]="f === loneFact()">
                    <dt>{{ f.label }}</dt>
                    <dd>
                      @if (f.chips) {
                        <span class="fact__chips">@for (c of f.chips; track c) {<span class="fact__chip">{{ c }}</span>}</span>
                      } @else if (f.links) {
                        <span class="fact__links">
                          @for (l of f.links; track l.url) {
                            <a class="fact__link" [href]="l.url" rel="noopener" target="_blank">{{ l.label }}<folio-icon name="external" /></a>
                          }
                        </span>
                      } @else {
                        {{ f.value }}
                      }
                    </dd>
                  </div>
                }
              </dl>
            </section>
          </div>
        </div>

        <div class="folio-container study__main">
          <div class="study__body">
            <aside class="study__rail" [attr.aria-label]="'About this piece' | t">
              <button type="button" class="rail__toggle" [attr.aria-expanded]="railOpen()" aria-controls="study-rail" (click)="railOpen.set(!railOpen())">
                <span>{{ 'About this piece' | t }}</span><folio-icon class="rail__chev" name="chevron-down" />
              </button>
              <div class="rail__content" id="study-rail" [class.rail__content--open]="railOpen()">
                <folio-facet-panel [item]="w" [media]="mediaById()" [playable]="playable()" [strip]="true" />

                @if (w.awards.length) {
                  <section class="rail" aria-labelledby="rail-awards">
                    <h2 class="rail__title" id="rail-awards">{{ 'Awards' | t }}</h2>
                    <ul class="awards">
                      @for (a of w.awards; track a.title) {
                        <li class="award">
                          <span class="award__dot" aria-hidden="true"></span>
                          <span class="award__words">
                            <b>@if (a.url) { <a [href]="a.url" rel="noopener" target="_blank">{{ a.title }}</a> } @else { {{ a.title }} }</b>
                            <span class="award__meta">{{ a.issuer }}, <time [attr.datetime]="a.receivedOn">{{ a.receivedOn | date: 'yyyy' }}</time></span>
                            @if (a.note) { <span class="award__note">{{ a.note }}</span> }
                          </span>
                        </li>
                      }
                    </ul>
                  </section>
                }

                @if (tags().length) {
                  <section class="rail" aria-labelledby="rail-tags">
                    <h2 class="rail__title" id="rail-tags">{{ 'Filed under' | t }}</h2>
                    <p class="tags">
                      @for (t of tags(); track t.id) {
                        <a class="folio-tag" [routerLink]="['/work']" [queryParams]="withCarried({ tag: t.slug })">{{ t.name }}</a>
                      }
                    </p>
                  </section>
                }

                <section class="rail" aria-labelledby="rail-share">
                  <h2 class="rail__title" id="rail-share">{{ 'Share' | t }}</h2>
                  <p class="rail__share">
                    <button type="button" class="rail__copy" (click)="copyLink()">{{ copied() ? ('Link copied' | t) : ('Copy link' | t) }}<folio-icon [name]="copied() ? 'check' : 'copy'" /></button>
                  </p>
                  <span class="folio-visually-hidden" aria-live="polite">{{ copied() ? ('Link copied' | t) : '' }}</span>
                </section>

                @if (stages().length) {
                  <nav class="rail" aria-labelledby="rail-toc">
                    <h2 class="rail__title" id="rail-toc">{{ 'On this page' | t }}</h2>
                    <ol class="toc">
                      <li><a [routerLink]="[]" fragment="story" queryParamsHandling="preserve"><span>{{ 'The story' | t }}</span></a></li>
                      @for (s of stages(); track s.id) {
                        <li>
                          <a [routerLink]="[]" [fragment]="s.id" queryParamsHandling="preserve">
                            <span>{{ s.title }}</span>@if (s.detail) {<span class="toc__detail">{{ s.detail }}</span>}
                          </a>
                        </li>
                      }
                    </ol>
                  </nav>
                }
              </div>
            </aside>

            <div class="study__story">
              <!-- A game's ways in, before the words: play it, download it, read its source. -->
              @if (actions().length) {
                <p class="study__actions">
                  @for (l of actions(); track l.url + l.label) {
                    <a class="folio-button" [class.folio-button--primary]="l.primary" [href]="l.url" rel="noopener" target="_blank">
                      {{ l.label }}<folio-icon [name]="l.primary ? 'play' : 'external'" />
                    </a>
                  }
                </p>
              }
              <folio-block-host class="study__blocks" id="story" [attr.lang]="w.primaryLanguage"
                                [blocks]="w.blocks" [media]="mediaById()" [layout]="w.customLayout"
                                empty="This piece has no content yet." />

          @if (facetOf(w, 'Sequence')?.sequence; as s) {
            <folio-storyboard class="study__stage" [facet]="s" [media]="mediaById()" [workSlug]="w.slug" [token]="token()" />
          }
          @if (systems().length) {
            <folio-systems class="study__stage" [systems]="systems()" [media]="mediaById()" />
          }
          @if (facetOf(w, 'Gallery')?.gallery; as g) {
            <folio-facet-gallery class="study__stage" [facet]="g" [media]="mediaById()" />
          }
          @if (boardsOf(w); as b) {
            <folio-facet-boards class="study__stage" [facet]="b" [media]="mediaById()" />
          }
          @if (facetOf(w, 'Provenance')?.provenance; as p) {
            <folio-facet-provenance class="study__stage" [facet]="p" [media]="mediaById()" />
          }

          @if (references().length || canSay()) {
            <section class="refs" id="references" [attr.aria-labelledby]="references().length ? 'refs-title' : null" [attr.aria-label]="references().length ? null : 'Say something about this piece'">
              @if (references().length) {
                <header class="refs__head">
                  <h2 class="refs__title" id="refs-title">{{ 'References' | t }}</h2>
                  <p class="refs__meta">{{ references().length }} {{ references().length === 1 ? ('person' | t) : ('people' | t) }} {{ 'on this piece' | t }}</p>
                </header>
                <div class="refs__list" [class.refs__list--many]="references().length > 1">
                  @for (r of references(); track r.id; let first = $first) {
                    <figure class="ref" [class.ref--lead]="first">
                      <blockquote class="ref__body"><p>{{ r.body }}</p></blockquote>
                      <figcaption class="ref__by">
                        <span class="ref__author">{{ r.authorName }}</span>
                        @if (r.authorContext) { <span>{{ r.authorContext }}</span> }
                        @if (r.rating) { <span class="ref__rating" role="img" [attr.aria-label]="r.rating + ' out of 5'">{{ stars(r.rating) }}</span> }
                        <time [attr.datetime]="r.submittedAt">{{ r.submittedAt | date: 'MMMM yyyy' }}</time>
                      </figcaption>
                      @if (r.reply; as reply) {
                        <div class="ref__reply">
                          <p class="ref__reply-by">{{ '{name} replies,' | t: { name: ownerFirstName() } }} <time [attr.datetime]="reply.at">{{ reply.at | date: 'MMMM yyyy' }}</time></p>
                          <p>{{ reply.text }}</p>
                        </div>
                      }
                    </figure>
                  }
                </div>
              }
              @if (canSay()) {
                <p class="refs__say">
                  <a class="folio-button" routerLink="/contact" [queryParams]="sayParams()">{{ 'Say something about this piece' | t }} <folio-icon name="chat" /></a>
                </p>
              }
            </section>
          }
            </div>
          </div>

          <folio-related class="study__related" [items]="related()" [kinds]="relatedKinds()" />

          <footer class="study__foot">
            <folio-neighbours [previous]="neighbours().previous" [next]="neighbours().next" [token]="token()" [named]="relatedIds()" />
            <a class="folio-link study__back" [routerLink]="back()" queryParamsHandling="preserve"><folio-icon class="study__back-icon" name="arrow" />{{ token() ? ('Back to the selection' | t) : ('Back to the work' | t) }}</a>
          </footer>
        </div>
      </article>
    } @else if (missing()) {
      <folio-not-found />
    } @else if (problem()) {
      <div class="folio-container"><folio-page-state [problem]="problem()" [retry]="again" loading="Loading the piece" unreadable="The piece could not be read just now." shape="study" /></div>
    } @else {
      <!-- The page's own outline while the piece is on its way: the same band, the same frame, the same columns. -->
      <div class="study study--loading" aria-busy="true">
        <p class="folio-visually-hidden" role="status">{{ 'Loading the piece' | t }}</p>
        <div class="study__band">
          <div class="folio-container study__open">
            <div class="study__head">
              <span class="folio-skeleton sk-meta"></span>
              <span class="folio-skeleton sk-title"></span>
              <span class="folio-skeleton sk-lead"></span>
              <span class="folio-skeleton sk-lead sk-lead--short"></span>
            </div>
            <span class="folio-skeleton study__hero sk-hero"></span>
            <div class="facts">
              <div class="facts__list">
                @for (n of three; track n) {
                  <div class="fact"><span class="folio-skeleton sk-dt"></span><span class="folio-skeleton sk-dd"></span></div>
                }
              </div>
            </div>
          </div>
        </div>
        <div class="folio-container study__main">
          <div class="study__body">
            <div class="study__rail sk-col">
              @for (n of three; track n) { <span class="folio-skeleton sk-line" [class.sk-line--short]="n === 1"></span> }
            </div>
            <div class="study__blocks sk-col">
              @for (n of six; track n) { <span class="folio-skeleton sk-line" [class.sk-line--short]="n % 3 === 2"></span> }
            </div>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    :host { display: block; }

    /* --- the opening: the sheet's .study__head - 32 above, 28 to the work (16 / 20 on a phone),
       the meta "Work / Game · 2026", the title at 56 (36 on a phone), the summary as a lead ---- */
    .study__band { padding-block: 32px 0; }
    @media (max-width: 600px) { .study__band { padding-block-start: 16px; } }
    .study__open { display: grid; gap: 0; }
    .study__head { display: grid; gap: 18px; justify-items: start; max-inline-size: 800px; padding-block-end: 28px; }
    @media (max-width: 600px) { .study__head { gap: 12px; padding-block-end: 20px; } }
    .study__meta { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 0; margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); line-height: 1.5; color: var(--folio-text-faint); }
    .study__meta a { display: inline-flex; align-items: center; min-block-size: 24px; color: inherit; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .study__meta a:hover { color: var(--folio-accent); }
    .study__meta a:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 4px; }
    .study__slash { margin-inline: 8px; }
    .study__dot::before { content: '·'; margin-inline: 8px; }
    .study__title { margin: 0; font-size: 3.5rem; font-weight: 600; line-height: 1.04; letter-spacing: -0.035em; color: var(--folio-text-title); text-wrap: balance; max-inline-size: 20ch; }
    @media (max-width: 600px) { .study__title { font-size: 2.25rem; } }
    :host-context([lang='ka']) .study__title { letter-spacing: -0.015em; line-height: 1.12; }
    .study__lead { margin: 0; font-size: var(--folio-type-lead); line-height: 1.5; color: var(--folio-text-muted); max-inline-size: 46ch; text-wrap: pretty; }

    /* The work across the page: 16:9 at a 14 corner with a hairline inside (10 on a phone); a
       film's player and a game's trailer the same, with their bar along the foot. */
    .study__hero { position: relative; display: block; border-radius: 14px; overflow: hidden; background-color: var(--folio-sunk); }
    .study__hero::after { content: ''; position: absolute; inset: 0; z-index: 1; border-radius: inherit; box-shadow: inset 0 0 0 1px color-mix(in oklab, var(--folio-text-title) 8%, transparent); pointer-events: none; }
    @media (max-width: 600px) { .study__hero { border-radius: 10px; } }
    .study__trailer folio-media { display: block; }
    .stage__bar {
      position: absolute; inset-inline: 0; inset-block-end: 0; z-index: 2;
      display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap;
      padding: 28px 16px 12px; font-family: var(--folio-font-mono); font-size: 0.78125rem; font-weight: 500;
      color: #FFFFFF; background: linear-gradient(0deg, rgb(0 0 0 / 0.6), transparent);
      font-variant-numeric: tabular-nums;
    }
    .stage__go { display: inline-flex; align-items: center; gap: 6px; min-block-size: 24px; color: #FFFFFF; text-decoration: none; }
    .stage__go folio-icon { inline-size: 16px; block-size: 16px; transition: translate var(--folio-duration-small) var(--folio-ease); }
    .stage__go:hover folio-icon { translate: var(--folio-hover-shift) 0; }

    /* The facts: the sheet's .study__meta - the soft panel under a hairline, 24 below the work,
       one column a fact (two on a phone); mono labels at 12, the facts at 15 in the ink. */
    .facts { margin-block-start: 24px; padding: 20px 24px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-ground); }
    @media (max-width: 600px) { .facts { margin-block-start: 16px; padding: 16px 18px; } }
    .facts__list { display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0, 1fr); gap: 20px; align-items: start; margin: 0; }
    /* The stack takes two columns' room, so eight technologies wrap to two rows, not four. */
    @media (min-width: 601px) { .fact--chips { grid-column: span 2; } }
    /* A phone: two to a row, a row of chips across both. Dense, so the fact after the chips fills
       the cell their row-wide span left beside the one before them ("Timeline" stood alone). */
    @media (max-width: 600px) { .facts__list { grid-auto-flow: row dense; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 14px; } .fact--chips, .fact--lone { grid-column: 1 / -1; } }
    .fact { display: grid; gap: 6px; align-content: start; min-inline-size: 0; }
    .fact dt { font-family: var(--folio-font-mono); font-size: 0.75rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); line-height: 1.4; color: var(--folio-text-faint); }
    .fact dd { margin: 0; font-size: 0.9375rem; line-height: 1.45; font-weight: 500; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .fact__chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .fact__chip { display: inline-flex; align-items: center; block-size: 28px; padding: 0 10px; border: 1px solid var(--folio-edge); border-radius: 999px; background: var(--folio-surface); color: var(--folio-text-muted); font-size: 0.8125rem; font-weight: 500; white-space: nowrap; }
    .fact__links { display: flex; flex-wrap: wrap; gap: 4px 14px; }
    .fact__link { display: inline-flex; align-items: center; gap: 6px; min-block-size: 24px; color: var(--folio-accent); font-weight: 600; text-decoration: none; }
    .fact__link folio-icon { inline-size: 14px; block-size: 14px; }
    .fact__link:hover { color: var(--folio-text-title); }
    .fact__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 4px; }

    /* --- the body: the story and its stages on the left, the rail a card beside it (300, 64
       apart) from 901px; one column, the rail folded above, to 900 ---------------------------- */
    .study__main { display: grid; gap: 56px; padding-block: 40px 24px; }
    @media (max-width: 600px) { .study__main { gap: 40px; padding-block-start: 28px; } }
    .study__body { display: grid; gap: 24px; align-items: start; }
    @media (min-width: 901px) {
      .study__body { grid-template-columns: minmax(0, 1fr) 300px; grid-template-areas: 'story rail'; column-gap: 64px; }
      .study__story { grid-area: story; }
      /* Held under the header, and ended above the assistant's launcher in the corner (24 from the
         bottom, 42 high, room to breathe): the rail ran to the window's foot, and its last lines -
         "On this page" - sat under the launcher at every scroll. A rail longer than that scrolls. */
      .study__rail { grid-area: rail; position: sticky; inset-block-start: calc(var(--folio-header-height, 64px) + 24px); }
      .study__rail .rail__content {
        max-block-size: calc(100dvh - var(--folio-header-height, 64px) - 24px - 96px);
        overflow-y: auto; overscroll-behavior: contain; scrollbar-width: thin;
      }
    }
    .study__story { display: grid; gap: 40px; align-content: start; min-inline-size: 0; }
    .study__blocks { scroll-margin-block-start: calc(var(--folio-header-height, 64px) + 16px); }
    .study__actions { display: flex; flex-wrap: wrap; gap: 10px; margin: 0; }

    /* On a phone and a tablet the rail is a disclosure above the story; from 901 it is open. */
    .rail__toggle {
      display: flex; justify-content: space-between; align-items: center; inline-size: 100%;
      min-block-size: 48px; padding: 0 18px;
      border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface);
      font: inherit; font-size: 0.9375rem; font-weight: 600; color: var(--folio-text-title); cursor: pointer;
      transition: border-color var(--folio-duration-small) var(--folio-ease), border-radius var(--folio-duration-small) var(--folio-ease);
    }
    .rail__toggle:hover { border-color: var(--folio-control); }
    .rail__toggle[aria-expanded='true'] { border-end-start-radius: 0; border-end-end-radius: 0; border-block-end-color: transparent; }
    .rail__toggle:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .rail__chev { inline-size: 18px; block-size: 18px; transition: rotate var(--folio-duration-small) var(--folio-ease); }
    .rail__toggle[aria-expanded='true'] .rail__chev { rotate: 180deg; }
    /* The rail: the sheet's card - a 22 inset, a hairline, the surface; its parts 20 apart, each
       under a hairline after the first. */
    .rail__content { display: none; gap: 20px; padding: 22px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface); }
    .rail__content--open { display: grid; border-start-start-radius: 0; border-start-end-radius: 0; border-block-start: 0; }
    @media (min-width: 901px) {
      .rail__toggle { display: none; }
      .rail__content, .rail__content--open { display: grid; border: 1px solid var(--folio-border); border-radius: 14px; }
    }
    .rail__content > :first-child, .rail__content > folio-facet-panel:first-child { padding-block-start: 0; border-block-start: 0; }

    .rail { display: grid; gap: 8px; padding-block-start: 16px; border-block-start: 1px solid var(--folio-border); }
    .rail__title { display: flex; align-items: center; gap: 8px; margin: 0; font-size: 0.875rem; font-weight: 600; line-height: 1.4; color: var(--folio-text-title); }
    .rail__share { margin: 0; }
    .rail__copy { display: inline-flex; align-items: center; gap: 6px; min-block-size: 28px; padding: 0; border: 0; background: none; color: var(--folio-accent); font: inherit; font-size: 0.875rem; font-weight: 600; cursor: pointer; }
    .rail__copy folio-icon { inline-size: 14px; block-size: 14px; }
    .rail__copy:hover { color: var(--folio-text-title); }
    .rail__copy:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 4px; }
    .awards { margin: 0; padding: 0; list-style: none; display: grid; gap: 10px; }
    .award { display: grid; grid-template-columns: 8px minmax(0, 1fr); gap: 8px; align-items: start; font-size: 0.90625rem; line-height: 1.5; }
    .award__dot { inline-size: 8px; block-size: 8px; margin-block-start: 0.5em; border-radius: 50%; background: var(--folio-horizon-glow); }
    .award__words { display: grid; }
    .award b { font-weight: 600; color: var(--folio-text-title); }
    .award a, .toc a { color: inherit; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .award a:hover { color: var(--folio-accent); }
    .award a:focus-visible, .toc a:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 4px; }
    .award__meta { color: var(--folio-text-muted); }
    .award__note { color: var(--folio-text-faint); }
    .tags { display: flex; flex-wrap: wrap; gap: 6px; margin: 0; }
    .toc { margin: 0; padding: 0; list-style: none; display: grid; }
    .toc a { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; min-block-size: 36px; padding-block: 8px; border-block-end: 1px solid var(--folio-border); font-size: 0.90625rem; font-weight: 500; color: var(--folio-text-muted); }
    .toc li:last-child a { border-block-end: 0; }
    .toc a:hover { color: var(--folio-accent); }
    .toc__detail { font-family: var(--folio-font-mono); font-size: 0.75rem; font-weight: 400; color: var(--folio-text-faint); text-align: end; }

    /* --- what people said: large type under a thin rule ------------------------------------ */
    .refs { display: grid; gap: var(--folio-space-5); scroll-margin-block-start: calc(var(--folio-header-height, 64px) + var(--folio-space-4)); }
    .refs__head { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 8px 24px; padding-block-start: 24px; border-block-start: 1px solid var(--folio-border); }
    .refs__title { font-size: 1.5rem; letter-spacing: -0.02em; color: var(--folio-text-title); }
    .refs__meta { margin: 0; color: var(--folio-text-muted); }
    .refs__list { display: grid; gap: var(--folio-space-5); }
    @media (min-width: 960px) {
      .refs__list--many { grid-template-columns: repeat(2, minmax(0, 1fr)); column-gap: var(--folio-space-6); }
      .refs__list--many .ref--lead { grid-column: 1 / -1; }
    }
    .ref { margin: 0; display: grid; gap: var(--folio-space-3); align-content: start; padding: 20px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-card); background: var(--folio-surface); }
    .ref__body { margin: 0; }
    .ref__body p { margin: 0; font-family: var(--folio-font-display); font-size: var(--folio-step-1); font-weight: 500; line-height: 1.4; letter-spacing: -0.01em; color: var(--folio-text-title); text-wrap: pretty; max-inline-size: 52ch; }
    .ref--lead .ref__body p { font-size: var(--folio-step-3); line-height: 1.25; letter-spacing: -0.015em; max-inline-size: 34ch; text-wrap: balance; }
    .ref__by { display: flex; flex-wrap: wrap; gap: var(--folio-space-1) 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .ref__by > * + *::before { content: '·'; margin-inline: var(--folio-space-2); color: var(--folio-text-faint); }
    .ref__author { color: var(--folio-text-title); font-weight: 600; }
    .ref__rating { color: var(--folio-text-title); letter-spacing: 0.1em; }
    .ref__reply { display: grid; gap: var(--folio-space-1); padding-inline-start: var(--folio-space-3); border-inline-start: 1px solid var(--folio-border); max-inline-size: 60ch; }
    .ref__reply p { margin: 0; line-height: 1.6; }
    .ref__reply-by { font-size: 0.8125rem; color: var(--folio-text-faint); }
    .refs__say { margin: 0; }

    /* --- the way on ------------------------------------------------------------------------ */
    .study__foot { display: grid; gap: var(--folio-space-4); }
    .study__back { justify-self: start; min-block-size: 44px; }
    .study__back-icon { rotate: 180deg; }
    .study__back:hover .study__back-icon { translate: calc(-1 * var(--folio-hover-shift)) 0; }

    /* --- the outline while loading: the sizes of the real thing ---------------------------- */
    .sk-meta { inline-size: 16rem; max-inline-size: 70%; block-size: 0.875rem; }
    .sk-title { inline-size: 26rem; max-inline-size: 90%; block-size: 2.6rem; margin-block: var(--folio-space-1); }
    .sk-lead { inline-size: 34rem; max-inline-size: 100%; block-size: 1.1rem; }
    .sk-lead--short { inline-size: 22rem; max-inline-size: 80%; }
    .sk-hero { aspect-ratio: 16 / 9; border-radius: var(--folio-radius-media); }
    .sk-dt { inline-size: 3rem; block-size: 0.8rem; }
    .sk-dd { inline-size: 7rem; block-size: 1rem; }
    .study--loading .fact { gap: var(--folio-space-2); }
    .sk-col { display: grid; gap: var(--folio-space-3); align-content: start; }
    .study__blocks.sk-col { max-inline-size: var(--folio-measure); }
    .sk-line { inline-size: 100%; block-size: 1rem; }
    .sk-line--short { inline-size: 65%; }
  `
})
export class CaseStudy {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);
  private readonly document = inject(DOCUMENT);

  readonly three = [0, 1, 2];
  readonly six = [0, 1, 2, 3, 4, 5];

  readonly slug = toSignal(this.route.paramMap.pipe(map(p => p.get('slug') ?? '')), { initialValue: '' });
  /** On `/s/{token}/work/{slug}` the same page reads the piece through the link - drafts included when it says so. */
  readonly token = toSignal(this.route.paramMap.pipe(map(p => p.get('token'))), { initialValue: null as string | null });

  private readonly request = computed(() => ({ slug: this.slug(), token: this.token(), lang: this.site.language() }));

  /** "Try again" after a failed read asks for the piece again. */
  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  /** On a phone the rail is folded until the reader opens it. */
  readonly railOpen = signal(false);

  /** The piece, or the server's problem with it. */
  private readonly loaded = toSignal(
    combineLatest([toObservable(this.request), toObservable(this.attempt)]).pipe(
      switchMap(([{ slug, token, lang }]) =>
        slug
          ? (token ? this.api.shareWorkItem(token, slug, lang) : this.api.workItem(this.site.slug, slug, lang)).pipe(
              map(item => ({ item: item as WorkItem | null, problem: null as ApiProblem | null })),
              catchError((problem: ApiProblem) => of({ item: null as WorkItem | null, problem })),
              startWith({ item: null as WorkItem | null, problem: null as ApiProblem | null })
            )
          : of({ item: null as WorkItem | null, problem: null as ApiProblem | null })
      )
    ),
    { initialValue: { item: null as WorkItem | null, problem: null as ApiProblem | null } }
  );

  /**
   * No piece answers to this address, or the link it came through does not open: the 404 page
   * takes it - which first asks the owner's redirects whether the piece moved (a renamed slug
   * keeps its old address) and follows the answer, and otherwise sets the response's status to
   * 404 under the server render, so a crawler drops the address instead of indexing a page that
   * says it is not there.
   */
  readonly missing = computed(() => {
    const p = this.problem();
    return !!p && (p.status === 404 || p.code === 'work.not_found' || p.code === 'sharelink.not_found');
  });

  /** The way back: the index, or the share page this piece was opened from. */
  readonly back = computed(() => (this.token() ? ['/s', this.token()] : ['/work']));

  readonly item = computed(() => this.loaded().item);
  readonly problem = computed(() => this.loaded().problem);

  /** Everything the piece mentions, by id: the cover, a block's picture, the film, a panel, a reference. */
  /** The boards facet, when the piece has one. */
  boardsOf(w: WorkItem): BoardsFacetDto | null {
    return this.facetOf(w, 'Boards')?.boards ?? null;
  }

  readonly mediaById = computed<ReadonlyMap<string, MediaRef>>(() => new Map((this.item()?.media ?? []).map(m => [m.id, m])));
  readonly cover = computed(() => {
    const id = this.item()?.coverImageId;
    return id ? this.mediaById().get(id) ?? null : null;
  });

  /** A film with a video or a poster stands where the cover would. */
  readonly film = computed(() => {
    const f = this.item()?.facets.find(x => facetKind(x.type) === 'Film')?.film;
    return f && (f.videoId || f.posterId) ? f : null;
  });

  /** The tags behind the ids, named, each linking to the index narrowed by it. */
  readonly tags = computed(() => {
    const all = this.site.vocabulary()?.tags ?? [];
    return (this.item()?.tagIds ?? []).map(id => all.find(t => t.id === id)).filter((t): t is NonNullable<typeof t> => !!t);
  });

  /**
   * The practices the piece is filed under, named, each linking to the index narrowed by it -
   * less any the kind already says: a film filed under Film reads "Film", not "Film · Film".
   */
  readonly practices = computed(() => {
    const w = this.item();
    const all = this.site.vocabulary()?.disciplines ?? [];
    const kinds = new Set((w?.facets ?? []).map(f => label(FACET, facetKind(f.type)).toLowerCase()));
    return (w?.disciplineIds ?? [])
      .map(id => all.find(d => d.id === id))
      .filter((d): d is NonNullable<typeof d> => !!d && !kinds.has(d.name.toLowerCase()));
  });

  // --- the facts strip ---------------------------------------------------------------------

  private facet<K extends 'code' | 'game' | 'film' | 'design'>(kind: string, key: K) {
    return this.item()?.facets.find(f => facetKind(f.type) === kind)?.[key] ?? null;
  }

  /** What the owner did, from every facet that says: "Lead engineer, Director". */
  readonly roles = computed(() => {
    const code = this.facet('Code', 'code');
    const game = this.facet('Game', 'game');
    const film = this.facet('Film', 'film');
    const all = [code?.myRole, game?.myRole, film ? label(PRODUCTION_ROLE, film.role) : null]
      .map(r => r?.trim())
      .filter((r): r is string => !!r);
    return [...new Set(all)];
  });

  /** The team's size, the largest any facet gives; "Solo" for one. */
  readonly team = computed(() => {
    const sizes = [this.facet('Code', 'code')?.teamSize, this.facet('Game', 'game')?.teamSize].filter((n): n is number => !!n && n > 0);
    if (!sizes.length) return null;
    const n = Math.max(...sizes);
    return n === 1 ? copy('Solo') : `${n} ${copy('people')}`;
  });

  /** The stack in real marks: the code's technologies, then the tools a film or a design was made with. */
  readonly stack = computed(() => {
    const vocab = this.site.vocabulary();
    const code = this.facet('Code', 'code');
    const chips: TaxonomyChip[] = [
      ...(code ? codeStack(vocab?.technologies ?? [], code) : []),
      ...toolChips(vocab?.tools ?? [], this.facet('Film', 'film')?.toolIds),
      ...toolChips(vocab?.tools ?? [], this.facet('Design', 'design')?.toolIds)
    ];
    const unique = chips.filter((c, i) => chips.findIndex(x => x.id === c.id) === i);
    return { label: copy(code?.technologyIds.length ? 'Stack' : 'Made with'), chips: unique };
  });

  /**
   * Where the work lives: the game, its stores, the film, the live site, the source, the package.
   * One button an address: a game whose store page is also its playable build and its "live" site
   * offered three buttons to one page. A game that runs on the web is played "in the browser", as
   * the sheet names it.
   */
  readonly links = computed<FactLink[]>(() => {
    const out: FactLink[] = [];
    const add = (l: FactLink) => { if (!out.some(x => sameUrl(x.url, l.url))) out.push(l); };
    const code = this.facet('Code', 'code');
    const film = this.facet('Film', 'film');
    const game = this.facet('Game', 'game');
    const play = this.playable()?.playableUrl ?? game?.playableUrl ?? null;
    const web = (game?.platforms ?? []).includes('Web');
    if (play) add({ label: copy(web ? 'Play in the browser' : 'Play'), url: play, icon: 'game', primary: true });
    for (const s of game?.stores ?? []) add({ label: label(STORE, s.store), url: s.url, icon: 'external', primary: false });
    // The stage carries "Watch the film" when it shows the poster alone; the strip does otherwise.
    const watchOnStage = !!film && !film.videoId && !!film.posterId && !!film.externalUrl;
    if (film?.externalUrl && !watchOnStage) add({ label: copy('Watch'), url: film.externalUrl, icon: 'play', primary: !play });
    if (code?.liveUrl) add({ label: copy('Live'), url: code.liveUrl, icon: 'website', primary: !play && !film?.externalUrl });
    if (code?.repositoryUrl) add({ label: copy('Source'), url: code.repositoryUrl, icon: /github\.com/i.test(code.repositoryUrl) ? 'github' : 'code', primary: false });
    if (code?.packageUrl) add({ label: copy('Package'), url: code.packageUrl, icon: 'download', primary: false });
    return out;
  });

  /**
   * On a phone the facts stand two to a row; with an odd number of them besides the chips, the last
   * takes its row whole rather than leave the cell beside it empty.
   */
  readonly loneFact = computed<Fact | null>(() => {
    const single = this.facts().filter(f => !f.chips);
    return single.length % 2 === 1 ? single[single.length - 1] : null;
  });

  /** The piece's medium, which decides its facts and its ways in: "Film", "Game", "Code". */
  readonly leadKind = computed(() => workKindKey((this.item()?.facets ?? []).map(f => facetKind(f.type))));

  /**
   * The facts under the work, as the sheet lays them out for each kind. A game: what the owner
   * did, the engine, where it runs, where it was made. A film: the role, the format (kind, frame,
   * length), what it was made with, where it was shown. Anything else: the role, the team, the
   * timeline, the stack and where it lives.
   */
  readonly facts = computed<Fact[]>(() => {
    const w = this.item();
    if (!w) return [];
    const out: Fact[] = [];
    const roles = this.roles();
    if (roles.length) out.push({ label: copy('Role'), value: roles.join(', ') });
    const kind = this.leadKind();
    const game = this.facet('Game', 'game');
    const film = this.facet('Film', 'film');
    if (kind === 'Game' && game) {
      const engine = [[game.engine, game.engineVersion].filter(Boolean).join(' '), game.renderPipeline].filter(Boolean).join(' · ');
      if (engine) out.push({ label: copy('Engine'), value: engine });
      if (game.platforms?.length) out.push({ label: copy('Platform'), value: game.platforms.join(' · ') });
      const made = [game.jamName, game.jamPlacement].filter(Boolean).join(' · ');
      if (made) out.push({ label: copy('Made at'), value: made });
      else if (this.team()) out.push({ label: copy('Team'), value: this.team()! });
    } else if (kind === 'Film' && film) {
      const minutes = film.durationSeconds ? (film.durationSeconds < 120 ? this.clock(film.durationSeconds * 1000) : `${Math.round(film.durationSeconds / 60)} min`) : null;
      const aspect = film.aspect ? `${film.aspect.width}:${film.aspect.height}` : null;
      out.push({ label: copy('Format'), value: [label(FILM_FORMAT, film.format), aspect, minutes].filter(Boolean).join(' · ') });
      const tools = this.stack().chips.map(c => c.name);
      if (tools.length) out.push({ label: copy('Made with'), value: tools.join(' · ') });
      const shown = w.awards[0];
      if (shown) out.push({ label: copy('Shown at'), value: `${shown.issuer} ${shown.receivedOn.slice(0, 4)}` });
      else if (film.client) out.push({ label: copy('For'), value: film.client });
    } else {
      if (this.team()) out.push({ label: copy('Team'), value: this.team()! });
      out.push({ label: copy('Timeline'), value: this.timeline(w) });
      const chips = this.stack().chips;
      if (chips.length) out.push({ label: this.stack().label, chips: chips.map(c => c.name) });
      const links = this.links();
      if (links.length) out.push({ label: copy('Links'), links });
    }
    return out;
  });

  /** A game's and a film's ways in - play, watch, download, the source - as buttons before the story. */
  readonly actions = computed<FactLink[]>(() => {
    const kind = this.leadKind();
    return kind === 'Game' || kind === 'Film' ? this.links() : [];
  });

  /** "Code", "Film", "Game": the medium in the meta line. */
  kindWord(w: WorkItem): string {
    return workKind(w.facets.map(f => facetKind(f.type))) ?? '';
  }

  /** "Copy link" in the rail: the address of this piece, as the reader sees it. */
  readonly copied = signal(false);
  private copiedTimer: ReturnType<typeof setTimeout> | undefined;
  copyLink(): void {
    const view = this.document.defaultView;
    const url = view?.location.href;
    if (!url || !view?.navigator.clipboard) return;
    void view.navigator.clipboard.writeText(url).then(() => {
      this.copied.set(true);
      clearTimeout(this.copiedTimer);
      this.copiedTimer = setTimeout(() => this.copied.set(false), 2000);
    }, () => undefined);
  }

  /** "July 2026 — now", "March 2023 — January 2024" (the sheet's dash), or one month when it began and ended in it. */
  timeline(w: WorkItem): string {
    const month = (d: string) => formatDate(d, 'MMMM yyyy', 'en-US');
    const from = month(w.start);
    if (!w.end) return `${from} — ${copy('now')}`;
    const to = month(w.end);
    return from === to ? from : `${from} — ${to}`;
  }

  /** A game's trailer, resolved through the piece's own media list; the stage opens on it. */
  readonly trailer = computed(() => {
    const g = this.facet('Game', 'game');
    return g?.trailerId ? this.mediaById().get(g.trailerId) ?? null : null;
  });
  /** Where the game is played in the browser, from the play route or the facet's own address. */
  readonly playUrl = computed(() => this.playable()?.playableUrl ?? this.facet('Game', 'game')?.playableUrl ?? null);
  /** "0:06", "11:00". */
  clock(ms: number): string {
    const s = Math.round(ms / 1000);
    return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
  }

  /** The stages this piece has, for "On this page", each with what it holds. */
  readonly stages = computed<Stage[]>(() => {
    const w = this.item();
    if (!w) return [];
    const out: Stage[] = [];
    const seq = this.facetOf(w, 'Sequence')?.sequence;
    if (seq) out.push({ id: 'storyboard', title: copy('Storyboard'), detail: `${seq.panelCount ?? seq.panels.length} panels, ${seq.aspect.width}:${seq.aspect.height}${seq.frameRate ? `, ${seq.frameRate} fps` : ''}` });
    const systems = this.systems().length;
    if (systems) out.push({ id: 'systems', title: copy('Systems'), detail: `${systems}` });
    const gallery = this.facetOf(w, 'Gallery')?.gallery;
    const pictures = gallery ? gallery.items.filter(i => this.mediaById().has(i.mediaId)).length : 0;
    if (pictures) out.push({ id: 'gallery', title: copy('Gallery'), detail: `${pictures} ${copy(pictures === 1 ? 'picture' : 'pictures')}` });
    const prov = this.facetOf(w, 'Provenance')?.provenance;
    if (prov) out.push({ id: 'provenance', title: copy('How it was made'), detail: `${prov.steps.length} ${copy('steps')}, ${copy('from')} ${firstModel(prov)}` });
    const refs = this.references().length;
    if (refs) out.push({ id: 'references', title: copy('References'), detail: `${refs}` });
    return out;
  });

  // --- what people said ------------------------------------------------------------------

  /**
   * What people said about this piece in particular - a read of its own, not whichever page of
   * the site's references happens to be loaded, so it neither misses the ones past page one nor
   * changes when another page turns the pager.
   */
  readonly references = toSignal(
    toObservable(computed(() => this.item()?.id ?? null)).pipe(
      switchMap(id => (id ? this.api.feedbackFor(this.site.slug, id).pipe(catchError(() => of([] as Feedback[]))) : of([] as Feedback[])))
    ),
    { initialValue: [] as Feedback[] }
  );

  /** Whether the owner takes notes at all - the "say something" button goes nowhere otherwise. */
  readonly acceptsFeedback = computed(() => this.site.portfolio()?.feedbackPolicy?.acceptsFeedback ?? true);
  /** Not inside a share link: the reader there was sent one page, not the site's contact form. */
  readonly canSay = computed(() => !this.token() && this.acceptsFeedback());

  /** The Contact form, opened as a reference about this piece. */
  readonly sayParams = computed(() => ({ ...this.site.carried(), about: this.item()?.slug ?? null }));

  readonly ownerFirstName = computed(() => (this.site.ownerName() ?? '').split(/\s+/)[0] || 'The owner');

  // --- the way on ------------------------------------------------------------------------

  /** The three the API ranks beside it, read in the visitor's language. */
  readonly related = toSignal(
    toObservable(this.request).pipe(
      switchMap(({ slug, token, lang }) =>
        slug && !token ? this.api.related(this.site.slug, slug, 3, lang).pipe(catchError(() => of([] as RelatedWork[]))) : of([] as RelatedWork[])
      )
    ),
    { initialValue: [] as RelatedWork[] }
  );
  readonly relatedIds = computed<ReadonlySet<string>>(() => new Set(this.related().map(r => r.id)));
  /** The related pieces' kinds, from the index this page reads anyway. */
  readonly relatedKinds = computed<ReadonlyMap<string, string>>(() =>
    new Map(this.index().map(w => [w.id, workKind(w.facets) ?? ''] as [string, string]).filter(e => !!e[1])));

  /**
   * The index in its own order (newest first), or the share link's selection in the order the
   * owner gave it - one read either way, so the newer and the older piece are known.
   */
  private readonly index = toSignal(
    toObservable(computed(() => ({ token: this.token(), lang: this.site.language() }))).pipe(
      switchMap(({ token, lang }) =>
        (token ? this.api.shareWork(token, lang) : this.api.work(this.site.slug, {}, 1, 100, lang).pipe(map(p => p.items))).pipe(
          catchError(() => of([] as WorkItemSummary[]))
        )
      )
    ),
    { initialValue: [] as WorkItemSummary[] }
  );

  /**
   * The newer and the older piece beside this one. Walked within the face the reader is viewing
   * as, when this piece belongs to it, so the game face's reader steps from game to game.
   */
  readonly neighbours = computed(() => {
    const w = this.item();
    const all = this.index();
    if (!w || !all.length) return { previous: null, next: null };
    const faced = this.token() ? all : all.filter(x => this.site.shows(x.disciplineIds));
    const list = faced.some(x => x.slug === w.slug) ? faced : all;
    const i = list.findIndex(x => x.slug === w.slug);
    if (i < 0) return { previous: null, next: null };
    return { previous: list[i - 1] ?? null, next: list[i + 1] ?? null };
  });

  /**
   * Keyed on the piece that has loaded, not on the address: between a click on a related piece
   * and its arrival the address is already the new one while the item is still the old, and a
   * game's facet must not send the next piece's slug to the play route.
   */
  private readonly game = computed(() => {
    const w = this.item();
    return {
      slug: w && w.slug === this.slug() ? w.slug : '',
      token: this.token(),
      game: w?.facets.some(f => facetKind(f.type) === 'Game') ?? false
    };
  }, { equal: (a, b) => a.slug === b.slug && a.token === b.token && a.game === b.game });

  readonly playable = toSignal(
    toObservable(this.game).pipe(
      switchMap(({ slug, token, game }) =>
        slug && game && !token ? this.api.play(this.site.slug, slug).pipe(catchError(() => of(null as Playable | null))) : of(null as Playable | null)
      )
    ),
    { initialValue: null as Playable | null }
  );

  /** The systems in full from their route; on a share link, what the summarised read carried. */
  private readonly fetchedSystems = toSignal(
    toObservable(this.game).pipe(
      switchMap(({ slug, token, game }) =>
        slug && game && !token ? this.api.systems(this.site.slug, slug).pipe(catchError(() => of([] as SystemNote[]))) : of([] as SystemNote[])
      )
    ),
    { initialValue: [] as SystemNote[] }
  );
  readonly systems = computed(() => {
    const fetched = this.fetchedSystems();
    if (fetched.length) return fetched;
    return this.item()?.facets.find(f => facetKind(f.type) === 'Game')?.game?.systems ?? [];
  });

  constructor() {
    effect(() => {
      const w = this.item();
      const p = this.site.portfolio();
      if (!w || !p) return;
      this.seo.write(w.seo, { title: `${w.title} – ${p.fullName}`, description: w.summary, image: this.shareImage(), type: 'article' }, this.mediaById());
      this.seo.noindex(this.token() !== null);
      // The piece knows which languages it exists in; the shell writes the alternates from this.
      this.site.pageLanguages.set({
        languages: [...new Set([w.primaryLanguage, ...(w.translations ?? [])].map(l => l.toLowerCase()))],
        served: (w.language ?? w.primaryLanguage).toLowerCase()
      });
    });
    // A new piece opens with its rail folded again.
    effect(() => { this.item(); this.railOpen.set(false); });
    // "On this page" lands a stage under the sticky header, not behind it: the router's anchor
    // scrolling measures from the top of the window and knows nothing of scroll-margin.
    const doc = this.document;
    inject(ViewportScroller).setOffset(() => {
      const view = doc.defaultView;
      const header = view ? parseFloat(view.getComputedStyle(doc.documentElement).getPropertyValue('--folio-header-height')) : NaN;
      return [0, (Number.isFinite(header) ? header : 64) + 16];
    });
    inject(DestroyRef).onDestroy(() => {
      this.site.pageLanguages.set(null);
      this.seo.noindex(false);
    });
  }

  /** The picture a shared link to this piece previews: its cover, else its film's poster. */
  private readonly shareImage = computed(() => {
    const f = this.film();
    return this.cover() ?? (f?.posterId ? this.mediaById().get(f.posterId) ?? null : null);
  });

  /** A link inside the site keeps the face and the language the reader came with. */
  withCarried(params: Record<string, string>): Record<string, string | null> {
    return { ...this.site.carried(), ...params };
  }

  stars(rating: number): string {
    const r = Math.max(0, Math.min(5, Math.round(rating)));
    return '★'.repeat(r) + '☆'.repeat(5 - r);
  }

  kinds(w: WorkItem): string {
    return w.facets.map(f => label(FACET, facetKind(f.type))).join(', ');
  }

  kindIcon(w: WorkItem): IconName | null {
    const first = w.facets[0];
    return first ? FACET_ICON[facetKind(first.type)] ?? null : null;
  }

  years(w: WorkItem): string {
    return period(w.start, w.end);
  }

  facetOf(w: WorkItem, type: string) {
    return w.facets.find(f => facetKind(f.type) === type);
  }
}
