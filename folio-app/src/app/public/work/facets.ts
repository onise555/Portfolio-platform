import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, signal, viewChild } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Brand, Icon } from 'design';
import { catchError, map, of, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import {
  CodeFacet, DesignFacet, Facet, FilmFacet, GalleryFacet, GameFacet, LayoutSpec, MediaRef, Page, Panel, Playable,
  ProvenanceFacet, RepoStats, SequenceFacet, SystemNote, Tool, WorkItem, Technology
} from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { CompositionStyles } from '../composition/composition';
import { Media } from '../media/media';
import { FACET, label, languageLabel } from '../sections/labels';
import { Pager } from '../shell/pager';
import { CODE_PANEL, CODE_PANEL_DARK, languageName } from './blocks';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';

/**
 * What each facet knows, drawn as itself - FRONTEND-DESIGN §9's rail and the stages under it.
 *
 * The case study says the headline facts once, in the strip under its picture - the role, the
 * team, the stack, the links (`studyFacts`) - so the rail beside the body says the rest: the
 * repository for code, the engine and the build for a game, the format, the client and the
 * credits for a film, the client and the deliverables for design. The big things stand in the
 * main column as stages of their own: the film itself, the storyboard's panels, the game's
 * systems with their code and clips, the gallery, and the generation steps of a piece made with
 * machines.
 */

// --- the words for the facets' enumerations ---------------------------------------------------

const PLATFORM: Record<string, string> = { MacOS: 'macOS', iOS: 'iOS', PlayStation: 'PlayStation' };
const INPUT: Record<string, string> = { KeyboardMouse: 'Keyboard and mouse', Gamepad: 'Gamepad', Touch: 'Touch', Motion: 'Motion controls' };
const STATUS: Record<string, string> = {
  Prototype: 'Prototype', GameJam: 'Game jam entry', Demo: 'Demo', EarlyAccess: 'Early access', Released: 'Released', Cancelled: 'Cancelled'
};
export const STORE: Record<string, string> = {
  Itch: 'itch.io', Steam: 'Steam', GooglePlay: 'Google Play', AppStore: 'App Store', GameJolt: 'Game Jolt', Epic: 'Epic Games Store', Other: 'Store'
};
export const FILM_FORMAT: Record<string, string> = {
  ShortFilm: 'Short film', Ad: 'Advertisement', MusicVideo: 'Music video', Documentary: 'Documentary', Trailer: 'Trailer', Explainer: 'Explainer', Titles: 'Titles'
};
export const PRODUCTION_ROLE: Record<string, string> = {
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

/**
 * "12 min" - and a piece under two minutes by the clock, "1:32", as the facts strip says it: 92
 * seconds rounded to "2 min" in one place and "1:32" in the next read as two different films.
 */
function minutes(seconds: number): string {
  if (seconds < 60) return `${seconds} s`;
  if (seconds < 120) return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
  return `${Math.round(seconds / 60)} min`;
}

/** The facet's kind as the switch spells it, whatever case the wire used. */
export function facetKind(type: string | null | undefined): string {
  return type ? type.charAt(0).toUpperCase() + type.slice(1) : '';
}

/** A chip's worth of a tool or a technology. */
export interface TaxonomyChip { id: string; name: string; category: string; icon?: string | null; websiteUrl?: string | null; mark?: string | null }

/** The tools behind the ids, with what a chip shows of each. */
export function toolChips(all: readonly Tool[], ids: readonly string[] | null | undefined): TaxonomyChip[] {
  return (ids ?? [])
    .map(id => all.find(t => t.id === id))
    .filter((t): t is Tool => !!t)
    .map(t => ({ id: t.id, name: t.name, category: t.category, icon: t.icon, websiteUrl: t.websiteUrl, mark: t.markUrl }));
}

/**
 * The rail's lines: a faint label over its value, the labels at meta size and the values at
 * reading size less one, so the rail reads as notes beside the story and never as a form.
 */
const RAIL_STYLES = `
  :host { display: grid; gap: 10px; font-size: 0.90625rem; line-height: 1.5; color: var(--folio-text-muted); }
  p { margin: 0; }
  .k { display: block; font-family: var(--folio-font-mono); font-size: 0.71875rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); margin-block-end: 2px; }
  .small { color: var(--folio-text-muted); }
  a { color: var(--folio-text-title); font-weight: 600; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
  a:hover { color: var(--folio-accent); }
  a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
  .links { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-3); }
  .links a { min-block-size: 32px; display: inline-flex; align-items: center; gap: 6px; color: var(--folio-accent); }
  .links a:hover { color: var(--folio-text-title); }
  .links folio-icon { font-size: 0.875rem; color: var(--folio-text-faint); }
  .sub { font-size: 0.875rem; font-weight: 600; color: var(--folio-text-title); margin-block-start: 8px; }
  .list { margin: 0; padding: 0; list-style: none; display: grid; gap: 8px; }
  .list li { display: grid; gap: 0; }
  .lines { margin: 0; padding: 0; list-style: none; display: grid; gap: 4px; }
`;

// --- tools and technologies as chips ----------------------------------------------------------

/**
 * A tool or a technology: its real mark in its own colours and its name, linked to its own site
 * when the owner gave one, its category as the title a pointer reveals.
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
            <a [href]="t.websiteUrl" rel="noopener" target="_blank"><folio-brand [icon]="t.icon ?? null" [mark]="markOf(t)" [name]="t.name" /><span>{{ t.name }}</span></a>
          } @else {
            <folio-brand [icon]="t.icon ?? null" [mark]="markOf(t)" [name]="t.name" /><span>{{ t.name }}</span>
          }
        </li>
      }
    </ul>
  `,
  styles: `
    :host { display: block; }
    /* 12px between rows: the link's hit area reaches 4px past the chip, never into the next row. */
    .chips { display: flex; flex-wrap: wrap; gap: 12px var(--folio-space-3); margin: 0; padding: 0; list-style: none; }
    .chip, .chip a { display: inline-flex; align-items: center; gap: var(--folio-space-2); font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text); }
    .chip a { min-block-size: 36px; margin-block: -4px; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .chip a:hover { color: var(--folio-accent); }
    .chip a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    folio-brand { --brand-size: 28px; }
  `
})
export class TaxonomyChips {
  private readonly api = inject(PortfolioApi);

  /** The entry's own mark as a full address; null leaves the icon key to stand. */
  markOf(t: TaxonomyChip): string | null { return t.mark ? this.api.mediaUrl(t.mark) : null; }

  readonly items = input.required<readonly TaxonomyChip[]>();
}

// --- code ---------------------------------------------------------------------------------

@Component({
  selector: 'folio-facet-code',
  imports: [DatePipe, TaxonomyChips, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let c = facet();
    @if (!strip()) {
      @if (stack().length) {
        <div><span class="k">{{ 'Stack' | t }}</span><folio-taxonomy-chips [items]="stack()" /></div>
      }
      @if (c.myRole) { <p><span class="k">{{ 'Role' | t }}</span>{{ c.myRole }}@if (c.teamSize && c.teamSize > 1) {, {{ 'team of' | t }} {{ c.teamSize }}}</p> }
    }
    @if (c.stats; as s) {
      <ul class="lines">
        @if (s.stars > 0 || s.forks > 0 || s.primaryLanguage) {
          <li>{{ 'Repository' | t }}@if (s.stars > 0) { · {{ (s.stars === 1 ? '{n} star' : '{n} stars') | t: { n: count(s.stars) } }}}@if (s.forks > 0) { · {{ (s.forks === 1 ? '{n} fork' : '{n} forks') | t: { n: count(s.forks) } }}}@if (s.primaryLanguage) { · {{ 'mostly {language}' | t: { language: s.primaryLanguage } }}}</li>
        }
        @if (s.testCount || s.guardrailCount) {
          <li>@if (s.testCount) {{{ (s.testCount === 1 ? '{n} test' : '{n} tests') | t: { n: count(s.testCount) } }}}@if (s.testCount && s.guardrailCount) { · }@if (s.guardrailCount) {{{ (s.guardrailCount === 1 ? '{n} guardrail' : '{n} guardrails') | t: { n: count(s.guardrailCount) } }}}</li>
        }
        @if (s.lastCommit) { <li>{{ 'Last commit' | t }} <time [attr.datetime]="s.lastCommit">{{ s.lastCommit | date: 'd MMMM yyyy' }}</time></li> }
      </ul>
    }
    @if (!strip()) {
      <p class="links">
        @if (c.repositoryUrl) { <a [href]="c.repositoryUrl" rel="noopener" target="_blank">{{ 'Source' | t }}<folio-icon name="external" /></a> }
        @if (c.liveUrl) { <a [href]="c.liveUrl" rel="noopener" target="_blank">{{ 'Live' | t }}<folio-icon name="external" /></a> }
        @if (c.packageUrl) { <a [href]="c.packageUrl" rel="noopener" target="_blank">{{ 'Package' | t }}<folio-icon name="external" /></a> }
      </p>
    }
  `,
  styles: RAIL_STYLES
})
export class FacetCode {
  private readonly site = inject(SiteStore);
  readonly facet = input.required<CodeFacet>();
  /** The case study's facts strip already says the stack, the role and the links. */
  readonly strip = input(false);

  /**
   * The repository in a line, saying only what is there: "12 stars, mostly C#, 1,204 tests". A
   * private repository's zero stars and zero forks are not facts about the work, so they go.
   */
  repoLine(s: RepoStats): string {
    return repoLine(s);
  }

  /** A count as the sheet writes it: Latin digits, grouped - 1,180. */
  count(n: number): string {
    return n.toLocaleString('en');
  }

  /** The technologies behind the ids, named, with their category, mark and site. */
  readonly stack = computed(() => codeStack(this.site.vocabulary()?.technologies ?? [], this.facet()));
}

export function repoLine(s: RepoStats): string {
  const n = (v: number, one: string, many: string) => `${v.toLocaleString('en')} ${v === 1 ? one : many}`;
  return [
    s.stars > 0 ? n(s.stars, 'star', 'stars') : '',
    s.forks > 0 ? n(s.forks, 'fork', 'forks') : '',
    s.primaryLanguage ? `mostly ${s.primaryLanguage}` : '',
    s.testCount ? n(s.testCount, 'test', 'tests') : '',
    s.guardrailCount ? n(s.guardrailCount, 'guardrail', 'guardrails') : ''
  ].filter(Boolean).join(', ');
}

/** A code facet's technologies as chips. */
export function codeStack(all: readonly Technology[], c: CodeFacet): TaxonomyChip[] {
  return c.technologyIds
    .map(id => all.find(t => t.id === id))
    .filter((t): t is Technology => !!t)
    .map(t => ({ id: t.id, name: t.name, category: t.category, icon: t.icon, websiteUrl: t.websiteUrl, mark: t.markUrl }));
}

// --- a game -------------------------------------------------------------------------------

/** What it takes to play it: the button, the stores, the platforms and inputs, the size and the time. */
@Component({
  selector: 'folio-play-panel',
  imports: [Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = playable();
    <p><span class="k">{{ 'Status' | t }}</span>{{ status(p.status) }}</p>
    @if (p.platforms.length) { <p><span class="k">{{ 'Platforms' | t }}</span>{{ platforms(p.platforms) }}</p> }
    @if (p.inputs.length) { <p><span class="k">{{ 'Controls' | t }}</span>{{ inputs(p.inputs) }}</p> }
    @if (p.playtime) { <p><span class="k">{{ 'Playtime' | t }}</span>{{ p.playtime }}</p> }
    @if (p.buildSizeMb) { <p><span class="k">{{ 'Download' | t }}</span>{{ p.buildSizeMb }} MB</p> }
    @if (p.playableUrl && !strip()) { <a class="folio-button folio-button--primary button" [href]="p.playableUrl" rel="noopener" target="_blank"><folio-icon name="play" />{{ 'Play in the browser' | t }}</a> }
    @if (p.stores.length) {
      <div><span class="k">{{ 'Stores' | t }}</span><p class="links">@for (s of p.stores; track s.url) { <a [href]="s.url" rel="noopener" target="_blank">{{ store(s.store) }}<folio-icon name="external" /></a> }</p></div>
    }
  `,
  styles: RAIL_STYLES + `.button { justify-self: start; color: inherit; font-weight: 500; }`
})
export class PlayPanel {
  readonly playable = input.required<Playable>();
  readonly strip = input(false);
  status(s: string): string { return label(STATUS, s); }
  store(s: string): string { return label(STORE, s); }
  platforms(p: readonly string[]): string { return p.map(x => label(PLATFORM, x)).join(', '); }
  inputs(i: readonly string[]): string { return i.map(x => label(INPUT, x)).join(', '); }
}

@Component({
  selector: 'folio-facet-game',
  imports: [PlayPanel, RouterLink, Icon, Media, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let g = facet();
    @if (trailer(); as t) {
      @if (!strip()) {
        <!-- The trailer, when the owner attached one and the page's stage does not already carry it. -->
        <folio-media class="trailer" [ref]="t" sizes="(min-width: 1024px) 640px, 100vw" />
      }
    }
    <p><span class="k">{{ 'Engine' | t }}</span>{{ g.engine }}@if (g.engineVersion) { {{ g.engineVersion }}}@if (g.renderPipeline) {, {{ g.renderPipeline }}}</p>
    @if (g.genre) { <p><span class="k">{{ 'Genre' | t }}</span>{{ g.genre }}</p> }
    @if (g.myRole && !strip()) { <p><span class="k">{{ 'Role' | t }}</span>{{ g.myRole }}@if (g.teamSize && g.teamSize > 1) {, {{ 'team of' | t }} {{ g.teamSize }}}</p> }
    @if (g.jamName) { <p><span class="k">{{ 'Jam' | t }}</span>{{ g.jamName }}@if (g.jamPlacement) {, {{ g.jamPlacement }}}</p> }
    @if (systemNames().length) {
      <p><span class="k">{{ 'Systems' | t }}</span><a [routerLink]="[]" fragment="systems" queryParamsHandling="preserve">{{ systemNames().join(', ') }}</a></p>
    }

    @if (playable(); as p) {
      <folio-play-panel [playable]="p" [strip]="strip()" />
    } @else {
      <!-- A share link reads the piece through the token and has no play route: the facet's own words stand in. -->
      <p><span class="k">{{ 'Status' | t }}</span>{{ status(g.status) }}</p>
      @if (g.platforms.length) { <p><span class="k">{{ 'Platforms' | t }}</span>{{ platforms(g.platforms) }}</p> }
      @if (g.inputs?.length) { <p><span class="k">{{ 'Controls' | t }}</span>{{ inputs(g.inputs!) }}</p> }
      @if (g.playtime || g.buildSizeMb) {
        <p class="small">@if (g.playtime) {{{ g.playtime }}}@if (g.playtime && g.buildSizeMb) {, }@if (g.buildSizeMb) {{{ g.buildSizeMb }} MB}</p>
      }
      @if (g.playableUrl && !strip()) { <a class="folio-button folio-button--primary button" [href]="g.playableUrl" rel="noopener" target="_blank"><folio-icon name="play" />{{ 'Play in the browser' | t }}</a> }
      @if (g.stores?.length) {
        <div><span class="k">{{ 'Stores' | t }}</span><p class="links">@for (s of g.stores; track s.url) { <a [href]="s.url" rel="noopener" target="_blank">{{ store(s.store) }}<folio-icon name="external" /></a> }</p></div>
      }
    }
  `,
  styles: RAIL_STYLES + `
    .button { justify-self: start; color: inherit; font-weight: 500; }
    .trailer { display: block; overflow: hidden; border-radius: var(--folio-radius-media, var(--folio-radius-2)); margin-block-end: var(--folio-space-2); }
  `
})
export class FacetGame {
  readonly facet = input.required<GameFacet>();
  readonly playable = input<Playable | null>(null);
  readonly strip = input(false);
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());

  /** The trailer, resolved through the piece's own media list; nothing without one. */
  readonly trailer = computed(() => (this.facet().trailerId ? this.media().get(this.facet().trailerId!) ?? null : null));

  /** The systems by name - the summarised read carries the names, the systems route the rest. */
  readonly systemNames = computed(() => this.facet().systemNames ?? (this.facet().systems ?? []).map(s => s.name));

  status(s: string): string { return label(STATUS, s); }
  store(s: string): string { return label(STORE, s); }
  platforms(p: readonly string[]): string { return p.map(x => label(PLATFORM, x)).join(', '); }
  inputs(i: readonly string[]): string { return i.map(x => label(INPUT, x)).join(', '); }
}

/**
 * The game's systems in full, each a two-column story: the problem and the approach on one side,
 * the clip that shows it and the code that does it on the other.
 */
@Component({
  selector: 'folio-systems',
  imports: [Media, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (ordered().length) {
      <section class="stage" id="systems" aria-labelledby="systems-title">
        <header class="stage__head">
          <h2 class="stage__title" id="systems-title">{{ 'Systems' | t }}</h2>
          <p class="stage__meta">{{ ordered().length }} {{ ordered().length === 1 ? ('system' | t) : ('systems' | t) }}{{ (allShown() ? ', each with the problem, the approach and the code' : ', each with the problem and the approach') | t }}</p>
        </header>
        <ol class="systems">
          @for (s of ordered(); track s.order; let i = $index) {
            <li class="system" [class.system--told]="!clip(s) && !s.snippet">
              <div class="system__story">
                <p class="system__n" aria-hidden="true">{{ i + 1 < 10 ? '0' + (i + 1) : i + 1 }}</p>
                <h3 class="system__name">{{ s.name }}</h3>
                <div class="system__part"><p class="system__k">{{ 'The problem' | t }}</p><p>{{ s.problem }}</p></div>
                <div class="system__part"><p class="system__k">{{ 'The approach' | t }}</p><p>{{ s.approach }}</p></div>
                @if (!s.snippet && s.sourceUrl) {
                  <a class="system__source" [href]="s.sourceUrl" rel="noopener" target="_blank">{{ 'Read the source' | t }}<folio-icon name="external" /></a>
                }
              </div>
              @if (clip(s) || s.snippet) {
                <div class="system__proof">
                  @if (clip(s); as c) { <folio-media class="system__clip" [ref]="c" sizes="(min-width: 1024px) 640px, 100vw" /> }
                  @if (s.snippet) {
                    <figure class="system__code">
                      <figcaption>
                        <span class="system__lang">{{ lang(s.language) || ('Code' | t) }}</span>
                        @if (s.sourceUrl) { <a [href]="s.sourceUrl" rel="noopener" target="_blank">{{ 'The source' | t }}<folio-icon name="external" /></a> }
                      </figcaption>
                      <pre tabindex="0" [attr.aria-label]="(lang(s.language) || ('Code' | t)) + ' - ' + s.name"><code>{{ trimmed(s.snippet) }}</code></pre>
                    </figure>
                  }
                </div>
              }
            </li>
          }
        </ol>
      </section>
    }
  `,
  styles: `
    :host { display: block; }
    .stage { scroll-margin-block-start: calc(var(--folio-header-height, 64px) + var(--folio-space-4)); }
    /* A stage in the story column, as the sheet's: its name at 24, a mono count under it, 18 to the content. */
    .stage__head { display: grid; gap: 4px; margin-block-end: 18px; }
    .stage__title { margin: 0; font-size: 1.5rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); }
    .stage__meta { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .systems { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-6); }
    .system { display: grid; gap: var(--folio-space-4); align-items: start; }
    @media (min-width: 1024px) {
      .system { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); gap: var(--folio-space-5); }
      .system__story { position: sticky; inset-block-start: calc(var(--folio-header-height, 64px) + var(--folio-space-4)); }
      .system--told { grid-template-columns: minmax(0, 1fr); }
      .system--told .system__story { position: static; max-inline-size: 64ch; }
    }
    .system__story { display: grid; gap: var(--folio-space-3); align-content: start; }
    .system p { margin: 0; }
    .system__n { font-family: var(--folio-font-mono); font-size: 0.8125rem; color: var(--folio-text-faint); }
    .system__name { font-size: var(--folio-step-2); line-height: 1.2; color: var(--folio-text-title); }
    .system__part { display: grid; gap: 2px; line-height: 1.65; }
    .system__k { font-size: var(--folio-step--1); font-weight: 600; color: var(--folio-text-title); }
    .system__proof { display: grid; gap: var(--folio-space-3); min-inline-size: 0; }
    .system__clip { border-radius: var(--folio-radius-media, var(--folio-radius-2)); }
    a { color: var(--folio-text-title); font-weight: 600; text-decoration: none; display: inline-flex; align-items: center; gap: var(--folio-space-1); min-block-size: 44px; transition: color var(--folio-duration-small) var(--folio-ease); }
    a:hover { color: var(--folio-accent); }
    a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    a folio-icon { font-size: 0.875rem; }
    .system__source { justify-self: start; }
    .system__code {
      ${CODE_PANEL}
      margin: 0; border-radius: var(--folio-radius-media, var(--folio-radius-2)); overflow: hidden;
      background: var(--code-bg); color: var(--code-ink);
    }
    :host-context([data-theme='dark']) .system__code { ${CODE_PANEL_DARK} border: 1px solid var(--code-rule); }
    .system__code figcaption { display: flex; justify-content: space-between; align-items: center; gap: var(--folio-space-3); padding: 0 var(--folio-space-3); min-block-size: 44px; border-block-end: 1px solid var(--code-rule); font-size: var(--folio-step--1); color: var(--code-faint); }
    .system__lang { font-family: var(--folio-font-mono); font-size: 0.8125rem; }
    .system__code figcaption a { color: var(--code-faint); font-weight: 500; }
    .system__code figcaption a:hover { color: var(--code-ink); }
    .system__code pre { margin: 0; padding: var(--folio-space-3); overflow: auto; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); line-height: 1.6; tab-size: 2; }
    .system__code pre:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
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
  /** The snippet's language as its people write it: C#, not "csharp". */
  lang(language: string | null | undefined): string { return languageName(language); }
  /** Whether every system shows its code or a clip - the line under the title says "and the code" only then. */
  readonly allShown = computed(() => this.ordered().every(s => !!s.snippet || !!this.clip(s)));
  /** A snippet without the blank lines around it, which a `<pre>` would draw as space. */
  trimmed(code: string): string {
    return code.replace(/\r\n?/g, '\n').replace(/^\n+|\s+$/g, '');
  }
}

// --- a film ---------------------------------------------------------------------------------

/**
 * A film. On the stage, the film itself: the video with its poster at the frame the owner gave,
 * playing in place, or the poster and the way to watch it where the film lives elsewhere. In
 * the rail, what it is: the format and the frame, the running time, the role, the client, the
 * language and the subtitles, the tools, and the credits with their attribution.
 */
@Component({
  selector: 'folio-facet-film',
  imports: [Media, TaxonomyChips, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let m = facet();
    @if (stage()) {
      @if (video(); as v) {
        @if (started()) {
          <folio-media class="film__player" [ref]="v" [posterUrl]="poster()?.url ?? v.posterUrl ?? null" [crop]="frame()" sizes="(min-width: 1200px) 1200px, 100vw" [priority]="true" [autostart]="true" />
        } @else {
          <!-- The poster first, with one way in: a 56px play in the middle and the film's numbers on a bar. -->
          <figure class="film__poster film__poster--film">
            @if (poster(); as p) {
              <folio-media [ref]="p" [crop]="frame()" sizes="(min-width: 1200px) 1200px, 100vw" [priority]="true" />
            } @else {
              <folio-media [ref]="v" [posterUrl]="v.posterUrl ?? null" [crop]="frame()" sizes="(min-width: 1200px) 1200px, 100vw" [priority]="true" [loop]="true" />
            }
            <button type="button" class="stage__play" (click)="start()" [attr.aria-label]="'Play the film' | t"><folio-icon name="play" /></button>
            <div class="stage__bar" aria-hidden="true">
              <span class="stage__time">{{ m.durationSeconds ? minutes(m.durationSeconds) : '' }}</span>
              <span class="stage__badges">@if (v.captions?.length) { <span class="stage__badge">CC</span> }<span class="stage__badge">HD</span></span>
            </div>
          </figure>
        }
      } @else if (poster(); as p) {
        <figure class="film__poster">
          <folio-media [ref]="p" [crop]="frame()" sizes="(min-width: 1200px) 1200px, 100vw" [priority]="true" />
          @if (m.externalUrl) {
            <a class="film__watch" [href]="m.externalUrl" rel="noopener" target="_blank"><span class="film__play"><folio-icon name="play" /></span>{{ 'Watch the film' | t }}</a>
          }
        </figure>
      }
    } @else {
      <p><span class="k">{{ 'Format' | t }}</span>{{ format(m.format) }}@if (m.aspect) {, {{ m.aspect.width }}:{{ m.aspect.height }}}@if (m.durationSeconds) {, {{ minutes(m.durationSeconds) }}}</p>
      @if (!strip()) { <p><span class="k">{{ 'Role' | t }}</span>{{ role(m.role) }}</p> }
      @if (m.client) { <p><span class="k">{{ 'Client' | t }}</span>{{ m.client }}</p> }
      @if (m.spokenLanguage) { <p><span class="k">{{ 'Language' | t }}</span>{{ language(m.spokenLanguage) }}@if (m.subtitles?.length) {{{ ', subtitles in {list}' | t: { list: languages(m.subtitles!) } }}}</p> }
      @if (tools().length && !strip()) { <div><span class="k">{{ 'Made with' | t }}</span><folio-taxonomy-chips [items]="tools()" /></div> }
      <!-- Once on the page: the stage carries the button when it shows the poster alone, the strip otherwise. -->
      @if (m.externalUrl && !watchOnStage() && !strip()) { <a class="folio-button folio-button--primary button" [href]="m.externalUrl" rel="noopener" target="_blank"><folio-icon name="play" />{{ 'Watch the film' | t }}</a> }
      @if (m.credits?.length) {
        <h3 class="sub">{{ 'Credits' | t }}</h3>
        <ul class="list">
          @for (c of m.credits; track c.name + c.role) {
            <li>
              <span class="k">{{ creditRole(c.role) }}</span>
              <span>@if (c.url) { <a [href]="c.url" rel="noopener" target="_blank">{{ c.name }}</a> } @else { {{ c.name }} }</span>
              @if (c.attribution) { <span class="small">{{ c.attribution }}</span> }
            </li>
          }
        </ul>
      }
    }
  `,
  styles: RAIL_STYLES + `
    .button { justify-self: start; color: inherit; font-weight: 500; }
    :host(.film--stage) { display: block; font-size: inherit; }
    .film__player, .film__poster folio-media { border-radius: var(--folio-radius-media, var(--folio-radius-2)); }
    .film__poster { position: relative; margin: 0; }
    .film__watch {
      position: absolute; inset-inline-start: var(--folio-space-3); inset-block-end: var(--folio-space-3);
      display: inline-flex; align-items: center; gap: var(--folio-space-3);
      min-block-size: 56px; padding: var(--folio-space-1) var(--folio-space-4) var(--folio-space-1) var(--folio-space-1);
      border-radius: 999px;
      background: var(--folio-panel); backdrop-filter: var(--folio-panel-blur); -webkit-backdrop-filter: var(--folio-panel-blur);
      color: var(--folio-text-title); font-size: var(--folio-step-0); font-weight: 500;
    }
    .film__play { display: inline-grid; place-items: center; inline-size: 48px; block-size: 48px; border-radius: 50%; background: var(--folio-text-title); color: var(--folio-bg); font-size: 1.125rem; transition: background var(--folio-duration-small) var(--folio-ease); }
    .film__play folio-icon { translate: 1px 0; }
    .film__watch:hover { color: var(--folio-text-title); }
    .film__watch:hover .film__play { background: var(--folio-accent-solid); color: var(--folio-surface); }
    .film__watch:active { translate: 0 1px; }
    .film__poster--film { border-radius: 12px; overflow: hidden; }
    .stage__play {
      position: absolute; inset-inline-start: 50%; inset-block-start: 50%; translate: -50% -50%;
      display: grid; place-items: center; inline-size: 56px; block-size: 56px; padding: 0;
      border: 0; border-radius: 50%; background: var(--folio-bg); color: var(--folio-text-title);
      box-shadow: 0 1px 2px rgb(0 0 0 / 0.2), 0 16px 40px -16px rgb(0 0 0 / 0.5); cursor: pointer;
      transition: scale var(--folio-duration-small) var(--folio-ease), background var(--folio-duration-small) var(--folio-ease);
    }
    .stage__play folio-icon { inline-size: 22px; block-size: 22px; translate: 2px 0; }
    .stage__play:hover { scale: 1.06; }
    .stage__play:active { scale: 0.96; }
    .stage__play:focus-visible { outline: 2px solid var(--folio-bg); outline-offset: 3px; }
    .stage__bar {
      position: absolute; inset-inline: 0; inset-block-end: 0;
      display: flex; align-items: center; justify-content: space-between; gap: 12px;
      padding: 28px 16px 12px; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta);
      color: rgb(255 255 255 / 0.92); background: linear-gradient(180deg, transparent, rgb(0 0 0 / 0.55));
      font-variant-numeric: tabular-nums;
    }
    .stage__badges { display: inline-flex; gap: 6px; }
    .stage__badge { padding: 1px 5px; border: 1px solid rgb(255 255 255 / 0.5); border-radius: 4px; font-size: 0.6875rem; }
  `,
  host: { '[class.film--stage]': 'stage()' }
})
export class FacetFilm {
  private readonly site = inject(SiteStore);
  readonly facet = input.required<FilmFacet>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  /** The film itself rather than what it is. */
  readonly stage = input(false);
  /** The case study's facts strip already says the role, the tools and the way to watch. */
  readonly strip = input(false);

  readonly video = computed(() => (this.facet().videoId ? this.media().get(this.facet().videoId!) ?? null : null));
  readonly poster = computed(() => (this.facet().posterId ? this.media().get(this.facet().posterId!) ?? null : null));
  readonly frame = computed(() => (this.facet().aspect ? `${this.facet().aspect!.width} / ${this.facet().aspect!.height}` : null));
  /** The case study's stage shows the poster with its own "Watch the film"; the rail does not repeat it. */
  readonly watchOnStage = computed(() => !this.video() && !!this.poster() && !!this.facet().externalUrl);
  /** Pressed play: the player takes the poster's place and starts. */
  readonly started = signal(false);
  start(): void { this.started.set(true); }
  readonly tools = computed(() => toolChips(this.site.vocabulary()?.tools ?? [], this.facet().toolIds));

  minutes = minutes;
  format(f: string): string { return label(FILM_FORMAT, f); }
  role(r: string): string { return label(PRODUCTION_ROLE, r); }
  creditRole(r: string): string { return label(CREDIT_ROLE, r); }
  language = languageLabel;
  languages(codes: readonly string[]): string { return codes.map(languageLabel).join(', '); }
}

// --- a storyboard ---------------------------------------------------------------------------

/**
 * The board, a page of panels at a time from `/panels`: each frame at the board's aspect with
 * its shot number on it, the slugline, the action and the dialogue, the camera note and the
 * lens, how long it holds and how it leaves, and - where the owner made it - the shot it became.
 */
@Component({
  selector: 'folio-storyboard',
  imports: [Media, Pager, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let s = facet();
    <section class="stage" id="storyboard" aria-labelledby="storyboard-title">
      <header class="stage__head">
        <h2 class="stage__title" id="storyboard-title">{{ 'Storyboard' | t }}</h2>
        <p class="stage__meta">{{ '{n} panels' | t: { n: s.panelCount ?? panels().length } }}, {{ s.aspect.width }}:{{ s.aspect.height }}@if (s.frameRate) {, {{ s.frameRate }} fps}</p>
        @if (s.boardNote) { <p class="board__note">{{ s.boardNote }}</p> }
      </header>

      <ol class="board">
        @for (p of panels(); track p.order) {
          <li class="panel">
            <div class="panel__frame" [style.aspect-ratio]="s.aspect.width + ' / ' + s.aspect.height">
              @if (shown(p); as img) { <folio-media [ref]="img" [crop]="s.aspect.width + ' / ' + s.aspect.height" sizes="(min-width: 1024px) 380px, (min-width: 600px) 50vw, 100vw" /> }
              <span class="panel__shot" [attr.aria-label]="'Shot ' + p.shotNumber">{{ p.shotNumber }}</span>
              @if (showingDelivered().has(p.order)) { <span class="panel__state">{{ 'The shot' | t }}</span> }
            </div>
            @if (p.slugline) { <p class="panel__slug">{{ p.slugline }}</p> }
            @if (p.action) { <p class="panel__action">{{ p.action }}</p> }
            @if (p.dialogue) { <p class="panel__dialogue">“{{ p.dialogue }}”</p> }
            @if (p.cameraNote || p.lensMm || p.durationMs || p.out) {
              <p class="panel__tech">
                @if (p.cameraNote) { <span>{{ p.cameraNote }}</span> }
                @if (p.lensMm) { <span>{{ p.lensMm }} mm</span> }
                @if (p.durationMs) { <span>{{ seconds(p.durationMs) }}</span> }
                @if (p.out) { <span>{{ '{transition} out' | t: { transition: transition(p.out) } }}</span> }
              </p>
            }
            @if (delivered(p)) {
              <button type="button" class="folio-button folio-button--small panel__toggle" [attr.aria-pressed]="showingDelivered().has(p.order)" (click)="flip(p.order)">
                <folio-icon [name]="showingDelivered().has(p.order) ? 'sequence' : 'film'" />{{ showingDelivered().has(p.order) ? ('Show the board' | t) : ('Show the shot it became' | t) }}
              </button>
            }
          </li>
        }
      </ol>

      @if (page(); as pg) { <folio-pager [page]="pg" [label]="'Storyboard pages' | t" previous="Earlier panels" next="Later panels" (go)="pageNumber.set($event)" /> }
    </section>
  `,
  styles: `
    :host { display: block; }
    .stage { scroll-margin-block-start: calc(var(--folio-header-height, 64px) + var(--folio-space-4)); }
    /* A stage in the story column, as the sheet's: its name at 24, a mono count under it, 18 to the content. */
    .stage__head { display: grid; gap: 4px; margin-block-end: 18px; }
    .stage__title { margin: 0; font-size: 1.5rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); }
    .stage__meta { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .board__note { margin: var(--folio-space-2) 0 0; max-inline-size: var(--folio-measure); color: var(--folio-text-muted); line-height: 1.6; }
    .board { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(min(17rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); }
    .panel { display: grid; gap: var(--folio-space-1); align-content: start; font-size: var(--folio-step--1); line-height: 1.5; }
    .panel p { margin: 0; }
    .panel__frame { position: relative; margin-block-end: var(--folio-space-2); border-radius: var(--folio-radius-media, var(--folio-radius-2)); overflow: hidden; background: var(--folio-sunk); box-shadow: inset 0 0 0 1px var(--folio-border); }
    .panel__frame folio-media { position: absolute; inset: 0; }
    .panel__shot, .panel__state {
      position: absolute; inset-block-start: var(--folio-space-2); inset-inline-start: var(--folio-space-2);
      min-inline-size: 28px; padding: 2px var(--folio-space-2); border-radius: var(--folio-radius-1);
      background: var(--folio-panel); backdrop-filter: var(--folio-panel-blur); -webkit-backdrop-filter: var(--folio-panel-blur);
      font-family: var(--folio-font-mono); font-size: 0.8125rem; font-weight: 500; text-align: center; color: var(--folio-text-title);
    }
    .panel__state { inset-inline-start: auto; inset-inline-end: var(--folio-space-2); font-family: var(--folio-font-text); }
    .panel__slug { font-weight: 600; color: var(--folio-text-title); }
    .panel__action { color: var(--folio-text); }
    .panel__dialogue { color: var(--folio-text-muted); font-style: italic; }
    .panel__tech { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-2); color: var(--folio-text-faint); }
    .panel__tech span + span::before { content: '·'; margin-inline-end: var(--folio-space-2); }
    .panel__toggle { justify-self: start; margin-block-start: var(--folio-space-1); }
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

/**
 * The pictures in the owner's order, laid out on the primitive the facet names - a grid, a
 * masonry, a carousel - or, when it names none, as a masonry of their own proportions. A picture
 * opens in the browser's own modal dialog: focus kept inside, Escape closes, the arrows step.
 */
@Component({
  selector: 'folio-facet-gallery',
  imports: [Media, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (pictures().length) {
      <section class="stage" id="gallery" aria-labelledby="gallery-title">
        <header class="stage__head">
          <h2 class="stage__title" id="gallery-title">{{ 'Gallery' | t }}</h2>
          <p class="stage__meta">{{ pictures().length }} {{ pictures().length === 1 ? ('picture' | t) : ('pictures' | t) }}</p>
        </header>
        <div [class]="layoutClass()">
          <div class="gallery spec-items" [class.gallery--own]="!layoutClass()">
            @for (p of pictures(); track p.mediaId; let i = $index) {
              <figure class="gallery__item">
                @if (p.ref.kind === 'Video') {
                  <folio-media class="gallery__media" [ref]="p.ref" sizes="(min-width: 1024px) 400px, (min-width: 600px) 50vw, 100vw" />
                } @else {
                  <button type="button" class="gallery__open" (click)="show(i)" [attr.aria-label]="'Open picture ' + (i + 1) + ' of ' + pictures().length + (p.ref.altText ? ': ' + p.ref.altText : '')">
                    <folio-media class="gallery__media" [ref]="p.ref" sizes="(min-width: 1024px) 400px, (min-width: 600px) 50vw, 100vw" />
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
            <header class="viewer__head">
              <h2 class="viewer__title" id="viewer-title">{{ 'Picture {n} of {total}' | t: { n: at() + 1, total: pictures().length } }}</h2>
              <button type="button" class="viewer__icon" (click)="close()" [attr.aria-label]="'Close' | t"><folio-icon name="close" /></button>
            </header>
            <folio-media class="viewer__picture" [ref]="p.ref" sizes="100vw" />
            <div class="viewer__foot">
              @if (p.caption) { <p class="viewer__caption">{{ p.caption }}</p> }
              <div class="viewer__controls">
                <button type="button" class="viewer__icon" (click)="step(-1)" [disabled]="pictures().length < 2" [attr.aria-label]="'Previous picture' | t"><folio-icon name="chevron-left" /></button>
                <button type="button" class="viewer__icon" (click)="step(1)" [disabled]="pictures().length < 2" [attr.aria-label]="'Next picture' | t"><folio-icon name="chevron-right" /></button>
              </div>
            </div>
          </div>
        }
      </dialog>
    }
  `,
  styles: `
    :host { display: block; }
    .stage { scroll-margin-block-start: calc(var(--folio-header-height, 64px) + var(--folio-space-4)); }
    /* A stage in the story column, as the sheet's: its name at 24, a mono count under it, 18 to the content. */
    .stage__head { display: grid; gap: 4px; margin-block-end: 18px; }
    .stage__title { margin: 0; font-size: 1.5rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); }
    .stage__meta { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    /* Without a layout of the owner's, a masonry: each picture at its own proportion. */
    .gallery--own { columns: 3 16rem; column-gap: var(--folio-space-3); }
    .gallery--own .gallery__item { break-inside: avoid; margin-block-end: var(--folio-space-3); }
    .gallery__item { margin: 0; display: grid; gap: var(--folio-space-2); }
    .gallery__media { border-radius: var(--folio-radius-media, var(--folio-radius-2)); }
    .gallery__open { display: block; inline-size: 100%; padding: 0; border: 0; background: none; cursor: zoom-in; border-radius: var(--folio-radius-media, var(--folio-radius-2)); overflow: hidden; }
    .gallery__open .gallery__media ::ng-deep img { transition: scale var(--folio-duration-large) var(--folio-ease); }
    .gallery__open:hover .gallery__media ::ng-deep img { scale: var(--folio-hover-scale); }
    .gallery__open:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 3px; }
    figcaption { font-size: var(--folio-step--1); line-height: 1.5; color: var(--folio-text-faint); }

    /* The lightbox: the browser's own modal dialog - focus kept inside, Escape closes, the page
       behind inert - with the picture as large as the screen allows and its caption under it. */
    .viewer { inline-size: min(96vw, 1400px); max-block-size: 96vh; padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); color: var(--folio-text); }
    .viewer::backdrop { background: color-mix(in oklab, var(--folio-sunk) 88%, transparent); }
    .viewer__frame { display: grid; gap: var(--folio-space-3); }
    .viewer__head, .viewer__foot { display: flex; justify-content: space-between; align-items: center; gap: var(--folio-space-3); }
    .viewer__title { font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text-muted); margin: 0; font-variant-numeric: tabular-nums; }
    .viewer__picture { max-block-size: 74vh; background: transparent; border-radius: var(--folio-radius-media, var(--folio-radius-2)); }
    .viewer__picture ::ng-deep img { object-fit: contain; }
    .viewer__caption { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .viewer__controls { display: flex; gap: var(--folio-space-2); margin-inline-start: auto; }
    .viewer__icon {
      display: inline-grid; place-items: center; inline-size: 44px; block-size: 44px;
      border: 1px solid var(--folio-control); border-radius: var(--folio-radius-2); background: var(--folio-surface); color: var(--folio-text-title);
      font-size: 1.125rem; cursor: pointer;
      transition: background var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease);
    }
    .viewer__icon:hover:not(:disabled) { border-color: var(--folio-text-title); background: var(--folio-raised); }
    .viewer__icon:active:not(:disabled) { translate: 0 1px; }
    .viewer__icon:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .viewer__icon:disabled { opacity: 0.45; cursor: not-allowed; }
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

  /** The facet's `layout` as the composition engine lays it out; the masonry when it names none. */
  readonly layoutClass = computed(() => {
    const primitive = this.facet().layout;
    return primitive ? this.styles.classFor({ layout: { primitive } as LayoutSpec }) ?? '' : '';
  });
}

// --- design ---------------------------------------------------------------------------------

@Component({
  selector: 'folio-facet-design',
  imports: [TaxonomyChips, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let d = facet();
    @if (discipline()) { <p><span class="k">{{ 'Discipline' | t }}</span>{{ discipline() }}</p> }
    @if (d.client) { <p><span class="k">{{ 'Client' | t }}</span>{{ d.client }}</p> }
    @if (tools().length && !strip()) { <div><span class="k">{{ 'Tools' | t }}</span><folio-taxonomy-chips [items]="tools()" /></div> }
    @if (d.deliverables?.length) { <p><span class="k">{{ 'Delivered' | t }}</span>{{ d.deliverables!.join(', ') }}</p> }
  `,
  styles: RAIL_STYLES
})
export class FacetDesign {
  private readonly site = inject(SiteStore);
  readonly facet = input.required<DesignFacet>();
  readonly strip = input(false);
  readonly discipline = computed(() => this.site.discipline(this.facet().disciplineId));
  readonly tools = computed(() => toolChips(this.site.vocabulary()?.tools ?? [], this.facet().toolIds));
}

// --- provenance -----------------------------------------------------------------------------

/**
 * How a piece made with machines was made, as a timeline: each step's kind, the model and its
 * version, the iterations and the seed; where the owner made the step public, the prompt and
 * the negative prompt, the references it was given and the output it produced, and the notes.
 * A private step says that it is private rather than vanishing, so the chain stays readable.
 */
@Component({
  selector: 'folio-facet-provenance',
  imports: [Media, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = facet();
    <section class="stage" id="provenance" aria-labelledby="provenance-title">
      <header class="stage__head">
        <h2 class="stage__title" id="provenance-title">{{ 'How it was made' | t }}</h2>
        <p class="stage__meta">{{ steps().length }} {{ steps().length === 1 ? ('step' | t) : ('steps' | t) }}</p>
        @if (p.summary) { <p class="prov__summary">{{ p.summary }}</p> }
      </header>
      <ol class="steps">
        @for (s of steps(); track s.order) {
          <li class="step">
            <span class="step__node" aria-hidden="true">{{ $index + 1 }}</span>
            <div class="step__body">
              <h3 class="step__head"><span class="sr">{{ 'Step {n}:' | t: { n: $index + 1 } }} </span>{{ kind(s.kind) }}</h3>
              @if (modelLine(s); as line) { <p class="step__model">{{ line }}</p> }
              @if (s.isPublic) {
                @if (s.prompt) { <div class="step__prompt"><p class="step__k">{{ 'Prompt' | t }}</p><p class="step__text">{{ s.prompt }}</p></div> }
                @if (s.negativePrompt) { <div class="step__prompt"><p class="step__k">{{ 'Negative prompt' | t }}</p><p class="step__text">{{ s.negativePrompt }}</p></div> }
                @if (refs(s.referenceIds); as rs) {
                  @if (rs.length) {
                    <div class="step__refs" role="group" [attr.aria-label]="'References' | t">
                      @for (r of rs; track r.id) { <folio-media class="step__ref" [ref]="r" crop="1 / 1" sizes="96px" /> }
                    </div>
                  }
                }
                @if (output(s.outputId); as o) { <folio-media class="step__out" [ref]="o" sizes="(min-width: 768px) 560px, 100vw" /> }
              } @else {
                <p class="step__private"><folio-icon name="lock" />{{ 'The prompt and the settings for this step are not published.' | t }}</p>
              }
              @if (s.notes) { <p class="step__notes">{{ s.notes }}</p> }
            </div>
          </li>
        }
      </ol>
    </section>
  `,
  styles: `
    :host { display: block; }
    .stage { scroll-margin-block-start: calc(var(--folio-header-height, 64px) + var(--folio-space-4)); }
    /* A stage in the story column, as the sheet's: its name at 24, a mono count under it, 18 to the content. */
    .stage__head { display: grid; gap: 4px; margin-block-end: 18px; }
    .stage__title { margin: 0; font-size: 1.5rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); }
    .stage__meta { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .prov__summary { margin: var(--folio-space-2) 0 0; max-inline-size: var(--folio-measure); color: var(--folio-text); line-height: 1.65; }
    .sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    /* A timeline: a rule down the left, each step a numbered node on it. */
    .steps { list-style: none; margin: 0; padding: 0; display: grid; max-inline-size: 76ch; }
    .step { position: relative; display: grid; grid-template-columns: 30px minmax(0, 1fr); gap: 14px; padding-block-end: 28px; }
    .step::before { content: ''; position: absolute; inset-block: 38px 6px; inset-inline-start: 14.5px; border-inline-start: 1px solid var(--folio-border); }
    .step:last-child { padding-block-end: 0; }
    .step:last-child::before { display: none; }
    .step__node {
      display: inline-grid; place-items: center; inline-size: 30px; block-size: 30px; border-radius: 50%;
      background: var(--folio-raised); color: var(--folio-text-title);
      font-family: var(--folio-font-mono); font-size: 0.8125rem; font-weight: 500; font-variant-numeric: tabular-nums;
    }
    .step__body { display: grid; gap: 8px; min-inline-size: 0; padding-block-start: 3px; }
    .step p { margin: 0; }
    .step__head { margin: 0; font-size: 1.0625rem; font-weight: 600; line-height: 1.4; color: var(--folio-text-title); }
    .step__model { font-size: 0.875rem; color: var(--folio-text-muted); }
    .step__prompt { display: grid; gap: 2px; padding: 10px 14px; border-radius: 10px; background: var(--folio-raised); }
    .step__k { font-family: var(--folio-font-mono); font-size: 0.71875rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .step__text { font-family: var(--folio-font-mono); font-size: 0.8125rem; line-height: 1.6; color: var(--folio-text); overflow-wrap: anywhere; }
    .step__refs { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .step__ref { inline-size: 96px; border-radius: var(--folio-radius-1); }
    .step__out { border-radius: var(--folio-radius-media, var(--folio-radius-2)); max-inline-size: 35rem; }
    .step__private { display: inline-flex; align-items: center; gap: 8px; font-size: 0.875rem; color: var(--folio-text-faint); }
    .step__private folio-icon { inline-size: 14px; block-size: 14px; flex: none; }
    .step__notes { font-size: var(--folio-step--1); line-height: 1.6; color: var(--folio-text-muted); }
  `
})
export class FacetProvenance {
  readonly facet = input.required<ProvenanceFacet>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  readonly steps = computed(() => [...this.facet().steps].sort((a, b) => a.order - b.order));
  kind(k: string): string { return label(STEP_KIND, k); }
  /** "Midjourney 7, 38 iterations, seed 41123" - a step done by hand names no model. */
  modelLine(s: ProvenanceFacet['steps'][number]): string {
    const model = realModel(s.model) ? [s.model, s.modelVersion].filter(Boolean).join(' ') : '';
    const parts = [model];
    if (s.iterations) parts.push(copy(s.iterations === 1 ? '{n} iteration' : '{n} iterations', undefined, { n: s.iterations }));
    if (s.isPublic && s.seed != null) parts.push(`seed ${s.seed}`);
    return parts.filter(Boolean).join(', ');
  }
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
 * picking the panel. With `strip` the case study's facts strip has said the role, the team, the
 * stack and the links, and its "On this page" list carries the stages - the storyboard, the
 * gallery, the generation steps - so the rail draws what is left, and a facet with nothing left
 * draws nothing. Without it (any other page that wants a piece's facts) every line is here.
 */
@Component({
  selector: 'folio-facet-panel',
  imports: [FacetCode, FacetGame, FacetFilm, FacetDesign, RouterLink, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @for (f of shown(); track f.type) {
      <section class="facet" [attr.aria-labelledby]="'facet-' + kind(f)">
        <h2 class="facet__title" [id]="'facet-' + kind(f)">{{ name(f) }}</h2>
        @switch (kind(f)) {
          @case ('Code') { @if (f.code; as c) { <folio-facet-code [facet]="c" [strip]="strip()" /> } }
          @case ('Game') { @if (f.game; as g) { <folio-facet-game [facet]="g" [media]="media()" [playable]="playable()" [strip]="strip()" /> } }
          @case ('Film') { @if (f.film; as m) { <folio-facet-film [facet]="m" [media]="media()" [strip]="strip()" /> } }
          @case ('Design') { @if (f.design; as d) { <folio-facet-design [facet]="d" [strip]="strip()" /> } }
          @case ('Sequence') {
            @if (f.sequence; as s) {
              <p><a [routerLink]="[]" fragment="storyboard" queryParamsHandling="preserve">{{ '{n} panels' | t: { n: s.panelCount ?? s.panels.length } }}</a>, {{ s.aspect.width }}:{{ s.aspect.height }}@if (s.frameRate) {, {{ s.frameRate }} fps}</p>
            }
          }
          @case ('Gallery') {
            @if (f.gallery; as g) {
              @if (shownCount(g); as n) { <p><a [routerLink]="[]" fragment="gallery" queryParamsHandling="preserve">{{ n }} {{ n === 1 ? ('picture' | t) : ('pictures' | t) }}</a></p> }
            }
          }
          @case ('Provenance') {
            @if (f.provenance; as p) { <p><a [routerLink]="[]" fragment="provenance" queryParamsHandling="preserve">{{ '{n} steps' | t: { n: p.steps.length } }}</a>{{ ', from {model}' | t: { model: firstModel(p) } }}</p> }
          }
        }
      </section>
    }
  `,
  styles: `
    /* The rail's parts as the sheet's .rail section: 20 apart, a hairline over each after the
       first, the name at 14 in the ink, the notes at 14.5 muted. */
    :host { display: grid; gap: 20px; align-content: start; }
    .facet { display: grid; gap: 8px; padding-block-start: 16px; border-block-start: 1px solid var(--folio-border); }
    .facet:first-child { padding-block-start: 0; border-block-start: 0; }
    .facet__title { display: flex; align-items: center; gap: 8px; margin: 0; font-size: 0.875rem; font-weight: 600; line-height: 1.4; color: var(--folio-text-title); }
    .facet p { margin: 0; font-size: 0.90625rem; color: var(--folio-text-muted); }
    .facet a { color: var(--folio-accent); font-weight: 600; text-decoration: none; min-block-size: 32px; display: inline-flex; align-items: center; transition: color var(--folio-duration-small) var(--folio-ease); }
    .facet a:hover { color: var(--folio-text-title); }
    .facet a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
  `
})
export class FacetPanel {
  readonly item = input.required<WorkItem>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  readonly playable = input<Playable | null>(null);
  /** The facts strip and the page's own list of stages carry part of what the rail would say. */
  readonly strip = input(false);

  /** The facets with something left to say here. */
  readonly shown = computed(() => this.item().facets.filter(f => this.hasRail(f)));

  kind(f: Facet): string { return facetKind(f.type); }
  name(f: Facet): string { return facetKind(f.type) === 'Code' ? copy('Software') : label(FACET, facetKind(f.type)); }
  /** The pictures the gallery will actually draw: the ones whose media the read resolved. */
  shownCount(g: GalleryFacet): number { return g.items.filter(i => this.media().has(i.mediaId)).length; }
  firstModel(p: ProvenanceFacet): string { return firstModel(p); }

  private hasRail(f: Facet): boolean {
    if (!this.strip()) return true;
    switch (facetKind(f.type)) {
      case 'Code': return !!f.code?.stats && (!!repoLine(f.code.stats) || !!f.code.stats.lastCommit);
      case 'Sequence': case 'Gallery': case 'Provenance': case 'Boards': return false;
      case 'Design': return !!f.design && (!!f.design.disciplineId || !!f.design.client || !!f.design.deliverables?.length);
      default: return true;
    }
  }
}

/** "Midjourney and Runway": the first two models a provenance names. */
export function firstModel(p: ProvenanceFacet): string {
  return [...new Set(p.steps.map(s => s.model).filter(realModel))].slice(0, 2).join(' and ') || 'its tools';
}

/** A model a step was made with - not the "none" a step done by hand records. */
function realModel(m: string | null | undefined): boolean {
  const t = (m ?? '').trim().toLowerCase();
  return !!t && t !== 'none' && t !== 'n/a' && t !== '-';
}
