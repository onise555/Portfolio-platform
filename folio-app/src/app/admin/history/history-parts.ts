import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import type { Discipline } from '../admin-api';
import type { ListEditor, Row } from './list-editor';

/**
 * The pieces every history screen repeats: the strip between the six lists, the controls on a
 * row, the practice checkboxes, the reading and failed states, and the save bar.
 *
 * They take the screen's own `ListEditor` rather than a dozen inputs and outputs, because the
 * screen already holds the state they show; passing it whole keeps one source of truth and keeps
 * six templates from wiring the same twelve bindings.
 */

/** The shared look of a list and its rows. One string, read by every screen's `styles`. */
export const HISTORY_STYLES = `
  .entries { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-3); }
  .entry { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
  .entry__head { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--folio-space-2); }
  .entry__name { margin: 0; font-weight: 500; font-size: var(--folio-step--1); display: inline-flex; align-items: center; gap: var(--folio-space-2); min-inline-size: 0; }
  .entry__name span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .entry__n { color: var(--folio-text-muted); font-variant-numeric: tabular-nums; }
  .entry__side { display: grid; gap: var(--folio-space-3); }
  @media (min-width: 720px) { .entry__body { display: grid; grid-template-columns: minmax(0, 1fr) 220px; gap: var(--folio-space-4); } }
  .entry__body { display: grid; gap: var(--folio-space-3); }
  .entry__main { display: grid; gap: var(--folio-space-3); align-content: start; }
  .field-error { margin: 0; font-size: var(--folio-step--1); color: var(--folio-accent); }
  .count { font-variant-numeric: tabular-nums; }
`;

@Component({
  selector: 'folio-history-nav',
  imports: [RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="tabs" aria-label="History">
      @for (t of tabs; track t.path) {
        <a [routerLink]="'/admin/history/' + t.path" routerLinkActive="on" ariaCurrentWhenActive="page">{{ t.label }}</a>
      }
    </nav>
  `,
  styles: `
    .tabs { display: flex; flex-wrap: wrap; gap: var(--folio-space-1); border-block-end: 1px solid var(--folio-border); padding-block-end: var(--folio-space-2); }
    .tabs a { padding: var(--folio-space-1) var(--folio-space-3); border-radius: var(--folio-radius-2); text-decoration: none; color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .tabs a:hover { color: var(--folio-text); }
    .tabs a.on { background: color-mix(in oklab, var(--folio-text) 8%, transparent); color: var(--folio-text); font-weight: 500; }
  `
})
export class HistoryNav {
  readonly tabs = [
    { path: 'experience', label: 'Experience' },
    { path: 'education', label: 'Education' },
    { path: 'certificates', label: 'Certificates' },
    { path: 'languages', label: 'Languages' },
    { path: 'skills', label: 'Skills' },
    { path: 'awards', label: 'Awards' }
  ];
}

/** Up, down, remove - and the second click remove needs. */
@Component({
  selector: 'folio-row-tools',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @let ed = editor();
    <div class="actions">
      @if (ed.confirming() === key()) {
        <span class="note note--bad">Remove this {{ ed.noun }}?</span>
        <button type="button" class="button button--danger" (click)="ed.remove(key())">Yes, remove</button>
        <button type="button" class="button button--quiet" (click)="ed.confirming.set(null)">Keep</button>
      } @else {
        @if (movable()) {
          <button type="button" class="button button--quiet" (click)="ed.move(index(), -1)" [disabled]="index() === 0" [attr.aria-label]="'Move ' + ed.noun + ' ' + (index() + 1) + ' up'">Up</button>
          <button type="button" class="button button--quiet" (click)="ed.move(index(), 1)" [disabled]="index() === ed.rows().length - 1" [attr.aria-label]="'Move ' + ed.noun + ' ' + (index() + 1) + ' down'">Down</button>
        }
        <button type="button" class="button button--danger" (click)="ed.askRemove(key())">Remove</button>
      }
    </div>
  `
})
export class RowTools {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  readonly editor = input.required<ListEditor<any, Row>>();
  readonly index = input.required<number>();
  readonly key = input.required<number>();
  readonly movable = input(true);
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
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @let ed = editor();
    <div class="bar" [class.bar--dirty]="ed.dirty()">
      @if (ed.leaving(); as answer) {
        <p class="note note--bad" role="alert">This list has unsaved changes. Leave and lose them?</p>
        <div class="actions">
          <button type="button" class="button button--danger" (click)="answer(true)">Yes, leave</button>
          <button type="button" class="button button--quiet" (click)="answer(false)">Stay</button>
        </div>
      } @else {
        <div class="actions">
          <button type="button" class="button button--quiet" (click)="ed.add()" [disabled]="ed.full() || ed.phase() !== 'ready'">Add {{ article() }} {{ ed.noun }}</button>
          <span class="note count">{{ ed.rows().length }} of at most {{ ed.max }}</span>
          @if (ed.dirty()) { <span class="state" role="status">Unsaved changes</span> }
        </div>
        <div class="actions">
          @if (ed.note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          @if (ed.dirty()) {
            @if (ed.confirmingUndo()) {
              <button type="button" class="button button--danger" (click)="ed.undo()">Yes, undo</button>
              <button type="button" class="button button--quiet" (click)="ed.confirmingUndo.set(false)">Keep</button>
            } @else {
              <button type="button" class="button button--quiet" (click)="ed.confirmingUndo.set(true)">Undo changes</button>
            }
          }
          <button type="button" class="button" (click)="ed.save()" [disabled]="!ed.dirty() || ed.busy()">{{ ed.busy() ? 'Saving…' : 'Save ' + label() }}</button>
        </div>
      }
    </div>
  `,
  styles: `
    .bar {
      position: sticky; inset-block-end: 0; z-index: 1;
      display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--folio-space-2);
      padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2);
      background: var(--folio-surface);
    }
    .bar--dirty { border-color: var(--folio-text); }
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
