import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { ErrorEntry, SystemApi } from './system-api';

import { SectionTabs } from '../shared/section-tabs';
/**
 * The error contract, browsable: every code the API can answer with, its HTTP status and the
 * sentence that goes with it. The screens branch on these codes, so this is the list a refusal
 * seen anywhere in the admin can be looked up in. Search matches the code, the module, the
 * reason and the words; a status narrows it further. The reason - the part after the module,
 * which decides the status - is shown in words beside each code.
 */
@Component({
  selector: 'folio-admin-error-catalogue',
  imports: [SectionTabs],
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
      <folio-admin-tabs />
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
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else if (all().length) {
        <table class="table">
          <thead><tr><th>Code</th><th>Reason</th><th>Status</th><th>Meaning</th></tr></thead>
          <tbody>
            @for (e of shown(); track e.code) {
              <tr><td class="code">{{ e.code }}</td><td>{{ reason(e.reason) }}</td><td class="status"><span class="state">{{ e.status }}</span><small>{{ e.title }}</small></td><td class="meaning">{{ e.message }}</td></tr>
            } @empty {
              <tr><td colspan="4" class="empty">Nothing matches. Clear the search or choose every module.</td></tr>
            }
          </tbody>
        </table>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    /* A code is one long word; on a narrow screen it breaks where it must rather than push the page sideways. */
    .code { font-family: var(--folio-font-mono); overflow-wrap: anywhere; min-inline-size: 12ch; }
    .status { white-space: nowrap; }
    .status small { white-space: normal; }
    .status small { display: block; margin-block-start: 4px; font-size: 12.5px; color: var(--folio-text-muted); }
    .table td.meaning { color: var(--folio-text); }
  `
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
      && (!q || e.code.includes(q) || e.reason.includes(q) || e.message.toLowerCase().includes(q) || e.title.toLowerCase().includes(q)));
  });

  constructor() { this.load(); }

  load(): void {
    this.problem.set(null);
    firstValueFrom(this.api.errors()).then(list => this.all.set(list), (e: Partial<ApiProblem>) =>
      this.problem.set(e.detail || e.title || 'The catalogue could not be read.'));
  }

  /** "already_published" as "already published". */
  reason(r: string): string { return r.replace(/_/g, ' '); }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
}
