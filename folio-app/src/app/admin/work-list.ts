import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import { firstValueFrom } from 'rxjs';
import { AdminEnums } from './shared/enums';
import { ApiProblem, WorkItemSummary } from '../core/api/models';
import { AdminApi } from './admin-api';
import { AdminSession } from './admin-session';

/**
 * Every piece, published or not, with what can be done to it from a list: open it, publish
 * it, take it down. Publishing needs a cover and a block; the API says so when it refuses, and
 * the refusal is shown beside the row it belongs to. A new piece starts blank or from a
 * repository; the bin holds what was taken out of this list.
 *
 * Narrowed on the server: by state, by words in the title or summary, by kind - "the drafts
 * that mention Unity" is one request - and paged. A draft that will publish itself says when.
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
          <p class="screen__lead">{{ total() }} {{ narrowed() ? 'matching' : '' }} pieces. A piece is on the site once it has a cover, a block and is published.</p>
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/work/bin">Bin</a>
          <a class="button button--quiet" routerLink="/admin/work/from-repository">From a repository</a>
          <a class="button" routerLink="/admin/work/new">New piece</a>
        </div>
      </header>

      <div class="actions" role="search">
        <input class="input" type="search" placeholder="Words in the title or summary" aria-label="Words in the title or summary"
               [value]="words()" (input)="words.set(text($event)); pageNumber.set(1)" maxlength="100" style="inline-size: min(24rem, 100%)" />
        <select class="input" style="inline-size:auto" aria-label="State" (change)="state.set(text($event)); pageNumber.set(1)">
          <option value="" [selected]="!state()">Every state</option>
          @for (s of states; track s) { <option [value]="s" [selected]="s === state()">{{ s }}</option> }
        </select>
        <select class="input" style="inline-size:auto" aria-label="Kind" (change)="facet.set(text($event)); pageNumber.set(1)">
          <option value="" [selected]="!facet()">Every kind</option>
          @for (f of facets; track f) { <option [value]="f" [selected]="f === facet()">{{ f }}</option> }
        </select>
        @if (narrowed()) { <button class="button button--quiet" type="button" (click)="clear()">Clear</button> }
      </div>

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
                <td>
                  <span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span>
                  @if (w.scheduledPublishAt) { <br /><small class="note">Publishes {{ w.scheduledPublishAt | date: 'd MMM yyyy, HH:mm' }}</small> }
                </td>
                <td>{{ w.publishedAt ? (w.publishedAt | date: 'd MMM yyyy') : '—' }}</td>
                <td class="actions">
                  @if (w.state === 'Published') {
                    <button class="button button--quiet" type="button" (click)="unpublish(w)" [disabled]="busy() === w.id">Take down</button>
                    <button class="button button--quiet" type="button" (click)="archive(w)" [disabled]="busy() === w.id" title="Finished: off the site and out of the index, kept as it is, publishable again">Archive</button>
                  } @else {
                    <button class="button button--quiet" type="button" (click)="publish(w)" [disabled]="busy() === w.id">Publish</button>
                  }
                  @if (notes()[w.id]; as n) { <span class="note note--bad">{{ n }}</span> }
                </td>
              </tr>
            }
          </tbody>
        </table>
        @if (page(); as p) {
          @if (p.totalPages > 1) {
            <div class="actions">
              <button class="button button--quiet" type="button" [disabled]="!p.hasPrevious" (click)="pageNumber.set(p.pageNumber - 1)">Previous</button>
              <span class="note">Page {{ p.pageNumber }} of {{ p.totalPages }}</span>
              <button class="button button--quiet" type="button" [disabled]="!p.hasNext" (click)="pageNumber.set(p.pageNumber + 1)">Next</button>
            </div>
          }
        }
      } @else if (loaded() && narrowed()) {
        <p class="empty">Nothing matches. <button class="button button--quiet" type="button" (click)="clear()">Clear the filters</button></p>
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

  private readonly enums = inject(AdminEnums);

  readonly words = signal('');
  readonly state = signal('');
  readonly facet = signal('');
  readonly pageNumber = signal(1);
  readonly narrowed = computed(() => !!(this.words().trim() || this.state() || this.facet()));

  get states() { return this.enums.values('PublicationState', ['Draft', 'Published', 'Archived']); }
  get facets() { return this.enums.values('FacetKind', ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance']); }

  private readonly reload = signal(0);
  readonly page = toSignal(
    toObservable(computed(() => ({
      id: this.session.portfolio()?.id, n: this.reload(), q: this.words().trim(), state: this.state(), facet: this.facet(), page: this.pageNumber()
    }))).pipe(
      // Words are typed a letter at a time; the request waits for a pause.
      debounceTime(200),
      distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
      switchMap(({ id, q, state, facet, page }) =>
        id ? this.api.work(id, page, 50, { q, state, facets: facet ? [facet] : null }).pipe(catchError(() => of(null))) : of(null))
    ),
    { initialValue: null }
  );

  readonly loaded = computed(() => this.page() !== null);
  readonly items = computed<WorkItemSummary[]>(() => this.page()?.items ?? []);
  readonly total = computed(() => this.page()?.totalCount ?? 0);

  clear(): void {
    this.words.set('');
    this.state.set('');
    this.facet.set('');
    this.pageNumber.set(1);
  }

  text(e: Event): string { return (e.target as HTMLInputElement).value; }
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  async publish(w: WorkItemSummary): Promise<void> { await this.act(w, () => this.api.publish(w.id)); }
  async unpublish(w: WorkItemSummary): Promise<void> { await this.act(w, () => this.api.unpublish(w.id)); }

  /** Files a published piece away as finished - not a draft to come back to, not a deletion. */
  async archive(w: WorkItemSummary): Promise<void> { await this.act(w, () => this.api.archive(w.id)); }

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
