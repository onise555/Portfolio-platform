import { ChangeDetectionStrategy, Component, input, model, signal } from '@angular/core';
import { MediaAsset } from '../admin-api';
import { BlockDesign } from '../shared/block-design';
import { MediaPicker } from '../shared/media-picker';
import { Block, kindName } from './pages-api';

type Kind = 'richtext' | 'media' | 'code' | 'metrics' | 'decision' | 'embed' | 'diagram' | 'comparison';

/**
 * A page's body: the same eight blocks a case study uses, edited the way the work editor edits
 * them - one bordered panel per block, its own fields inside, moved with Up and Down because the
 * API takes order from position. Used twice: for a page's own body and for its translation.
 *
 * The list is a two-way `blocks` model; this component never saves. Whoever holds it decides
 * when the list goes to the API, so the same editor serves both a page and its translation.
 * A block keeps its `id` through every edit, so replacing the list does not re-mint ids a thread
 * anchors to; its design - width, emphasis, lens, motion - is edited under it by
 * `folio-block-design`, the same panel the case study's blocks use.
 *
 * Media ids are chosen with the shared media picker, which offers images; a film already on a
 * block is kept, and shown as chosen-but-not-an-image.
 */
@Component({
  selector: 'folio-block-editor',
  imports: [MediaPicker, BlockDesign],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="blocks">
      @for (b of blocks(); track $index; let i = $index) {
        <div class="block">
          <div class="block__bar">
            <span class="state">{{ name(b.type) }}</span>
            <span class="actions">
              <button class="button button--quiet" type="button" (click)="move(i, -1)" [disabled]="i === 0 || disabled()">Up</button>
              <button class="button button--quiet" type="button" (click)="move(i, 1)" [disabled]="i === blocks().length - 1 || disabled()">Down</button>
              @if (confirming() === i) {
                <button class="button button--danger" type="button" (click)="remove(i)">Yes, remove</button>
                <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep</button>
              } @else {
                <button class="button button--danger" type="button" (click)="confirming.set(i)" [disabled]="disabled()">Remove</button>
              }
            </span>
          </div>
          @switch (kind(b.type)) {
            @case ('richtext') {
              <label class="field"><span class="field__label">Text <em>Markdown</em></span>
                <textarea class="input input--area input--mono" rows="8" [value]="b.markdown ?? ''" (input)="set(i, 'markdown', text($event))"></textarea></label>
            }
            @case ('media') {
              <div class="field"><span class="field__label">Picture</span>
                <folio-media-picker [value]="b.mediaId ?? null" [label]="'Picture for block ' + (i + 1)" (picked)="pick(i, 'mediaId', $event)" /></div>
              <div class="row row--2">
                <label class="field"><span class="field__label">Width</span>
                  <select class="input" [value]="b.mediaLayout ?? 'Inline'" (change)="set(i, 'mediaLayout', text($event))">
                    <option value="Inline">Reading column</option><option value="Wide">Wide</option><option value="FullBleed">Edge to edge</option>
                  </select></label>
                <label class="field"><span class="field__label">Caption</span>
                  <input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', text($event) || null)" /></label>
              </div>
            }
            @case ('code') {
              <div class="row row--2">
                <label class="field"><span class="field__label">Language</span>
                  <input class="input" [value]="b.language ?? ''" (input)="set(i, 'language', text($event) || null)" placeholder="csharp" /></label>
                <label class="field"><span class="field__label">Lines to mark <em>3-5, 9</em></span>
                  <input class="input" [value]="b.highlightRange ?? ''" (input)="set(i, 'highlightRange', text($event) || null)" /></label>
              </div>
              <label class="field"><span class="field__label">Code</span>
                <textarea class="input input--area input--mono" rows="8" [value]="b.code ?? ''" (input)="set(i, 'code', text($event))"></textarea></label>
              <label class="check"><input type="checkbox" [checked]="b.scrollReveal" (change)="set(i, 'scrollReveal', checked($event))" /> Reveal line by line as the reader scrolls</label>
            }
            @case ('metrics') {
              @for (m of b.metrics ?? []; track $index; let j = $index) {
                <div class="row row--metric">
                  <label class="field"><span class="field__label">Label</span><input class="input" [value]="m.label" (input)="setMetric(i, j, 'label', text($event))" /></label>
                  <label class="field"><span class="field__label">Value</span><input class="input" [value]="m.value" (input)="setMetric(i, j, 'value', text($event))" /></label>
                  <label class="field"><span class="field__label">Unit</span><input class="input" [value]="m.unit ?? ''" (input)="setMetric(i, j, 'unit', text($event))" /></label>
                  <button class="button button--quiet" type="button" (click)="removeMetric(i, j)" aria-label="Remove this number">Remove</button>
                </div>
              }
              <div class="actions"><button class="button button--quiet" type="button" (click)="addMetric(i)">Add a number</button></div>
            }
            @case ('decision') {
              <label class="field"><span class="field__label">Title</span><input class="input" [value]="b.title ?? ''" (input)="set(i, 'title', text($event))" /></label>
              <label class="field"><span class="field__label">Context</span><textarea class="input input--area" rows="2" [value]="b.context ?? ''" (input)="set(i, 'context', text($event))"></textarea></label>
              <label class="field"><span class="field__label">The choice</span><textarea class="input input--area" rows="2" [value]="b.choice ?? ''" (input)="set(i, 'choice', text($event))"></textarea></label>
              <label class="field"><span class="field__label">The cost</span><textarea class="input input--area" rows="2" [value]="b.tradeoff ?? ''" (input)="set(i, 'tradeoff', text($event))"></textarea></label>
            }
            @case ('embed') {
              <div class="row row--2">
                <label class="field"><span class="field__label">Address <em>YouTube, Vimeo, CodePen, Figma</em></span><input class="input" type="url" [value]="b.url ?? ''" (input)="set(i, 'url', text($event))" /></label>
                <label class="field"><span class="field__label">Provider</span><input class="input" [value]="b.embedProvider ?? ''" (input)="set(i, 'embedProvider', text($event) || null)" placeholder="YouTube" /></label>
              </div>
              <label class="field"><span class="field__label">Caption</span><input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', text($event) || null)" /></label>
            }
            @case ('diagram') {
              <label class="field"><span class="field__label">Source <em>the diagram's own text, when it has one</em></span>
                <textarea class="input input--area input--mono" rows="4" [value]="b.diagramSource ?? ''" (input)="set(i, 'diagramSource', text($event) || null)"></textarea></label>
              <label class="field"><span class="field__label">Steps <em>one per line; each is a version of the diagram</em></span>
                <textarea class="input input--area input--mono" rows="5" [value]="(b.steps ?? []).join('\n')" (input)="set(i, 'steps', lines(text($event)))"></textarea></label>
              <label class="field"><span class="field__label">Caption</span><input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', text($event) || null)" /></label>
              <label class="check"><input type="checkbox" [checked]="b.interactive" (change)="set(i, 'interactive', checked($event))" /> The reader can step through it</label>
            }
            @case ('comparison') {
              <div class="row row--2">
                <div class="field"><span class="field__label">Before</span>
                  <folio-media-picker [value]="b.beforeMediaId ?? null" [label]="'Before picture for block ' + (i + 1)" (picked)="pick(i, 'beforeMediaId', $event)" /></div>
                <div class="field"><span class="field__label">After</span>
                  <folio-media-picker [value]="b.afterMediaId ?? null" [label]="'After picture for block ' + (i + 1)" (picked)="pick(i, 'afterMediaId', $event)" /></div>
              </div>
              <label class="field"><span class="field__label">How</span>
                <select class="input" [value]="b.comparisonMode ?? 'Slider'" (change)="set(i, 'comparisonMode', text($event))">
                  <option value="Slider">Slider</option><option value="SideBySide">Side by side</option><option value="Toggle">Toggle</option>
                </select></label>
            }
            @default {
              <p class="note">This block is a kind this editor does not know ({{ b.type }}). It is kept as it is.</p>
            }
          }
          <folio-block-design [style]="b.style" [disabled]="disabled()" (changed)="set(i, 'style', $event)" />
        </div>
      } @empty {
        <p class="empty">{{ emptyText() }}</p>
      }

      <div class="actions">
        <select class="input input--auto" [value]="newKind()" (change)="newKind.set(text($event))" aria-label="Kind of block to add">
          <option value="RichText">Text</option>
          <option value="Media">Picture or film</option>
          <option value="Code">Code</option>
          <option value="Metrics">Numbers</option>
          <option value="Decision">Decision</option>
          <option value="Embed">Embed</option>
          <option value="Diagram">Diagram</option>
          <option value="Comparison">Before and after</option>
        </select>
        <button class="button button--quiet" type="button" (click)="add()" [disabled]="disabled() || blocks().length >= max()">Add block</button>
        <span class="note">{{ blocks().length }} of at most {{ max() }}</span>
      </div>
    </div>
  `,
  styles: `
    .blocks { display: grid; gap: var(--folio-space-3); }
    .block { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .block__bar { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: var(--folio-space-2); }
    .input--auto { inline-size: auto; }
    @media (min-width: 720px) { .row--metric { grid-template-columns: 2fr 1fr 1fr auto; align-items: end; } }
  `
})
export class BlockEditor {
  /** The body, in order. Two-way: `[(blocks)]`. */
  readonly blocks = model.required<Block[]>();
  /** The domain's ceiling on blocks per page. */
  readonly max = input(60);
  readonly disabled = input(false);
  readonly emptyText = input('No content yet.');

  readonly newKind = signal('RichText');
  readonly confirming = signal<number | null>(null);

  add(): void {
    const type = this.newKind();
    const empty: Block = { type, scrollReveal: false, interactive: false };
    if (type === 'Metrics') empty.metrics = [{ label: '', value: '', unit: null }];
    if (type === 'Media') empty.mediaLayout = 'Inline';
    if (type === 'Comparison') empty.comparisonMode = 'Slider';
    this.blocks.update(b => [...b, empty]);
  }

  remove(i: number): void {
    this.confirming.set(null);
    this.blocks.update(b => b.filter((_, j) => j !== i));
  }

  move(i: number, by: number): void {
    this.confirming.set(null);
    this.blocks.update(b => {
      const j = i + by;
      if (j < 0 || j >= b.length) return b;
      const next = [...b];
      [next[i], next[j]] = [next[j], next[i]];
      return next;
    });
  }

  set(i: number, key: keyof Block, value: unknown): void {
    this.blocks.update(b => b.map((x, j) => (j === i ? { ...x, [key]: value } : x)));
  }

  pick(i: number, key: 'mediaId' | 'beforeMediaId' | 'afterMediaId', asset: MediaAsset | null): void {
    this.set(i, key, asset?.id ?? null);
  }

  setMetric(i: number, j: number, key: 'label' | 'value' | 'unit', value: string): void {
    this.blocks.update(b => b.map((x, k) => k === i
      ? { ...x, metrics: (x.metrics ?? []).map((m, l) => (l === j ? { ...m, [key]: key === 'unit' ? (value || null) : value } : m)) }
      : x));
  }

  addMetric(i: number): void {
    this.blocks.update(b => b.map((x, k) => (k === i ? { ...x, metrics: [...(x.metrics ?? []), { label: '', value: '', unit: null }] } : x)));
  }

  removeMetric(i: number, j: number): void {
    this.blocks.update(b => b.map((x, k) => (k === i ? { ...x, metrics: (x.metrics ?? []).filter((_, l) => l !== j) } : x)));
  }

  kind(type: string): Kind | string { return type.toLowerCase(); }
  name(type: string): string { return kindName(type); }
  text(e: Event): string { return (e.target as HTMLInputElement).value; }
  checked(e: Event): boolean { return (e.target as HTMLInputElement).checked; }
  lines(s: string): string[] { return s.split('\n').filter(l => l.trim().length > 0); }
}
