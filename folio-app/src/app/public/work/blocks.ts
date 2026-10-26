import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, ViewEncapsulation, afterNextRender, computed, inject, input, signal
} from '@angular/core';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { Icon } from 'design';
import { Block, LayoutSpec, MediaRef } from '../../core/api/models';
import { markdownToHtml } from '../../core/markdown';
import { SiteStore } from '../../core/site/site';
import { CompositionStyles } from '../composition/composition';
import { FolioMotion } from '../composition/motion';
import { Media } from '../media/media';
import { TPipe } from '../copy-pipe';

/**
 * The eight block kinds, each drawn as itself, and the host that lays them out.
 *
 * Shared by the case study and the owner's pages: a page's blocks are the same contract, so a
 * "Uses" page with a metrics block and a decision reads exactly as a case study would.
 *
 * The look is editorial rather than boxed: prose at the measure with a typographic rhythm, a
 * quote set large under a thin rule, pictures at the width the owner gave them with the caption
 * beneath, code on a dark panel, numbers set big. Every colour is a token, every radius the
 * media radius, so a theme from the API re-dresses all of it.
 */

/** "code" and "Code" are the same kind; the switch spells it capitalised. */
export function blockKind(type: string | null | undefined): string {
  return type ? type.charAt(0).toUpperCase() + type.slice(1) : '';
}

/** The code panel's inks, shared by the code block, a fence inside prose and a system's snippet. */
export const CODE_PANEL = `
  --code-bg: var(--folio-text-title);
  --code-ink: var(--folio-bg);
  --code-faint: color-mix(in oklab, var(--folio-bg) 66%, var(--folio-text-title));
  --code-rule: color-mix(in oklab, var(--folio-bg) 14%, var(--folio-text-title));
`;
export const CODE_PANEL_DARK = `
  --code-bg: var(--folio-sunk);
  --code-ink: var(--folio-text);
  --code-faint: var(--folio-text-faint);
  --code-rule: var(--folio-border);
`;

// --- prose ------------------------------------------------------------------------------------

@Component({
  selector: 'folio-block-text',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // The prose arrives as HTML, which emulated encapsulation never marks; the rules are scoped
  // by the element's own name instead.
  encapsulation: ViewEncapsulation.None,
  template: `<div class="prose" [innerHTML]="html()"></div>`,
  styles: `
    folio-block-text { display: block; }
    folio-block-text .prose { font-size: 1.125rem; line-height: 1.65; color: var(--folio-text); }
    @media (max-width: 600px) { folio-block-text .prose { font-size: 1.03125rem; } }
    folio-block-text .prose :is(p, ul, ol) { max-inline-size: 66ch; }
    folio-block-text .prose > :first-child { margin-block-start: 0; }
    folio-block-text .prose > :last-child { margin-block-end: 0; }
    folio-block-text .prose :is(h2, h3, h4) { color: var(--folio-text-title); text-wrap: balance; }
    folio-block-text .prose h2 { font-size: 1.5rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; margin-block: 32px 12px; }
    folio-block-text .prose h3 { font-size: 1.25rem; font-weight: 600; letter-spacing: -0.015em; line-height: 1.3; margin-block: 28px 10px; }
    folio-block-text .prose h4 { font-size: 1.0625rem; font-weight: 600; line-height: 1.4; margin-block: 24px 8px; }
    folio-block-text .prose p { margin-block: 0 16px; text-wrap: pretty; }
    folio-block-text .prose :is(ul, ol) { padding-inline-start: 1.25em; margin-block: 0 var(--folio-space-3); }
    folio-block-text .prose li { margin-block: 0.35em; padding-inline-start: 0.25em; }
    folio-block-text .prose li::marker { color: var(--folio-text-faint); }
    folio-block-text .prose ol li::marker { font-variant-numeric: tabular-nums; }
    folio-block-text .prose strong { font-weight: 600; color: var(--folio-text-title); }
    /* Links in running text read by weight, not colour; hover shifts the colour, never a line. */
    folio-block-text .prose a { font-weight: 600; color: var(--folio-text-title); text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    folio-block-text .prose a:hover { color: var(--folio-accent); }
    folio-block-text .prose a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    /* A quote is a pull quote: large type under a thin rule, the words carrying it. */
    folio-block-text .prose blockquote {
      margin: var(--folio-space-5) 0;
      padding-block-start: var(--folio-space-3);
      border-block-start: 1px solid var(--folio-text-title);
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-2);
      font-weight: 500;
      line-height: 1.35;
      letter-spacing: -0.01em;
      color: var(--folio-text-title);
    }
    folio-block-text .prose blockquote p { margin: 0 0 var(--folio-space-2); max-inline-size: 32ch; text-wrap: balance; }
    folio-block-text .prose blockquote > :last-child { margin-block-end: 0; }
    folio-block-text .prose hr { border: 0; border-block-start: 1px solid var(--folio-border); margin-block: var(--folio-space-5); }
    folio-block-text .prose code { font-family: var(--folio-font-mono); font-size: 0.875em; background: var(--folio-raised); padding: 0.1em 0.35em; border-radius: var(--folio-radius-1); }
    folio-block-text .prose pre {
      ${CODE_PANEL}
      margin: var(--folio-space-4) 0;
      padding: var(--folio-space-3);
      background: var(--code-bg);
      color: var(--code-ink);
      border-radius: var(--folio-radius-media, var(--folio-radius-2));
      overflow: auto;
      font-size: var(--folio-step--1);
      line-height: 1.6;
    }
    :root[data-theme='dark'] folio-block-text .prose pre { ${CODE_PANEL_DARK} border: 1px solid var(--code-rule); }
    folio-block-text .prose pre code { background: none; padding: 0; font-size: inherit; color: inherit; }
  `
})
export class BlockText {
  readonly block = input.required<Block>();
  readonly html = computed(() => markdownToHtml(this.block().markdown));
}

// --- a picture or a film ----------------------------------------------------------------------

/**
 * A picture or a film at the width the block asks for - the reading measure, the body's width
 * (Wide), or to the page's edges (FullBleed, set on the slot) - with its caption beneath at the
 * measure, so a wide picture never makes a line of text too long to read.
 */
@Component({
  selector: 'folio-block-media',
  imports: [Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (ref(); as m) {
      <figure class="media" [class.media--wide]="block().mediaLayout === 'Wide'" [class.media--bleed]="block().mediaLayout === 'FullBleed'">
        <folio-media [ref]="m" [sizes]="sizes()" />
        @if (block().caption) { <figcaption>{{ block().caption }}</figcaption> }
      </figure>
    }
  `,
  styles: `
    :host { display: block; }
    .media { margin: 0; display: grid; gap: var(--folio-space-2); }
    .media folio-media { border-radius: var(--folio-radius-media, var(--folio-radius-2)); }
    .media--bleed folio-media { border-radius: 0; }
    @media (min-width: 1024px) { .media--bleed folio-media { border-radius: var(--folio-radius-media, var(--folio-radius-2)); } }
    figcaption { max-inline-size: var(--folio-measure); font-size: var(--folio-step--1); line-height: 1.5; color: var(--folio-text-faint); text-wrap: pretty; }
    .media--bleed figcaption { padding-inline: var(--folio-gutter, var(--folio-space-3)); }
    @media (min-width: 1024px) { .media--bleed figcaption { padding-inline: 0; } }
  `
})
export class BlockMedia {
  readonly block = input.required<Block>();
  readonly media = input.required<ReadonlyMap<string, MediaRef>>();
  readonly ref = computed(() => (this.block().mediaId ? this.media().get(this.block().mediaId!) ?? null : null));
  /** How wide the slot is: the measure, the body or the page. */
  readonly sizes = computed(() => {
    const l = this.block().mediaLayout;
    if (l === 'FullBleed') return '(min-width: 1200px) 800px, 100vw';
    if (l === 'Wide') return '(min-width: 1200px) 800px, (min-width: 1024px) 66vw, 100vw';
    return '(min-width: 1024px) 680px, 100vw';
  });
}

// --- code -------------------------------------------------------------------------------------

/** A language as its people write it - "csharp" is C# - or the owner's own word for it. */
export function languageName(language: string | null | undefined): string {
  const raw = (language ?? '').trim();
  return LANGUAGE_NAMES[raw.toLowerCase()] ?? raw;
}

/** The languages a code block names, as their people write them. */
export const LANGUAGE_NAMES: Record<string, string> = {
  csharp: 'C#', cs: 'C#', 'c#': 'C#', fsharp: 'F#', ts: 'TypeScript', typescript: 'TypeScript', js: 'JavaScript',
  javascript: 'JavaScript', py: 'Python', python: 'Python', sql: 'SQL', json: 'JSON', html: 'HTML', css: 'CSS',
  scss: 'SCSS', bash: 'Shell', sh: 'Shell', shell: 'Shell', powershell: 'PowerShell', ps1: 'PowerShell', yaml: 'YAML',
  yml: 'YAML', xml: 'XML', go: 'Go', rust: 'Rust', rs: 'Rust', kotlin: 'Kotlin', kt: 'Kotlin', swift: 'Swift',
  java: 'Java', cpp: 'C++', 'c++': 'C++', c: 'C', gdscript: 'GDScript', hlsl: 'HLSL', glsl: 'GLSL',
  shaderlab: 'ShaderLab', lua: 'Lua', md: 'Markdown', markdown: 'Markdown', dockerfile: 'Dockerfile', razor: 'Razor'
};

/**
 * Code with its language and a copy button, the lines inside `highlightRange` marked, on the
 * dark panel - ink on paper by day, a step below the page by night. With `scrollReveal` the
 * lines come in one after another as the block scrolls into view - and are simply there for a
 * reader who asked for less motion, or before script runs.
 */
@Component({
  selector: 'folio-block-code',
  imports: [Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <figure class="code" [class.code--reveal]="block().scrollReveal" [class.code--shown]="shown()">
      <figcaption class="code__bar">
        <span class="code__lang">@if (fileName(); as f) {<span class="code__file">{{ f }}</span> · }{{ languageName() || ('Code' | t) }}</span>
        <button type="button" class="code__copy" (click)="copy()" [attr.aria-label]="copied() ? ('Copied' | t) : ('Copy the code' | t)">
          <folio-icon [name]="copied() ? 'check' : 'copy'" /><span aria-hidden="true">{{ copied() ? ('Copied' | t) : ('Copy' | t) }}</span>
        </button>
        <span class="sr" role="status">{{ copied() ? ('Copied to the clipboard' | t) : '' }}</span>
      </figcaption>
      <pre tabindex="0" [attr.aria-label]="(fileName() ? fileName() + ', ' : '') + (languageName() || ('Code' | t)) + ', ' + lines().length + ' lines'"><code>@for (line of lines(); track $index; let i = $index) {<span class="code__line" [class.code__line--hit]="line.hit" [style.--i]="i">{{ line.text || ' ' }}</span>}</code></pre>
      @if (block().caption && !fileName()) { <p class="code__caption">{{ block().caption }}</p> }
    </figure>
  `,
  styles: `
    :host { display: block; }
    .code {
      ${CODE_PANEL}
      margin: 0;
      border-radius: 12px;
      overflow: hidden;
      background: var(--code-bg);
      color: var(--code-ink);
    }
    :host-context([data-theme='dark']) .code { ${CODE_PANEL_DARK} border: 1px solid var(--code-rule); }
    .code__bar {
      display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 8px 12px;
      margin: 0; padding: 10px 16px;
      border-block-end: 1px solid var(--code-rule);
      font-size: 0.78125rem; letter-spacing: 0.04em; color: var(--code-faint);
    }
    .code__lang { font-family: var(--folio-font-mono); }
    .code__file { color: var(--code-ink); }
    .code__copy {
      position: relative; display: inline-flex; align-items: center; gap: 6px;
      block-size: 28px; padding: 0 10px;
      border: 1px solid color-mix(in oklab, var(--code-ink) 18%, transparent); border-radius: 7px;
      background: none; color: var(--code-ink); font: inherit; font-family: var(--folio-font-text); font-size: 0.78125rem; font-weight: 500; letter-spacing: 0; cursor: pointer;
      transition: background-color var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease);
    }
    .code__copy::after { content: ''; position: absolute; inset: -8px -4px; }
    .code__copy:hover { background: color-mix(in oklab, var(--code-ink) 8%, transparent); border-color: color-mix(in oklab, var(--code-ink) 30%, transparent); }
    .code__copy:active { scale: 0.97; }
    .code__copy:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .code__copy folio-icon { inline-size: 14px; block-size: 14px; }
    pre { margin: 0; padding: 18px 0; overflow: auto; font-family: var(--folio-font-mono); font-size: 0.84375rem; line-height: 1.65; tab-size: 2; }
    pre:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
    code { display: block; min-inline-size: max-content; }
    .code__line { display: block; padding-inline: 20px; white-space: pre; }
    .code__line--hit { background: color-mix(in oklab, var(--code-ink) 9%, transparent); box-shadow: inset 2px 0 0 var(--folio-focus); }
    .code__caption { margin: 0; padding: var(--folio-space-2) var(--folio-space-3); border-block-start: 1px solid var(--code-rule); font-size: var(--folio-step--1); color: var(--code-faint); max-inline-size: none; }
    .sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    /* Hidden only once script has said it will reveal them; a page without script shows every line. */
    .code--reveal.code--armed .code__line { opacity: 0.12; transition: opacity var(--folio-duration-large) var(--folio-ease) calc(var(--i) * 30ms); }
    .code--reveal.code--armed.code--shown .code__line { opacity: 1; }
  `,
  host: { '[class.code--armed]': 'armed()' }
})
export class BlockCode {
  readonly block = input.required<Block>();

  /** The language as its people write it - "csharp" is C# - or the owner's own word for it. */
  readonly languageName = computed(() => languageName(this.block().language));

  /**
   * A caption that is a file's name - "PublishWorkItemHandler.cs" - heads the panel beside the
   * language, as the sheet's bar does; any other caption stays under the code.
   */
  readonly fileName = computed(() => {
    const c = this.block().caption?.trim();
    return c && /^[\w.\/-]+\.[A-Za-z][A-Za-z0-9]{0,7}$/.test(c) ? c : null;
  });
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
    // A trailing newline is the end of the last line, not an empty line after it.
    return (b.code ?? '').replace(/\r\n?/g, '\n').replace(/\n+$/, '').split('\n').map((text, i) => ({ text, hit: hits.has(i + 1) }));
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

/** One edge as its parts, so the boxes can be drawn as boxes and the arrow as an arrow. */
function edgeParts(line: string): { nodes: string[]; note: string | null } | null {
  if (!line.includes(' → ')) return null;
  const m = /^(.*?)(?:\s\(([^()]*)\))?$/.exec(line);
  const body = m?.[1] ?? line;
  return { nodes: body.split(' → '), note: m?.[2] ?? null };
}

/**
 * A diagram as steps or as its source. `interactive` decides whether the reader walks the steps
 * one at a time - numbered buttons, the current step beneath - or reads them all in order. A
 * source is drawn as its edges, one flow to a line, each box a quiet chip and the arrow an
 * arrow (`diagramLines`), and the source as written folds away beneath for whoever wants it.
 */
@Component({
  selector: 'folio-block-diagram',
  imports: [Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    <figure class="diagram">
      @if (b.steps?.length) {
        @if (b.interactive) {
          <div class="diagram__steps" role="group" [attr.aria-label]="'Diagram steps' | t">
            @for (s of b.steps; track $index; let i = $index) {
              <button type="button" class="diagram__step" [class.diagram__step--on]="step() === i" [attr.aria-pressed]="step() === i" [attr.aria-label]="'Step ' + (i + 1) + ' of ' + b.steps!.length" (click)="step.set(i)">{{ i + 1 }}</button>
            }
          </div>
          <p class="diagram__current" aria-live="polite"><span class="diagram__n" aria-hidden="true">{{ step() + 1 }}</span><span>{{ b.steps![step()] }}</span></p>
        } @else {
          <ol class="diagram__all">
            @for (s of b.steps; track $index; let i = $index) {
              <li><span class="diagram__n" aria-hidden="true">{{ i + 1 }}</span><span class="diagram__text">{{ s }}</span></li>
            }
          </ol>
        }
      } @else if (b.diagramSource) {
        @if (lines().length) {
          <ol class="diagram__flow">
            @for (l of lines(); track $index) {
              <li class="flow">
                @if (parts(l); as e) {
                  <span class="sr">{{ l }}</span>
                  <span class="flow__line" aria-hidden="true">
                    @for (n of e.nodes; track $index; let last = $last) {
                      <span class="flow__node">{{ n }}</span>@if (!last) {<folio-icon class="flow__arrow" name="arrow" />}
                    }
                    @if (e.note) { <span class="flow__note">{{ e.note }}</span> }
                  </span>
                } @else {
                  <span class="flow__text">{{ l }}</span>
                }
              </li>
            }
          </ol>
          <details class="diagram__raw">
            <summary><folio-icon name="chevron-right" class="diagram__chev" />{{ "The diagram's source" | t }}</summary>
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
    :host { display: block; }
    .diagram { margin: 0; display: grid; gap: var(--folio-space-3); }
    .sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    .diagram__steps { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .diagram__step {
      font: inherit; font-weight: 500; font-variant-numeric: tabular-nums;
      inline-size: 44px; block-size: 44px; border-radius: var(--folio-radius-2);
      border: 1px solid var(--folio-control); background: var(--folio-surface); color: var(--folio-text); cursor: pointer;
      transition: background var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .diagram__step:hover { border-color: var(--folio-text-title); }
    .diagram__step:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .diagram__step--on, .diagram__step--on:hover { background: var(--folio-text-title); color: var(--folio-bg); border-color: var(--folio-text-title); }
    /* Steps read in order: a numbered node on a rule, the words beside it. */
    .diagram__all { margin: 0; padding: 0; list-style: none; display: grid; gap: 14px; }
    .diagram__all li, .diagram__current { position: relative; display: grid; grid-template-columns: 30px minmax(0, 1fr); gap: 14px; align-items: start; }
    .diagram__current { margin: 0; padding: 14px 16px; border-radius: 10px; background: var(--folio-raised); max-inline-size: none; }
    .diagram__n {
      display: inline-grid; place-items: center; inline-size: 30px; block-size: 30px; border-radius: 50%;
      background: var(--folio-raised);
      font-family: var(--folio-font-mono); font-size: 0.8125rem; font-weight: 500; font-variant-numeric: tabular-nums; color: var(--folio-text-title);
    }
    .diagram__current .diagram__n { background: var(--folio-surface); }
    .diagram__text, .diagram__current > span:last-child { padding-block-start: 3px; font-size: 1.0625rem; line-height: 1.5; white-space: pre-line; color: var(--folio-text); }
    @media (max-width: 600px) { .diagram__text, .diagram__current > span:last-child { font-size: 0.96875rem; } }
    .diagram__source { margin: 0; padding: var(--folio-space-3); background: var(--folio-raised); border-radius: var(--folio-radius-media, var(--folio-radius-2)); overflow: auto; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); line-height: 1.6; white-space: pre-wrap; }

    /* The edges as flows, one to a line, joined by a rule down the left like a route. */
    .diagram__flow { margin: 0; padding: 0; list-style: none; display: grid; }
    .flow { position: relative; padding: var(--folio-space-2) 0 var(--folio-space-2) var(--folio-space-4); }
    .flow::before { content: ''; position: absolute; inset-block: 0; inset-inline-start: 5px; border-inline-start: 1px solid var(--folio-border); }
    .flow:first-child::before { inset-block-start: 50%; }
    .flow:last-child::before { inset-block-end: 50%; }
    .flow:only-child::before { display: none; }
    .flow::after { content: ''; position: absolute; inset-inline-start: 1px; inset-block-start: calc(50% - 5px); inline-size: 9px; block-size: 9px; border-radius: 50%; background: var(--folio-bg); border: 1px solid var(--folio-control); }
    .flow__line { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-1) var(--folio-space-2); }
    .flow__node { display: inline-flex; align-items: center; min-block-size: 32px; padding: 0 var(--folio-space-2); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text-title); }
    .flow__arrow { color: var(--folio-text-faint); font-size: 1rem; }
    .flow__note { font-size: var(--folio-step--1); color: var(--folio-text-faint); }
    .flow__text { font-size: var(--folio-step--1); font-weight: 600; color: var(--folio-text-muted); }

    .diagram__raw { font-size: var(--folio-step--1); }
    .diagram__raw summary { cursor: pointer; color: var(--folio-text-muted); min-block-size: 44px; display: inline-flex; align-items: center; gap: var(--folio-space-2); list-style: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .diagram__raw summary::-webkit-details-marker { display: none; }
    .diagram__raw summary:hover { color: var(--folio-text-title); }
    .diagram__raw summary:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .diagram__chev { transition: rotate var(--folio-duration-small) var(--folio-ease); }
    .diagram__raw[open] .diagram__chev { rotate: 90deg; }
    figcaption { max-inline-size: var(--folio-measure); font-size: var(--folio-step--1); line-height: 1.5; color: var(--folio-text-faint); }
  `
})
export class BlockDiagram {
  readonly block = input.required<Block>();
  readonly step = signal(0);
  readonly lines = computed(() => diagramLines(this.block().diagramSource ?? ''));
  parts = edgeParts;
}

// --- before and after -------------------------------------------------------------------------

/**
 * Before and after, three ways. The slider is a range input laid over the stage - the arrows
 * move it, a screen reader hears how much of each picture shows - and its thumb is the divider
 * with a handle on it, which carries the focus ring so a keyboard reader sees what will move.
 */
@Component({
  selector: 'folio-block-compare',
  imports: [Media, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    @if (before(); as before) {
      @if (after(); as after) {
        <figure class="compare">
          @if (b.comparisonMode === 'SideBySide') {
            <div class="compare__pair">
              <div class="compare__cell"><folio-media [ref]="before" sizes="(min-width: 1024px) 400px, 50vw" /><span class="compare__tag">{{ 'Before' | t }}</span></div>
              <div class="compare__cell"><folio-media [ref]="after" sizes="(min-width: 1024px) 400px, 50vw" /><span class="compare__tag">{{ 'After' | t }}</span></div>
            </div>
          } @else if (b.comparisonMode === 'Toggle') {
            <div class="compare__stage">
              <folio-media [ref]="toggled() ? after : before" sizes="(min-width: 1024px) 800px, 100vw" />
              <span class="compare__tag" aria-live="polite">{{ toggled() ? ('After' | t) : ('Before' | t) }}</span>
            </div>
            <button type="button" class="folio-button folio-button--small compare__toggle" [attr.aria-pressed]="toggled()" (click)="toggled.set(!toggled())">
              <folio-icon name="refresh" />{{ toggled() ? ('Show before' | t) : ('Show after' | t) }}
            </button>
          } @else {
            <div class="compare__stage compare__stage--slide" [style.--cut]="cut()">
              <folio-media class="compare__after" [ref]="after" sizes="(min-width: 1024px) 800px, 100vw" />
              <folio-media class="compare__before" [ref]="before" sizes="(min-width: 1024px) 800px, 100vw" />
              <span class="compare__tag compare__tag--before" aria-hidden="true">{{ 'Before' | t }}</span>
              <span class="compare__tag compare__tag--after" aria-hidden="true">{{ 'After' | t }}</span>
              <span class="compare__divider" aria-hidden="true"><span class="compare__handle"><folio-icon name="chevron-left" /><folio-icon name="chevron-right" /></span></span>
              <input class="compare__range" type="range" min="0" max="100" [value]="cut()" (input)="setCut($event)"
                     [attr.aria-label]="'Before and after' | t" [attr.aria-valuetext]="valueText()" />
            </div>
          }
          @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
        </figure>
      }
    }
  `,
  styles: `
    :host { display: block; }
    .compare { margin: 0; display: grid; gap: var(--folio-space-2); }
    .compare__stage { position: relative; --cut: 50; border-radius: var(--folio-radius-media, var(--folio-radius-2)); overflow: hidden; }
    .compare__before { position: absolute; inset: 0; clip-path: inset(0 calc(100% - var(--cut) * 1%) 0 0); }
    .compare__divider { position: absolute; inset-block: 0; inset-inline-start: calc(var(--cut) * 1%); inline-size: 2px; translate: -1px 0; background: var(--folio-surface); pointer-events: none; }
    .compare__handle folio-icon { inline-size: 14px; block-size: 14px; }
    .compare__handle {
      position: absolute; inset-block-start: 50%; inset-inline-start: 50%; translate: -50% -50%;
      display: inline-flex; align-items: center; justify-content: center;
      inline-size: 44px; block-size: 44px; border-radius: 50%;
      background: var(--folio-surface); color: var(--folio-text-title); border: 1px solid var(--folio-border);
      font-size: 0.875rem;
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .compare__range { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; margin: 0; opacity: 0; cursor: ew-resize; }
    /* The range itself is invisible - the divider is its thumb - so its focus is drawn on the handle. */
    .compare__stage:has(.compare__range:focus-visible) .compare__handle { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .compare__stage:has(.compare__range:hover) .compare__handle,
    .compare__stage:has(.compare__range:focus-visible) .compare__handle { background: var(--folio-text-title); color: var(--folio-bg); border-color: var(--folio-text-title); }
    .compare__pair { display: grid; grid-template-columns: 1fr 1fr; gap: var(--folio-space-2); }
    .compare__cell { position: relative; border-radius: var(--folio-radius-media, var(--folio-radius-2)); overflow: hidden; }
    .compare__tag {
      position: absolute; inset-block-start: var(--folio-space-2); inset-inline-start: var(--folio-space-2);
      padding: 2px var(--folio-space-2); border-radius: var(--folio-radius-1);
      background: var(--folio-panel); backdrop-filter: var(--folio-panel-blur); -webkit-backdrop-filter: var(--folio-panel-blur);
      font-size: 0.8125rem; font-weight: 500; color: var(--folio-text-title); pointer-events: none;
    }
    .compare__tag--after { inset-inline-start: auto; inset-inline-end: var(--folio-space-2); }
    .compare__toggle { justify-self: start; }
    figcaption { max-inline-size: var(--folio-measure); font-size: var(--folio-step--1); line-height: 1.5; color: var(--folio-text-faint); }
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

/**
 * A decision as a card: the question, what made it hard, the option taken - marked, so the eye
 * finds it first - and what it cost.
 */
@Component({
  selector: 'folio-block-decision',
  imports: [TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    <section class="decision" [attr.aria-label]="b.title ? null : 'Decision'" [attr.aria-labelledby]="b.title ? headingId : null">
      <p class="decision__label">{{ 'Decision' | t }}</p>
      @if (b.title) { <h3 class="decision__title" [id]="headingId">{{ b.title }}</h3> }
      @if (b.context) { <p class="decision__context">{{ b.context }}</p> }
      @if (b.choice || b.tradeoff) {
        <div class="decision__r" [class.decision__r--one]="!b.choice || !b.tradeoff">
          @if (b.choice) {
            <div class="decision__choice"><p class="decision__k">{{ 'Chosen' | t }}</p><p class="decision__chosen">{{ b.choice }}</p></div>
          }
          @if (b.tradeoff) {
            <div class="decision__cost"><p class="decision__k">{{ 'The cost' | t }}</p><p>{{ cost(b.tradeoff) }}</p></div>
          }
        </div>
      }
    </section>
  `,
  styles: `
    :host { display: block; }
    .decision {
      display: grid; gap: 12px;
      padding: 24px;
      border: 1px solid var(--folio-border); border-radius: 14px;
      background: var(--folio-surface);
    }
    @media (max-width: 600px) { .decision { padding: 18px; } }
    .decision p { margin: 0; }
    .decision__label { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .decision__title { margin: 0; font-size: 1.3125rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.25; color: var(--folio-text-title); text-wrap: balance; }
    .decision__context { color: var(--folio-text-muted); font-size: 0.9375rem; line-height: 1.6; max-inline-size: 66ch; }
    .decision__r { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; margin-block-start: 6px; }
    .decision__r--one { grid-template-columns: minmax(0, 1fr); }
    @media (max-width: 600px) { .decision__r { grid-template-columns: minmax(0, 1fr); } }
    .decision__choice, .decision__cost { display: grid; gap: 4px; align-content: start; padding: 14px 16px; border-radius: 10px; background: var(--folio-raised); font-size: 0.9375rem; line-height: 1.5; color: var(--folio-text); }
    .decision__k { display: inline-flex; align-items: center; gap: 6px; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); font-weight: 500; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .decision__chosen { color: var(--folio-text-title); }
  `
})
export class BlockDecision {
  private static next = 0;
  private readonly fallbackId = `decision-n${BlockDecision.next++}`;
  readonly block = input.required<Block>();
  /** The heading's id: the block's own when it has one, so the server and the browser agree. */
  get headingId(): string { return this.block().id ? `decision-${this.block().id}` : this.fallbackId; }

  /**
   * The cost as the owner wrote it, without the "Cost:" its label already says - "THE COST / Cost:
   * no long takes" read the word twice - and starting with a capital once the prefix is gone.
   */
  cost(text: string): string {
    const rest = text.replace(/^\s*(?:the\s+)?(?:cost|trade-?offs?)\s*[:—–-]\s*/i, '');
    return rest === text ? text : rest.replace(/^\p{Ll}/u, c => c.toUpperCase());
  }
}

// --- numbers ----------------------------------------------------------------------------------

/** The numbers set big, each with its label beneath - read in a glance, a rule above the row. */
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
    :host { display: block; }
    .metrics { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(8.5rem, 100%), 1fr)); gap: 16px; margin: 0; }
    @media (max-width: 600px) { .metrics { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; } }
    .metric { display: flex; flex-direction: column-reverse; justify-content: flex-end; gap: 6px; padding: 18px 20px; border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-ground); }
    .metric dd {
      margin: 0;
      font-weight: 500; font-size: 2.5rem;
      font-variant-numeric: tabular-nums; line-height: 1; letter-spacing: -0.035em; color: var(--folio-text-title);
      /* A long unit ("postings/day") goes under the number rather than out of the card on a phone. */
      overflow-wrap: anywhere;
    }
    @media (max-width: 600px) { .metric { padding: 16px; } .metric dd { font-size: 2rem; } }
    .metric dd small { display: inline-block; font-size: 0.45em; font-weight: 500; letter-spacing: 0; color: var(--folio-text-muted); margin-inline-start: 0.2em; }
    .metric dt { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); line-height: 1.4; color: var(--folio-text-faint); }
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
 * block names one, else the provider's still for the video - with a play button on it and the
 * provider's name, then the player. Only a YouTube or Vimeo address that `playableVideo` accepts
 * becomes an iframe, and only then is it marked trusted; anything else stays a plain link out.
 */
@Component({
  selector: 'folio-block-embed',
  imports: [Media, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let b = block();
    @if (b.url) {
      <figure class="embed">
        @if (playing() && player(); as src) {
          <iframe [src]="src" [title]="title()" allow="autoplay; fullscreen; picture-in-picture; encrypted-media" allowfullscreen
                  referrerpolicy="strict-origin-when-cross-origin"></iframe>
        } @else {
          <div class="embed__poster" [class.embed__poster--bare]="!poster() && !still()">
            @if (poster(); as p) {
              <folio-media class="embed__still" [ref]="p" [crop]="'16 / 9'" sizes="(min-width: 1024px) 800px, 100vw" />
            } @else if (still(); as s) {
              <img class="embed__still" [src]="s" alt="" width="480" height="360" loading="lazy" decoding="async" referrerpolicy="no-referrer" />
            }
            @if (player()) {
              <button type="button" class="embed__play" (click)="playing.set(true)" [attr.aria-label]="'Play ' + title() + ' here'">
                <folio-icon name="play" />
              </button>
            }
            <p class="embed__bar">
              <span class="embed__provider">{{ provider() }}</span>
              <a class="embed__out" [href]="b.url" rel="noopener" target="_blank">{{ 'Open on {provider}' | t: { provider: provider() } }}<folio-icon name="external" /></a>
            </p>
          </div>
        }
        @if (b.caption) { <figcaption>{{ b.caption }}</figcaption> }
      </figure>
    }
  `,
  styles: `
    :host { display: block; }
    .embed { margin: 0; display: grid; gap: var(--folio-space-2); }
    iframe { display: block; inline-size: 100%; aspect-ratio: 16 / 9; border: 0; border-radius: var(--folio-radius-media, var(--folio-radius-2)); background: var(--folio-sunk); }
    .embed__poster { position: relative; display: grid; place-items: center; aspect-ratio: 16 / 9; border-radius: var(--folio-radius-media, var(--folio-radius-2)); background: var(--folio-sunk); overflow: hidden; }
    .embed__poster--bare { border: 1px solid var(--folio-border); background: var(--folio-raised); }
    .embed__still { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; object-fit: cover; }
    .embed__play {
      position: relative; display: inline-grid; place-items: center;
      inline-size: 64px; block-size: 64px; border-radius: 50%;
      border: 1px solid var(--folio-border); background: var(--folio-surface); color: var(--folio-text-title);
      font-size: 1.5rem; cursor: pointer;
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease), scale var(--folio-duration-small) var(--folio-ease);
    }
    .embed__play folio-icon { translate: 2px 0; }
    .embed__play:hover { background: var(--folio-text-title); color: var(--folio-bg); }
    .embed__play:active { translate: 0 1px; }
    .embed__play:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 3px; }
    .embed__bar {
      position: absolute; inset-inline: var(--folio-space-2); inset-block-end: var(--folio-space-2);
      display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: var(--folio-space-2);
      margin: 0; max-inline-size: none; pointer-events: none;
    }
    .embed__provider, .embed__out {
      display: inline-flex; align-items: center; gap: var(--folio-space-1);
      padding: 0 var(--folio-space-2); min-block-size: 32px; border-radius: var(--folio-radius-1);
      background: var(--folio-panel); backdrop-filter: var(--folio-panel-blur); -webkit-backdrop-filter: var(--folio-panel-blur);
      font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text-title);
    }
    .embed__out { position: relative; pointer-events: auto; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .embed__out::after { content: ''; position: absolute; inset: -6px 0; }
    .embed__out:hover { color: var(--folio-accent); }
    .embed__out:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .embed__out folio-icon { font-size: 0.875rem; }
    figcaption { max-inline-size: var(--folio-measure); font-size: var(--folio-step--1); line-height: 1.5; color: var(--folio-text-faint); }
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
 *
 * The reading column: prose at the measure (66ch); a picture, code, a diagram, a comparison,
 * numbers and an embed at the body's width; Inset narrower; full bleed to the page's edges on a
 * phone (`--folio-gutter` is the page's side margin) and to the body's on a desktop, where the
 * rail stands beside it. Split puts the block to one side of the prose next to it - three fifths
 * to two, from a tablet up; with no prose beside it, it takes the row rather than leave half of
 * it empty.
 */
@Component({
  selector: 'folio-block-host',
  imports: [BlockText, BlockMedia, BlockCode, BlockDiagram, BlockCompare, BlockDecision, BlockMetrics, BlockEmbed, FolioMotion],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class]': 'layoutClass()' },
  template: `
    <div class="blocks spec-items" [class.blocks--composed]="!!layout()">
      @for (b of shown(); track b.id ?? $index; let i = $index) {
        <div class="slot"
             [id]="b.id ? 'block-' + b.id : null"
             [class]="slotClass(b, i)"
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
    .blocks { display: grid; gap: var(--folio-space-5); }
    .slot { min-inline-size: 0; max-inline-size: var(--folio-measure); scroll-margin-block-start: calc(var(--folio-header-height, 64px) + var(--folio-space-4)); }
    .slot--Wide, .slot--kind-Media, .slot--kind-Code, .slot--kind-Diagram, .slot--kind-Comparison, .slot--kind-Metrics, .slot--kind-Embed { max-inline-size: none; }
    /* A picture in the default width keeps to the measure, like the words around it. */
    .slot--kind-Media:not(.slot--Wide):not(.slot--bleed) { max-inline-size: var(--folio-measure); }
    .slot--Inset { max-inline-size: calc(var(--folio-measure) - 6ch); margin-inline: auto; }
    .slot--SplitLeft, .slot--SplitRight { max-inline-size: none; }
    /* A split and its prose share a row of five fifths: the block three, the words two, on the side
       the variant names. Dense flow lets words that follow a SplitRight take the cells to its left;
       every other slot spans the row, so nothing else can move into a gap. */
    @media (min-width: 768px) {
      .blocks:not(.blocks--composed):has(> .slot--pair) { grid-template-columns: repeat(5, minmax(0, 1fr)); grid-auto-flow: row dense; }
      .blocks:not(.blocks--composed):has(> .slot--pair) > .slot { grid-column: 1 / -1; }
      .blocks:not(.blocks--composed) > .slot--pair-main.slot--SplitLeft { grid-column: 1 / 4; }
      .blocks:not(.blocks--composed) > .slot--pair-main.slot--SplitRight { grid-column: 3 / 6; }
      .blocks:not(.blocks--composed) > .slot--pair.slot--pair-end { grid-column: 4 / 6; align-self: center; }
      .blocks:not(.blocks--composed) > .slot--pair.slot--pair-start { grid-column: 1 / 3; align-self: center; }
    }
    /* Full bleed runs to the page's edges on a phone and to the body's on a desktop. */
    .slot--bleed { max-inline-size: none; margin-inline: calc(-1 * var(--folio-gutter, var(--folio-space-4))); }
    @media (min-width: 1024px) { .slot--bleed { margin-inline: 0; } }
    /* Prose following prose is one passage: the paragraph rhythm, not a block's gap. */
    .slot--kind-RichText + .slot--kind-RichText:not(.slot--pair) { margin-block-start: calc(-1 * var(--folio-space-3)); }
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

  /**
   * Which slots stand side by side: a split block with the prose after it, else the prose before
   * it, each paragraph used once. Keyed by the slot's place in `shown()`; none under a piece's own
   * layout, which places every slot itself.
   */
  readonly pairs = computed(() => {
    const out = new Map<number, string>();
    if (this.layout()) return out;
    const list = this.shown();
    const split = (b: Block) => b.style?.variant === 'SplitLeft' || b.style?.variant === 'SplitRight';
    const prose = (j: number) => j >= 0 && j < list.length && !out.has(j) && blockKind(list[j].type) === 'RichText' && !split(list[j]);
    list.forEach((b, i) => {
      if (!split(b) || out.has(i)) return;
      const j = prose(i + 1) ? i + 1 : prose(i - 1) ? i - 1 : -1;
      if (j < 0) return;
      out.set(i, 'slot--pair slot--pair-main');
      out.set(j, `slot--pair ${b.style?.variant === 'SplitLeft' ? 'slot--pair-end' : 'slot--pair-start'}`);
    });
    return out;
  });

  slotClass(b: Block, i: number): string {
    const s = b.style;
    return [
      'slot',
      this.pairs().get(i) ?? '',
      `slot--kind-${blockKind(b.type)}`,
      s?.variant && s.variant !== 'Default' ? `slot--${s.variant}` : '',
      b.type === 'Media' && b.mediaLayout === 'Wide' ? 'slot--Wide' : '',
      s?.fullBleed || (blockKind(b.type) === 'Media' && b.mediaLayout === 'FullBleed') ? 'slot--bleed' : '',
      this.styles.classFor({ style: s?.overrides }) ?? ''
    ].filter(Boolean).join(' ');
  }
}
