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
import { FACET, FACET_ICON, label, period } from '../sections/labels';
import { BlockHost } from '../work/blocks';
import {
  FacetFilm, FacetGallery, FacetPanel, FacetProvenance, PRODUCTION_ROLE, Storyboard, Systems, TaxonomyChip, TaxonomyChips,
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
    Storyboard, Systems, Related, Neighbours, TaxonomyChips, FacetBoards, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (item(); as w) {
      <article class="study">
        <!-- The opening: the work in the dark band, the way a film's title card sits on black. -->
        <div class="study__band">
          <div class="folio-container study__open">
            <header class="study__head" [attr.lang]="w.language ?? w.primaryLanguage">
              <p class="study__meta">
                <span class="study__kind">@if (kindIcon(w); as i) {<folio-icon [name]="i" />}{{ kinds(w) }}</span>
                @if (practices().length) {
                  <span>
                    @for (d of practices(); track d.id; let last = $last) {
                      <a [routerLink]="['/work']" [queryParams]="withCarried({ discipline: d.slug })">{{ d.name }}</a>@if (!last) {, }
                    }
                  </span>
                }
                <span>{{ years(w) }}</span>
                @if (w.publishedAt) { <span>{{ 'Published' | t }} <time [attr.datetime]="w.publishedAt">{{ w.publishedAt | date: 'MMMM yyyy' }}</time></span> }
              </p>
              <h1 class="study__title">{{ w.title }}</h1>
              <p class="study__lead">{{ w.summary }}</p>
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

            <section class="facts" [attr.aria-label]="'At a glance' | t">
              <dl class="facts__list">
                @if (roles().length) {
                  <div class="fact"><dt>{{ 'Role' | t }}</dt><dd>{{ roles().join(', ') }}</dd></div>
                }
                @if (team(); as t) {
                  <div class="fact"><dt>{{ 'Team' | t }}</dt><dd>{{ t }}</dd></div>
                }
                <div class="fact"><dt>{{ 'Timeline' | t }}</dt><dd>{{ timeline(w) }}</dd></div>
                @if (stack().chips.length) {
                  <div class="fact fact--stack"><dt>{{ stack().label }}</dt><dd><folio-taxonomy-chips [items]="stack().chips" /></dd></div>
                }
                @if (links().length) {
                  <div class="fact fact--links">
                    <dt class="folio-visually-hidden">{{ 'Links' | t }}</dt>
                    <dd>
                      @for (l of links(); track l.url + l.label) {
                        <a class="folio-button folio-button--small" [class.folio-button--primary]="l.primary" [href]="l.url" rel="noopener" target="_blank">
                          <folio-icon [name]="l.icon" />{{ l.label }}
                        </a>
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
                    <h2 class="rail__title" id="rail-awards"><folio-icon name="award" />{{ 'Awards' | t }}</h2>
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
                    <h2 class="rail__title" id="rail-tags"><folio-icon name="tag" />{{ 'Filed under' | t }}</h2>
                    <p class="tags">
                      @for (t of tags(); track t.id) {
                        <a class="folio-chip" [routerLink]="['/work']" [queryParams]="withCarried({ tag: t.slug })">{{ t.name }}</a>
                      }
                    </p>
                  </section>
                }

                @if (stages().length) {
                  <nav class="rail" aria-labelledby="rail-toc">
                    <h2 class="rail__title" id="rail-toc"><folio-icon name="layers" />{{ 'On this page' | t }}</h2>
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

            <folio-block-host class="study__blocks" id="story" [attr.lang]="w.primaryLanguage"
                              [blocks]="w.blocks" [media]="mediaById()" [layout]="w.customLayout"
                              empty="This piece has no content yet." />
          </div>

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
                  <a class="folio-button" routerLink="/contact" [queryParams]="sayParams()">{{ 'Say something about this piece' | t }} <folio-icon name="message" /></a>
                </p>
              }
            </section>
          }

          <folio-related class="study__related" [items]="related()" />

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

    /* --- the opening --------------------------------------------------------------------- */
    .study__band { padding-block: 16px 0; }
    @media (min-width: 960px) { .study__band { padding-block-start: 36px; } }
    .study__open { display: grid; gap: 28px; }
    @media (min-width: 960px) { .study__open { gap: 32px; } }
    .study__head { display: grid; gap: 16px; max-inline-size: 52rem; }
    .study__meta { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 0; margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); line-height: 1.5; color: var(--folio-text-faint); max-inline-size: none; }
    .study__meta > span { display: inline-flex; align-items: center; gap: 6px; }
    .study__meta > span + span::before { content: '·'; margin-inline: 8px; }
    .study__kind { color: var(--folio-text-title); font-weight: 500; }
    .study__kind folio-icon { inline-size: 14px; block-size: 14px; }
    .study__meta a { display: inline-flex; align-items: center; min-block-size: 24px; color: var(--folio-text-muted); font-weight: 500; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .study__meta a:hover { color: var(--folio-accent); }
    .study__meta a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .study__title { font-size: clamp(2.25rem, 1.5rem + 2.4vw, 3.5rem); font-weight: 600; line-height: 1.04; letter-spacing: -0.035em; color: var(--folio-text-title); text-wrap: balance; max-inline-size: 20ch; }
    .study__lead { margin: 0; font-size: clamp(1.0625rem, 1rem + 0.4vw, 1.25rem); line-height: 1.5; color: var(--folio-text-muted); max-inline-size: 58ch; text-wrap: pretty; }

    /* The work, across the container: 16:9 for a picture (cropped about its focal point), the
       film's own frame for a film. The media radius, nothing rounder. */
    .study__hero { display: block; border-radius: 12px; overflow: hidden; }
    .study__trailer { position: relative; background: var(--folio-sunk); }
    .study__trailer folio-media { display: block; }
    .stage__bar {
      position: absolute; inset-inline: 0; inset-block-end: 0;
      display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap;
      padding: 28px 16px 12px; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta);
      color: rgb(255 255 255 / 0.92); background: linear-gradient(180deg, transparent, rgb(0 0 0 / 0.55));
      font-variant-numeric: tabular-nums;
    }
    .stage__go { display: inline-flex; align-items: center; gap: 6px; min-block-size: 24px; color: #fff; text-decoration: none; font-weight: 500; }
    .stage__go folio-icon { inline-size: 16px; block-size: 16px; }
    .stage__go:hover folio-icon { translate: var(--folio-hover-shift) 0; }
    folio-media.study__hero { background-color: var(--folio-sunk); }

    /* The facts: a quiet strip on a desktop, two columns on a phone. */
    /* The facts: a quiet panel with the hairline and the control radius; mono labels, one line each. */
    .facts { padding: 18px 20px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-raised); }
    @media (min-width: 960px) { .facts { padding: 22px 28px; } }
    .facts__list { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 20px 16px; margin: 0; }
    .fact { display: grid; gap: var(--folio-space-1); align-content: start; min-inline-size: 0; }
    .fact--stack, .fact--links { grid-column: 1 / -1; }
    @media (min-width: 960px) {
      .facts__list { display: flex; flex-wrap: wrap; gap: var(--folio-space-4) var(--folio-space-5); align-items: flex-start; }
      .fact { flex: 0 1 auto; max-inline-size: 16rem; }
      .fact--stack { flex: 1 1 18rem; max-inline-size: none; }
      .fact--links { flex: 0 0 auto; max-inline-size: none; margin-inline-start: auto; align-self: center; }
    }
    .fact dt { font-family: var(--folio-font-mono); font-size: 0.75rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); line-height: 1.4; color: var(--folio-text-faint); }
    .fact dd { margin: 0; font-size: 0.9375rem; line-height: 1.5; font-weight: 500; color: var(--folio-text-title); }
    .fact--stack dd { padding-block-start: 2px; }
    .fact--links dd { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }

    /* --- the body: the story at the measure, the rail beside it ----------------------------- */
    .study__main { display: grid; gap: 56px; padding-block: 32px 24px; }
    @media (min-width: 960px) { .study__main { gap: 72px; padding-block: 48px 24px; } }
    .study__body { display: grid; gap: 24px; align-items: start; }
    @media (min-width: 1024px) {
      .study__body { grid-template-columns: minmax(0, 1fr) 300px; grid-template-areas: 'story rail'; column-gap: 72px; }
      .study__blocks { grid-area: story; }
      .study__rail {
        grid-area: rail;
        position: sticky;
        inset-block-start: calc(var(--folio-header-height, 64px) + 24px);
      }
    }
    .study__blocks { scroll-margin-block-start: calc(var(--folio-header-height, 64px) + var(--folio-space-4)); }

    /* On a phone the rail is a disclosure above the story; from 1024 it is always open. */
    .rail__toggle {
      display: flex; justify-content: space-between; align-items: center; inline-size: 100%;
      min-block-size: var(--folio-control-height, 44px); padding: 0;
      border: 0; border-block: 1px solid var(--folio-border); background: none;
      font: inherit; font-size: var(--folio-step-0); font-weight: 600; color: var(--folio-text-title); cursor: pointer;
    }
    .rail__toggle:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .rail__chev { inline-size: 18px; block-size: 18px; transition: rotate var(--folio-duration-small) var(--folio-ease); }
    .rail__toggle[aria-expanded='true'] .rail__chev { rotate: 180deg; }
    .rail__content { display: none; gap: var(--folio-space-4); padding-block: var(--folio-space-3) var(--folio-space-2); }
    .rail__content--open { display: grid; }
    @media (min-width: 1024px) {
      .rail__toggle { display: none; }
      .rail__content { display: grid; padding-block: 0; }
    }

    .rail { display: grid; gap: 10px; padding-block-start: 16px; border-block-start: 1px solid var(--folio-border); }
    .rail__title { display: inline-flex; align-items: center; gap: 8px; font-size: 0.875rem; font-weight: 600; line-height: 1.4; color: var(--folio-text-title); }
    .rail__title folio-icon { inline-size: 16px; block-size: 16px; color: var(--folio-text-faint); }
    .awards { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-3); }
    .award { display: grid; grid-template-columns: 8px minmax(0, 1fr); gap: var(--folio-space-2); align-items: start; font-size: var(--folio-step--1); line-height: 1.5; }
    .award__dot { inline-size: 8px; block-size: 8px; margin-block-start: 0.5em; border-radius: 50%; background: var(--folio-horizon-glow); }
    .award__words { display: grid; }
    .award b { font-weight: 600; color: var(--folio-text-title); }
    .award a, .toc a { color: inherit; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .award a:hover { color: var(--folio-accent); }
    .award a:focus-visible, .toc a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .award__meta { color: var(--folio-text-muted); }
    .award__note { color: var(--folio-text-faint); }
    .tags { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); margin: 0; }
    .toc { margin: 0; padding: 0; list-style: none; display: grid; }
    .toc a { display: flex; justify-content: space-between; align-items: baseline; gap: var(--folio-space-3); min-block-size: 44px; padding-block: var(--folio-space-2); border-block-end: 1px solid var(--folio-border); font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text-title); }
    .toc li:last-child a { border-block-end: 0; }
    .toc a:hover { color: var(--folio-accent); }
    .toc__detail { font-size: 0.8125rem; font-weight: 400; color: var(--folio-text-faint); text-align: end; }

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
    return n === 1 ? 'Solo' : `${n} people`;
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

  /** Where the work lives: the game, the film, the live site, the source, the package. */
  readonly links = computed<FactLink[]>(() => {
    const out: FactLink[] = [];
    const code = this.facet('Code', 'code');
    const film = this.facet('Film', 'film');
    const game = this.facet('Game', 'game');
    const play = this.playable()?.playableUrl ?? game?.playableUrl ?? null;
    if (play) out.push({ label: copy('Play'), url: play, icon: 'game', primary: true });
    // The stage carries "Watch the film" when it shows the poster alone; the strip does otherwise.
    const watchOnStage = !!film && !film.videoId && !!film.posterId && !!film.externalUrl;
    if (film?.externalUrl && !watchOnStage) out.push({ label: copy('Watch'), url: film.externalUrl, icon: 'play', primary: !play });
    if (code?.liveUrl) out.push({ label: copy('Live'), url: code.liveUrl, icon: 'website', primary: !play && !film?.externalUrl });
    if (code?.repositoryUrl) out.push({ label: copy('Source'), url: code.repositoryUrl, icon: /github\.com/i.test(code.repositoryUrl) ? 'github' : 'code', primary: false });
    if (code?.packageUrl) out.push({ label: copy('Package'), url: code.packageUrl, icon: 'download', primary: false });
    return out;
  });

  /** "July 2026 – now", "March 2023 – January 2024", or one month when it began and ended in it. */
  timeline(w: WorkItem): string {
    const month = (d: string) => formatDate(d, 'MMMM yyyy', 'en-US');
    const from = month(w.start);
    if (!w.end) return `${from} – now`;
    const to = month(w.end);
    return from === to ? from : `${from} – ${to}`;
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
      this.seo.write(w.seo, { title: `${w.title} – ${p.fullName}`, description: w.summary, image: this.shareImage() }, this.mediaById());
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
    const doc = inject(DOCUMENT);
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
