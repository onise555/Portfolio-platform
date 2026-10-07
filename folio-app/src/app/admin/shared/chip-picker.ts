import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { Brand } from 'design';

/** One choice the picker offers: what it is called, and the mark it is known by when it has one. */
export interface ChipOption {
  id: string;
  name: string;
  /** A brand key for `folio-brand`; null shows the letter tile, undefined shows no mark at all. */
  icon?: string | null;
  /** A second line in the list: a category, a slug. */
  note?: string | null;
}

/**
 * Many ids from one list, shown as the names they stand for - the control every admin field uses
 * when it holds a list of vocabulary ids: a piece's tags, a code facet's stack, a film's tools.
 *
 * The choices are chips, each with its mark when the vocabulary has one and a button that takes
 * it off; "Add" opens the whole list with a filter on top, and what is already chosen is shown
 * ticked and taking it again takes it off. Order is the order of choosing, because a stack reads
 * in the order the owner names it. `max` is the domain's own limit, so the list stops offering
 * before the API would refuse.
 *
 * A host that can add to the vocabulary passes `create`: when the filter names something the
 * list does not have, the picker offers to add it, and what is added is chosen at once. The host
 * makes the call and puts the new option in its own list; the picker only asks and waits.
 */
@Component({
  selector: 'folio-chip-picker',
  imports: [Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="chips">
      <ul class="chips__on" [attr.aria-label]="label()">
        @for (c of chosen(); track c.id) {
          <li class="chip">
            @if (marks()) { <folio-brand [icon]="c.icon ?? null" [name]="c.name" /> }
            <span>{{ c.name }}</span>
            <button type="button" class="chip__x" (click)="toggle(c.id)" [attr.aria-label]="'Remove ' + c.name">×</button>
          </li>
        } @empty {
          <li class="note">{{ empty() }}</li>
        }
        @if (missing() > 0) { <li class="note note--bad">{{ missing() }} no longer in the vocabulary</li> }
      </ul>
      <div class="actions">
        <button type="button" class="button button--quiet" (click)="open.set(!open())" [attr.aria-expanded]="open()">{{ open() ? 'Close' : 'Add' }}</button>
        @if (max(); as m) { <span class="note">{{ count() }} of at most {{ m }}</span> }
      </div>
      @if (open()) {
        <div class="chips__panel">
          <input class="input" type="search" placeholder="Filter" [value]="query()" (input)="query.set(asInput($event).value)" [attr.aria-label]="'Filter ' + label()" />
          <ul class="chips__grid" role="listbox" aria-multiselectable="true" [attr.aria-label]="label()">
            @for (o of shown(); track o.id) {
              <li>
                <button type="button" class="chips__item" role="option" [attr.aria-selected]="isOn(o.id)" [class.chips__item--on]="isOn(o.id)"
                  [disabled]="!isOn(o.id) && full()" (click)="toggle(o.id)" [title]="o.note || o.name">
                  @if (marks()) { <folio-brand [icon]="o.icon ?? null" [name]="o.name" /> }
                  <span>{{ o.name }}</span>
                  @if (o.note) { <small>{{ o.note }}</small> }
                </button>
              </li>
            } @empty {
              <li class="empty">{{ options().length ? 'Nothing matches the filter.' : 'The vocabulary has nothing of this kind yet.' }}</li>
            }
          </ul>
          @if (canCreate()) {
            <div class="actions">
              <button type="button" class="button button--quiet" (click)="make()" [disabled]="creating() || full()">{{ creating() ? 'Adding…' : 'Add “' + query().trim() + '” as a new ' + noun() }}</button>
              @if (createProblem(); as p) { <span class="note note--bad" role="alert">{{ p }}</span> }
            </div>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .chips { display: grid; gap: var(--folio-space-2); }
    .chips__on { list-style: none; margin: 0; padding: 0; display: flex; flex-wrap: wrap; gap: var(--folio-space-1); align-items: center; }
    .chip { display: inline-flex; align-items: center; gap: var(--folio-space-1); padding: 2px 2px 2px var(--folio-space-2); border: 1px solid var(--folio-border); border-radius: 999px; background: var(--folio-bg); font-size: var(--folio-step--1); --brand-size: 20px; }
    .chip folio-brand { margin-inline-start: calc(var(--folio-space-1) * -1); }
    .chip__x { font: inherit; inline-size: 28px; block-size: 28px; border: 0; border-radius: 999px; background: none; color: var(--folio-text-muted); cursor: pointer; }
    .chip__x:hover { color: var(--folio-accent); }
    .chip__x:focus-visible { outline: 2px solid var(--folio-accent); }
    .chips__panel { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); }
    .chips__grid { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(160px, 1fr)); gap: var(--folio-space-1); max-block-size: 280px; overflow: auto; }
    .chips__item { display: grid; grid-template-columns: auto 1fr; align-items: center; column-gap: var(--folio-space-2); inline-size: 100%; min-block-size: 40px; padding: var(--folio-space-1) var(--folio-space-2); font: inherit; font-size: var(--folio-step--1); color: var(--folio-text); text-align: start; background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); cursor: pointer; --brand-size: 22px; }
    .chips__item:not(:has(folio-brand)) { grid-template-columns: 1fr; }
    .chips__item small { grid-column: -2; color: var(--folio-text-muted); font-size: 12px; }
    .chips__item span, .chips__item small { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .chips__item:hover:not(:disabled) { border-color: var(--folio-text); }
    .chips__item:disabled { opacity: 0.45; cursor: not-allowed; }
    .chips__item--on { outline: 2px solid var(--folio-accent); outline-offset: 1px; }
  `
})
export class ChipPicker {
  readonly options = input.required<ChipOption[]>();
  readonly value = input<readonly string[] | null | undefined>([]);
  readonly label = input('Choose');
  /** Show a brand mark beside each name. */
  readonly marks = input(false);
  readonly max = input<number | null>(null);
  readonly empty = input('Nothing chosen.');
  /** Adds a new entry to the vocabulary and answers it, or null; null hides the offer. */
  readonly create = input<((name: string) => Promise<ChipOption | null>) | null>(null);
  /** What a new entry is called in the offer: "tag", "tool". */
  readonly noun = input('entry');

  readonly changed = output<string[]>();

  readonly open = signal(false);
  readonly query = signal('');

  private readonly ids = computed(() => [...(this.value() ?? [])]);
  readonly count = computed(() => this.ids().length);
  readonly chosen = computed(() => {
    const byId = new Map(this.options().map(o => [o.id, o]));
    return this.ids().map(id => byId.get(id)).filter((o): o is ChipOption => !!o);
  });
  readonly missing = computed(() => this.options().length ? this.ids().length - this.chosen().length : 0);
  readonly full = computed(() => { const m = this.max(); return m !== null && this.ids().length >= m; });
  readonly shown = computed(() => {
    const q = this.query().trim().toLowerCase();
    const all = [...this.options()].sort((a, b) => a.name.localeCompare(b.name));
    return q ? all.filter(o => o.name.toLowerCase().includes(q) || (o.note ?? '').toLowerCase().includes(q)) : all;
  });

  readonly creating = signal(false);
  readonly createProblem = signal<string | null>(null);
  /** Offered when the host can create and the filter names nothing the list has. */
  readonly canCreate = computed(() => {
    const q = this.query().trim().toLowerCase();
    return !!this.create() && q.length > 0 && !this.options().some(o => o.name.toLowerCase() === q);
  });

  async make(): Promise<void> {
    const create = this.create();
    const name = this.query().trim();
    if (!create || !name) return;
    this.creating.set(true);
    this.createProblem.set(null);
    try {
      const made = await create(name);
      if (made) {
        this.query.set('');
        if (!this.isOn(made.id)) this.changed.emit([...this.ids(), made.id]);
      }
    } catch (e) {
      const p = (e ?? {}) as { detail?: string | null; title?: string };
      this.createProblem.set(p.detail || p.title || 'It could not be added.');
    } finally {
      this.creating.set(false);
    }
  }

  isOn(id: string): boolean { return this.ids().includes(id); }

  toggle(id: string): void {
    const now = this.ids();
    this.changed.emit(now.includes(id) ? now.filter(x => x !== id) : [...now, id]);
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
