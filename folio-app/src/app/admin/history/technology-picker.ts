import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { Brand } from 'design';
import type { Technology } from './history-api';

/**
 * Choose one technology from the vocabulary, by its mark and its name.
 *
 * A native select cannot show a brand mark, and the mark is how an owner scans a list of fifty
 * technologies, so this is a small listbox instead: collapsed it is the current choice with its
 * mark, opened it is every technology with its mark and a filter on top. A technology another
 * skill already names is shown but not offered - the server takes each technology once.
 *
 * A host that can add to the vocabulary passes `create`: when the filter names a technology the
 * list does not have, the picker offers to add it under a category, and chooses it once added.
 */
@Component({
  selector: 'folio-technology-picker',
  imports: [Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="tech">
      <div class="tech__current">
        @if (current(); as t) {
          <folio-brand [icon]="t.icon ?? null" [name]="t.name" />
          <span class="tech__name">{{ t.name }}</span>
          <span class="note">{{ t.category }}</span>
        } @else if (value()) {
          <span class="note note--bad">A technology that is no longer in the vocabulary.</span>
        } @else {
          <span class="note">No technology chosen.</span>
        }
        <button type="button" class="button button--quiet" (click)="toggle()" [attr.aria-expanded]="open()">{{ open() ? 'Close' : (value() ? 'Change' : 'Choose') }}</button>
      </div>

      @if (open()) {
        <div class="tech__panel">
          <input class="input" type="search" placeholder="Filter by name or category" [value]="query()" (input)="query.set(asInput($event).value)" [attr.aria-label]="'Filter technologies for ' + label()" />
          <ul class="tech__grid" role="listbox" [attr.aria-label]="label()">
            @for (t of shown(); track t.id) {
              <li>
                <button type="button" class="tech__item" role="option" [attr.aria-selected]="t.id === value()" [class.tech__item--on]="t.id === value()"
                  [disabled]="t.id !== value() && taken().includes(t.id)" [title]="t.id !== value() && taken().includes(t.id) ? 'Already a skill' : t.category" (click)="choose(t)">
                  <folio-brand [icon]="t.icon ?? null" [name]="t.name" />
                  <span>{{ t.name }}</span>
                </button>
              </li>
            } @empty {
              <li class="empty">{{ technologies().length ? 'Nothing matches the filter.' : 'The vocabulary has no technologies yet.' }}</li>
            }
          </ul>
          @if (canCreate()) {
            <div class="actions">
              <select class="input tech__cat" (change)="category.set(asInput($event).value)" aria-label="Category of the new technology">
                @for (c of categories; track c.value) { <option [value]="c.value" [selected]="c.value === category()">{{ c.name }}</option> }
              </select>
              <button type="button" class="button button--quiet" (click)="make()" [disabled]="creating()">{{ creating() ? 'Adding…' : 'Add “' + query().trim() + '”' }}</button>
              @if (createProblem(); as p) { <span class="note note--bad" role="alert">{{ p }}</span> }
            </div>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .tech { display: grid; gap: var(--folio-space-2); }
    .tech__current { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2); }
    .tech__name { font-weight: 500; }
    .tech__panel { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); }
    .tech__grid { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); gap: var(--folio-space-1); max-block-size: 280px; overflow: auto; }
    .tech__item { display: flex; align-items: center; gap: var(--folio-space-2); inline-size: 100%; padding: var(--folio-space-1) var(--folio-space-2); font: inherit; font-size: var(--folio-step--1); color: var(--folio-text); text-align: start; background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); cursor: pointer; --brand-size: 22px; }
    .tech__item:hover:not(:disabled) { border-color: var(--folio-text); }
    .tech__item:disabled { opacity: 0.45; cursor: not-allowed; }
    .tech__item--on { outline: 2px solid var(--folio-accent); outline-offset: 1px; }
    .tech__item span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .tech__cat { inline-size: auto; }
  `
})
export class TechnologyPicker {
  readonly technologies = input.required<Technology[]>();
  readonly value = input<string | null>(null);
  /** Ids other rows already use. */
  readonly taken = input<(string | null)[]>([]);
  readonly label = input('Choose a technology');
  /** Adds a technology by name and category and answers it; null hides the offer. */
  readonly create = input<((name: string, category: string) => Promise<Technology | null>) | null>(null);

  readonly picked = output<Technology>();

  readonly open = signal(false);
  readonly query = signal('');

  readonly current = computed(() => this.technologies().find(t => t.id === this.value()) ?? null);
  readonly shown = computed(() => {
    const q = this.query().trim().toLowerCase();
    const all = [...this.technologies()].sort((a, b) => a.name.localeCompare(b.name));
    return q ? all.filter(t => t.name.toLowerCase().includes(q) || t.category.toLowerCase().includes(q)) : all;
  });

  readonly categories = [
    { value: 'Language', name: 'A language' }, { value: 'Framework', name: 'A framework' }, { value: 'Database', name: 'A database' },
    { value: 'Cloud', name: 'A cloud service' }, { value: 'DevOps', name: 'Build and delivery' }, { value: 'Testing', name: 'Testing' },
    { value: 'Ai', name: 'AI' }, { value: 'Other', name: 'Something else' }
  ];
  readonly category = signal('Framework');
  readonly creating = signal(false);
  readonly createProblem = signal<string | null>(null);
  readonly canCreate = computed(() => {
    const q = this.query().trim().toLowerCase();
    return !!this.create() && q.length > 0 && !this.technologies().some(t => t.name.toLowerCase() === q);
  });

  async make(): Promise<void> {
    const create = this.create();
    const name = this.query().trim();
    if (!create || !name) return;
    this.creating.set(true);
    this.createProblem.set(null);
    try {
      const made = await create(name, this.category());
      if (made) this.choose(made);
    } catch (e) {
      const p = (e ?? {}) as { detail?: string | null; title?: string };
      this.createProblem.set(p.detail || p.title || 'It could not be added.');
    } finally {
      this.creating.set(false);
    }
  }

  toggle(): void { this.open.set(!this.open()); }

  choose(t: Technology): void {
    this.picked.emit(t);
    this.open.set(false);
    this.query.set('');
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
