import { AdminConfirm } from '../../shared/confirm';
import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, input, model, signal, inject } from '@angular/core';
import type { components } from '../../../core/api/schema';
import { MediaAsset } from '../../admin-api';
import { count } from '../plural';
import { BlockDesign } from '../block-design';
import { MediaPicker } from '../media-picker';
import { BLOCK_KINDS, CODE_LANGUAGES, codeLanguageName, embedProvider } from './block-words';

type Block = components['schemas']['BlockDto'];

/**
 * A body of blocks - a case study's, a page's, or a page's translation - edited one bordered
 * panel per block, its own fields inside, moved with Up and Down because the API takes order from
 * position. One editor for all three, so a fix to one is a fix to every one.
 *
 * The list is a two-way `blocks` model; this component never saves. Whoever holds it decides when
 * the list goes to the API. A block keeps its `id` through every edit, so replacing the list does
 * not re-mint the ids a throughline anchors to. Its design - width, emphasis, lens, motion - is
 * edited under it by `folio-block-design`.
 *
 * When the host passes `stored` - the list as the API holds it - each block says whether it is
 * new or changed since, so the owner can see what Save will send.
 *
 * Nothing here is typed that a list can offer: a picture or film is chosen by thumbnail, a code
 * language from the languages a case study shows, and an embed's provider is read from its
 * address. Removing a block asks first. Only a picture-or-film block offers a caption: the API
 * keeps a caption on that kind alone and drops it on the others, so offering one there would be
 * offering a sentence that is silently lost.
 */
@Component({
  selector: 'folio-block-editor',
  imports: [MediaPicker, BlockDesign, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  template: `
    <div class="blocks">
      @for (b of blocks(); track $index; let i = $index) {
        <div class="block">
          <div class="block__bar">
            <span class="actions">
              <span class="state">{{ name(b.type) }}</span>
              @if (mark(b); as m) { <span class="note">{{ m }}</span> }
            </span>
            <span class="actions">
              
                <button class="ibtn ibtn--small" type="button" (click)="move(i, -1)" [disabled]="i === 0 || disabled()" [attr.aria-label]="'Move block ' + (i + 1) + ' up'" title="Move up"><folio-icon name="chevron-up" /></button>
                <button class="ibtn ibtn--small" type="button" (click)="move(i, 1)" [disabled]="i === blocks().length - 1 || disabled()" [attr.aria-label]="'Move block ' + (i + 1) + ' down'" title="Move down"><folio-icon name="chevron-down" /></button>
                <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="askRemove(i)" [disabled]="disabled()" [attr.aria-label]="'Remove block ' + (i + 1)" title="Remove"><folio-icon name="trash" /></button>
            </span>
          </div>
          @switch (kind(b.type)) {
            @case ('richtext') {
              <label class="field"><span class="field__label">Text <em>Markdown: **bold**, _italic_, [a link](https://…), # a heading</em></span>
                <textarea class="input input--area input--mono" rows="8" [value]="b.markdown ?? ''" (input)="set(i, 'markdown', text($event))"></textarea></label>
            }
            @case ('media') {
              <div class="field"><span class="field__label">Picture or film</span>
                <folio-media-picker [value]="b.mediaId ?? null" [kinds]="['Image', 'Video']" [label]="'Picture or film for block ' + (i + 1)" (picked)="pick(i, 'mediaId', $event)" /></div>
              <div class="row row--2">
                <label class="field"><span class="field__label">Width</span>
                  <select class="input" (change)="set(i, 'mediaLayout', text($event))">
                    @for (l of layouts; track l.value) { <option [value]="l.value" [selected]="l.value === (b.mediaLayout ?? 'Inline')">{{ l.name }}</option> }
                  </select></label>
                <label class="field"><span class="field__label">Caption <em>optional</em></span>
                  <input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', text($event) || null)" /></label>
              </div>
            }
            @case ('code') {
              <div class="row row--2">
                <label class="field"><span class="field__label">Language</span>
                  <select class="input" (change)="set(i, 'language', text($event) || null)">
                    <option value="" [selected]="!b.language">Choose a language…</option>
                    @for (l of codeLanguages(b.language); track l.value) { <option [value]="l.value" [selected]="l.value === b.language">{{ l.name }}</option> }
                  </select></label>
                <label class="field"><span class="field__label">Lines to mark <em>optional: 3-5, 9</em></span>
                  <input class="input" [value]="b.highlightRange ?? ''" (input)="set(i, 'highlightRange', text($event) || null)" /></label>
              </div>
              <label class="field"><span class="field__label">Code</span>
                <textarea class="input input--area input--mono" rows="8" [value]="b.code ?? ''" (input)="set(i, 'code', text($event))" spellcheck="false"></textarea></label>
              <label class="check"><input type="checkbox" [checked]="b.scrollReveal" (change)="set(i, 'scrollReveal', checked($event))" /> Reveal line by line as the reader scrolls</label>
            }
            @case ('metrics') {
              @for (m of b.metrics ?? []; track $index; let j = $index) {
                <div class="row row--metric">
                  <label class="field"><span class="field__label">Label</span><input class="input" [value]="m.label" (input)="setMetric(i, j, 'label', text($event))" /></label>
                  <label class="field"><span class="field__label">Value</span><input class="input" [value]="m.value" (input)="setMetric(i, j, 'value', text($event))" /></label>
                  <label class="field"><span class="field__label">Unit <em>optional</em></span><input class="input" [value]="m.unit ?? ''" (input)="setMetric(i, j, 'unit', text($event))" /></label>
                  <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeMetric(i, j)" [attr.aria-label]="'Remove number ' + (j + 1)"><folio-icon name="trash" /></button>
                </div>
              } @empty {
                <p class="note">No numbers yet.</p>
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
              <label class="field"><span class="field__label">Address <em>a YouTube, Vimeo, CodePen or Figma link plays in the page; anything else is shown as a link</em></span>
                <input class="input" type="url" inputmode="url" [value]="b.url ?? ''" (input)="setEmbed(i, text($event))" placeholder="https://" /></label>
              @if (b.url) { <p class="note">{{ b.embedProvider && b.embedProvider !== 'Other' ? 'Plays as a ' + b.embedProvider + ' player.' : 'Not a player the site knows; it is shown as a link.' }}</p> }
            }
            @case ('diagram') {
              <label class="field"><span class="field__label">Source <em>the diagram's own text, when it has one</em></span>
                <textarea class="input input--area input--mono" rows="4" [value]="b.diagramSource ?? ''" (input)="set(i, 'diagramSource', text($event) || null)" spellcheck="false"></textarea></label>
              <label class="field"><span class="field__label">Steps <em>one per line; each is a version of the diagram</em></span>
                <textarea class="input input--area input--mono" rows="5" [value]="(b.steps ?? []).join('\n')" (input)="set(i, 'steps', lines(text($event)))"></textarea></label>
              <label class="check"><input type="checkbox" [checked]="b.interactive" (change)="set(i, 'interactive', checked($event))" /> The reader can step through it</label>
            }
            @case ('comparison') {
              <div class="row row--2">
                <div class="field"><span class="field__label">Before</span>
                  <folio-media-picker [value]="b.beforeMediaId ?? null" [label]="'Before picture for block ' + (i + 1)" (picked)="pick(i, 'beforeMediaId', $event)" /></div>
                <div class="field"><span class="field__label">After</span>
                  <folio-media-picker [value]="b.afterMediaId ?? null" [label]="'After picture for block ' + (i + 1)" (picked)="pick(i, 'afterMediaId', $event)" /></div>
              </div>
              <label class="field"><span class="field__label">How the reader compares them</span>
                <select class="input" (change)="set(i, 'comparisonMode', text($event))">
                  @for (m of modes; track m.value) { <option [value]="m.value" [selected]="m.value === (b.comparisonMode ?? 'Slider')">{{ m.name }}</option> }
                </select></label>
            }
            @default {
              <p class="note">This block is of a kind this editor does not know yet. It is kept as it is.</p>
            }
          }
          <folio-block-design [block]="b" [style]="b.style" [disabled]="disabled()" (changed)="set(i, 'style', $event)" />
        </div>
      } @empty {
        <p class="empty">{{ emptyText() }}</p>
      }

      <div class="actions">
        <select class="input input--auto" (change)="newKind.set(text($event))" aria-label="Kind of block to add">
          @for (k of kinds; track k.value) { <option [value]="k.value" [selected]="k.value === newKind()">{{ k.name }}</option> }
        </select>
        <button class="button button--quiet" type="button" (click)="add()" [disabled]="disabled() || blocks().length >= max()">Add block</button>
        <span class="note">{{ countText() }} of at most {{ max() }}</span>
      </div>
    </div>
  `,
  styles: `
    .blocks { display: grid; gap: var(--folio-space-3); }
    .block { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .block__bar { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: var(--folio-space-2); }
    .input--auto { inline-size: auto; }
    .row--metric { display: grid; gap: var(--folio-space-3); }
    @media (min-width: 720px) { .row--metric { grid-template-columns: 2fr 1fr 1fr auto; align-items: end; } }
  `
})
export class BlockEditor {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  /** The body, in order. Two-way: `[(blocks)]`. */
  readonly blocks = model.required<Block[]>();
  /** The list as the API holds it; when given, each block says whether it is new or changed. */
  readonly stored = input<readonly Block[] | null>(null);
  /** The domain's ceiling on blocks. */
  readonly max = input(60);
  readonly disabled = input(false);
  readonly emptyText = input('No content yet.');

  readonly kinds = BLOCK_KINDS;
  readonly layouts = [{ value: 'Inline', name: 'Reading column' }, { value: 'Wide', name: 'Wide' }, { value: 'FullBleed', name: 'Edge to edge' }];
  readonly modes = [{ value: 'Slider', name: 'A slider across both' }, { value: 'SideBySide', name: 'Side by side' }, { value: 'Toggle', name: 'A button that switches' }];

  readonly newKind = signal('RichText');

  readonly countText = computed(() => count(this.blocks().length, 'block'));
  private readonly storedById = computed(() => new Map((this.stored() ?? []).filter(b => b.id).map(b => [b.id as string, JSON.stringify(b)])));

  /** "Not saved yet" or "Changed", against the stored list, when the host gave one. */
  mark(b: Block): string | null {
    if (this.stored() === null) return null;
    if (!b.id) return 'Not saved yet';
    const was = this.storedById().get(b.id);
    return was === undefined ? 'Not saved yet' : was !== JSON.stringify(b) ? 'Changed' : null;
  }

  add(): void {
    const type = this.newKind();
    const empty: Block = { type, scrollReveal: false, interactive: false };
    if (type === 'Metrics') empty.metrics = [{ label: '', value: '', unit: null }];
    if (type === 'Media') empty.mediaLayout = 'Inline';
    if (type === 'Comparison') empty.comparisonMode = 'Slider';
    this.blocks.update(b => [...b, empty]);
  }

  async askRemove(i: number): Promise<void> {
    const yes = await this.dialog.ask({
      title: `Remove this ${this.name(this.blocks()[i]?.type ?? '').toLowerCase() || 'block'}?`,
      text: 'Its words and pictures leave the page with it.',
      yes: 'Remove', danger: true
    });
    if (yes) this.remove(i);
  }

  remove(i: number): void {
    this.blocks.update(b => b.filter((_, j) => j !== i));
  }

  move(i: number, by: number): void {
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

  /** The address, and the provider read from it: the owner never names the provider. */
  setEmbed(i: number, url: string): void {
    this.blocks.update(b => b.map((x, j) => (j === i ? { ...x, url, embedProvider: embedProvider(url) } : x)));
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

  /** The list, with a stored language that is not on it kept as an option. */
  codeLanguages(current: string | null | undefined): readonly { value: string; name: string }[] {
    return current && !CODE_LANGUAGES.some(l => l.value === current) ? [...CODE_LANGUAGES, { value: current, name: codeLanguageName(current) }] : CODE_LANGUAGES;
  }

  kind(type: string): string { return type.toLowerCase(); }
  name(type: string): string { return BLOCK_KINDS.find(k => k.value.toLowerCase() === type.toLowerCase())?.name ?? 'Block'; }
  text(e: Event): string { return (e.target as HTMLInputElement).value; }
  checked(e: Event): boolean { return (e.target as HTMLInputElement).checked; }
  lines(s: string): string[] { return s.split('\n').filter(l => l.trim().length > 0); }
}
