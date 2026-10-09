import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import type { MediaAsset } from '../../admin-api';
import { MediaPicker } from '../../shared/media-picker';
import { FACET_STYLES } from './facet-styles';
import { BoardDraft, BoardItemDraft, BoardsFacet, FACET_LIMITS, moved, textOf } from './facets-api';

/**
 * Boards: the folders of pictures kept with a piece - a film's character sheets, locations and
 * style frames; a game's environments, UI and assets. Left, the boards in their order: pick one,
 * move it, rename it, keep it off the public page, or make a new one. Right, the chosen board's
 * pictures from the library in their order, each with an optional caption. A board may stay
 * empty while the owner fills it; the public page does not draw an empty or a private one.
 */
@Component({
  selector: 'folio-boards-facet-form',
  imports: [MediaPicker, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  styles: [FACET_STYLES, `
    .boards { display: grid; gap: 20px; }
    @media (min-width: 900px) { .boards { grid-template-columns: 240px minmax(0, 1fr); gap: 28px; align-items: start; } }
    .boards__list { display: grid; gap: 4px; align-content: start; }
    .boards__pick {
      display: flex; align-items: center; justify-content: space-between; gap: 10px;
      min-block-size: 40px; padding: 0 12px; border: 0; border-radius: 10px;
      background: transparent; color: var(--folio-text-muted); font: inherit; font-size: 0.9375rem; font-weight: 500; text-align: start; cursor: pointer;
    }
    .boards__pick:hover { background: var(--folio-raised); color: var(--folio-text-title); }
    .boards__pick--on { background: var(--folio-raised); color: var(--folio-text-title); }
    .boards__pick small { font-family: var(--folio-font-mono); font-size: 0.6875rem; color: var(--folio-text-faint); }
    .boards__new { display: grid; gap: 8px; margin-block-start: 12px; padding-block-start: 12px; border-block-start: 1px solid var(--folio-border); }
    .boards__edit { display: grid; gap: 16px; }
    .boards__head { display: flex; align-items: flex-end; gap: 12px; flex-wrap: wrap; }
    .boards__head .field { flex: 1 1 16rem; }
    .boards__pics { display: grid; grid-template-columns: repeat(auto-fill, minmax(11rem, 1fr)); gap: 12px; margin: 0; padding: 0; list-style: none; }
    .pic { display: grid; gap: 6px; padding: 10px; border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-surface); }
    .pic__bar { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
    .pic__n { margin: 0; font-family: var(--folio-font-mono); font-size: 0.75rem; color: var(--folio-text-faint); }
  `],
  template: `
    <div class="boards">
      <aside class="boards__list" aria-label="Boards">
        @for (b of boards(); track b.id; let i = $index) {
          <button type="button" class="boards__pick" [class.boards__pick--on]="i === selected()" (click)="selected.set(i)" [attr.aria-current]="i === selected() ? 'true' : null">
            <span>{{ b.title || 'Untitled board' }}@if (b.isPublic === false) { <small> · private</small> }</span>
            <small>{{ b.items.length }}</small>
          </button>
        }
        <div class="boards__new">
          <label class="field"><span class="field__label">New board</span>
            <input class="input" [attr.maxlength]="limits.title" placeholder="Characters, Locations, Style frames…" #title (keydown.enter)="$event.preventDefault(); add(title.value); title.value = ''" /></label>
          <button class="button button--quiet" type="button" (click)="add(title.value); title.value = ''" [disabled]="boards().length >= limits.boards">Add board</button>
          @if (boards().length >= limits.boards) { <p class="note">At most {{ limits.boards }} boards.</p> }
        </div>
      </aside>

      @if (board(); as b) {
        <div class="boards__edit">
          <div class="boards__head">
            <label class="field"><span class="field__label">Title <em>up to {{ limits.title }}</em></span>
              <input class="input" [attr.maxlength]="limits.title" [value]="b.title" (change)="set({ title: text($event) ?? '' })" /></label>
            <label class="check"><input type="checkbox" [checked]="b.isPublic !== false" (change)="set({ isPublic: checked($event) })" /> Shown on the public page</label>
            <span class="actions">
              <button class="ibtn ibtn--small" type="button" (click)="moveBoard(-1)" [disabled]="selected() === 0" aria-label="Move up"><folio-icon name="chevron-up" /></button>
              <button class="ibtn ibtn--small" type="button" (click)="moveBoard(1)" [disabled]="selected() === boards().length - 1" aria-label="Move down"><folio-icon name="chevron-down" /></button>
              <button class="button button--danger" type="button" (click)="removeBoard()">Remove board</button>
            </span>
          </div>

          <h4 class="sub">Pictures <span class="note count">{{ b.items.length }}; at most {{ limits.items }}</span></h4>
          <ol class="boards__pics">
            @for (it of b.items; track it.mediaId; let i = $index) {
              <li class="pic">
                <div class="pic__bar">
                  <p class="pic__n">{{ i + 1 }}.</p>
                  <span class="actions">
                    <button class="button button--quiet" type="button" (click)="move(i, -1)" [disabled]="i === 0" aria-label="Move earlier">↑</button>
                    <button class="button button--quiet" type="button" (click)="move(i, 1)" [disabled]="i === b.items.length - 1" aria-label="Move later">↓</button>
                    <button class="button button--danger" type="button" (click)="remove(i)" aria-label="Remove">×</button>
                  </span>
                </div>
                <folio-media-picker [value]="it.mediaId" [label]="'Picture ' + (i + 1)" (picked)="replace(i, $event)" />
                <label class="field"><span class="field__label">Caption <em>optional</em></span>
                  <input class="input" [attr.maxlength]="limits.caption" [value]="it.caption ?? ''" (change)="setItem(i, { caption: text($event) || null })" /></label>
              </li>
            }
          </ol>
          @if (duplicate()) { <p class="note note--bad">That picture is already on this board.</p> }
          <div class="field">
            <span class="field__label">Add a picture</span>
            @if (b.items.length < limits.items) {
              <folio-media-picker [value]="null" label="Add to the board" (picked)="addItem($event)" />
            } @else {
              <p class="note">The board is full.</p>
            }
          </div>
        </div>
      } @else {
        <p class="note">Make a board on the left - Characters, Locations, Style frames - and fill it with pictures from the library.</p>
      }
    </div>
  `
})
export class BoardsFacetForm {
  readonly value = input.required<BoardsFacet>();
  readonly changed = output<BoardsFacet>();

  readonly limits = FACET_LIMITS.boards;
  readonly text = textOf;

  readonly selected = signal(0);
  readonly duplicate = signal(false);

  readonly boards = computed(() => this.value().boards);
  readonly board = computed<BoardDraft | null>(() => this.boards()[Math.min(this.selected(), this.boards().length - 1)] ?? null);

  checked(e: Event): boolean { return (e.target as HTMLInputElement).checked; }

  private emit(boards: BoardDraft[]): void {
    this.duplicate.set(false);
    this.changed.emit({ boards: boards.map((b, i) => ({ ...b, order: i })) });
  }

  add(title: string): void {
    const name = title.trim();
    if (!name || this.boards().length >= this.limits.boards) return;
    this.emit([...this.boards(), { id: '', title: name, order: this.boards().length, isPublic: true, items: [] }]);
    this.selected.set(this.boards().length);
  }

  set(change: Partial<BoardDraft>): void {
    const i = this.selected();
    this.emit(this.boards().map((b, j) => (j === i ? { ...b, ...change } : b)));
  }

  moveBoard(by: number): void {
    const i = this.selected();
    this.emit(moved(this.boards(), i, by));
    this.selected.set(Math.max(0, Math.min(this.boards().length - 1, i + by)));
  }

  removeBoard(): void {
    const i = this.selected();
    this.emit(this.boards().filter((_, j) => j !== i));
    this.selected.set(Math.max(0, i - 1));
  }

  private items(): BoardItemDraft[] { return this.board()?.items ?? []; }
  private setItems(items: BoardItemDraft[]): void { this.set({ items: items.map((x, i) => ({ ...x, order: i })) }); }

  addItem(m: MediaAsset | null): void {
    if (!m) return;
    if (this.items().some(i => i.mediaId === m.id)) { this.duplicate.set(true); return; }
    this.setItems([...this.items(), { order: this.items().length, mediaId: m.id, caption: null }]);
  }
  replace(i: number, m: MediaAsset | null): void {
    if (!m) { this.remove(i); return; }
    if (this.items().some((x, j) => j !== i && x.mediaId === m.id)) { this.duplicate.set(true); return; }
    this.setItem(i, { mediaId: m.id });
  }
  setItem(i: number, change: Partial<BoardItemDraft>): void { this.setItems(this.items().map((x, j) => (j === i ? { ...x, ...change } : x))); }
  remove(i: number): void { this.setItems(this.items().filter((_, j) => j !== i)); }
  move(i: number, by: number): void { this.setItems(moved(this.items(), i, by)); }
}
