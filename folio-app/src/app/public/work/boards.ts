import { ChangeDetectionStrategy, Component, ElementRef, computed, input, signal, viewChild } from '@angular/core';
import { Icon } from 'design';
import { MediaRef } from '../../core/api/models';
import type { components } from '../../core/api/schema';

type Schemas = components['schemas'];
import { Media } from '../media/media';
import { TPipe } from '../copy-pipe';

/** The boards facet as the public read carries it: the owner's public, filled folders only. */
export type BoardsFacetDto = Schemas['BoardsFacetDto'];

interface Picture { mediaId: string; ref: MediaRef; caption: string | null }
interface BoardView { id: string; title: string; pictures: Picture[] }

/**
 * The boards: the folders of pictures the owner keeps with a piece - a film's character sheets,
 * locations and style frames, a game's environments, UI and assets. Each board is a tab; the
 * chosen one is a grid of pictures with their captions, each opening full size in a viewer that
 * steps through the board with the arrow keys. Only boards with pictures are offered.
 */
@Component({
  selector: 'folio-facet-boards',
  imports: [Media, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (boards().length) {
      <section class="boards" id="boards" aria-labelledby="boards-title">
        <header class="boards__head">
          <h2 class="boards__title" id="boards-title">{{ 'Boards' | t }}</h2>
          <p class="boards__meta">{{ total() }} {{ total() === 1 ? ('picture' | t) : ('pictures' | t) }} · {{ boards().length }} {{ boards().length === 1 ? ('board' | t) : ('boards' | t) }}</p>
        </header>

        @if (boards().length > 1) {
          <div class="boards__tabs" role="tablist" [attr.aria-label]="'Boards' | t">
            @for (b of boards(); track b.id; let i = $index) {
              <button type="button" class="folio-chip" role="tab" [id]="'board-tab-' + b.id" [attr.aria-selected]="i === active()" [attr.aria-controls]="'board-' + b.id" (click)="active.set(i)">
                {{ b.title }} <small class="boards__count">{{ b.pictures.length }}</small>
              </button>
            }
          </div>
        }

        @if (current(); as b) {
          <div class="boards__grid" role="tabpanel" [id]="'board-' + b.id" [attr.aria-labelledby]="boards().length > 1 ? 'board-tab-' + b.id : null">
            @for (p of b.pictures; track p.mediaId; let i = $index) {
              <figure class="boards__item">
                <button type="button" class="boards__open" (click)="show(i)" [attr.aria-label]="'Open picture ' + (i + 1) + ' of ' + b.pictures.length + (p.ref.altText ? ': ' + p.ref.altText : '')">
                  <folio-media class="boards__media" [ref]="p.ref" sizes="(min-width: 1024px) 300px, (min-width: 600px) 33vw, 50vw" />
                </button>
                @if (p.caption) {
                  @let c = captionParts(p.caption);
                  <figcaption>@if (c.title) {<b>{{ c.title }}</b>}{{ c.rest }}</figcaption>
                }
              </figure>
            }
          </div>
        }
      </section>

      <dialog #viewer class="viewer" [attr.aria-label]="'Picture' | t" (close)="closed()" (click)="backdrop($event)" (keydown)="key($event)">
        @if (shown(); as p) {
          <div class="viewer__frame">
            <folio-media class="viewer__media" [ref]="p.ref" sizes="100vw" />
            <div class="viewer__bar">
              <p class="viewer__caption">{{ p.caption || p.ref.altText || '' }}<span class="viewer__n">{{ index() + 1 }} / {{ current().pictures.length }}</span></p>
              <div class="viewer__nav">
                <button type="button" class="folio-button folio-button--icon folio-button--small viewer__btn" (click)="step(-1)" [attr.aria-label]="'Previous picture' | t"><folio-icon name="chevron-left" /></button>
                <button type="button" class="folio-button folio-button--icon folio-button--small viewer__btn" (click)="step(1)" [attr.aria-label]="'Next picture' | t"><folio-icon name="chevron-right" /></button>
                <button type="button" class="folio-button folio-button--icon folio-button--small viewer__btn" (click)="close()" [attr.aria-label]="'Close' | t"><folio-icon name="close" /></button>
              </div>
            </div>
          </div>
        }
      </dialog>
    }
  `,
  styles: `
    :host { display: block; }
    .boards { display: grid; gap: 20px; scroll-margin-block-start: calc(var(--folio-header-height, 64px) + 16px); }
    .boards__head { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 8px 24px; }
    .boards__title { margin: 0; font-size: 1.5rem; font-weight: 600; letter-spacing: -0.02em; color: var(--folio-text-title); }
    .boards__meta { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .boards__tabs { display: flex; flex-wrap: wrap; gap: 8px; }
    .boards__count { font-family: var(--folio-font-mono); font-size: 0.6875rem; opacity: 0.7; }
    /* The sheet's .boards__grid: three to a row, 14 apart; two on a phone, 10 apart. */
    .boards__grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 14px; }
    @media (max-width: 600px) { .boards__grid { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; } }
    /* Each picture keeps its place at the top of its cell: stretched to a neighbour with a longer caption, the button centred its picture lower. */
    .boards__item { margin: 0; display: grid; gap: 8px; min-inline-size: 0; align-content: start; }
    .boards__open { display: block; inline-size: 100%; padding: 0; border: 0; background: none; cursor: zoom-in; border-radius: var(--folio-radius-media); overflow: hidden; }
    .boards__open:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 3px; }
    .boards__media { display: block; aspect-ratio: 4 / 5; background: var(--folio-raised); }
    .boards__media ::ng-deep img { inline-size: 100%; block-size: 100%; object-fit: cover; transition: scale 600ms var(--folio-ease); }
    .boards__open:hover .boards__media ::ng-deep img { scale: var(--folio-hover-scale); }
    figcaption { font-size: 0.84375rem; line-height: 1.45; color: var(--folio-text-muted); }
    figcaption b { display: block; font-size: 0.90625rem; font-weight: 600; color: var(--folio-text-title); }

    /* ---- the viewer: the picture on the night, the caption and the way through under it ------ */
    .viewer { inline-size: 100vw; max-inline-size: 100vw; block-size: 100dvh; max-block-size: 100dvh; margin: 0; padding: 0; border: 0; background: rgb(0 0 0 / 0.92); color: #fff; }
    .viewer::backdrop { background: transparent; }
    .viewer__frame { display: grid; grid-template-rows: minmax(0, 1fr) auto; block-size: 100dvh; }
    .viewer__media { display: grid; place-items: center; min-block-size: 0; padding: 16px; }
    .viewer__media ::ng-deep img { max-inline-size: 100%; max-block-size: calc(100dvh - 96px); inline-size: auto; block-size: auto; object-fit: contain; }
    .viewer__bar { display: flex; align-items: center; justify-content: space-between; gap: 16px; padding: 12px 16px calc(12px + env(safe-area-inset-bottom, 0px)); }
    .viewer__caption { margin: 0; display: flex; flex-wrap: wrap; gap: 4px 12px; font-size: 0.875rem; color: rgb(255 255 255 / 0.85); min-inline-size: 0; }
    .viewer__n { font-family: var(--folio-font-mono); font-size: 0.75rem; color: rgb(255 255 255 / 0.6); }
    .viewer__nav { display: flex; gap: 6px; flex: none; }
    .viewer__btn { border-color: rgb(255 255 255 / 0.3); background: rgb(255 255 255 / 0.08); color: #fff; }
    .viewer__btn:hover { border-color: rgb(255 255 255 / 0.6); background: rgb(255 255 255 / 0.16); color: #fff; }
  `
})
export class FacetBoards {
  /** "The keeper: front, three-quarter, profile" - the name in the ink, the note under it, as the sheet. */
  captionParts(text: string): { title: string; rest: string } {
    const i = text.indexOf(':');
    return i > 0 && i <= 40 ? { title: text.slice(0, i).trim(), rest: text.slice(i + 1).trim() } : { title: '', rest: text };
  }

  readonly facet = input.required<BoardsFacetDto>();
  /** Every asset the piece mentions, by id. */
  readonly media = input.required<ReadonlyMap<string, MediaRef>>();

  readonly active = signal(0);
  readonly index = signal(0);
  private readonly viewer = viewChild<ElementRef<HTMLDialogElement>>('viewer');

  /** The boards with pictures the piece's media can resolve, in the owner's order. */
  readonly boards = computed<BoardView[]>(() => {
    const media = this.media();
    return [...this.facet().boards]
      .filter(b => b.isPublic !== false)
      .sort((a, b) => a.order - b.order)
      .map(b => ({
        id: b.id,
        title: b.title,
        pictures: [...b.items].sort((a, c) => a.order - c.order)
          .map(i => ({ mediaId: i.mediaId, ref: media.get(i.mediaId), caption: i.caption ?? null }))
          .filter((p): p is Picture => !!p.ref)
      }))
      .filter(b => b.pictures.length > 0);
  });

  readonly total = computed(() => this.boards().reduce((n, b) => n + b.pictures.length, 0));
  readonly current = computed(() => this.boards()[Math.min(this.active(), this.boards().length - 1)] ?? null);
  readonly shown = computed(() => this.current()?.pictures[this.index()] ?? null);

  show(i: number): void {
    this.index.set(i);
    const d = this.viewer()?.nativeElement;
    if (d && !d.open) d.showModal();
  }

  close(): void {
    this.viewer()?.nativeElement.close();
  }

  closed(): void { /* the dialog closed itself (Escape); nothing to restore */ }

  step(by: number): void {
    const n = this.current()?.pictures.length ?? 0;
    if (!n) return;
    this.index.set(((this.index() + by) % n + n) % n);
  }

  key(event: KeyboardEvent): void {
    if (event.key === 'ArrowLeft') { event.preventDefault(); this.step(-1); }
    if (event.key === 'ArrowRight') { event.preventDefault(); this.step(1); }
  }

  /** A press on the night around the picture closes the viewer. */
  backdrop(event: MouseEvent): void {
    if (event.target === this.viewer()?.nativeElement) this.close();
  }
}
