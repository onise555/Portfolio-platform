import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { LIMITS, SiteApi, allWork, problemText } from './site-api';

/**
 * The few pieces Home leads with, in order.
 *
 * The API holds at most four, without repeats, and in the order sent - so this is a short ordered
 * list beside the whole body of work to pick from. The public Work band puts these first among
 * what it shows; it only ever shows published pieces, so a draft may be chosen here but will not
 * appear until it is published, and the row says so. An id the API still holds for a piece that
 * is gone is shown as such and can be dropped.
 */
@Component({
  selector: 'folio-admin-showcase',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Showcase</h1>
          <p class="screen__lead">The pieces Home leads with, first to last. At most {{ max }}.</p>
        </div>
      </header>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (work() === null) {
        <p class="empty">Loading…</p>
      } @else {
        <section class="panel" aria-labelledby="sc-chosen">
          <h2 class="panel__title" id="sc-chosen">Leading with {{ chosen().length }} of {{ max }}</h2>
          @if (chosen().length) {
            <table class="table">
              <thead><tr><th>#</th><th>Piece</th><th>State</th><th></th></tr></thead>
              <tbody>
                @for (id of chosen(); track id; let i = $index, first = $first, last = $last) {
                  <tr>
                    <td>{{ i + 1 }}</td>
                    @if (byId().get(id); as w) {
                      <td>{{ w.title }}<br /><small class="note">/work/{{ w.slug }}</small></td>
                      <td>
                        <span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span>
                        @if (w.state !== 'Published') { <br /><small class="note">not shown until published</small> }
                      </td>
                    } @else {
                      <td colspan="2"><span class="note note--bad">A piece that is no longer in the work list</span></td>
                    }
                    <td class="actions">
                      <button class="button button--quiet" type="button" (click)="move(i, -1)" [disabled]="first" aria-label="Move up">Up</button>
                      <button class="button button--quiet" type="button" (click)="move(i, 1)" [disabled]="last" aria-label="Move down">Down</button>
                      <button class="button button--quiet" type="button" (click)="drop(id)">Take out</button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">Nothing chosen: Home's Work band shows the work in its usual order.</p>
          }
          @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions">
            <button class="button" type="button" (click)="save()" [disabled]="busy() || !dirty()">Save the showcase</button>
            @if (dirty()) { <button class="button button--quiet" type="button" (click)="chosen.set(saved())" [disabled]="busy()">Discard changes</button> }
          </div>
        </section>

        <section class="panel" aria-labelledby="sc-pick">
          <h2 class="panel__title" id="sc-pick">The work</h2>
          @if (rest().length) {
            <table class="table">
              <thead><tr><th>Piece</th><th>Kind</th><th>State</th><th></th></tr></thead>
              <tbody>
                @for (w of rest(); track w.id) {
                  <tr>
                    <td>{{ w.title }}<br /><small class="note">/work/{{ w.slug }}</small></td>
                    <td>{{ w.facets.join(', ') || '—' }}</td>
                    <td><span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span></td>
                    <td class="actions"><button class="button button--quiet" type="button" (click)="pick(w.id)" [disabled]="full()">Lead with this</button></td>
                  </tr>
                }
              </tbody>
            </table>
            @if (full()) { <p class="note">The showcase is full; take one out to add another.</p> }
          } @else if (work()!.length) {
            <p class="empty">Every piece is in the showcase.</p>
          } @else {
            <p class="empty">No work yet. Pieces appear here once they are created.</p>
          }
        </section>
      }
    </div>
  `
})
export class ShowcaseEditor {
  private readonly adminApi = inject(AdminApi);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  readonly max = LIMITS.showcase;
  readonly work = signal<WorkItemSummary[] | null>(null);
  readonly saved = signal<string[]>([]);
  readonly chosen = signal<string[]>([]);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly byId = computed(() => new Map((this.work() ?? []).map(w => [w.id, w])));
  readonly rest = computed(() => (this.work() ?? []).filter(w => !this.chosen().includes(w.id)));
  readonly full = computed(() => this.chosen().length >= LIMITS.showcase);
  readonly dirty = computed(() => this.chosen().join() !== this.saved().join());

  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
  }

  reload(): void {
    const id = this.portfolioId();
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      const [admin, work] = await Promise.all([firstValueFrom(this.adminApi.portfolio(id)), allWork(this.adminApi, id)]);
      this.work.set(work);
      this.saved.set([...admin.content.showcase]);
      this.chosen.set([...admin.content.showcase]);
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  pick(id: string): void {
    if (this.full()) return;
    this.chosen.update(c => (c.includes(id) ? c : [...c, id]));
    this.note.set(null);
  }

  drop(id: string): void {
    this.chosen.update(c => c.filter(x => x !== id));
    this.note.set(null);
  }

  move(i: number, by: -1 | 1): void {
    this.chosen.update(c => {
      const j = i + by;
      if (j < 0 || j >= c.length) return c;
      const next = [...c];
      [next[i], next[j]] = [next[j], next[i]];
      return next;
    });
    this.note.set(null);
  }

  async save(): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    this.busy.set(true);
    this.note.set(null);
    try {
      const ids = this.chosen();
      await firstValueFrom(this.api.setShowcase(id, ids));
      this.saved.set([...ids]);
      this.note.set({ text: 'The showcase is saved.', bad: false });
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }
}
