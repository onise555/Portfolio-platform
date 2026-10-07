import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, inject, input, signal
} from '@angular/core';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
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
      <pre><code>@for (line of lines(); track $index; let i = $index) {<span class="code__line" [class.code__line--hit]="line.hit" [style.--i]="i">{{ line.text }}</span>}</code></pre>
      @if (block().caption) { <p class="code__caption">{{ block().caption }}</p> }
    </figure>
  `,
  styles: `
    .code { margin: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: hidden; background: var(--folio-surface); }
    .code__bar { display: flex; justify-content: space-between; align-items: center; margin: 0; padding: var(--folio-space-2) var(--folio-space-3); border-block-end: 1px solid var(--folio-border); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .code__copy { min-block-size: 44px; min-inline-size: 44px; }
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
 * A diagram's source as a reader can follow it. The source is the mermaid-like text an owner
 * writes - `flowchart LR`, `A[Upload] --> B(Encode)`, `B -->|ready| C` - and drawing it as a graph
 * would need a renderer heavier than the page it sits on. So each edge becomes one line, the
 * boxes by their labels and the arrow as an arrow: "Upload → Encode", "Encode → Store (ready)".
 * A line that is not an edge - a note, a heading, plain prose - stays as written; the direction
 * and style keywords that only a renderer needs are left out.
 */
export function diagramLines(source: string): string[] {
  const names = new Map<string, string>();
  const node = (raw: string): string => {
    const m = /^\s*([\w.-]+)\s*(?:\[\[?([^\]]*)\]?\]|\(\(?([^)]*)\)?\)|\{([^}]*)\}|>([^\]]*)\])?\s*$/.exec(raw);
    if (!m) return raw.trim();
    const label = (m[2] ?? m[3] ?? m[4] ?? m[5])?.trim().replace(/^"|"$/g, '');
    if (label) names.set(m[1], label);
    return names.get(m[1]) ?? m[1];
  };
  const out: string[] = [];
  for (const raw of source.replace(/\r\n?/g, '\n').split('\n')) {
    const line = raw.trim();
    if (!line || line.startsWith('%%')) continue;
    if (/^(flowchart|graph|sequenceDiagram|classDiagram|stateDiagram(-v2)?|erDiagram)\b/i.test(line)) continue;
    if (/^(style|classDef|class|linkStyle|click|direction|end)\b/i.test(line)) continue;
    const sub = /^subgraph\s+(.+)$/i.exec(line);
    if (sub) { out.push(`${sub[1].replace(/^\w+\s*\[(.*)\]$/, '$1').trim()}:`); continue; }
    const parts = line.split(/\s*(?:-->>|->>|-\.+->|={2,}>|-{2,}>|-{2,})\s*/);
    if (parts.length < 2) { out.push(line); continue; }
    const labels: string[] = [];
    const nodes = parts.map(p => {
      const withLabel = /^\|([^|]*)\|\s*(.*)$/.exec(p);
      if (withLabel) { labels.push(withLabel[1].trim()); return node(withLabel[2]); }
      const colon = /^(.*?):\s*(.+)$/.exec(p);
      if (colon && !/[[({]/.test(p)) { labels.push(colon[2].trim()); return node(colon[1]); }
      return node(p);
    });
    out.push(nodes.join(' → ') + (labels.length ? ` (${labels.join(', ')})` : ''));
  }
  return out;
}

/**
 * A diagram as steps or as its source. `interactive` decides whether the reader walks the steps
 * one at a time - numbered buttons, the current step beneath - or reads them all in order. A
 * source is drawn as its edges, one arrow to a line (`diagramLines`), and the source as written
 * folds away beneath for whoever wants it.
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
              <button type="button" class="diagram__step" [class.diagram__step--on]="step() === i" [attr.aria-pressed]="step() === i" [attr.aria-label]="'Step ' + (i + 1) + ' of ' + b.steps!.length" (click)="step.set(i)">{{ i + 1 }}</button>
            }
          </div>
          <pre class="diagram__source" aria-live="polite">{{ b.steps![step()] }}</pre>
        } @else {
          <ol class="diagram__all">
            @for (s of b.steps; track $index) { <li><pre class="diagram__source">{{ s }}</pre></li> }
          </ol>
        }
      } @else if (b.diagramSource) {
        @if (lines().length) {
          <ol class="diagram__flow">
            @for (l of lines(); track $index) { <li>{{ l }}</li> }
          </ol>
          <details class="diagram__raw">
            <summary>The diagram's source</summary>
            <pre class="diagram__source">{{ b.diagramSource }}</pre>
          </details>
        } @else {
          <pre class="diagram__source">{{ b.diagramSource }}</pre>
        }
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
    /* The edges as a list of arrows on the code panel's surface, one to a line, read top to bottom. */
    .diagram__flow {
      margin: 0;
      padding: var(--folio-space-3) var(--folio-space-3) var(--folio-space-3) calc(var(--folio-space-3) + 1.6em);
      display: grid;
      gap: var(--folio-space-2);
      background: var(--folio-surface);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      font-family: var(--folio-font-mono);
      font-size: var(--folio-step--1);
      line-height: 1.5;
    }
    .diagram__flow li::marker { color: var(--folio-text-muted); }
    .diagram__raw { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); }
    .diagram__raw summary { cursor: pointer; color: var(--folio-text-muted); min-block-size: 44px; display: flex; align-items: center; }
    .diagram__raw summary:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    figcaption { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class BlockDiagram {
  readonly block = input.required<Block>();
  readonly step = signal(0);
  readonly lines = computed(() => diagramLines(this.block().diagramSource ?? ''));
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
              <input class="compare__range" type="range" min="0" max="100" [value]="cut()" (input)="setCut($event)"
                     aria-label="Before and after" [attr.aria-valuetext]="valueText()" />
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
    /* The range itself is invisible - the divider is its thumb - so its focus is drawn on the stage
       and the divider thickens: a keyboard reader sees where the arrows will move it. */
    .compare__stage:has(.compare__range:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 3px; }
    .compare__stage:has(.compare__range:focus-visible) .compare__divider { inline-size: 4px; translate: -2px 0; background: var(--folio-accent); }
    .compare__pair { display: grid; grid-template-columns: 1fr 1fr; gap: var(--folio-space-2); }
    .compare__pair folio-media { border-radius: var(--folio-radius-2); }
    .compare__labels { display: flex; justify-content: space-between; margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .compare__toggle { margin-block-start: var(--folio-space-2); min-block-size: 44px; }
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

  /** What a screen reader says as it moves: how much of each picture shows. */
  readonly valueText = computed(() => {
    const c = this.cut();
    if (c <= 0) return 'All after';
    if (c >= 100) return 'All before';
    return `${c}% before, ${100 - c}% after`;
  });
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
          <dt>{{ m.label }}</dt>
          <dd>{{ m.value }}@if (m.unit) { <small>{{ m.unit }}</small> }</dd>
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

/** A video the page may play in place: which service, and the id that names it there. */
export interface PlayableVideo { service: 'YouTube' | 'Vimeo'; id: string }

/**
 * The one door to an iframe on this site. The address is parsed, not pattern-matched: https
 * only, the host one of YouTube's or Vimeo's own exactly, and the id only the characters such an
 * id has - so "youtube.com.evil.test/watch?v=…" and "javascript:" are links, never players. What
 * passes is rebuilt from the id alone on the provider's player host; nothing the owner typed
 * reaches the iframe beyond those characters.
 */
export function playableVideo(url: string | null | undefined): PlayableVideo | null {
  let u: URL;
  try { u = new URL(url ?? ''); } catch { return null; }
  if (u.protocol !== 'https:') return null;
  const host = u.hostname.toLowerCase();
  const path = u.pathname.split('/').filter(Boolean);
  const ytId = (v: string | null | undefined) => (v && /^[\w-]{11}$/.test(v) ? v : null);
  if (['youtube.com', 'www.youtube.com', 'm.youtube.com', 'youtube-nocookie.com', 'www.youtube-nocookie.com'].includes(host)) {
    const id = path[0] === 'watch' ? ytId(u.searchParams.get('v'))
      : ['embed', 'shorts', 'live', 'v'].includes(path[0]) ? ytId(path[1]) : null;
    return id ? { service: 'YouTube', id } : null;
  }
  if (host === 'youtu.be') {
    const id = ytId(path[0]);
    return id ? { service: 'YouTube', id } : null;
  }
  if (host === 'vimeo.com' || host === 'www.vimeo.com' || host === 'player.vimeo.com') {
    const id = path.find(p => /^\d{1,12}$/.test(p));
    return id ? { service: 'Vimeo', id } : null;
  }
  return null;
}

/**
 * Nothing third-party plays until the reader asks: a poster - the owner's own picture when the
 * block names one, else the provider's still for the video - with the provider's name, then the
 * player. Only a YouTube or Vimeo address that `playableVideo` accepts becomes an iframe, and only
 * then is it marked trusted; anything else stays a plain link out.
 */
@Component({
  selector: 'folio-block-embed',
  imports: [Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    @if (b.url) {
      <figure class="embed">
        @if (playing() && player(); as src) {
          <iframe [src]="src" [title]="title()" allow="autoplay; fullscreen; picture-in-picture; encrypted-media" allowfullscreen
                  referrerpolicy="strict-origin-when-cross-origin"></iframe>
        } @else {
          <div class="embed__poster">
            @if (poster(); as p) {
              <folio-media class="embed__still" [ref]="p" sizes="(min-width: 1200px) 1200px, 100vw" />
            } @else if (still(); as s) {
              <img class="embed__still" [src]="s" alt="" loading="lazy" decoding="async" referrerpolicy="no-referrer" />
            }
            <div class="embed__over">
              <p>{{ provider() }}</p>
              @if (player()) {
                <button type="button" class="embed__play" (click)="playing.set(true)" [attr.aria-label]="'Play ' + title() + ' here'">Play here</button>
              }
              <a [href]="b.url" rel="noopener">Open on {{ provider() }}</a>
            </div>
          </div>
        }
        @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
      </figure>
    }
  `,
  styles: `
    .embed { margin: 0; }
    iframe { display: block; inline-size: 100%; aspect-ratio: 16 / 9; border: 0; border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .embed__poster { position: relative; display: grid; aspect-ratio: 16 / 9; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); overflow: hidden; }
    .embed__still { grid-area: 1 / 1; inline-size: 100%; block-size: 100%; object-fit: cover; }
    .embed__over { grid-area: 1 / 1; display: grid; place-content: center; justify-items: center; gap: var(--folio-space-2); text-align: center; }
    .embed__still + .embed__over { background: linear-gradient(to top, rgb(0 0 0 / 0.6), rgb(0 0 0 / 0.15)); color: #F2EFE9; }
    .embed__still + .embed__over p, .embed__still + .embed__over a { color: inherit; }
    .embed__over p { margin: 0; color: var(--folio-text-muted); }
    .embed__over a { display: inline-flex; align-items: center; min-block-size: 44px; }
    .embed__play { font: inherit; font-weight: 500; min-block-size: 44px; background: var(--folio-text); color: var(--folio-bg); border: 0; border-radius: 999px; padding: 0.5em 1.4em; cursor: pointer; }
    .embed__play:focus-visible, .embed__over a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    figcaption { margin-block-start: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class BlockEmbed {
  private readonly sanitizer = inject(DomSanitizer);

  readonly block = input.required<Block>();
  readonly media = input<ReadonlyMap<string, MediaRef>>(new Map());
  readonly playing = signal(false);

  private readonly video = computed(() => playableVideo(this.block().url));

  /** The player's address, rebuilt from the validated id and only then trusted for the iframe. */
  readonly player = computed<SafeResourceUrl | null>(() => {
    const v = this.video();
    if (!v) return null;
    const src = v.service === 'YouTube'
      ? `https://www.youtube-nocookie.com/embed/${v.id}?autoplay=1`
      : `https://player.vimeo.com/video/${v.id}?autoplay=1`;
    return this.sanitizer.bypassSecurityTrustResourceUrl(src);
  });

  /** The owner's own poster for the block, when it names one. */
  readonly poster = computed(() => {
    const id = this.block().mediaId;
    return id ? this.media().get(id) ?? null : null;
  });

  /** YouTube's still for the video; Vimeo publishes none at a fixed address. */
  readonly still = computed(() => {
    const v = this.video();
    return v?.service === 'YouTube' ? `https://i.ytimg.com/vi/${v.id}/hqdefault.jpg` : null;
  });

  readonly provider = computed(() => {
    if (this.block().embedProvider) return this.block().embedProvider!;
    const v = this.video();
    if (v) return v.service;
    try { return new URL(this.block().url ?? '').hostname.replace(/^www\./, ''); } catch { return 'the source'; }
  });

  /** The frame's name for a screen reader: the caption, else what it is and where from. */
  readonly title = computed(() => this.block().caption?.trim() || this.block().title?.trim() || `Video on ${this.provider()}`);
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
          @switch (kind(b.type)) {
            @case ('RichText') { <folio-block-text [block]="b" /> }
            @case ('Media') { <folio-block-media [block]="b" [media]="media()" /> }
            @case ('Code') { <folio-block-code [block]="b" /> }
            @case ('Diagram') { <folio-block-diagram [block]="b" /> }
            @case ('Comparison') { <folio-block-compare [block]="b" [media]="media()" /> }
            @case ('Decision') { <folio-block-decision [block]="b" /> }
            @case ('Metrics') { <folio-block-metrics [block]="b" /> }
            @case ('Embed') { <folio-block-embed [block]="b" [media]="media()" /> }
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
