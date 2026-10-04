import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { SiteApi, Thread, reason, remote } from './site-api';

/**
 * The throughlines: each a claim and the pieces, across at least two practices, that prove it.
 * A thread has no draft state - it is on the site the moment it is saved and the portfolio is
 * published - so the list offers what there is: open it, delete it. Read from the export, which
 * answers whether or not the portfolio is published; the public list does not.
 */
@Component({
  selector: 'folio-site-threads',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Throughlines</h1>
          <p class="screen__lead">A claim, and the pieces that prove it across at least two practices. A throughline is on the site as soon as it is saved.</p>
        </div>
        <a class="button" routerLink="/admin/threads/new">New throughline</a>
      </header>

      @switch (threads().state) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
        }
        @case ('ready') {
          @if (items().length) {
            <table class="table">
              <thead>
                <tr><th>Title</th><th>Claim</th><th>Pieces</th><th>Order</th><th></th></tr>
              </thead>
              <tbody>
                @for (t of items(); track t.id) {
                  <tr>
                    <td><a [routerLink]="['/admin/threads', t.id]">{{ t.title }}</a><br /><small class="note">/threads/{{ t.slug }}</small></td>
                    <td class="claim">{{ t.claim }}</td>
                    <td>{{ t.evidence.length }}</td>
                    <td>{{ t.order }}</td>
                    <td class="actions">
                      <button class="button button--danger" type="button" (click)="remove(t)" [disabled]="busy() === t.id">Delete</button>
                      @if (notes()[t.id]; as n) { <span class="note note--bad">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">No throughlines yet. Start with a new one.</p>
          }
        }
      }
    </div>
  `,
  styles: `.claim { max-inline-size: 36ch; color: var(--folio-text-muted); }`
})
export class ThreadsList {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  private readonly source = remote(() => {
    const id = this.session.portfolio()?.id;
    return id ? this.api.export(id) : null;
  });
  readonly threads = this.source.value;
  readonly items = computed<Thread[]>(() => {
    const r = this.threads();
    return r.state === 'ready' ? [...r.data.threads].sort((a, b) => a.order - b.order) : [];
  });
  readonly problem = computed(() => { const r = this.threads(); return r.state === 'error' ? reason(r.problem) : ''; });
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  reload(): void { this.source.reload(); }

  async remove(t: Thread): Promise<void> {
    if (!confirm(`Delete "${t.title}"? The pieces it strings together stay.`)) return;
    this.busy.set(t.id);
    this.notes.update(n => ({ ...n, [t.id]: '' }));
    try {
      await firstValueFrom(this.api.deleteThread(t.id));
      this.reload();
    } catch (e) {
      this.notes.update(n => ({ ...n, [t.id]: reason(e) }));
    } finally {
      this.busy.set(null);
    }
  }
}
