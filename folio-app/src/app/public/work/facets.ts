import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, signal, viewChild } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Brand } from 'design';
import { catchError, map, of, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import {
  CodeFacet, DesignFacet, Facet, FilmFacet, GalleryFacet, GameFacet, LayoutSpec, MediaRef, Page, Panel, Playable,
  ProvenanceFacet, RepoStats, SequenceFacet, SystemNote, Tool, WorkItem
} from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { CompositionStyles } from '../composition/composition';
import { Media } from '../media/media';
import { FACET, label, languageLabel } from '../sections/labels';
import { Pager } from '../shell/pager';

/**
 * What each facet knows, drawn as itself - FRONTEND-DESIGN §9's rail and the stages under it.
 *
 * The rail is short labelled lines: the stack and the repository for code, the engine and the
 * build for a game, the format, the role and the credits for a film, the client and the tools
 * for design. The big things stand in the main column as stages of their own: the film itself,
 * the storyboard's panels, the game's systems with their code and clips, the gallery, and the
 * generation steps of a piece made with machines.
 */

// --- the words for the facets' enumerations ---------------------------------------------------

const PLATFORM: Record<string, string> = { MacOS: 'macOS', iOS: 'iOS', PlayStation: 'PlayStation' };
const INPUT: Record<string, string> = { KeyboardMouse: 'Keyboard and mouse', Gamepad: 'Gamepad', Touch: 'Touch', Motion: 'Motion controls' };
const STATUS: Record<string, string> = {
  Prototype: 'Prototype', GameJam: 'Game jam entry', Demo: 'Demo', EarlyAccess: 'Early access', Released: 'Released', Cancelled: 'Cancelled'
};
const STORE: Record<string, string> = {
  Itch: 'itch.io', Steam: 'Steam', GooglePlay: 'Google Play', AppStore: 'App Store', GameJolt: 'Game Jolt', Epic: 'Epic Games Store', Other: 'Store'
};
const FORMAT: Record<string, string> = {
  ShortFilm: 'Short film', Ad: 'Advertisement', MusicVideo: 'Music video', Documentary: 'Documentary', Trailer: 'Trailer', Explainer: 'Explainer', Titles: 'Titles'
};
const PRODUCTION_ROLE: Record<string, string> = {
  Director: 'Director', Writer: 'Writer', Storyboard: 'Storyboard artist', Editor: 'Editor', Sound: 'Sound', Vfx: 'VFX', FullProduction: 'Everything, start to finish'
};
const CREDIT_ROLE: Record<string, string> = {
  Music: 'Music', Voice: 'Voice', Sound: 'Sound', Colour: 'Colour', Edit: 'Edit', Vfx: 'VFX', Camera: 'Camera', Writing: 'Writing', Other: 'With'
};
const STEP_KIND: Record<string, string> = {
  Script: 'Script', Reference: 'Reference', Still: 'Still', Clip: 'Clip', Upscale: 'Upscale', Grade: 'Grade', Sound: 'Sound', Cut: 'Cut'
};
const TRANSITION: Record<string, string> = {
  Cut: 'Cut', Dissolve: 'Dissolve', FadeIn: 'Fade in', FadeOut: 'Fade out', Wipe: 'Wipe', MatchCut: 'Match cut', SmashCut: 'Smash cut'
};

/** "12 min", or seconds under a minute. */
function minutes(seconds: number): string {
  const m = Math.round(seconds / 60);
  return m < 1 ? `${seconds} s` : `${m} min`;
}

/** The facet's kind as the switch spells it, whatever case the wire used. */
export function facetKind(type: string | null | undefined): string {
  return type ? type.charAt(0).toUpperCase() + type.slice(1) : '';
}

const RAIL_STYLES = `
  :host { display: grid; gap: var(--folio-space-2); font-size: var(--folio-step--1); }
  p { margin: 0; }
  .k { display: block; color: var(--folio-text-muted); }
  .small { color: var(--folio-text-muted); }
  .links { display: flex; flex-wrap: wrap; gap: var(--folio-space-3); }
  .links a, .chip a { min-block-size: 44px; display: inline-flex; align-items: center; }
  .button { justify-self: start; margin-block-start: var(--folio-space-2); }
  .chips { display: flex; flex-wrap: wrap; gap: var(--folio-space-1) var(--folio-space-3); margin: 0; padding: 0; list-style: none; }
  .chip { display: inline-flex; align-items: center; gap: 0.4em; }
  .chip folio-brand { inline-size: 1.1em; block-size: 1.1em; }
  .sub { font-size: var(--folio-step--1); font-weight: 600; margin-block-start: var(--folio-space-2); }
  .list { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-2); }
  .list li { display: grid; gap: 2px; }
`;

// --- tools and technologies as chips ----------------------------------------------------------

/**
 * A tool or a technology: its mark, its name, linked to its own site when the owner gave one,
 * and its category as the title a pointer reveals.
 */
@Component({
  selector: 'folio-taxonomy-chips',
  imports: [Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ul class="chips">
      @for (t of items(); track t.id) {
        <li class="chip" [attr.title]="t.category">
          @if (t.websiteUrl) {
            <a [href]="t.websiteUrl" rel="noopener" target="_blank"><folio-brand [icon]="t.icon ?? null" [name]="t.name" />{{ t.name }}</a>
          } @else {
            <folio-brand [icon]="t.icon ?? null" [name]="t.name" />{{ t.name }}
          }
        </li>
      }
    </ul>
  `,
  styles: RAIL_STYLES
})
export class TaxonomyChips {
  readonly items = input.required<readonly { id: string; name: string; category: string; icon?: string | null; websiteUrl?: string | null }[]>();
}

// --- code ---------------------------------------------------------------------------------

@Component({
  selector: 'folio-facet-code',
  imports: [DatePipe, TaxonomyChips],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let c = facet();
    @if (stack().length) {
      <div><span class="k">Stack</span><folio-taxonomy-chips [items]="stack()" /></div>
    }
    @if (c.myRole) { <p><span class="k">Role</span>{{ c.myRole }}@if (c.teamSize && c.teamSize > 1) {, team of {{ c.teamSize }}}</p> }
    @if (c.stats; as s) {
      @if (repoLine(s); as line) {
        <p><span class="k">Repository</span>{{ line }}</p>
      }
      @if (s.lastCommit) { <p class="small">Last commit <time [attr.datetime]="s.lastCommit">{{ s.lastCommit | date: 'd MMMM yyyy' }}</time></p> }
    }
    <p class="links">
      @if (c.repositoryUrl) { <a [href]="c.repositoryUrl" rel="noopener">Source</a> }
      @if (c.liveUrl) { <a [href]="c.liveUrl" rel="noopener">Live</a> }
      @if (c.packageUrl) { <a [href]="c.packageUrl" rel="noopener">Package</a> }
    </p>
  `,
  styles: RAIL_STYLES
})
export class FacetCode {
  private readonly site = inject(SiteStore);
  readonly facet = input.required<CodeFacet>();

  /**
   * The repository in a line, saying only what is there: "12 stars, mostly C#, 1,204 tests". A
   * private repository's zero stars and zero forks are not facts about the work, so they go.
   */
  repoLine(s: RepoStats): string {
    const n = (v: number, one: string, many: string) => `${v.toLocaleString('en')} ${v === 1 ? one : many}`;
    return [
      s.stars > 0 ? n(s.stars, 'star', 'stars') : '',
      s.forks > 0 ? n(s.forks, 'fork', 'forks') : '',
      s.primaryLanguage ? `mostly ${s.primaryLanguage}` : '',
      s.testCount ? n(s.testCount, 'test', 'tests') : '',
      s.guardrailCount ? n(s.guardrailCount, 'guardrail', 'guardrails') : ''
    ].filter(Boolean).join(', ');
  }

  /** The technologies behind the ids, named, with their category, mark and site. */
  readonly stack = computed(() => {
    const all = this.site.vocabulary()?.technologies ?? [];
    return this.facet().technologyIds
      .map(id => all.find(t => t.id === id))
      .filter((t): t is NonNullable<typeof t> => !!t)
      .map(t => ({ id: t.id, name: t.name, category: t.category, icon: t.icon, websiteUrl: t.websiteUrl }));
  });
}

// --- a game -------------------------------------------------------------------------------

/** What it takes to play it: the button, the stores, the platforms and inputs, the size and the time. */
@Component({
  selector: 'folio-play-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = playable();
    <p><span class="k">Status</span>{{ status(p.status) }}</p>
    @if (p.platforms.length) { <p><span class="k">Platforms</span>{{ platforms(p.platforms) }}</p> }
    @if (p.inputs.length) { <p><span class="k">Controls</span>{{ inputs(p.inputs) }}</p> }
    @if (p.playtime || p.buildSizeMb) {
      <p class="small">@if (p.playtime) {{{ p.playtime }}}@if (p.playtime && p.buildSizeMb) {, }@if (p.buildSizeMb) {{{ p.buildSizeMb }} MB to download}</p>
    }
    @if (p.playableUrl) { <a class="folio-button folio-button--primary button" [href]="p.playableUrl" rel="noopener">Play in the browser</a> }
    @if (p.stores.length) {
      <p class="links">@for (s of p.stores; track s.url) { <a [href]="s.url" rel="noopener">{{ store(s.store) }}</a> }</p>
    }
  `,
  styles: RAIL_STYLES
})
export class PlayPanel {
  readonly playable = input.required<Playable>();
  status(s: string): string { return label(STATUS, s); }
  store(s: string): string { return label(STORE, s); }
  platforms(p: readonly string[]): string { return p.map(x => label(PLATFORM, x)).join(', '); }
  inputs(i: readonly string[]): string { return i.map(x => label(INPUT, x)).join(', '); }
}

@Component({
  selector: 'folio-facet-game',
  imports: [PlayPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let g = facet();
    <p><span class="k">Engine</span>{{ g.engine }}@if (g.engineVersion) { {{ g.engineVersion }}}@if (g.renderPipeline) {, {{ g.renderPipeline }}}</p>
    @if (g.genre) { <p><span class="k">Genre</span>{{ g.genre }}</p> }
    @if (g.myRole) { <p><span class="k">Role</span>{{ g.myRole }}@if (g.teamSize && g.teamSize > 1) {, team of {{ g.teamSize }}}</p> }
    @if (g.jamName) { <p><span class="k">Jam</span>{{ g.jamName }}@if (g.jamPlacement) {, {{ g.jamPlacement }}}</p> }
    @if (systemNames().length) {
      <p><span class="k">Systems</span><a href="#systems">{{ systemNames().join(', ') }}</a></p>
    }

    @if (playable(); as p) {
      <folio-play-panel [playable]="p" />
    } @else {
      <!-- A share link reads the piece through the token and has no play route: the facet's own words stand in. -->
      <p><span class="k">Status</span>{{ status(g.status) }}</p>
      @if (g.platforms.length) { <p><span class="k">Platforms</span>{{ platforms(g.platforms) }}</p> }
      @if (g.inputs?.length) { <p><span class="k">Controls</span>{{ inputs(g.inputs!) }}</p> }
      @if (g.playtime || g.buildSizeMb) {
        <p class="small">@if (g.playtime) {{{ g.playtime }}}@if (g.playtime && g.buildSizeMb) {, }@if (g.buildSizeMb) {{{ g.buildSizeMb }} MB}</p>
      }
      @if (g.playableUrl) { <a class="folio-button folio-button--primary button" [href]="g.playableUrl" rel="noopener">Play in the browser</a> }
      @if (g.stores?.length) {
        <p class="links">@for (s of g.stores; track s.url) { <a [href]="s.url" rel="noopener">{{ store(s.store) }}</a> }</p>
      }
    }
  `,
  styles: RAIL_STYLES
})
export class FacetGame {
  readonly facet = input.required<GameFacet>();
  readonly playable = input<Playable | null>(null);

  /** The systems by name - the summarised read carries the names, the systems route the rest. */
  readonly systemNames = computed(() => this.facet().systemNames ?? (this.facet().systems ?? []).map(s => s.name));

  status(s: string): string { return label(STATUS, s); }
  store(s: string): string { return label(STORE, s); }
  platforms(p: readonly string[]): string { return p.map(x => label(PLATFORM, x)).join(', '); }
  inputs(i: readonly string[]): string { return i.map(x => label(INPUT, x)).join(', '); }
}

/** The game's systems in full: the problem, the approach, the code that does it, the clip that shows it. */
@Component({
  selector: 'folio-systems',
  imports: [Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (ordered().length) {
      <section class="stage" id="systems" aria-labelledby="systems-title">
        <h2 class="stage__title" id="systems-title">Systems</h2>
        <ol class="systems">
          @for (s of ordered(); track s.order) {
            <li class="system">
              <h3 class="system__name">{{ s.name }}</h3>
              <p class="system__problem"><span>The problem</span> {{ s.problem }}</p>
              <p class="system__approach"><span>The approach</span> {{ s.approach }}</p>
              @if (clip(s); as c) { <folio-media class="system__clip" [ref]="c" sizes="(min-width: 1024px) 50vw, 100vw" /> }
              @if (s.snippet) {
                <figure class="system__code">
                  <figcaption>{{ s.language || 'code' }}@if (s.sourceUrl) { · <a [href]="s.sourceUrl" rel="noopener">the source</a>}</figcaption>
                  <pre><code>{{ s.snippet }}</code></pre>
                </figure>
              } @else if (s.sourceUrl) {
                <a class="system__source" [href]="s.sourceUrl" rel="noopener">Read the source</a>
              }
            </li>
          }
        </ol>
      </section>
    }
  `,
  styles: `
    .stage { margin-block-start: var(--folio-space-6); padding-block-start: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .stage__title { font-size: var(--folio-step-2); margin-block-end: var(--folio-space-4); }
    .systems { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-5); }
    .system { display: grid; gap: var(--folio-space-2); max-inline-size: 72ch; }
    .system__name { font-size: var(--folio-step-1); }
    .system__problem, .system__approach { margin: 0; }
    .system__problem span, .system__approach span { font-weight: 500; margin-inline-end: 0.3em; }
    .system__clip { border-radius: var(--folio-radius-2); }
    .system__code { margin: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); overflow: hidden; }
    .system__code figcaption { padding: var(--folio-space-2) var(--folio-space-3); border-block-end: 1px solid var(--folio-border); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .system__code pre { margin: 0; padding: var(--folio-space-3); overflow: auto; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); line-height: 1.6; }
    .system__source { min-block-size: 44px; display: inline-flex; align-items: center; }
  `
})
export class Systems {
  readonly systems = input.required<readonly SystemNote[]>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  readonly ordered = computed(() => [...this.systems()].sort((a, b) => a.order - b.order));
  /** The clip as the systems route resolved it, else through the piece's own media list. */
  clip(s: SystemNote): MediaRef | null {
    return s.clip ?? (s.clipId ? this.media().get(s.clipId) ?? null : null);
  }
}

// --- a film ---------------------------------------------------------------------------------

/**
 * A film. On the stage, the film itself: the video with its poster, at the frame the owner
 * gave, or the poster and the way to watch it where the film lives elsewhere. In the rail, what
 * it is: the format and the frame, the running time, the role, the client, the language and the
 * subtitles, the tools, and the credits with their attribution.
 */
@Component({
  selector: 'folio-facet-film',
  imports: [Media, TaxonomyChips],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let m = facet();
    @if (stage()) {
      @if (video(); as v) {
        <folio-media class="film__player" [ref]="v" [posterUrl]="poster()?.url ?? null" [crop]="frame()" sizes="(min-width: 1200px) 1200px, 100vw" [priority]="true" />
      } @else if (poster(); as p) {
        <figure class="film__poster">
          <folio-media [ref]="p" [crop]="frame()" sizes="(min-width: 1200px) 1200px, 100vw" [priority]="true" />
          @if (m.externalUrl) { <a class="folio-button folio-button--primary film__watch" [href]="m.externalUrl" rel="noopener">Watch the film</a> }
        </figure>
      }
    } @else {
      <p><span class="k">Format</span>{{ format(m.format) }}@if (m.aspect) {, {{ m.aspect.width }}:{{ m.aspect.height }}}@if (m.durationSeconds) {, {{ minutes(m.durationSeconds) }}}</p>
      <p><span class="k">Role</span>{{ role(m.role) }}</p>
      @if (m.client) { <p><span class="k">Client</span>{{ m.client }}</p> }
      @if (m.spokenLanguage) { <p><span class="k">Language</span>{{ language(m.spokenLanguage) }}@if (m.subtitles?.length) {, subtitles in {{ languages(m.subtitles!) }}}</p> }
      @if (tools().length) { <div><span class="k">Made with</span><folio-taxonomy-chips [items]="tools()" /></div> }
      <!-- Once on the page: the stage carries the button when it shows the poster alone. -->
      @if (m.externalUrl && !watchOnStage()) { <a class="folio-button folio-button--primary button" [href]="m.externalUrl" rel="noopener">Watch the film</a> }
      @if (m.credits?.length) {
        <h3 class="sub">Credits</h3>
        <ul class="list">
          @for (c of m.credits; track c.name + c.role) {
            <li>
              <span class="small">{{ creditRole(c.role) }}</span>
              <span>@if (c.url) { <a [href]="c.url" rel="noopener">{{ c.name }}</a> } @else { {{ c.name }} }</span>
              @if (c.attribution) { <span class="small">{{ c.attribution }}</span> }
            </li>
          }
        </ul>
      }
    }
  `,
  styles: RAIL_STYLES + `
    :host(.film--stage) { display: block; font-size: inherit; }
    .film__player, .film__poster folio-media { border-radius: var(--folio-radius-2); }
    .film__poster { margin: 0; display: grid; gap: var(--folio-space-3); }
    .film__watch { justify-self: start; }
  `,
  host: { '[class.film--stage]': 'stage()' }
})
export class FacetFilm {
  private readonly site = inject(SiteStore);
  readonly facet = input.required<FilmFacet>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  /** The film itself rather than what it is. */
  readonly stage = input(false);

  readonly video = computed(() => (this.facet().videoId ? this.media().get(this.facet().videoId!) ?? null : null));
  readonly poster = computed(() => (this.facet().posterId ? this.media().get(this.facet().posterId!) ?? null : null));
  readonly frame = computed(() => (this.facet().aspect ? `${this.facet().aspect!.width} / ${this.facet().aspect!.height}` : null));
  /** The case study's stage shows the poster with its own "Watch the film"; the rail does not repeat it. */
  readonly watchOnStage = computed(() => !this.video() && !!this.poster() && !!this.facet().externalUrl);
  readonly tools = computed(() => tools(this.site.vocabulary()?.tools ?? [], this.facet().toolIds));

  minutes = minutes;
  format(f: string): string { return label(FORMAT, f); }
  role(r: string): string { return label(PRODUCTION_ROLE, r); }
  creditRole(r: string): string { return label(CREDIT_ROLE, r); }
  language = languageLabel;
  languages(codes: readonly string[]): string { return codes.map(languageLabel).join(', '); }
}

/** The tools behind the ids, with what a chip shows of each. */
function tools(all: readonly Tool[], ids: readonly string[] | null | undefined) {
  return (ids ?? [])
    .map(id => all.find(t => t.id === id))
    .filter((t): t is Tool => !!t)
    .map(t => ({ id: t.id, name: t.name, category: t.category, icon: t.icon, websiteUrl: t.websiteUrl }));
}

// --- a storyboard ---------------------------------------------------------------------------

/**
 * The board, a page of panels at a time from `/panels`: each frame at the board's aspect, its
 * shot number and slugline, the action and the dialogue, the camera note and the lens, how long
 * it holds and how it leaves, and - where the owner made it - the shot it became.
 */
@Component({
  selector: 'folio-storyboard',
  imports: [Media, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let s = facet();
    <section class="stage" id="storyboard" aria-labelledby="storyboard-title">
      <header class="board__head">
        <h2 class="stage__title" id="storyboard-title">Storyboard</h2>
        <p class="board__meta">{{ s.panelCount ?? panels().length }} panels, {{ s.aspect.width }}:{{ s.aspect.height }}@if (s.frameRate) {, {{ s.frameRate }} fps}</p>
        @if (s.boardNote) { <p class="board__note">{{ s.boardNote }}</p> }
      </header>

      <ol class="board" [style.--frame]="s.aspect.width + ' / ' + s.aspect.height">
        @for (p of panels(); track p.order) {
          <li class="panel">
            @if (shown(p); as img) { <folio-media class="panel__frame" [ref]="img" [crop]="s.aspect.width + ' / ' + s.aspect.height" sizes="(min-width: 1024px) 33vw, (min-width: 600px) 50vw, 100vw" /> }
            <p class="panel__shot"><b>{{ p.shotNumber }}</b>@if (p.slugline) { <span>{{ p.slugline }}</span> }</p>
            @if (p.action) { <p class="panel__action">{{ p.action }}</p> }
            @if (p.dialogue) { <p class="panel__dialogue">“{{ p.dialogue }}”</p> }
            <p class="panel__tech">
              @if (p.cameraNote) { <span>{{ p.cameraNote }}</span> }
              @if (p.lensMm) { <span>{{ p.lensMm }} mm</span> }
              @if (p.durationMs) { <span>{{ seconds(p.durationMs) }}</span> }
              @if (p.out) { <span>{{ transition(p.out) }} out</span> }
            </p>
            @if (delivered(p)) {
              <button type="button" class="panel__toggle" [attr.aria-pressed]="showingDelivered().has(p.order)" (click)="flip(p.order)">
                {{ showingDelivered().has(p.order) ? 'Show the board' : 'Show the shot it became' }}
              </button>
            }
          </li>
        }
      </ol>

      @if (page(); as pg) { <folio-pager [page]="pg" label="Storyboard pages" previous="Earlier panels" next="Later panels" (go)="pageNumber.set($event)" /> }
    </section>
  `,
  styles: `
    .stage { margin-block-start: var(--folio-space-6); padding-block-start: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .stage__title { font-size: var(--folio-step-2); }
    .board__head { display: grid; gap: var(--folio-space-2); margin-block-end: var(--folio-space-4); max-inline-size: 62ch; }
    .board__meta, .board__note { margin: 0; color: var(--folio-text-muted); }
    .board { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(min(17rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); }
    .panel { display: grid; gap: var(--folio-space-1); align-content: start; font-size: var(--folio-step--1); }
    .panel__frame { border-radius: var(--folio-radius-1); margin-block-end: var(--folio-space-2); box-shadow: 0 0 0 1px var(--folio-border); }
    .panel p { margin: 0; }
    .panel__shot { display: flex; gap: var(--folio-space-2); }
    .panel__shot span { color: var(--folio-text-muted); }
    .panel__dialogue { font-style: italic; }
    .panel__tech { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-2); color: var(--folio-text-muted); }
    .panel__tech span + span::before { content: '· '; }
    .panel__toggle { justify-self: start; min-block-size: 44px; font: inherit; color: var(--folio-text); background: none; border: 0; padding: 0; text-decoration: underline; text-underline-offset: 0.2em; cursor: pointer; }
    .panel__toggle:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class Storyboard {
  private readonly api = inject(PortfolioApi);
  private readonly site = inject(SiteStore);

  readonly facet = input.required<SequenceFacet>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  readonly workSlug = input.required<string>();
  /** On a share link there is no panels route; the panels the read carried are what there is. */
  readonly token = input<string | null>(null);

  readonly pageNumber = signal(1);
  readonly showingDelivered = signal(new Set<number>());

  readonly page = toSignal(
    toObservable(computed(() => ({ slug: this.workSlug(), token: this.token(), page: this.pageNumber() }))).pipe(
      switchMap(({ slug, token, page }) =>
        slug && !token
          ? this.api.panels(this.site.slug, slug, page, 24).pipe(map(p => p as Page<Panel> | null), catchError(() => of(null)))
          : of(null)
      )
    ),
    { initialValue: null as Page<Panel> | null }
  );

  readonly panels = computed(() => this.page()?.items ?? [...this.facet().panels].sort((a, b) => a.order - b.order));

  delivered(p: Panel): MediaRef | null {
    return p.deliveredShot ?? (p.deliveredShotId ? this.media().get(p.deliveredShotId) ?? null : null);
  }

  /** The frame on screen: the delivered shot when the reader asked for it, else the board's drawing. */
  shown(p: Panel): MediaRef | null {
    if (this.showingDelivered().has(p.order)) return this.delivered(p);
    return p.image ?? this.media().get(p.imageId) ?? null;
  }

  flip(order: number): void {
    this.showingDelivered.update(s => { const n = new Set(s); n.has(order) ? n.delete(order) : n.add(order); return n; });
  }

  seconds(ms: number): string { return `${(ms / 1000).toFixed(ms % 1000 === 0 ? 0 : 1)} s`; }
  transition(t: string): string { return label(TRANSITION, t); }
}

// --- a gallery ------------------------------------------------------------------------------

/** The pictures in the owner's order, laid out on the primitive the facet names: a grid, a masonry, a carousel. */
@Component({
  selector: 'folio-facet-gallery',
  imports: [Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (pictures().length) {
      <section class="stage" id="gallery" aria-labelledby="gallery-title">
        <h2 class="stage__title" id="gallery-title">Gallery <span class="stage__count">{{ pictures().length }} {{ pictures().length === 1 ? 'picture' : 'pictures' }}</span></h2>
        <div [class]="layoutClass()">
          <div class="gallery spec-items">
            @for (p of pictures(); track p.mediaId; let i = $index) {
              <figure class="gallery__item">
                @if (p.ref.kind === 'Video') {
                  <folio-media [ref]="p.ref" sizes="(min-width: 768px) 33vw, 100vw" />
                } @else {
                  <button type="button" class="gallery__open" (click)="show(i)" [attr.aria-label]="'Open picture ' + (i + 1) + ' of ' + pictures().length + (p.ref.altText ? ': ' + p.ref.altText : '')">
                    <folio-media [ref]="p.ref" sizes="(min-width: 768px) 33vw, 100vw" />
                  </button>
                }
                @if (p.caption) { <figcaption>{{ p.caption }}</figcaption> }
              </figure>
            }
          </div>
        </div>
      </section>

      <dialog #viewer class="viewer" aria-labelledby="viewer-title" (close)="closed()" (click)="backdrop($event)" (keydown)="key($event)">
        @if (current(); as p) {
          <div class="viewer__frame">
            <h2 class="viewer__title" id="viewer-title">Picture {{ at() + 1 }} of {{ pictures().length }}</h2>
            <folio-media class="viewer__picture" [ref]="p.ref" sizes="100vw" />
            @if (p.caption) { <p class="viewer__caption">{{ p.caption }}</p> }
            <div class="viewer__controls">
              <button type="button" class="folio-button" (click)="step(-1)" [disabled]="pictures().length < 2">Previous</button>
              <button type="button" class="folio-button" (click)="step(1)" [disabled]="pictures().length < 2">Next</button>
              <button type="button" class="folio-button folio-button--primary viewer__close" (click)="close()">Close</button>
            </div>
          </div>
        }
      </dialog>
    }
  `,
  styles: `
    .stage { display: block; margin-block-start: var(--folio-space-6); padding-block-start: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .stage__title { font-size: var(--folio-step-2); margin-block-end: var(--folio-space-4); }
    .stage__count { font-size: var(--folio-step--1); font-weight: 400; color: var(--folio-text-muted); margin-inline-start: var(--folio-space-2); }
    .gallery { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr)); gap: var(--folio-space-3); }
    .gallery__item { margin: 0; }
    .gallery__item folio-media { border-radius: var(--folio-radius-2); }
    .gallery__open { display: block; inline-size: 100%; padding: 0; border: 0; background: none; cursor: zoom-in; border-radius: var(--folio-radius-2); }
    .gallery__open:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 3px; }
    figcaption { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }

    /* The lightbox: the browser's own modal dialog - focus kept inside, Escape closes, the page
       behind inert - with the picture as large as the screen allows and its caption under it. */
    .viewer { inline-size: min(96vw, 1400px); max-block-size: 96vh; padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); color: var(--folio-text); }
    .viewer::backdrop { background: rgb(0 0 0 / 0.8); }
    .viewer__frame { display: grid; gap: var(--folio-space-3); }
    .viewer__title { font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text-muted); margin: 0; }
    .viewer__picture { max-block-size: 74vh; }
    .viewer__picture ::ng-deep img { object-fit: contain; }
    .viewer__caption { margin: 0; color: var(--folio-text-muted); }
    .viewer__controls { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .viewer__close { margin-inline-start: auto; }
  `
})
export class FacetGallery {
  private readonly styles = inject(CompositionStyles);
  readonly facet = input.required<GalleryFacet>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());

  private readonly viewer = viewChild<ElementRef<HTMLDialogElement>>('viewer');
  /** Which picture the lightbox shows; null when it is shut. */
  readonly at = signal(0);
  readonly current = computed(() => this.pictures()[this.at()] ?? null);
  /** The thumbnail that opened it, for focus to return to. */
  private opener: HTMLElement | null = null;

  show(i: number): void {
    const dialog = this.viewer()?.nativeElement;
    if (!dialog) return;
    this.opener = dialog.ownerDocument.activeElement as HTMLElement | null;
    this.at.set(i);
    dialog.showModal();
  }

  step(by: number): void {
    const n = this.pictures().length;
    if (n) this.at.set((this.at() + by + n) % n);
  }

  close(): void {
    this.viewer()?.nativeElement.close();
  }

  closed(): void {
    this.opener?.focus();
    this.opener = null;
  }

  /** A click on the dark around the picture closes it, as a click outside any dialog does. */
  backdrop(e: MouseEvent): void {
    if (e.target === this.viewer()?.nativeElement) this.close();
  }

  key(e: KeyboardEvent): void {
    if (e.key === 'ArrowRight') { e.preventDefault(); this.step(1); }
    else if (e.key === 'ArrowLeft') { e.preventDefault(); this.step(-1); }
  }

  readonly pictures = computed(() =>
    [...this.facet().items]
      .sort((a, b) => a.order - b.order)
      .map(i => ({ mediaId: i.mediaId, caption: i.caption ?? null, ref: this.media().get(i.mediaId) ?? null }))
      .filter((x): x is { mediaId: string; caption: string | null; ref: MediaRef } => x.ref !== null)
  );

  /** The facet's `layout` as the composition engine lays it out; a grid when it names none. */
  readonly layoutClass = computed(() => {
    const primitive = this.facet().layout;
    return primitive ? this.styles.classFor({ layout: { primitive } as LayoutSpec }) ?? '' : '';
  });
}

// --- design ---------------------------------------------------------------------------------

@Component({
  selector: 'folio-facet-design',
  imports: [TaxonomyChips],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let d = facet();
    @if (discipline()) { <p><span class="k">Discipline</span>{{ discipline() }}</p> }
    @if (d.client) { <p><span class="k">Client</span>{{ d.client }}</p> }
    @if (tools().length) { <div><span class="k">Tools</span><folio-taxonomy-chips [items]="tools()" /></div> }
    @if (d.deliverables?.length) { <p><span class="k">Delivered</span>{{ d.deliverables!.join(', ') }}</p> }
  `,
  styles: RAIL_STYLES
})
export class FacetDesign {
  private readonly site = inject(SiteStore);
  readonly facet = input.required<DesignFacet>();
  readonly discipline = computed(() => this.site.discipline(this.facet().disciplineId));
  readonly tools = computed(() => tools(this.site.vocabulary()?.tools ?? [], this.facet().toolIds));
}

// --- provenance -----------------------------------------------------------------------------

/**
 * How a piece made with machines was made: each step's kind, the model and its version, the
 * iterations and the seed; where the owner made the step public, the prompt and the negative
 * prompt, the references it was given and the output it produced, and the notes. A private step
 * says that it is private rather than vanishing, so the chain stays readable.
 */
@Component({
  selector: 'folio-facet-provenance',
  imports: [Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = facet();
    <section class="stage" id="provenance" aria-labelledby="provenance-title">
      <h2 class="stage__title" id="provenance-title">How it was made</h2>
      @if (p.summary) { <p class="prov__summary">{{ p.summary }}</p> }
      <ol class="steps">
        @for (s of steps(); track s.order) {
          <li class="step">
            <p class="step__head"><b>{{ s.order }}. {{ kind(s.kind) }}</b> <span>{{ s.model }}@if (s.modelVersion) { {{ s.modelVersion }}}@if (s.iterations) {, {{ s.iterations }} iterations}@if (s.isPublic && s.seed != null) {, seed {{ s.seed }}}</span></p>
            @if (s.isPublic) {
              @if (s.prompt) { <p class="step__prompt"><span>Prompt</span>{{ s.prompt }}</p> }
              @if (s.negativePrompt) { <p class="step__prompt step__prompt--neg"><span>Negative prompt</span>{{ s.negativePrompt }}</p> }
              @if (refs(s.referenceIds); as rs) {
                @if (rs.length) {
                  <div class="step__refs" aria-label="References">
                    @for (r of rs; track r.id) { <folio-media class="step__ref" [ref]="r" crop="1 / 1" sizes="96px" /> }
                  </div>
                }
              }
              @if (output(s.outputId); as o) { <folio-media class="step__out" [ref]="o" sizes="(min-width: 768px) 50vw, 100vw" /> }
            } @else {
              <p class="step__private">The prompt and the settings for this step are not published.</p>
            }
            @if (s.notes) { <p class="step__notes">{{ s.notes }}</p> }
          </li>
        }
      </ol>
    </section>
  `,
  styles: `
    .stage { margin-block-start: var(--folio-space-6); padding-block-start: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .stage__title { font-size: var(--folio-step-2); margin-block-end: var(--folio-space-3); }
    .prov__summary { margin: 0 0 var(--folio-space-4); max-inline-size: 62ch; color: var(--folio-text-muted); }
    .steps { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-4); max-inline-size: 72ch; }
    .step { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .step p { margin: 0; }
    .step__head span { color: var(--folio-text-muted); }
    .step__prompt { font-size: var(--folio-step--1); line-height: 1.55; }
    .step__prompt span { display: block; color: var(--folio-text-muted); }
    .step__refs { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .step__ref { inline-size: 96px; border-radius: var(--folio-radius-1); }
    .step__out { border-radius: var(--folio-radius-2); max-inline-size: 36rem; }
    .step__private, .step__notes { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class FacetProvenance {
  readonly facet = input.required<ProvenanceFacet>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  readonly steps = computed(() => [...this.facet().steps].sort((a, b) => a.order - b.order));
  kind(k: string): string { return label(STEP_KIND, k); }
  refs(ids: readonly string[] | null | undefined): MediaRef[] {
    return (ids ?? []).map(id => this.media().get(id)).filter((m): m is MediaRef => !!m);
  }
  output(id: string | null | undefined): MediaRef | null {
    return id ? this.media().get(id) ?? null : null;
  }
}

// --- the rail -------------------------------------------------------------------------------

/**
 * The rail: one section per facet the piece has, in the order the owner gave them, the type
 * picking the panel. The facets whose substance is a stage - the storyboard, the gallery, the
 * generation steps - say what is there and link down to it.
 */
@Component({
  selector: 'folio-facet-panel',
  imports: [FacetCode, FacetGame, FacetFilm, FacetDesign],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @for (f of item().facets; track f.type) {
      <section class="facet">
        <h2 class="facet__title">{{ name(f) }}</h2>
        @switch (kind(f)) {
          @case ('Code') { @if (f.code; as c) { <folio-facet-code [facet]="c" /> } }
          @case ('Game') { @if (f.game; as g) { <folio-facet-game [facet]="g" [playable]="playable()" /> } }
          @case ('Film') { @if (f.film; as m) { <folio-facet-film [facet]="m" [media]="media()" /> } }
          @case ('Design') { @if (f.design; as d) { <folio-facet-design [facet]="d" /> } }
          @case ('Sequence') {
            @if (f.sequence; as s) {
              <p><a href="#storyboard">{{ s.panelCount ?? s.panels.length }} panels</a>, {{ s.aspect.width }}:{{ s.aspect.height }}@if (s.frameRate) {, {{ s.frameRate }} fps}</p>
            }
          }
          @case ('Gallery') {
            @if (f.gallery; as g) {
              @if (shownCount(g); as n) { <p><a href="#gallery">{{ n }} {{ n === 1 ? 'picture' : 'pictures' }}</a></p> }
            }
          }
          @case ('Provenance') {
            @if (f.provenance; as p) { <p><a href="#provenance">{{ p.steps.length }} steps</a>, from {{ firstModel(p) }}</p> }
          }
        }
      </section>
    }
  `,
  styles: `
    :host { display: grid; gap: var(--folio-space-5); align-content: start; }
    .facet { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .facet__title { font-size: var(--folio-step-0); font-weight: 600; }
    .facet p { margin: 0; font-size: var(--folio-step--1); }
    .facet a { min-block-size: 44px; display: inline-flex; align-items: center; }
  `
})
export class FacetPanel {
  readonly item = input.required<WorkItem>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  readonly playable = input<Playable | null>(null);

  kind(f: Facet): string { return facetKind(f.type); }
  name(f: Facet): string { return label(FACET, facetKind(f.type)); }
  /** The pictures the gallery will actually draw: the ones whose media the read resolved. */
  shownCount(g: GalleryFacet): number { return g.items.filter(i => this.media().has(i.mediaId)).length; }
  firstModel(p: ProvenanceFacet): string { return [...new Set(p.steps.map(s => s.model))].slice(0, 2).join(' and ') || 'its tools'; }
}
