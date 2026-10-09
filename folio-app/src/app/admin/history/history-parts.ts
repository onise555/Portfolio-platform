import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { Icon } from 'design';
import type { Discipline } from '../admin-api';
import type { ListEditor, Row } from './list-editor';

/**
 * The pieces every history screen repeats: the controls on a row, the practice checkboxes, the reading and failed states, and the save bar.
 *
 * They take the screen's own `ListEditor` rather than a dozen inputs and outputs, because the
 * screen already holds the state they show; passing it whole keeps one source of truth and keeps
 * six templates from wiring the same twelve bindings.
 */

/** The shared look of a list and its rows. One string, read by every screen's `styles`. */
export const HISTORY_STYLES = `
  .entries { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
  .entry {
    display: grid; gap: 16px; padding: 10px 12px 10px 14px;
    border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-surface);
  }
  .entry--open { padding: 12px 16px 20px; border-color: var(--folio-control); }
  .entry__head { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px 12px; }
  .entry__head > folio-row-tools { margin-inline-start: auto; }
  .entry__name {
    display: flex; align-items: center; gap: 12px; flex: 1 1 16rem; min-inline-size: 0; margin: 0; padding: 4px 0;
    border: 0; background: none; font: inherit; text-align: start; color: inherit; cursor: pointer;
  }
  .entry__name:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: 6px; }
  .entry__name:hover .entry__words b { color: var(--folio-accent); }
  .entry__words { display: grid; gap: 2px; min-inline-size: 0; }
  .entry__words b { font-size: 14.5px; font-weight: 600; line-height: 1.35; color: var(--folio-text-title); overflow-wrap: anywhere; }
  .entry__words small { font-size: 13px; line-height: 1.4; color: var(--folio-text-muted); overflow-wrap: anywhere; }
  .entry__n { min-inline-size: 1.5ch; font-family: var(--folio-font-mono); font-size: 12px; font-variant-numeric: tabular-nums; color: var(--folio-text-faint); }
  .entry__flag { flex-shrink: 0; padding: 2px 8px; border-radius: 999px; background: var(--admin-danger-soft); color: var(--admin-danger); font-size: 12px; font-weight: 500; white-space: nowrap; }
  .entry__side { display: grid; gap: var(--folio-space-3); align-content: start; }
  .entry__body { display: grid; gap: var(--folio-space-3); padding-block-start: 16px; border-block-start: 1px solid var(--folio-border); }
  @container admin-screen (min-width: 760px) { .entry__body--split { grid-template-columns: minmax(0, 1fr) 240px; column-gap: 24px; } }
  .entry__main { display: grid; gap: var(--folio-space-3); align-content: start; min-inline-size: 0; }
  .field-error { margin: 0; font-size: var(--folio-step--1); color: var(--admin-danger); }
  .count { font-variant-numeric: tabular-nums; }
`;

/** Up, down, open the entry's form, remove it - the last after a question in the shell's dialog. */
@Component({
  selector: 'folio-row-tools',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @let ed = editor();
    <div class="tools">
      @if (movable()) {
        <button type="button" class="ibtn ibtn--small" (click)="ed.move(index(), -1)" [disabled]="index() === 0" [attr.aria-label]="'Move ' + ed.noun + ' ' + (index() + 1) + ' up'"><folio-icon name="chevron-up" /></button>
        <button type="button" class="ibtn ibtn--small" (click)="ed.move(index(), 1)" [disabled]="index() === ed.rows().length - 1" [attr.aria-label]="'Move ' + ed.noun + ' ' + (index() + 1) + ' down'"><folio-icon name="chevron-down" /></button>
      }
      @if (foldable()) {
        <button type="button" class="button button--quiet button--small tools__open" (click)="ed.toggle(key())" [attr.aria-expanded]="ed.isOpen(key())">{{ ed.isOpen(key()) ? 'Close' : 'Edit' }}</button>
      }
      <button type="button" class="ibtn ibtn--small ibtn--danger" (click)="ed.askRemove(key())" [attr.aria-label]="'Remove ' + ed.noun + ' ' + (index() + 1)"><folio-icon name="trash" /></button>
    </div>
  `,
  styles: `
    .tools { display: flex; align-items: center; gap: 4px; }
    .tools__open { min-inline-size: 64px; margin-inline: 4px; }
  `
})
export class RowTools {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  readonly editor = input.required<ListEditor<any, Row>>();
  readonly index = input.required<number>();
  readonly key = input.required<number>();
  readonly movable = input(true);
  /** False for a list whose whole entry fits on its line, such as the languages. */
  readonly foldable = input(true);
}

/** The practices a row belongs to; at most `max`, the rest disabled once the cap is reached. */
@Component({
  selector: 'folio-discipline-checks',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <fieldset class="field picks">
      <legend class="field__label">Practices <em>{{ value().length }} of at most {{ max() }} - none means unattributed</em></legend>
      <div class="actions">
        @for (d of disciplines(); track d.id) {
          <label class="check">
            <input type="checkbox" [checked]="value().includes(d.id)" [disabled]="!value().includes(d.id) && atMax()" (change)="toggle(d.id)" />
            {{ d.name }}
          </label>
        } @empty {
          <span class="note">No practices exist yet.</span>
        }
      </div>
    </fieldset>
  `,
  styles: `.picks { border: 0; padding: 0; margin: 0; min-inline-size: 0; } .picks legend { padding: 0; margin-block-end: var(--folio-space-1); }`
})
export class DisciplineChecks {
  readonly disciplines = input.required<Discipline[]>();
  readonly value = input.required<string[]>();
  readonly max = input(5);
  readonly changed = output<string[]>();

  readonly atMax = computed(() => this.value().length >= this.max());

  toggle(id: string): void {
    const v = this.value();
    this.changed.emit(v.includes(id) ? v.filter(x => x !== id) : [...v, id]);
  }
}

/** Reading, failed with a way to try again, or the screen. */
@Component({
  selector: 'folio-load-state',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @let ed = editor();
    @switch (ed.phase()) {
      @case ('loading') { <p class="empty" role="status">Reading the {{ ed.plural }}…</p> }
      @case ('failed') {
        <div class="actions" role="alert">
          <p class="note note--bad">{{ ed.loadProblem() }}</p>
          <button type="button" class="button button--quiet" (click)="ed.retry()">Try again</button>
        </div>
      }
    }
  `
})
export class LoadState {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  readonly editor = input.required<ListEditor<any, Row>>();
}

/**
 * Add, the count against the cap, the unsaved mark, Save and its answer - and the question asked
 * when the owner tries to leave with changes unsent. Sticky at the foot of the viewport, so a
 * long list can be saved from anywhere in it.
 */
@Component({
  selector: 'folio-save-bar',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @let ed = editor();
    <div class="sbar" [class.sbar--dirty]="ed.dirty()">
      <div class="sbar__side">
        <button type="button" class="button button--quiet button--small" (click)="ed.add()" [disabled]="ed.full() || ed.phase() !== 'ready'"><folio-icon name="plus" />Add {{ article() }} {{ ed.noun }}</button>
        <span class="note count">{{ ed.rows().length }} of at most {{ ed.max }}</span>
        @if (ed.dirty()) { <span class="sbar__dirty" role="status"><span class="sbar__dot" aria-hidden="true"></span>Unsaved changes</span> }
      </div>
      <div class="sbar__side">
        @if (ed.checkNote(); as c) { <span class="note note--bad" role="status">{{ c }}</span> }
        @else if (ed.note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        @if (ed.dirty()) {
          <button type="button" class="button button--quiet button--small" (click)="ed.askUndo()" [disabled]="ed.busy()">Undo changes</button>
        }
        <button type="button" class="button button--small" (click)="ed.save()" [disabled]="!ed.dirty() || ed.busy()">{{ ed.busy() ? 'Saving…' : 'Save ' + label() }}</button>
      </div>
    </div>
  `,
  styles: `
    .sbar {
      position: sticky; inset-block-end: 0; z-index: 2;
      display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px 12px;
      padding: 10px 12px calc(10px + env(safe-area-inset-bottom, 0px)); border: 1px solid var(--folio-border); border-radius: 14px;
      background: color-mix(in oklab, var(--folio-surface) 94%, transparent); backdrop-filter: blur(12px); -webkit-backdrop-filter: blur(12px);
    }
    .sbar--dirty { border-color: var(--folio-control); box-shadow: 0 8px 24px rgb(11 12 15 / 0.12); }
    .sbar__side { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; }
    .sbar__dirty { display: inline-flex; align-items: center; gap: 8px; font-size: 13.5px; color: var(--folio-text-muted); }
    .sbar__dot { inline-size: 6px; block-size: 6px; border-radius: 50%; background: var(--admin-warn); }
    .count { font-variant-numeric: tabular-nums; }
  `
})
export class SaveBar {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  readonly editor = input.required<ListEditor<any, Row>>();
  /** What Save says it saves: "the experience". */
  readonly label = input('the list');

  readonly article = computed(() => (/^[aeiou]/i.test(this.editor().noun) ? 'an' : 'a'));
}
