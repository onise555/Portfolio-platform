import {
  ChangeDetectionStrategy, Component, ElementRef, afterNextRender, computed, input, linkedSignal, output, signal, viewChild
} from '@angular/core';
import { Brand, brandKeyOf } from 'design';
import {
  BRAND_KEYS, Draft, FieldKey, FieldProblem, ICON_MAX, KindSpec, SLUG_MAX, SLUG_MIN, categoryLabel, isKnownBrandKey, slugify
} from './taxonomy-kinds';

/**
 * One entry's fields, for adding and for editing alike, opened in place inside the table rather
 * than on a page of its own - a vocabulary is corrected a word at a time, and the owner should
 * see the neighbours while doing it.
 *
 * The address follows the name, normalised the way the domain normalises it, until the owner
 * types into it; from then on it is theirs. The icon key is shown as the public site draws it,
 * with the keys the site knows offered beside it, because a key is otherwise a guess: one the
 * mark set does not know still saves, and the site shows the name's letter for it. The form
 * checks what the domain checks (lengths, a slug of three letters or more, an absolute http(s)
 * site) before sending, and a refusal from the API lands under the field it is about.
 */
@Component({
  selector: 'folio-taxonomy-form',
  imports: [Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  host: { '(keydown.escape)': 'cancel.emit()' },
  template: `
    <form class="txf" (submit)="submit($event)" novalidate>
      <div class="row row--2">
        <label class="field">
          <span class="field__label">Name <em>at most {{ spec().nameMax }} characters</em></span>
          <input #nameInput class="input" [value]="d().name" (input)="setName(text($event))" [attr.maxlength]="spec().nameMax" required
                 [attr.aria-invalid]="!!err('name')" />
          @if (err('name'); as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </label>
        <label class="field">
          <span class="field__label">Address <em>{{ spec().slugOptional ? 'from the name until you change it; empty takes the name' : 'from the name until you change it' }}</em></span>
          <input class="input input--mono" [value]="d().slug" (input)="setSlug(text($event))" [attr.maxlength]="slugMax"
                 [attr.aria-invalid]="!!err('slug')" />
          @if (err('slug'); as e) {
            <span class="note note--bad" role="alert">{{ e }}</span>
          } @else if (normalised() !== d().slug.trim() && normalised()) {
            <span class="field__help">Stored as <code>{{ normalised() }}</code></span>
          }
          @if (mode() === 'edit' && !spec().slugReadable) {
            <span class="field__help">The API does not send the stored address back, so this is proposed from the name. Changing the name, the address or the category saves it.</span>
          }
        </label>
      </div>

      @if (spec().categories || spec().hasOrder) {
        <div class="row row--2">
          @if (spec().categories; as cats) {
            <label class="field">
              <span class="field__label">Category</span>
              <select class="input" [value]="d().category" (change)="patch({ category: text($event) })" [attr.aria-invalid]="!!err('category')">
                @for (c of cats; track c) { <option [value]="c" [selected]="c === d().category">{{ label(c) }}</option> }
              </select>
              @if (err('category'); as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
            </label>
          }
          @if (spec().hasOrder) {
            <label class="field">
              <span class="field__label">Order <em>lower comes first</em></span>
              <input class="input" type="number" min="0" step="1" [value]="d().order" (input)="patch({ order: num($event) })"
                     [attr.aria-invalid]="!!err('order')" />
              @if (err('order'); as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
            </label>
          }
        </div>
      }

      @if (spec().hasPresentation) {
        <div class="row row--2">
          <div class="field">
            <label class="field__label" [attr.for]="iconId">Icon key <em>how the site draws it</em></label>
            <div class="txf__icon">
              <folio-brand [icon]="d().icon.trim() || null" [name]="d().name.trim() || '?'" />
              <input class="input input--mono" [id]="iconId" [value]="d().icon" (input)="setIcon(text($event))" [attr.maxlength]="iconMax"
                     placeholder="dotnet" [attr.aria-invalid]="!!err('icon')" />
            </div>
            @if (err('icon'); as e) {
              <span class="note note--bad" role="alert">{{ e }}</span>
            } @else if (d().icon.trim()) {
              <span class="field__help">{{ known() ? 'A key the site knows: it draws the mark.' : 'A key the site does not know: it shows a letter instead.' }}</span>
            } @else {
              <span class="field__help">No key: the site shows the name's letter.</span>
            }
          </div>
          <label class="field">
            <span class="field__label">Website <em>the {{ spec().singular }}'s own site</em></span>
            <input class="input" type="url" inputmode="url" [value]="d().websiteUrl" (input)="setSite(text($event))" placeholder="https://"
                   [attr.aria-invalid]="!!err('websiteUrl')" />
            @if (err('websiteUrl'); as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
          </label>
        </div>
        <div class="field">
          <span class="field__label">Keys the site knows <em>{{ keyFilter() ? 'matching what you typed' : 'pick one' }}</em></span>
          <div class="txf__keys" role="group" aria-label="Icon keys">
            @for (k of keys(); track k) {
              <button type="button" class="txf__key" [class.txf__key--on]="k === d().icon.trim().toLowerCase()"
                      [attr.aria-pressed]="k === d().icon.trim().toLowerCase()" (click)="setIcon(k)">
                <folio-brand [icon]="k" [name]="k" /><span>{{ k }}</span>
              </button>
            }
          </div>
        </div>
        @if (mode() === 'edit' && !spec().presentationReadable) {
          <p class="field__help">The API does not send a {{ spec().singular }}'s stored site and icon back. Leave both untouched to keep them; anything typed here replaces them, and clearing both after typing removes them.</p>
        }
      }

      <div class="actions">
        <button class="button" type="submit" [disabled]="busy()">{{ busy() ? 'Saving…' : mode() === 'add' ? 'Add' : 'Save' }}</button>
        <button class="button button--quiet" type="button" (click)="cancel.emit()" [disabled]="busy()">Cancel</button>
        @if (err('form'); as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
      </div>
    </form>
  `,
  styles: `
    .txf { display: grid; gap: var(--folio-space-3); }
    .txf code { font-family: var(--folio-font-mono); }
    .txf__icon { display: flex; align-items: center; gap: var(--folio-space-2); }
    .txf__icon folio-brand { --brand-size: 40px; }
    .txf__keys { display: flex; flex-wrap: wrap; gap: var(--folio-space-1); max-block-size: 9.5rem; overflow-y: auto; }
    .txf__key {
      display: inline-flex; align-items: center; gap: var(--folio-space-1);
      font: inherit; font-family: var(--folio-font-mono); font-size: var(--folio-step--1);
      color: var(--folio-text-muted); background: transparent;
      border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2);
      padding: 2px var(--folio-space-2) 2px 2px; min-block-size: 32px; cursor: pointer;
    }
    .txf__key folio-brand { --brand-size: 24px; }
    .txf__key:hover { color: var(--folio-text); border-color: var(--folio-text); }
    .txf__key--on { color: var(--folio-text); border-color: var(--folio-text); background: color-mix(in oklab, var(--folio-text) 6%, transparent); }
    .txf__key:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 1px; }
  `
})
export class TaxonomyForm {
  readonly spec = input.required<KindSpec>();
  readonly initial = input.required<Draft>();
  readonly mode = input<'add' | 'edit'>('add');
  readonly busy = input(false);
  /** The API's refusal of the last save, already placed on a field. */
  readonly problem = input<FieldProblem | null>(null);

  readonly save = output<Draft>();
  readonly cancel = output<void>();

  readonly d = linkedSignal(() => ({ ...this.initial() }));
  private readonly tried = signal(false);
  private readonly nameInput = viewChild<ElementRef<HTMLInputElement>>('nameInput');

  readonly slugMax = SLUG_MAX;
  readonly iconMax = ICON_MAX;
  readonly iconId = `txf-icon-${Math.random().toString(36).slice(2, 8)}`;

  /** What the address becomes once stored; for an optional one left empty, the name's. */
  readonly normalised = computed(() => {
    const v = this.d();
    return slugify(this.spec().slugOptional && !v.slug.trim() ? v.name : v.slug);
  });

  readonly known = computed(() => isKnownBrandKey(this.d().icon));
  readonly keyFilter = computed(() => {
    const q = this.d().icon.trim().toLowerCase();
    return q && !isKnownBrandKey(q) ? q : '';
  });
  /** What was typed narrows the keys; with nothing typed, the ones the name suggests lead. */
  readonly keys = computed(() => {
    const all = [...BRAND_KEYS.glyphs, ...BRAND_KEYS.tints].sort();
    const q = this.keyFilter();
    const hits = q ? all.filter(k => k.includes(q)) : [];
    if (hits.length) return hits;
    const name = brandKeyOf(this.d().name);
    if (!name || q) return all;
    const near = all.filter(k => k.startsWith(name.slice(0, 4)) || name.startsWith(k));
    return [...near, ...all.filter(k => !near.includes(k))];
  });

  /** The domain's own checks, run here so a plain mistake never makes a round trip. */
  private readonly local = computed<Partial<Record<FieldKey, string>>>(() => {
    const v = this.d();
    const s = this.spec();
    const out: Partial<Record<FieldKey, string>> = {};
    const name = v.name.trim();
    if (!name) out.name = 'A name is required.';
    else if (name.length > s.nameMax) out.name = `At most ${s.nameMax} characters.`;

    const slug = this.normalised();
    if (!(s.slugOptional && !v.slug.trim() && !name)) {
      if (slug.length < SLUG_MIN) out.slug = `The address needs at least ${SLUG_MIN} latin letters or digits${s.slugOptional && !v.slug.trim() ? ' - the name has too few, so write one' : ''}.`;
      else if (slug.length > SLUG_MAX) out.slug = `At most ${SLUG_MAX} characters.`;
    }

    if (s.categories && !s.categories.includes(v.category)) out.category = 'Pick a category.';
    if (s.hasOrder && (!Number.isInteger(v.order) || v.order < 0)) out.order = 'A whole number, 0 or more.';

    if (s.hasPresentation) {
      if (v.icon.trim().length > ICON_MAX) out.icon = `At most ${ICON_MAX} characters.`;
      const url = v.websiteUrl.trim();
      if (url && !isWebUrl(url)) out.websiteUrl = 'A full address starting with https:// or http://.';
    }
    return out;
  });

  constructor() {
    afterNextRender(() => this.nameInput()?.nativeElement.focus());
  }

  /** The local check once a save was tried, else the API's refusal for that field. */
  err(field: FieldKey): string | null {
    if (this.tried()) {
      const mine = this.local()[field];
      if (mine) return mine;
    }
    const p = this.problem();
    return p && p.field === field ? p.text : null;
  }

  label(c: string): string { return categoryLabel(c); }

  patch(change: Partial<Draft>): void { this.d.update(v => ({ ...v, ...change })); }

  setName(name: string): void {
    this.d.update(v => ({ ...v, name, slug: v.slugTouched ? v.slug : slugify(name) }));
  }
  setSlug(slug: string): void {
    // Emptying the field hands the address back to the name.
    this.d.update(v => ({ ...v, slug, slugTouched: slug.trim() !== '' }));
    if (!slug.trim()) this.d.update(v => ({ ...v, slug: this.spec().slugOptional ? '' : slugify(v.name) }));
  }
  setIcon(icon: string): void { this.patch({ icon, presentationTouched: true }); }
  setSite(websiteUrl: string): void { this.patch({ websiteUrl, presentationTouched: true }); }

  submit(e: Event): void {
    e.preventDefault();
    this.tried.set(true);
    if (Object.keys(this.local()).length) return;
    this.save.emit({ ...this.d() });
  }

  text(e: Event): string { return (e.target as HTMLInputElement | HTMLSelectElement).value; }
  num(e: Event): number { const n = (e.target as HTMLInputElement).valueAsNumber; return Number.isNaN(n) ? -1 : n; }
}

function isWebUrl(raw: string): boolean {
  try {
    const u = new URL(raw);
    return u.protocol === 'https:' || u.protocol === 'http:';
  } catch {
    return false;
  }
}
