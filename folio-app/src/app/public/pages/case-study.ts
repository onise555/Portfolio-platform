import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { WorkCard } from 'design';
import { catchError, combineLatest, map, of, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import {
  ApiProblem, Block, Facet, MediaRef, Metric, Playable, RelatedWork, SystemNote, WorkItem
} from '../../core/api/models';
import { markdownToHtml } from '../../core/markdown';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Media } from '../media/media';
import { FACET, facetKinds, label, period } from '../sections/labels';
import { PageState } from './page-state';

/**
 * The case study - FRONTEND-DESIGN §9, the page that matters. `/work/{slug}`.
 *
 * One read brings the piece with its blocks, its facets, its awards and every picture they
 * mention, so nothing above the fold waits on a second request. The title, the kind and the
 * period, the summary as a lead, the cover; then the blocks in order, each of the eight kinds
 * drawn as itself: prose from Markdown, a picture or a film at the width the owner chose, code
 * with its language and the lines that matter marked, a diagram as steps, a before-and-after
 * with a divider the reader drags, the decision with its cost, the numbers, an embed that loads
 * nothing until it is asked to. Beside them, what the facet knows: the stack and the repository
 * for code, the engine and the playable for a game, the format and where to watch for a film,
 * the generation steps for a piece made with machines. Then three related pieces, and the way
 * back to the index.
 */
@Component({
  selector: 'folio-case-study',
  imports: [RouterLink, DatePipe, Media, WorkCard, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (item(); as w) {
      <article class="study" [attr.lang]="w.primaryLanguage">
        <header class="study__head">
          <p class="study__meta">
            <span>{{ kinds(w) }}</span>
            <span>{{ years(w) }}</span>
            @if (w.publishedAt) { <span>Published {{ w.publishedAt | date: 'MMMM yyyy' }}</span> }
          </p>
          <h1 class="study__title">{{ w.title }}</h1>
          <p class="study__summary">{{ w.summary }}</p>
        </header>

        @if (cover(); as c) {
          <folio-media class="study__cover" [ref]="c" sizes="(min-width: 1200px) 1200px, 100vw" [priority]="true" [style.view-transition-name]="'work-' + w.id" />
        }

        <div class="study__body">
          <div class="study__blocks">
            @for (b of w.blocks; track $index) {
              @switch (blockKind(b)) {
                @case ('RichText') {
                  <div class="block block--prose prose" [innerHTML]="html(b)"></div>
                }
                @case ('Media') {
                  @if (media(b.mediaId); as m) {
                    <figure class="block block--media" [class.block--wide]="b.mediaLayout === 'Wide'" [class.block--bleed]="b.mediaLayout === 'FullBleed'">
                      <folio-media [ref]="m" sizes="(min-width: 1200px) 1200px, 100vw" />
                      @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
                    </figure>
                  }
                }
                @case ('Code') {
                  <figure class="block block--code block--wide">
                    <figcaption class="code__bar">
                      <span>{{ b.language || 'code' }}</span>
                      <button type="button" class="code__copy" (click)="copy(b.code)">{{ copied() === b.code ? 'Copied' : 'Copy' }}</button>
                    </figcaption>
                    <pre><code>@for (line of lines(b); track $index) {<span class="code__line" [class.code__line--hit]="line.hit">{{ line.text }}</span>
}</code></pre>
                  </figure>
                }
                @case ('Diagram') {
                  <figure class="block block--diagram block--wide">
                    @if (b.steps?.length) {
                      <div class="diagram__steps" role="group" aria-label="Diagram steps">
                        @for (s of b.steps; track $index; let i = $index) {
                          <button type="button" class="diagram__step" [class.diagram__step--on]="step(b) === i" (click)="setStep(b, i)">{{ i + 1 }}</button>
                        }
                      </div>
                      <pre class="diagram__source">{{ b.steps![step(b)] }}</pre>
                    } @else if (b.diagramSource) {
                      <pre class="diagram__source">{{ b.diagramSource }}</pre>
                    }
                    @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
                  </figure>
                }
                @case ('Comparison') {
                  @if (media(b.beforeMediaId); as before) {
                    @if (media(b.afterMediaId); as after) {
                      <figure class="block block--compare block--wide" [class.compare--side]="b.comparisonMode === 'SideBySide'">
                        @if (b.comparisonMode === 'SideBySide') {
                          <div class="compare__pair">
                            <folio-media [ref]="before" sizes="50vw" /><folio-media [ref]="after" sizes="50vw" />
                          </div>
                          <div class="compare__labels"><span>Before</span><span>After</span></div>
                        } @else if (b.comparisonMode === 'Toggle') {
                          <div class="compare__stage">
                            <folio-media [ref]="toggled(b) ? after : before" sizes="100vw" />
                          </div>
                          <button type="button" class="compare__toggle" (click)="toggle(b)">{{ toggled(b) ? 'Show before' : 'Show after' }}</button>
                        } @else {
                          <div class="compare__stage" [style.--cut.%]="cut(b)">
                            <folio-media class="compare__after" [ref]="after" sizes="100vw" />
                            <folio-media class="compare__before" [ref]="before" sizes="100vw" />
                            <span class="compare__divider" aria-hidden="true"></span>
                            <input class="compare__range" type="range" min="0" max="100" [value]="cut(b)" (input)="setCut(b, $event)" aria-label="Before and after" />
                          </div>
                          <div class="compare__labels"><span>Before</span><span>After</span></div>
                        }
                        @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
                      </figure>
                    }
                  }
                }
                @case ('Decision') {
                  <aside class="block block--decision">
                    <p class="decision__label">Decision</p>
                    @if (b.title) { <h3 class="decision__title">{{ b.title }}</h3> }
                    @if (b.context) { <p class="decision__context">{{ b.context }}</p> }
                    @if (b.choice) { <p class="decision__choice">{{ b.choice }}</p> }
                    @if (b.tradeoff) { <p class="decision__cost"><span>The cost</span> {{ b.tradeoff }}</p> }
                  </aside>
                }
                @case ('Metrics') {
                  <dl class="block block--metrics block--wide">
                    @for (m of b.metrics ?? []; track m.label) {
                      <div class="metric">
                        <dd>{{ m.value }}@if (m.unit) { <small>{{ m.unit }}</small> }</dd>
                        <dt>{{ m.label }}</dt>
                      </div>
                    }
                  </dl>
                }
                @case ('Embed') {
                  @if (b.url) {
                    <figure class="block block--embed block--wide">
                      @if (playing() === b.url && embedUrl(b.url); as src) {
                        <iframe [src]="src" title="Embedded player" allow="autoplay; fullscreen; picture-in-picture" allowfullscreen loading="lazy"></iframe>
                      } @else {
                        <div class="embed__poster">
                          <p>{{ b.embedProvider || provider(b.url) }}</p>
                          @if (embedUrl(b.url)) {
                            <button type="button" class="embed__play" (click)="playing.set(b.url)">Play here</button>
                          }
                          <a [href]="b.url" rel="noopener">Open on {{ b.embedProvider || provider(b.url) }}</a>
                        </div>
                      }
                      @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
                    </figure>
                  }
                }
              }
            } @empty {
              <p class="study__empty">This piece has no content yet.</p>
            }
          </div>

          <aside class="study__rail">
            @for (f of w.facets; track f.type) {
              <section class="facet">
                <h2 class="facet__title">{{ facetName(f.type) }}</h2>
                @switch (facetKind(f)) {
                  @case ('Code') {
                    @if (f.code; as c) {
                      @if (names(c.technologyIds); as stack) { @if (stack) { <p><span class="facet__k">Stack</span>{{ stack }}</p> } }
                      @if (c.myRole) { <p><span class="facet__k">Role</span>{{ c.myRole }}@if (c.teamSize) {, team of {{ c.teamSize }}}</p> }
                      @if (c.stats; as s) {
                        <p><span class="facet__k">Repository</span>{{ s.stars }} stars, {{ s.forks }} forks@if (s.testCount) {, {{ s.testCount }} tests}@if (s.guardrailCount) {, {{ s.guardrailCount }} guardrails}</p>
                      }
                      <p class="facet__links">
                        @if (c.repositoryUrl) { <a [href]="c.repositoryUrl" rel="noopener">Source</a> }
                        @if (c.liveUrl) { <a [href]="c.liveUrl" rel="noopener">Live</a> }
                        @if (c.packageUrl) { <a [href]="c.packageUrl" rel="noopener">Package</a> }
                      </p>
                    }
                  }
                  @case ('Game') {
                    @if (f.game; as g) {
                      <p><span class="facet__k">Engine</span>{{ g.engine }}@if (g.engineVersion) { {{ g.engineVersion }}}</p>
                      @if (g.platforms.length) { <p><span class="facet__k">Platforms</span>{{ g.platforms.join(', ') }}</p> }
                      @if (g.genre) { <p><span class="facet__k">Genre</span>{{ g.genre }}</p> }
                      @if (g.myRole) { <p><span class="facet__k">Role</span>{{ g.myRole }}@if (g.teamSize) {, team of {{ g.teamSize }}}</p> }
                      @if (g.jamName) { <p><span class="facet__k">Jam</span>{{ g.jamName }}@if (g.jamPlacement) {, {{ g.jamPlacement }}}</p> }
                      @if (playable(); as p) {
                        @if (p.playableUrl) {
                          <a class="facet__button" [href]="p.playableUrl" rel="noopener">Play in the browser</a>
                        }
                        @for (s of p.stores; track s.url) { <a class="facet__store" [href]="s.url" rel="noopener">{{ s.store }}</a> }
                        @if (p.playtime || p.buildSizeMb) {
                          <p class="facet__small">@if (p.playtime) {{{ p.playtime }}}@if (p.playtime && p.buildSizeMb) {, }@if (p.buildSizeMb) {{{ p.buildSizeMb }} MB}</p>
                        }
                      }
                      @if (systems().length) {
                        <h3 class="facet__sub">Systems</h3>
                        <ol class="facet__systems">
                          @for (s of systems(); track s.order) {
                            <li><b>{{ s.name }}</b><span>{{ s.problem }}</span><span class="facet__small">{{ s.approach }}</span></li>
                          }
                        </ol>
                      }
                    }
                  }
                  @case ('Film') {
                    @if (f.film; as m) {
                      <p><span class="facet__k">Format</span>{{ m.format }}@if (m.aspect) {, {{ m.aspect.width }}:{{ m.aspect.height }}}@if (m.durationSeconds) {, {{ minutes(m.durationSeconds) }}}</p>
                      <p><span class="facet__k">Role</span>{{ m.role }}</p>
                      @if (m.client) { <p><span class="facet__k">Client</span>{{ m.client }}</p> }
                      @if (m.spokenLanguage) { <p><span class="facet__k">Language</span>{{ m.spokenLanguage }}@if (m.subtitles?.length) {, subtitles in {{ m.subtitles!.join(', ') }}}</p> }
                      @if (tools(m.toolIds); as t) { @if (t) { <p><span class="facet__k">Made with</span>{{ t }}</p> } }
                      @if (m.externalUrl) { <a class="facet__button" [href]="m.externalUrl" rel="noopener">Watch the film</a> }
                      @if (m.credits?.length) {
                        <h3 class="facet__sub">Credits</h3>
                        <ul class="facet__credits">
                          @for (c of m.credits; track c.name) { <li><span>{{ c.role }}</span>@if (c.url) { <a [href]="c.url" rel="noopener">{{ c.name }}</a> } @else { {{ c.name }} }</li> }
                        </ul>
                      }
                    }
                  }
                  @case ('Design') {
                    @if (f.design; as d) {
                      @if (d.client) { <p><span class="facet__k">Client</span>{{ d.client }}</p> }
                      @if (tools(d.toolIds); as t) { @if (t) { <p><span class="facet__k">Tools</span>{{ t }}</p> } }
                      @if (d.deliverables?.length) { <p><span class="facet__k">Delivered</span>{{ d.deliverables!.join(', ') }}</p> }
                    }
                  }
                  @case ('Sequence') {
                    @if (f.sequence; as s) {
                      <p><span class="facet__k">Board</span>{{ s.panelCount ?? s.panels.length }} panels, {{ s.aspect.width }}:{{ s.aspect.height }}@if (s.frameRate) {, {{ s.frameRate }} fps}</p>
                      @if (s.boardNote) { <p class="facet__small">{{ s.boardNote }}</p> }
                    }
                  }
                  @case ('Gallery') {
                    @if (f.gallery; as g) {
                      <p><span class="facet__k">Gallery</span>{{ g.items.length }} pictures</p>
                    }
                  }
                  @case ('Provenance') {
                    @if (f.provenance; as p) {
                      @if (p.summary) { <p class="facet__small">{{ p.summary }}</p> }
                      <ol class="facet__steps">
                        @for (s of p.steps; track s.order) {
                          <li><b>{{ s.kind }}</b><span>{{ s.model }}@if (s.modelVersion) { {{ s.modelVersion }}}@if (s.iterations) {, {{ s.iterations }} iterations}</span></li>
                        }
                      </ol>
                    }
                  }
                }
              </section>
            }

            @if (w.awards.length) {
              <section class="facet">
                <h2 class="facet__title">Awards</h2>
                <ul class="facet__awards">
                  @for (a of w.awards; track a.title) {
                    <li><b>{{ a.title }}</b><span>{{ a.issuer }}, {{ a.receivedOn | date: 'yyyy' }}</span>@if (a.note) { <span class="facet__small">{{ a.note }}</span> }</li>
                  }
                </ul>
              </section>
            }

            @if (tagNames(w.tagIds); as tags) {
              @if (tags) { <p class="facet__tags">{{ tags }}</p> }
            }
          </aside>
        </div>

        @if (gallery(w); as pics) {
          @if (pics.length) {
            <section class="study__gallery">
              @for (p of pics; track p.id) {
                <figure><folio-media [ref]="p.ref" sizes="(min-width: 768px) 33vw, 100vw" />@if (p.caption) { <figcaption>{{ p.caption }}</figcaption> }</figure>
              }
            </section>
          }
        }

        @if (related().length) {
          <section class="study__related">
            <h2 class="study__related-title">Related</h2>
            <div class="study__related-grid">
              @for (r of related(); track r.id) {
                <folio-work-card
                  [title]="r.title"
                  [summary]="r.summary"
                  [kind]="r.reason"
                  [href]="'/work/' + r.slug"
                  [coverUrl]="r.coverImage?.url ?? null"
                  [coverAlt]="r.coverImage?.altText ?? ''" />
              }
            </div>
          </section>
        }

        <footer class="study__foot">
          <a [routerLink]="back()" queryParamsHandling="preserve">Back to the work</a>
        </footer>
      </article>
    } @else {
      <folio-page-state [problem]="problem()" loading="Loading the piece…" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding-inline: var(--folio-space-4); }

    .study__head { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-6) var(--folio-space-5); max-inline-size: 60ch; }
    .study__meta { display: flex; flex-wrap: wrap; gap: var(--folio-space-3); margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .study__title { font-size: var(--folio-step-4); }
    .study__summary { margin: 0; font-size: var(--folio-step-1); color: var(--folio-text-muted); line-height: 1.45; }

    .study__cover { border-radius: var(--folio-radius-2); margin-block-end: var(--folio-space-6); }

    /* Two tracks: the blocks at the measure, the facet's rail beside them from 1024. */
    .study__body { display: grid; gap: var(--folio-space-6); align-items: start; }
    @media (min-width: 1024px) { .study__body { grid-template-columns: minmax(0, 8fr) minmax(0, 4fr); gap: var(--folio-space-7); } }
    .study__blocks { display: grid; gap: var(--folio-space-4); min-inline-size: 0; }
    .block--prose + .block--prose { margin-block-start: calc(-1 * var(--folio-space-2)); }
    .block { max-inline-size: var(--folio-measure); }
    .block--wide { max-inline-size: none; }
    .block--bleed { max-inline-size: none; margin-inline: calc(-1 * var(--folio-space-4)); }
    @media (min-width: 1024px) { .block--bleed { margin-inline: 0; } }

    figcaption { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .block--media folio-media { border-radius: var(--folio-radius-2); }

    /* Prose from Markdown: the reading column, headings inside it one rank down. */
    .prose { line-height: 1.65; }
    .prose :is(h2, h3, h4) { margin-block: var(--folio-space-5) var(--folio-space-2); }
    .prose h2 { font-size: var(--folio-step-2); }
    .prose h3 { font-size: var(--folio-step-1); }
    .prose h4 { font-size: var(--folio-step-0); }
    .prose p { margin-block: 0 var(--folio-space-3); }
    .prose > :last-child { margin-block-end: 0; }
    .prose ul, .prose ol { padding-inline-start: 1.4em; margin-block: 0 var(--folio-space-3); }
    .prose li { margin-block: 0.25em; }
    .prose blockquote { margin: var(--folio-space-4) 0; padding-inline-start: var(--folio-space-3); border-inline-start: 2px solid var(--folio-border); color: var(--folio-text-muted); }
    .prose code { font-family: var(--folio-font-mono); font-size: 0.9em; background: var(--folio-surface); padding: 0.1em 0.35em; border-radius: var(--folio-radius-1); border: 1px solid var(--folio-border); }
    .prose pre { background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); padding: var(--folio-space-3); overflow: auto; }
    .prose pre code { border: 0; background: none; padding: 0; }

    /* Code: the language and a copy button on a bar, the lines the owner marked on a tint. */
    .block--code { margin: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: hidden; background: var(--folio-surface); }
    .code__bar { display: flex; justify-content: space-between; align-items: center; margin: 0; padding: var(--folio-space-2) var(--folio-space-3); border-block-end: 1px solid var(--folio-border); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .code__copy { font: inherit; background: none; border: 1px solid var(--folio-border); border-radius: 999px; padding: 0.15em 0.8em; color: var(--folio-text); cursor: pointer; }
    .code__copy:hover { border-color: var(--folio-text); }
    .block--code pre { margin: 0; padding: var(--folio-space-3) 0; overflow: auto; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); line-height: 1.6; }
    .code__line { display: block; padding-inline: var(--folio-space-3); min-block-size: 1.6em; white-space: pre; }
    .code__line--hit { background: color-mix(in oklab, var(--folio-accent) 10%, transparent); box-shadow: inset 2px 0 0 var(--folio-accent); }

    /* Diagram: the steps as numbered buttons, the current step's source beneath. */
    .block--diagram { margin: 0; }
    .diagram__steps { display: flex; gap: var(--folio-space-2); margin-block-end: var(--folio-space-3); }
    .diagram__step { font: inherit; inline-size: 36px; block-size: 36px; border-radius: 50%; border: 1px solid var(--folio-border); background: none; color: var(--folio-text); cursor: pointer; }
    .diagram__step--on { background: var(--folio-text); color: var(--folio-bg); border-color: var(--folio-text); }
    .diagram__source { margin: 0; padding: var(--folio-space-3); background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: auto; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; }

    /* Before and after: the after picture underneath, the before clipped to the divider. */
    .block--compare { margin: 0; }
    .compare__stage { position: relative; --cut: 50; border-radius: var(--folio-radius-2); overflow: hidden; }
    .compare__before { position: absolute; inset: 0; clip-path: inset(0 calc(100% - var(--cut) * 1%) 0 0); }
    .compare__divider { position: absolute; inset-block: 0; inset-inline-start: calc(var(--cut) * 1%); inline-size: 2px; background: var(--folio-bg); box-shadow: 0 0 0 1px rgb(0 0 0 / 0.2); translate: -1px 0; pointer-events: none; }
    .compare__range { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; margin: 0; opacity: 0; cursor: ew-resize; }
    .compare__pair { display: grid; grid-template-columns: 1fr 1fr; gap: var(--folio-space-2); }
    .compare__pair folio-media { border-radius: var(--folio-radius-2); }
    .compare__labels { display: flex; justify-content: space-between; margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .compare__toggle { font: inherit; margin-block-start: var(--folio-space-2); background: none; border: 1px solid var(--folio-border); border-radius: 999px; padding: 0.3em 1em; cursor: pointer; color: var(--folio-text); }

    /* The decision: the one block that says why, its choice in ink and its cost plainly named. */
    .block--decision { padding: var(--folio-space-4); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); display: grid; gap: var(--folio-space-2); }
    .decision__label { margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .decision__title { font-size: var(--folio-step-1); }
    .decision__context { margin: 0; color: var(--folio-text-muted); }
    .decision__choice { margin: 0; font-weight: 500; }
    .decision__cost { margin: 0; color: var(--folio-text-muted); }
    .decision__cost span { color: var(--folio-text); font-weight: 500; margin-inline-end: 0.4em; }

    /* Metrics: one to eight numbers at reading distance, the label beneath each. */
    .block--metrics { display: grid; grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr)); gap: var(--folio-space-4); margin: 0; padding-block: var(--folio-space-3); border-block: 1px solid var(--folio-border); }
    .metric dd { margin: 0; font-family: var(--folio-font-display); font-weight: 600; font-size: var(--folio-step-3); font-variant-numeric: tabular-nums; line-height: 1; }
    .metric dd small { font-size: 0.5em; font-weight: 500; color: var(--folio-text-muted); margin-inline-start: 0.2em; }
    .metric dt { margin-block-start: var(--folio-space-1); font-size: var(--folio-step--1); color: var(--folio-text-muted); }

    /* Embed: nothing third-party loads until the reader asks. */
    .block--embed { margin: 0; }
    .block--embed iframe { inline-size: 100%; aspect-ratio: 16 / 9; border: 0; border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .embed__poster { display: grid; place-content: center; gap: var(--folio-space-2); aspect-ratio: 16 / 9; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); text-align: center; }
    .embed__poster p { margin: 0; color: var(--folio-text-muted); }
    .embed__play { font: inherit; font-weight: 500; background: var(--folio-text); color: var(--folio-bg); border: 0; border-radius: 999px; padding: 0.5em 1.4em; cursor: pointer; }

    /* The rail: what the facet knows, as short labelled lines. */
    .study__rail { display: grid; gap: var(--folio-space-5); align-content: start; }
    @media (min-width: 1024px) { .study__rail { position: sticky; inset-block-start: calc(56px + var(--folio-space-4)); } }
    .facet { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .facet__title { font-size: var(--folio-step-0); font-weight: 600; }
    .facet p { margin: 0; font-size: var(--folio-step--1); }
    .facet__k { display: block; color: var(--folio-text-muted); }
    .facet__links { display: flex; gap: var(--folio-space-3); }
    .facet__button { display: inline-flex; align-items: center; justify-self: start; min-block-size: 44px; padding: 0 var(--folio-space-4); margin-block-start: var(--folio-space-2); border: 1px solid var(--folio-text); border-radius: var(--folio-radius-2); background: var(--folio-text); color: var(--folio-bg); font-weight: 500; text-decoration: none; }
    .facet__store { font-size: var(--folio-step--1); }
    .facet__small { color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .facet__sub { font-size: var(--folio-step--1); font-weight: 600; margin-block-start: var(--folio-space-2); }
    .facet__systems, .facet__steps, .facet__credits, .facet__awards { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-2); font-size: var(--folio-step--1); }
    .facet__systems li, .facet__steps li, .facet__awards li { display: grid; gap: 2px; }
    .facet__credits li { display: flex; gap: var(--folio-space-2); }
    .facet__credits li span { color: var(--folio-text-muted); min-inline-size: 6rem; }
    .facet__tags { margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }

    .study__gallery { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr)); gap: var(--folio-space-3); margin-block-start: var(--folio-space-6); }
    .study__gallery figure { margin: 0; }
    .study__gallery folio-media { border-radius: var(--folio-radius-2); }

    .study__related { margin-block-start: var(--folio-space-7); padding-block-start: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .study__related-title { font-size: var(--folio-step-2); margin-block-end: var(--folio-space-4); }
    .study__related-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); }

    .study__foot { padding-block: var(--folio-space-6); }
    .study__foot a { font-weight: 500; }
    .study__empty { color: var(--folio-text-muted); }
  `
})
export class CaseStudy {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);

  private readonly slug = toSignal(this.route.paramMap.pipe(map(p => p.get('slug') ?? '')), { initialValue: '' });
  /** On `/s/{token}/work/{slug}` the same page reads the piece through the link - drafts included when it says so. */
  private readonly token = toSignal(this.route.paramMap.pipe(map(p => p.get('token'))), { initialValue: null as string | null });

  /** The piece, or the server's problem with it. */
  private readonly loaded = toSignal(
    toObservable(computed(() => ({ slug: this.slug(), token: this.token() }))).pipe(
      switchMap(({ slug, token }) =>
        slug
          ? (token ? this.api.shareWorkItem(token, slug) : this.api.workItem(this.site.slug, slug)).pipe(
              map(item => ({ item, problem: null as ApiProblem | null })),
              catchError((problem: ApiProblem) => of({ item: null as WorkItem | null, problem }))
            )
          : of({ item: null as WorkItem | null, problem: null as ApiProblem | null })
      )
    ),
    { initialValue: { item: null as WorkItem | null, problem: null as ApiProblem | null } }
  );

  /** The way back: the index, or the share page this piece was opened from. */
  readonly back = computed(() => (this.token() ? ['/s', this.token()] : ['/work']));

  readonly item = computed(() => this.loaded().item);
  readonly problem = computed(() => this.loaded().problem);

  /** Everything the piece mentions, by id: the cover, a block's picture, a credit's poster. */
  private readonly mediaById = computed(() => new Map((this.item()?.media ?? []).map(m => [m.id, m])));
  readonly cover = computed(() => this.media(this.item()?.coverImageId));

  /** The three the API ranks beside it, the playable and the systems - only when the facet asks. */
  readonly related = toSignal(
    toObservable(computed(() => ({ slug: this.slug(), token: this.token() }))).pipe(
      switchMap(({ slug, token }) => (slug && !token ? this.api.related(this.site.slug, slug).pipe(catchError(() => of([] as RelatedWork[]))) : of([] as RelatedWork[])))
    ),
    { initialValue: [] as RelatedWork[] }
  );
  private readonly game = computed(() => this.item()?.facets.some(f => kind(f.type) === 'Game') ?? false);
  readonly playable = toSignal(
    combineLatest([toObservable(this.slug), toObservable(this.game)]).pipe(
      switchMap(([s, game]) => (s && game ? this.api.play(this.site.slug, s).pipe(catchError(() => of(null as Playable | null))) : of(null as Playable | null)))
    ),
    { initialValue: null as Playable | null }
  );
  readonly systems = toSignal(
    combineLatest([toObservable(this.slug), toObservable(this.game)]).pipe(
      switchMap(([s, game]) => (s && game ? this.api.systems(this.site.slug, s).pipe(catchError(() => of([] as SystemNote[]))) : of([] as SystemNote[])))
    ),
    { initialValue: [] as SystemNote[] }
  );

  readonly copied = signal<string | null>(null);
  readonly playing = signal<string | null>(null);
  private readonly steps = signal(new Map<Block, number>());
  private readonly cuts = signal(new Map<Block, number>());
  private readonly toggles = signal(new Set<Block>());

  constructor() {
    effect(() => {
      const w = this.item();
      const p = this.site.portfolio();
      if (!w || !p) return;
      this.seo.write(w.seo, { title: `${w.title} – ${p.fullName}`, description: w.summary }, this.mediaById());
      this.seo.noindex(this.token() !== null);
    });
  }

  media(id: string | null | undefined): MediaRef | null {
    return id ? this.mediaById().get(id) ?? null : null;
  }

  html(b: Block): string {
    return markdownToHtml(b.markdown);
  }

  /** The code as lines, the ones inside `highlightRange` ("3-5", "7") marked. */
  lines(b: Block): { text: string; hit: boolean }[] {
    const hits = new Set<number>();
    for (const part of (b.highlightRange ?? '').split(',')) {
      const m = /^\s*(\d+)(?:\s*-\s*(\d+))?\s*$/.exec(part);
      if (!m) continue;
      const from = Number(m[1]);
      const to = m[2] ? Number(m[2]) : from;
      for (let n = from; n <= to; n++) hits.add(n);
    }
    return (b.code ?? '').replace(/\r\n?/g, '\n').split('\n').map((text, i) => ({ text, hit: hits.has(i + 1) }));
  }

  copy(code: string | null | undefined): void {
    if (!code) return;
    const nav = globalThis.navigator as Navigator | undefined;
    nav?.clipboard?.writeText(code).then(() => {
      this.copied.set(code);
      setTimeout(() => this.copied.set(null), 1500);
    });
  }

  step(b: Block): number { return this.steps().get(b) ?? 0; }
  setStep(b: Block, i: number): void { this.steps.update(m => new Map(m).set(b, i)); }
  cut(b: Block): number { return this.cuts().get(b) ?? 50; }
  setCut(b: Block, e: Event): void { this.cuts.update(m => new Map(m).set(b, Number((e.target as HTMLInputElement).value))); }
  toggled(b: Block): boolean { return this.toggles().has(b); }
  toggle(b: Block): void {
    this.toggles.update(s => { const n = new Set(s); n.has(b) ? n.delete(b) : n.add(b); return n; });
  }

  /** YouTube and Vimeo addresses as their players; anything else stays a link. */
  embedUrl(url: string): string | null {
    const yt = /(?:youtube\.com\/watch\?v=|youtu\.be\/)([\w-]{6,})/.exec(url);
    if (yt) return `https://www.youtube-nocookie.com/embed/${yt[1]}?autoplay=1`;
    const vimeo = /vimeo\.com\/(\d+)/.exec(url);
    if (vimeo) return `https://player.vimeo.com/video/${vimeo[1]}?autoplay=1`;
    return null;
  }

  provider(url: string): string {
    try { return new URL(url).hostname.replace(/^www\./, ''); } catch { return 'the source'; }
  }

  kinds(w: WorkItem): string {
    return w.facets.map(f => label(FACET, kind(f.type))).join(', ');
  }

  facetName(type: string): string {
    return label(FACET, kind(type));
  }

  /** The block's kind as the switch spells it, whatever case the wire used. */
  blockKind(b: Block): string {
    return kind(b.type);
  }

  facetKind(f: Facet): string {
    return kind(f.type);
  }

  years(w: WorkItem): string {
    return period(w.start, w.end);
  }

  minutes(seconds: number): string {
    const m = Math.round(seconds / 60);
    return m < 1 ? `${seconds} s` : `${m} min`;
  }

  names(ids: readonly string[] | null | undefined): string {
    return (ids ?? []).map(id => this.site.technology(id)).filter(Boolean).join(', ');
  }

  tools(ids: readonly string[] | null | undefined): string {
    return (ids ?? []).map(id => this.site.tool(id)).filter(Boolean).join(', ');
  }

  tagNames(ids: readonly string[]): string {
    return ids.map(id => this.site.tag(id)).filter(Boolean).join(', ');
  }

  /** The gallery facet's pictures, resolved, in the owner's order. */
  gallery(w: WorkItem): { id: string; ref: MediaRef; caption: string | null }[] {
    const g = w.facets.find(f => kind(f.type) === 'Gallery')?.gallery;
    if (!g) return [];
    return [...g.items]
      .sort((a, b) => a.order - b.order)
      .map(i => ({ id: i.mediaId, ref: this.media(i.mediaId), caption: i.caption ?? null }))
      .filter((x): x is { id: string; ref: MediaRef; caption: string | null } => x.ref !== null);
  }

  facetKinds = facetKinds;
  metricValue(m: Metric): string { return m.value; }
  facetOf(w: WorkItem, type: string): Facet | undefined { return w.facets.find(f => kind(f.type) === type); }
}

/** "code" and "Code" and "richText" and "RichText" are the same kind; the switch spells it capitalised. */
function kind(type: string | null | undefined): string {
  if (!type) return '';
  return type.charAt(0).toUpperCase() + type.slice(1);
}
