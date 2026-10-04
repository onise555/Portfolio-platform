import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, Discipline } from '../admin-api';
import { AdminSession } from '../admin-session';
import { PagesApi, Thread } from './pages-api';

/**
 * The throughlines: one skill each, claimed once and proved in at least two practices. The
 * list shows the claim and which practices its evidence spans, because that span is what makes
 * a thread a thread rather than a tag. Deleting one asks twice; nothing else refers to a thread,
 * so nothing else changes when it goes.
 *
 * Read from the portfolio export, the one owner route that lists threads.
 */
@Component({
  selector: 'folio-admin-thread-list',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Throughlines</h1>
          <p class="screen__lead">
            @if (threads(); as list) { {{ list.length }} throughlines. } Each one is a skill, proved by work from at least two practices.
          </p>
        </div>
        <a class="button" routerLink="/admin/threads/new">New throughline</a>
      </header>

      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }

      @if (threads(); as list) {
        @if (list.length) {
          <table class="table">
            <thead>
              <tr><th>Title and claim</th><th>Practices</th><th>Evidence</th><th>Order</th><th></th></tr>
            </thead>
            <tbody>
              @for (t of list; track t.id) {
                <tr>
                  <td><a [routerLink]="['/admin/threads', t.id]">{{ t.title }}</a><br /><small class="note">{{ t.claim }}</small></td>
                  <td>{{ practices(t) }}</td>
                  <td>{{ t.evidence.length }}</td>
                  <td>{{ t.order }}</td>
                  <td>
                    <div class="actions">
                      @if (confirming() === t.id) {
                        <button class="button button--danger" type="button" (click)="remove(t)" [disabled]="busy() === t.id">Yes, delete</button>
                        <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep</button>
                      } @else {
                        <button class="button button--danger" type="button" (click)="confirming.set(t.id)" [disabled]="busy() === t.id">Delete</button>
                      }
                    </div>
                    @if (notes()[t.id]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">No throughlines yet. Name a skill your work proves in more than one practice.</p>
        }
      } @else if (!problem()) {
        <p class="empty">Loading…</p>
      }
    </div>
  `
})
export class ThreadList {
  private readonly api = inject(PagesApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);

  readonly threads = signal<Thread[] | null>(null);
  readonly disciplines = signal<Discipline[]>([]);
  readonly problem = signal<string | null>(null);
  readonly busy = signal<string | null>(null);
  readonly confirming = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});
  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
    void firstValueFrom(this.admin.disciplines()).then(d => this.disciplines.set(d), () => { /* ids stay unnamed */ });
  }

  private async load(portfolioId: string): Promise<void> {
    try {
      const content = await firstValueFrom(this.api.content(portfolioId));
      this.threads.set([...content.threads].sort((a, b) => a.order - b.order || a.title.localeCompare(b.title)));
      this.problem.set(null);
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'The throughlines could not be read.');
    }
  }

  practices(t: Thread): string {
    const ids = [...new Set(t.evidence.map(e => e.disciplineId))];
    return ids.map(id => this.disciplines().find(d => d.id === id)?.name ?? '…').join(', ');
  }

  async remove(t: Thread): Promise<void> {
    const portfolioId = this.portfolioId();
    this.busy.set(t.id);
    this.notes.update(n => ({ ...n, [t.id]: '' }));
    try {
      await firstValueFrom(this.api.deleteThread(t.id));
      this.confirming.set(null);
      if (portfolioId) await this.load(portfolioId);
    } catch (e) {
      const p = e as ApiProblem;
      this.notes.update(n => ({ ...n, [t.id]: p.detail || p.title }));
    } finally {
      this.busy.set(null);
    }
  }
}
