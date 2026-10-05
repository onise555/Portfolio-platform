import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { SystemNav } from './system-nav';
import { ErrorEntry, SystemApi } from './system-api';

/**
 * The error contract, browsable: every code the API can answer with, its HTTP status and the
 * sentence that goes with it. The screens branch on these codes, so this is the list a refusal
 * seen anywhere in the admin can be looked up in. Search matches the code, the module and the
 * words; a status narrows it further.
 */
@Component({
  selector: 'folio-admin-error-catalogue',
  imports: [SystemNav],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Error codes</h1>
          <p class="screen__lead">{{ all().length }} codes, each a contract: the code, the status it answers with, and what it means.</p>
        </div>
      </header>
      <folio-system-nav />

      <div class="actions">
        <input class="input" style="inline-size: min(100%, 24rem)" type="search" placeholder="Search codes and sentences" aria-label="Search the error codes" [value]="query()" (input)="query.set(asInput($event).value)" />
        <select class="input" style="inline-size:auto" aria-label="Module" (change)="module.set(asSelect($event).value)">
          <option value="" [selected]="!module()">Every module</option>
          @for (m of modules(); track m) { <option [value]="m" [selected]="m === module()">{{ m }}</option> }
        </select>
        <select class="input" style="inline-size:auto" aria-label="Status" (change)="status.set(asSelect($event).value)">
          <option value="" [selected]="!status()">Every status</option>
          @for (s of statuses(); track s) { <option [value]="s" [selected]="s === status()">{{ s }}</option> }
        </select>
        <span class="note">{{ shown().length }} shown</span>
      </div>

      @if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
      } @else if (all().length) {
        <table class="table">
          <thead><tr><th>Code</th><th>Status</th><th>Meaning</th></tr></thead>
          <tbody>
            @for (e of shown(); track e.code) {
              <tr><td class="code">{{ e.code }}</td><td><span class="state">{{ e.status }}</span> {{ e.title }}</td><td>{{ e.message }}</td></tr>
            } @empty {
              <tr><td colspan="3" class="empty">Nothing matches.</td></tr>
            }
          </tbody>
        </table>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `.code { font-family: var(--folio-font-mono); white-space: nowrap; }`
})
export class ErrorCatalogue {
  private readonly api = inject(SystemApi);

  readonly all = signal<ErrorEntry[]>([]);
  readonly problem = signal<string | null>(null);
  readonly query = signal('');
  readonly module = signal('');
  readonly status = signal('');

  readonly modules = computed(() => [...new Set(this.all().map(e => e.module))].sort());
  readonly statuses = computed(() => [...new Set(this.all().map(e => String(e.status)))].sort());
  readonly shown = computed(() => {
    const q = this.query().trim().toLowerCase();
    return this.all().filter(e =>
      (!this.module() || e.module === this.module())
      && (!this.status() || String(e.status) === this.status())
      && (!q || e.code.includes(q) || e.message.toLowerCase().includes(q) || e.title.toLowerCase().includes(q)));
  });

  constructor() {
    firstValueFrom(this.api.errors()).then(list => this.all.set(list), (e: Partial<ApiProblem>) =>
      this.problem.set(e.detail || e.title || 'The catalogue could not be read.'));
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
}
