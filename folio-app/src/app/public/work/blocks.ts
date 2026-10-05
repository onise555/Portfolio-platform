import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, PLATFORM_ID, afterNextRender, computed, inject, input, signal
} from '@angular/core';
import { Block, LayoutSpec, MediaRef } from '../../core/api/models';
import { markdownToHtml } from '../../core/markdown';
import { SiteStore } from '../../core/site/site';
import { CompositionStyles } from '../composition/composition';
import { FolioMotion } from '../composition/motion';
import { Media } from '../media/media';

/**
 * The eight block kinds, each drawn as itself, and the host that lays them out.
 *
 * Shared by the case study and the owner's pages: a page's blocks are the same contract, so a
 * "Uses" page with a metrics block and a decision reads exactly as a case study would.
 */

/** "code" and "Code" are the same kind; the switch spells it capitalised. */
export function blockKind(type: string | null | undefined): string {
  return type ? type.charAt(0).toUpperCase() + type.slice(1) : '';
}

// --- prose ------------------------------------------------------------------------------------

@Component({
  selector: 'folio-block-text',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="prose" [innerHTML]="html()"></div>`,
  styles: `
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
  `
})
export class BlockText {
  readonly block = input.required<Block>();
  readonly html = computed(() => markdownToHtml(this.block().markdown));
}

// --- a picture or a film ----------------------------------------------------------------------

@Component({
  selector: 'folio-block-media',
  imports: [Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (ref(); as m) {
      <figure class="media" [class.media--wide]="block().mediaLayout === 'Wide'" [class.media--bleed]="block().mediaLayout === 'FullBleed'">
        <folio-media [ref]="m" sizes="(min-width: 1200px) 1200px, 100vw" />
        @if (block().caption) { <figcaption>{{ block().caption }}</figcaption> }
      </figure>
    }
  `,
  styles: `
    .media { margin: 0; }
    .media folio-media { border-radius: var(--folio-radius-2); }
    .media--bleed folio-media { border-radius: 0; }
    figcaption { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class BlockMedia {
  readonly block = input.required<Block>();
  readonly media = input.required<ReadonlyMap<string, MediaRef>>();
  readonly ref = computed(() => (this.block().mediaId ? this.media().get(this.block().mediaId!) ?? null : null));
}

// --- code -------------------------------------------------------------------------------------

/**
 * Code with its language and a copy button, the lines inside `highlightRange` marked. With
 * `scrollReveal` the lines come in one after another as the block scrolls into view - and are
 * simply there for a reader who asked for less motion, or before script runs.
 */
@Component({
  selector: 'folio-block-code',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <figure class="code" [class.code--reveal]="block().scrollReveal" [class.code--shown]="shown()">
      <figcaption class="code__bar">
        <span>{{ block().language || 'code' }}</span>
        <button type="button" class="folio-button folio-button--small code__copy" (click)="copy()">{{ copied() ? 'Copied' : 'Copy' }}</button>
      </figcaption>
      <pre><code>@for (line of lines(); track $index; let i = $index) {<span class="code__line" [class.code__line--hit]="line.hit" [style.--i]="i">{{ line.text }}</span>
}</code></pre>
      @if (block().caption) { <p class="code__caption">{{ block().caption }}</p> }
    </figure>
  `,
  styles: `
    .code { margin: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: hidden; background: var(--folio-surface); }
    .code__bar { display: flex; justify-content: space-between; align-items: center; margin: 0; padding: var(--folio-space-2) var(--folio-space-3); border-block-end: 1px solid var(--folio-border); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .code__copy { min-block-size: 28px; }
    pre { margin: 0; padding: var(--folio-space-3) 0; overflow: auto; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); line-height: 1.6; }
    .code__line { display: block; padding-inline: var(--folio-space-3); min-block-size: 1.6em; white-space: pre; }
    .code__line--hit { background: color-mix(in oklab, var(--folio-accent) 10%, transparent); box-shadow: inset 2px 0 0 var(--folio-accent); }
    .code__caption { margin: 0; padding: var(--folio-space-2) var(--folio-space-3); border-block-start: 1px solid var(--folio-border); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    /* Hidden only once script has said it will reveal them; a page without script shows every line. */
    .code--reveal.code--armed .code__line { opacity: 0.12; transition: opacity var(--folio-duration-large) var(--folio-ease) calc(var(--i) * 30ms); }
    .code--reveal.code--armed.code--shown .code__line { opacity: 1; }
  `,
  host: { '[class.code--armed]': 'armed()' }
})
export class BlockCode {
  readonly block = input.required<Block>();
  readonly copied = signal(false);
  readonly armed = signal(false);
  readonly shown = signal(false);

  private readonly el = inject(ElementRef<HTMLElement>);

  /** The code as lines, the ones inside `highlightRange` ("3-5", "7") marked. */
  readonly lines = computed(() => {
    const b = this.block();
    const hits = new Set<number>();
    for (const part of (b.highlightRange ?? '').split(',')) {
      const m = /^\s*(\d+)(?:\s*-\s*(\d+))?\s*$/.exec(part);
      if (!m) continue;
      const from = Number(m[1]);
      const to = m[2] ? Number(m[2]) : from;
      for (let n = from; n <= to; n++) hits.add(n);
    }
    return (b.code ?? '').replace(/\r\n?/g, '\n').split('\n').map((text, i) => ({ text, hit: hits.has(i + 1) }));
  });

  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      if (!this.block().scrollReveal || typeof IntersectionObserver === 'undefined') return;
      if (globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;
      const host = this.el.nativeElement as HTMLElement;
      host.querySelector('.code')?.classList.add('code--armed');
      this.armed.set(true);
      const io = new IntersectionObserver(entries => {
        if (entries.some(e => e.isIntersecting)) { this.shown.set(true); io.disconnect(); }
      }, { threshold: 0.2 });
      io.observe(host);
      destroy.onDestroy(() => io.disconnect());
    });
  }

  copy(): void {
    const code = this.block().code;
    if (!code) return;
    (globalThis.navigator as Navigator | undefined)?.clipboard?.writeText(code).then(() => {
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 1500);
    });
  }
}

// --- a diagram --------------------------------------------------------------------------------

/**
 * A diagram as its source, or as steps. `interactive` decides whether the reader walks the steps
 * one at a time - numbered buttons, the current step beneath - or reads them all in order.
 */
@Component({
  selector: 'folio-block-diagram',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    <figure class="diagram">
      @if (b.steps?.length) {
        @if (b.interactive) {
          <div class="diagram__steps" role="group" aria-label="Diagram steps">
            @for (s of b.steps; track $index; let i = $index) {
              <button type="button" class="diagram__step" [class.diagram__step--on]="step() === i" [attr.aria-pressed]="step() === i" (click)="step.set(i)">{{ i + 1 }}</button>
            }
          </div>
          <pre class="diagram__source" aria-live="polite">{{ b.steps![step()] }}</pre>
        } @else {
          <ol class="diagram__all">
            @for (s of b.steps; track $index) { <li><pre class="diagram__source">{{ s }}</pre></li> }
          </ol>
        }
      } @else if (b.diagramSource) {
        <pre class="diagram__source">{{ b.diagramSource }}</pre>
      }
      @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
    </figure>
  `,
  styles: `
    .diagram { margin: 0; }
    .diagram__steps { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); margin-block-end: var(--folio-space-3); }
    .diagram__step { font: inherit; inline-size: 44px; block-size: 44px; border-radius: 50%; border: 1px solid var(--folio-border); background: none; color: var(--folio-text); cursor: pointer; }
    .diagram__step:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .diagram__step--on { background: var(--folio-text); color: var(--folio-bg); border-color: var(--folio-text); }
    .diagram__all { margin: 0; padding-inline-start: 1.4em; display: grid; gap: var(--folio-space-3); }
    .diagram__source { margin: 0; padding: var(--folio-space-3); background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: auto; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; }
    figcaption { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class BlockDiagram {
  readonly block = input.required<Block>();
  readonly step = signal(0);
}

// --- before and after -------------------------------------------------------------------------

@Component({
  selector: 'folio-block-compare',
  imports: [Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    @if (before(); as before) {
      @if (after(); as after) {
        <figure class="compare">
          @if (b.comparisonMode === 'SideBySide') {
            <div class="compare__pair">
              <folio-media [ref]="before" sizes="50vw" /><folio-media [ref]="after" sizes="50vw" />
            </div>
            <div class="compare__labels"><span>Before</span><span>After</span></div>
          } @else if (b.comparisonMode === 'Toggle') {
            <div class="compare__stage"><folio-media [ref]="toggled() ? after : before" sizes="100vw" /></div>
            <button type="button" class="folio-button folio-button--small compare__toggle" (click)="toggled.set(!toggled())">{{ toggled() ? 'Show before' : 'Show after' }}</button>
          } @else {
            <div class="compare__stage" [style.--cut]="cut()">
              <folio-media class="compare__after" [ref]="after" sizes="100vw" />
              <folio-media class="compare__before" [ref]="before" sizes="100vw" />
              <span class="compare__divider" aria-hidden="true"></span>
              <input class="compare__range" type="range" min="0" max="100" [value]="cut()" (input)="setCut($event)" aria-label="Before and after" />
            </div>
            <div class="compare__labels"><span>Before</span><span>After</span></div>
          }
          @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
        </figure>
      }
    }
  `,
  styles: `
    .compare { margin: 0; }
    .compare__stage { position: relative; --cut: 50; border-radius: var(--folio-radius-2); overflow: hidden; }
    .compare__before { position: absolute; inset: 0; clip-path: inset(0 calc(100% - var(--cut) * 1%) 0 0); }
    .compare__divider { position: absolute; inset-block: 0; inset-inline-start: calc(var(--cut) * 1%); inline-size: 2px; background: var(--folio-bg); box-shadow: 0 0 0 1px rgb(0 0 0 / 0.2); translate: -1px 0; pointer-events: none; }
    .compare__range { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; margin: 0; opacity: 0; cursor: ew-resize; }
    .compare__pair { display: grid; grid-template-columns: 1fr 1fr; gap: var(--folio-space-2); }
    .compare__pair folio-media { border-radius: var(--folio-radius-2); }
    .compare__labels { display: flex; justify-content: space-between; margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .compare__toggle { margin-block-start: var(--folio-space-2); }
    figcaption { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class BlockCompare {
  readonly block = input.required<Block>();
  readonly media = input.required<ReadonlyMap<string, MediaRef>>();
  readonly toggled = signal(false);
  readonly cut = signal(50);
  readonly before = computed(() => (this.block().beforeMediaId ? this.media().get(this.block().beforeMediaId!) ?? null : null));
  readonly after = computed(() => (this.block().afterMediaId ? this.media().get(this.block().afterMediaId!) ?? null : null));
  setCut(e: Event): void { this.cut.set(Number((e.target as HTMLInputElement).value)); }
}

// --- a decision -------------------------------------------------------------------------------

@Component({
  selector: 'folio-block-decision',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    <aside class="decision">
      <p class="decision__label">Decision</p>
      @if (b.title) { <h3 class="decision__title">{{ b.title }}</h3> }
      @if (b.context) { <p class="decision__context">{{ b.context }}</p> }
      @if (b.choice) { <p class="decision__choice">{{ b.choice }}</p> }
      @if (b.tradeoff) { <p class="decision__cost"><span>The cost</span> {{ b.tradeoff }}</p> }
    </aside>
  `,
  styles: `
    .decision { padding: var(--folio-space-4); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); display: grid; gap: var(--folio-space-2); }
    .decision__label { margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .decision__title { font-size: var(--folio-step-1); }
    .decision__context { margin: 0; color: var(--folio-text-muted); }
    .decision__choice { margin: 0; font-weight: 500; }
    .decision__cost { margin: 0; color: var(--folio-text-muted); }
    .decision__cost span { color: var(--folio-text); font-weight: 500; margin-inline-end: 0.4em; }
  `
})
export class BlockDecision {
  readonly block = input.required<Block>();
}

// --- numbers ----------------------------------------------------------------------------------

@Component({
  selector: 'folio-block-metrics',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dl class="metrics">
      @for (m of block().metrics ?? []; track m.label) {
        <div class="metric">
          <dd>{{ m.value }}@if (m.unit) { <small>{{ m.unit }}</small> }</dd>
          <dt>{{ m.label }}</dt>
        </div>
      }
    </dl>
  `,
  styles: `
    .metrics { display: grid; grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr)); gap: var(--folio-space-4); margin: 0; padding-block: var(--folio-space-3); border-block: 1px solid var(--folio-border); }
    .metric { display: flex; flex-direction: column-reverse; }
    .metric dd { margin: 0; font-family: var(--folio-font-display); font-weight: 600; font-size: var(--folio-step-3); font-variant-numeric: tabular-nums; line-height: 1; }
    .metric dd small { font-size: 0.5em; font-weight: 500; color: var(--folio-text-muted); margin-inline-start: 0.2em; }
    .metric dt { margin-block-start: var(--folio-space-1); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class BlockMetrics {
  readonly block = input.required<Block>();
}

// --- an embed ---------------------------------------------------------------------------------

/** Nothing third-party loads until the reader asks: a poster with the provider's name, then the player. */
@Component({
  selector: 'folio-block-embed',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    @if (b.url) {
      <figure class="embed">
        @if (playing() && player(); as src) {
          <iframe [src]="src" title="Embedded player" allow="autoplay; fullscreen; picture-in-picture" allowfullscreen loading="lazy"></iframe>
        } @else {
          <div class="embed__poster">
            <p>{{ provider() }}</p>
            @if (player()) { <button type="button" class="embed__play" (click)="playing.set(true)">Play here</button> }
            <a [href]="b.url" rel="noopener">Open on {{ provider() }}</a>
          </div>
        }
        @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
      </figure>
    }
  `,
  styles: `
    .embed { margin: 0; }
    iframe { inline-size: 100%; aspect-ratio: 16 / 9; border: 0; border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .embed__poster { display: grid; place-content: center; gap: var(--folio-space-2); aspect-ratio: 16 / 9; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); text-align: center; }
    .embed__poster p { margin: 0; color: var(--folio-text-muted); }
    .embed__play { font: inherit; font-weight: 500; min-block-size: 44px; background: var(--folio-text); color: var(--folio-bg); border: 0; border-radius: 999px; padding: 0.5em 1.4em; cursor: pointer; }
    figcaption { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class BlockEmbed {
  readonly block = input.required<Block>();
  readonly playing = signal(false);

  /** YouTube and Vimeo addresses as their players; anything else stays a link. */
  readonly player = computed(() => {
    const url = this.block().url ?? '';
    const yt = /(?:youtube\.com\/watch\?v=|youtu\.be\/)([\w-]{6,})/.exec(url);
    if (yt) return `https://www.youtube-nocookie.com/embed/${yt[1]}?autoplay=1`;
    const vimeo = /vimeo\.com\/(\d+)/.exec(url);
    if (vimeo) return `https://player.vimeo.com/video/${vimeo[1]}?autoplay=1`;
    return null;
  });

  readonly provider = computed(() => {
    if (this.block().embedProvider) return this.block().embedProvider!;
    try { return new URL(this.block().url ?? '').hostname.replace(/^www\./, ''); } catch { return 'the source'; }
  });
}

// --- the host ---------------------------------------------------------------------------------

/**
 * The blocks in order, each in a slot that carries its `BlockStyle`: the variant (wide, inset,
 * split left or right), full bleed, the emphasis, the overrides as a scoped style, the motion
 * played on it, and the lens - a block the owner wrote for engineers is not drawn for a
 * recruiter. The id is the slot's anchor, so a throughline's evidence can link to the block it
 * means. A piece's `customLayout` lays the slots out instead of the reading column.
 */
@Component({
  selector: 'folio-block-host',
  imports: [BlockText, BlockMedia, BlockCode, BlockDiagram, BlockCompare, BlockDecision, BlockMetrics, BlockEmbed, FolioMotion],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class]': 'layoutClass()' },
  template: `
    <div class="blocks spec-items" [class.blocks--composed]="!!layout()">
      @for (b of shown(); track b.id ?? $index) {
        <div class="slot"
             [id]="b.id ? 'block-' + b.id : null"
             [class]="slotClass(b)"
             [attr.data-emphasis]="b.style?.emphasis !== 'Normal' ? b.style?.emphasis : null"
             [folioMotion]="b.style?.motion">
          @switch (kind(b)) {
            @case ('RichText') { <folio-block-text [block]="b" /> }
            @case ('Media') { <folio-block-media [block]="b" [media]="media()" /> }
            @case ('Code') { <folio-block-code [block]="b" /> }
            @case ('Diagram') { <folio-block-diagram [block]="b" /> }
            @case ('Comparison') { <folio-block-compare [block]="b" [media]="media()" /> }
            @case ('Decision') { <folio-block-decision [block]="b" /> }
            @case ('Metrics') { <folio-block-metrics [block]="b" /> }
            @case ('Embed') { <folio-block-embed [block]="b" /> }
          }
        </div>
      } @empty {
        <p class="blocks__empty">{{ empty() }}</p>
      }
    </div>
  `,
  styles: `
    :host { display: block; min-inline-size: 0; }
    .blocks { display: grid; gap: var(--folio-space-4); }
    .slot { min-inline-size: 0; max-inline-size: var(--folio-measure); }
    .slot--Wide, .slot--kind-Code, .slot--kind-Diagram, .slot--kind-Comparison, .slot--kind-Metrics, .slot--kind-Embed { max-inline-size: none; }
    .slot--Inset { max-inline-size: calc(var(--folio-measure) - 6ch); margin-inline: auto; }
    .slot--SplitLeft, .slot--SplitRight { max-inline-size: none; }
    @media (min-width: 768px) {
      .slot--SplitLeft { inline-size: 60%; justify-self: start; }
      .slot--SplitRight { inline-size: 60%; justify-self: end; }
    }
    /* Full bleed runs to the page's edges on a phone and to the column's on a desktop. */
    .slot--bleed { max-inline-size: none; margin-inline: calc(-1 * var(--folio-space-4)); }
    @media (min-width: 1024px) { .slot--bleed { margin-inline: 0; } }
    .slot--kind-RichText + .slot--kind-RichText { margin-block-start: calc(-1 * var(--folio-space-2)); }
    .blocks--composed .slot { max-inline-size: none; }
    .blocks__empty { color: var(--folio-text-muted); }
  `
})
export class BlockHost {
  private readonly site = inject(SiteStore);
  private readonly styles = inject(CompositionStyles);

  readonly blocks = input.required<readonly Block[]>();
  readonly media = input.required<ReadonlyMap<string, MediaRef>>();
  /** A piece's own layout for its blocks; null is the reading column. */
  readonly layout = input<LayoutSpec | null | undefined>(null);
  readonly empty = input('Nothing here yet.');

  readonly layoutClass = computed(() => this.styles.classFor({ layout: this.layout() }) ?? '');

  /** The blocks this reader's lens may see, in order. */
  readonly shown = computed(() => {
    const lens = this.site.lens();
    return this.blocks().filter(b => !b.style?.lens?.visibleTo?.length || b.style.lens.visibleTo.includes(lens));
  });

  kind = blockKind;

  slotClass(b: Block): string {
    const s = b.style;
    return [
      'slot',
      `slot--kind-${blockKind(b.type)}`,
      s?.variant && s.variant !== 'Default' ? `slot--${s.variant}` : '',
      b.type === 'Media' && b.mediaLayout === 'Wide' ? 'slot--Wide' : '',
      s?.fullBleed || (blockKind(b.type) === 'Media' && b.mediaLayout === 'FullBleed') ? 'slot--bleed' : '',
      this.styles.classFor({ style: s?.overrides }) ?? ''
    ].filter(Boolean).join(' ');
  }
}

/** Whether this runs where the reader is - for the few things only a browser can do. */
export function inBrowser(): boolean {
  return isPlatformBrowser(inject(PLATFORM_ID));
}
