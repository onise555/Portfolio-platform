import { ChangeDetectionStrategy, Component, input, model, signal } from '@angular/core';
import { Block, MediaAsset } from './site-api';

type BlockKind = 'RichText' | 'Media' | 'Code' | 'Metrics' | 'Decision' | 'Embed' | 'Diagram' | 'Comparison';

/**
 * The block list, edited the way the work editor edits it: one panel per block, each block's own
 * fields and nothing it cannot hold, order from position. A two-way `blocks` model so a page and
 * its translation can each own a list. The media library is handed in; this draws nothing itself.
 */
@Component({
  selector: 'folio-site-blocks',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen__head">
      <p class="note">{{ blocks().length }} blocks, in this order.</p>
      <div class="actions">
        <label class="field">
          <span class="field__label">Add</span>
          <select class="input" style="inline-size:auto" [value]="newKind()" (change)="newKind.set(asInput($event).value)">
            <option value="RichText" [selected]="'RichText' === (newKind())">Text</option>
            <option value="Media" [selected]="'Media' === (newKind())">Picture or film</option>
            <option value="Code" [selected]="'Code' === (newKind())">Code</option>
            <option value="Metrics" [selected]="'Metrics' === (newKind())">Numbers</option>
            <option value="Decision" [selected]="'Decision' === (newKind())">Decision</option>
            <option value="Embed" [selected]="'Embed' === (newKind())">Embed</option>
            <option value="Diagram" [selected]="'Diagram' === (newKind())">Diagram</option>
            <option value="Comparison" [selected]="'Comparison' === (newKind())">Before and after</option>
          </select>
        </label>
        <button class="button button--quiet" type="button" (click)="addBlock()">Add block</button>
      </div>
    </div>

    @for (b of blocks(); track $index; let i = $index) {
      <div class="block">
        <div class="block__bar">
          <span class="state">{{ kindName(b.type) }}</span>
          <span class="actions">
            <button class="button button--quiet" type="button" (click)="move(i, -1)" [disabled]="i === 0">Up</button>
            <button class="button button--quiet" type="button" (click)="move(i, 1)" [disabled]="i === blocks().length - 1">Down</button>
            <button class="button button--danger" type="button" (click)="remove(i)">Remove</button>
          </span>
        </div>
        @switch (kind(b.type)) {
          @case ('RichText') {
            <label class="field"><span class="field__label">Text <em>Markdown</em></span>
              <textarea class="input input--area input--mono" rows="6" [value]="b.markdown ?? ''" (input)="set(i, 'markdown', asInput($event).value)"></textarea></label>
          }
          @case ('Media') {
            <div class="row row--2">
              <label class="field"><span class="field__label">Media</span>
                <select class="input" [value]="b.mediaId ?? ''" (change)="set(i, 'mediaId', asInput($event).value || null)">
                  <option value="" [selected]="'' === (b.mediaId ?? '')">Choose an upload…</option>
                  @for (m of library(); track m.id) { <option [value]="m.id" [selected]="m.id === (b.mediaId ?? '')">{{ m.altText || m.storageKey }}</option> }
                </select></label>
              <label class="field"><span class="field__label">Width</span>
                <select class="input" [value]="b.mediaLayout ?? 'Inline'" (change)="set(i, 'mediaLayout', asInput($event).value)">
                  <option value="Inline" [selected]="'Inline' === (b.mediaLayout ?? 'Inline')">Reading column</option><option value="Wide" [selected]="'Wide' === (b.mediaLayout ?? 'Inline')">Wide</option><option value="FullBleed" [selected]="'FullBleed' === (b.mediaLayout ?? 'Inline')">Edge to edge</option>
                </select></label>
            </div>
            <label class="field"><span class="field__label">Caption</span>
              <input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', asInput($event).value || null)" /></label>
          }
          @case ('Code') {
            <div class="row row--2">
              <label class="field"><span class="field__label">Language</span>
                <input class="input" [value]="b.language ?? ''" (input)="set(i, 'language', asInput($event).value || null)" placeholder="csharp" /></label>
              <label class="field"><span class="field__label">Lines to mark <em>3-5, 9</em></span>
                <input class="input" [value]="b.highlightRange ?? ''" (input)="set(i, 'highlightRange', asInput($event).value || null)" /></label>
            </div>
            <label class="field"><span class="field__label">Code</span>
              <textarea class="input input--area input--mono" rows="8" [value]="b.code ?? ''" (input)="set(i, 'code', asInput($event).value)"></textarea></label>
          }
          @case ('Metrics') {
            @for (m of b.metrics ?? []; track $index; let j = $index) {
              <div class="row row--3">
                <label class="field"><span class="field__label">Label</span><input class="input" [value]="m.label" (input)="setMetric(i, j, 'label', asInput($event).value)" /></label>
                <label class="field"><span class="field__label">Value</span><input class="input" [value]="m.value" (input)="setMetric(i, j, 'value', asInput($event).value)" /></label>
                <label class="field"><span class="field__label">Unit</span><input class="input" [value]="m.unit ?? ''" (input)="setMetric(i, j, 'unit', asInput($event).value)" /></label>
              </div>
            }
            <div class="actions"><button class="button button--quiet" type="button" (click)="addMetric(i)">Add a number</button></div>
          }
          @case ('Decision') {
            <label class="field"><span class="field__label">Title</span><input class="input" [value]="b.title ?? ''" (input)="set(i, 'title', asInput($event).value)" /></label>
            <label class="field"><span class="field__label">Context</span><textarea class="input input--area" rows="2" [value]="b.context ?? ''" (input)="set(i, 'context', asInput($event).value)"></textarea></label>
            <label class="field"><span class="field__label">The choice</span><textarea class="input input--area" rows="2" [value]="b.choice ?? ''" (input)="set(i, 'choice', asInput($event).value)"></textarea></label>
            <label class="field"><span class="field__label">The cost</span><textarea class="input input--area" rows="2" [value]="b.tradeoff ?? ''" (input)="set(i, 'tradeoff', asInput($event).value)"></textarea></label>
          }
          @case ('Embed') {
            <div class="row row--2">
              <label class="field"><span class="field__label">Address <em>YouTube, Vimeo, CodePen, Figma</em></span><input class="input" type="url" [value]="b.url ?? ''" (input)="set(i, 'url', asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Provider</span><input class="input" [value]="b.embedProvider ?? ''" (input)="set(i, 'embedProvider', asInput($event).value || null)" placeholder="YouTube" /></label>
            </div>
            <label class="field"><span class="field__label">Caption</span><input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', asInput($event).value || null)" /></label>
          }
          @case ('Diagram') {
            <label class="field"><span class="field__label">Steps <em>one per line; each is a version of the diagram</em></span>
              <textarea class="input input--area input--mono" rows="6" [value]="(b.steps ?? []).join('\n')" (input)="set(i, 'steps', splitLines(asInput($event).value))"></textarea></label>
            <label class="field"><span class="field__label">Caption</span><input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', asInput($event).value || null)" /></label>
          }
          @case ('Comparison') {
            <div class="row row--3">
              <label class="field"><span class="field__label">Before</span>
                <select class="input" [value]="b.beforeMediaId ?? ''" (change)="set(i, 'beforeMediaId', asInput($event).value || null)">
                  <option value="" [selected]="'' === (b.beforeMediaId ?? '')">Choose…</option>@for (m of library(); track m.id) { <option [value]="m.id" [selected]="m.id === (b.beforeMediaId ?? '')">{{ m.altText || m.storageKey }}</option> }
                </select></label>
              <label class="field"><span class="field__label">After</span>
                <select class="input" [value]="b.afterMediaId ?? ''" (change)="set(i, 'afterMediaId', asInput($event).value || null)">
                  <option value="" [selected]="'' === (b.afterMediaId ?? '')">Choose…</option>@for (m of library(); track m.id) { <option [value]="m.id" [selected]="m.id === (b.afterMediaId ?? '')">{{ m.altText || m.storageKey }}</option> }
                </select></label>
              <label class="field"><span class="field__label">How</span>
                <select class="input" [value]="b.comparisonMode ?? 'Slider'" (change)="set(i, 'comparisonMode', asInput($event).value)">
                  <option value="Slider" [selected]="'Slider' === (b.comparisonMode ?? 'Slider')">Slider</option><option value="SideBySide" [selected]="'SideBySide' === (b.comparisonMode ?? 'Slider')">Side by side</option><option value="Toggle" [selected]="'Toggle' === (b.comparisonMode ?? 'Slider')">Toggle</option>
                </select></label>
            </div>
          }
        }
      </div>
    } @empty {
      <p class="note">No content yet. A page cannot be published without at least one block.</p>
    }
  `,
  styles: `
    :host { display: grid; gap: var(--folio-space-3); }
    .block { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .block__bar { display: flex; justify-content: space-between; align-items: center; gap: var(--folio-space-2); }
  `
})
export class SiteBlockEditor {
  readonly blocks = model<Block[]>([]);
  readonly library = input<MediaAsset[]>([]);
  readonly newKind = signal('RichText');

  addBlock(): void {
    const type = this.newKind();
    const empty: Block = { type, scrollReveal: false, interactive: false };
    if (type === 'Metrics') empty.metrics = [{ label: '', value: '', unit: null }];
    if (type === 'Media') empty.mediaLayout = 'Inline';
    if (type === 'Comparison') empty.comparisonMode = 'Slider';
    this.blocks.update(b => [...b, empty]);
  }

  remove(i: number): void { this.blocks.update(b => b.filter((_, j) => j !== i)); }

  move(i: number, by: number): void {
    this.blocks.update(b => {
      const next = [...b];
      const j = i + by;
      if (j < 0 || j >= next.length) return b;
      [next[i], next[j]] = [next[j], next[i]];
      return next;
    });
  }

  set(i: number, key: keyof Block, value: unknown): void {
    this.blocks.update(b => b.map((x, j) => (j === i ? { ...x, [key]: value } : x)));
  }

  setMetric(i: number, j: number, key: 'label' | 'value' | 'unit', value: string): void {
    this.blocks.update(b => b.map((x, k) => k === i
      ? { ...x, metrics: (x.metrics ?? []).map((m, l) => (l === j ? { ...m, [key]: key === 'unit' ? (value || null) : value } : m)) }
      : x));
  }

  addMetric(i: number): void {
    this.blocks.update(b => b.map((x, k) => (k === i ? { ...x, metrics: [...(x.metrics ?? []), { label: '', value: '', unit: null }] } : x)));
  }

  kind(type: string): BlockKind { return (type.charAt(0).toUpperCase() + type.slice(1)) as BlockKind; }
  kindName(type: string): string {
    const names: Record<string, string> = { RichText: 'Text', Media: 'Picture or film', Code: 'Code', Metrics: 'Numbers', Decision: 'Decision', Embed: 'Embed', Diagram: 'Diagram', Comparison: 'Before and after' };
    return names[this.kind(type)] ?? type;
  }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  splitLines(s: string): string[] { return s.split('\n').filter(l => l.trim().length > 0); }
}
