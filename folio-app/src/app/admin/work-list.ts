import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, of, switchMap } from 'rxjs';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, WorkItemSummary } from '../core/api/models';
import { AdminApi } from './admin-api';
import { AdminSession } from './admin-session';

/**
 * Every piece, published or not, with what can be done to it from a list: open it, publish
 * it, take it down. Publishing needs a cover and a block; the API says so when it refuses, and
 * the refusal is shown beside the row it belongs to. A new piece starts blank or from a
 * repository; the bin holds what was taken out of this list.
 */
@Component({
  selector: 'folio-admin-work-list',
  imports: [RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Work</h1>
          <p class="screen__lead">{{ items().length }} pieces. A piece is on the site once it has a cover, a block and is published.</p>
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/work/bin">Bin</a>
          <a class="button button--quiet" routerLink="/admin/work/from-repository">From a repository</a>
          <a class="button" routerLink="/admin/work/new">New piece</a>
        </div>
      </header>

      @if (items().length) {
        <table class="table">
          <thead>
            <tr><th>Title</th><th>Kind</th><th>State</th><th>Published</th><th></th></tr>
          </thead>
          <tbody>
            @for (w of items(); track w.id) {
              <tr>
                <td><a [routerLink]="['/admin/work', w.id]">{{ w.title }}</a><br /><small class="note">/work/{{ w.slug }}</small></td>
                <td>{{ w.facets.join(', ') || '—' }}</td>
                <td><span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span></td>
                <td>{{ w.publishedAt ? (w.publishedAt | date: 'd MMM yyyy') : '—' }}</td>
                <td class="actions">
                  @if (w.state === 'Published') {
                    <button class="button button--quiet" type="button" (click)="unpublish(w)" [disabled]="busy() === w.id">Take down</button>
                  } @else {
                    <button class="button button--quiet" type="button" (click)="publish(w)" [disabled]="busy() === w.id">Publish</button>
                  }
                  @if (notes()[w.id]; as n) { <span class="note note--bad">{{ n }}</span> }
                </td>
              </tr>
            }
          </tbody>
        </table>
      } @else if (loaded()) {
        <p class="empty">Nothing yet. Start with a new piece.</p>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `
})
export class WorkList {
  private readonly api = inject(AdminApi);
  private readonly session = inject(AdminSession);

  private readonly reload = signal(0);
  private readonly page = toSignal(
    toObservable(computed(() => ({ id: this.session.portfolio()?.id, n: this.reload() }))).pipe(
      switchMap(({ id }) => (id ? this.api.work(id).pipe(catchError(() => of(null))) : of(null)))
    ),
    { initialValue: null }
  );

  readonly loaded = computed(() => this.page() !== null);
  readonly items = computed<WorkItemSummary[]>(() => this.page()?.items ?? []);
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  async publish(w: WorkItemSummary): Promise<void> { await this.act(w, () => this.api.publish(w.id)); }
  async unpublish(w: WorkItemSummary): Promise<void> { await this.act(w, () => this.api.unpublish(w.id)); }

  private async act(w: WorkItemSummary, call: () => ReturnType<AdminApi['publish']>): Promise<void> {
    this.busy.set(w.id);
    this.notes.update(n => ({ ...n, [w.id]: '' }));
    try {
      await firstValueFrom(call());
      this.reload.update(n => n + 1);
    } catch (e) {
      const p = e as ApiProblem;
      this.notes.update(n => ({ ...n, [w.id]: p.detail || p.title }));
    } finally {
      this.busy.set(null);
    }
  }
}
