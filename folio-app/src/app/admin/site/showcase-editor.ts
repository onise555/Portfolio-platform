import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { LIMITS, SiteApi, allWork, problemText } from './site-api';

import { SectionTabs } from '../shared/section-tabs';
/**
 * The few pieces the site puts first, in order.
 *
 * The API holds at most four, without repeats, in the order sent. Wherever the public site lists
 * work - every Work section on Home and the Work page - these come first, then the rest in their
 * usual order. Only published pieces are ever shown, so a draft may be pinned here but will not
 * appear until it is published, and the row says so. An id the API still holds for a piece that
 * is gone is shown as such and can be dropped.
 */
@Component({
  selector: 'folio-admin-showcase',
  imports: [SectionTabs, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Pinned work</h1>
          <p class="screen__lead">Pinned pieces come first wherever the site lists work: every Work section and the Work page. Up to {{ max }}.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (work() === null) {
        <p class="empty">Loading…</p>
      } @else {
        <section class="panel" aria-labelledby="sc-chosen">
          <h2 class="panel__title" id="sc-chosen">Pinned: {{ chosen().length }} of {{ max }}</h2>
          @if (chosen().length) {
            <ol class="list">
              @for (id of chosen(); track id; let i = $index, first = $first, last = $last) {
                <li class="item">
                  <span class="item__pos">{{ i + 1 }}</span>
                  @if (byId().get(id); as w) {
                    <span class="item__thumb">@if (thumb(w); as src) { <img [src]="src" alt="" loading="lazy" /> }</span>
                    <span class="item__text">
                      <a [routerLink]="['/admin/work', w.id]">{{ w.title }}</a>
                      <small class="note">
                        <span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span>
                        @if (w.state === 'Published') { <a [href]="'/work/' + w.slug" target="_blank" rel="noopener">See it on the site</a> }
                        @else { not shown until published }
                      </small>
                    </span>
                  } @else {
                    <span class="item__thumb"></span>
                    <span class="item__text note note--bad">A piece that is no longer in the work list</span>
                  }
                  <span class="actions">
                    <button class="ibtn ibtn--small" type="button" (click)="move(i, -1)" [disabled]="first" [attr.aria-label]="'Move ' + (i + 1) + ' up'"><folio-icon name="chevron-up" /></button>
                    <button class="ibtn ibtn--small" type="button" (click)="move(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + (i + 1) + ' down'"><folio-icon name="chevron-down" /></button>
                    <button class="button button--quiet button--small" type="button" (click)="drop(id)">Unpin</button>
                  </span>
                </li>
              }
            </ol>
          } @else {
            <p class="empty">Nothing pinned: the site lists work in its usual order. Pin a piece from the list below.</p>
          }
          <div class="actions">
            <button class="button" type="button" (click)="save()" [disabled]="busy() || !dirty()">Save the order</button>
            @if (dirty()) { <button class="button button--quiet" type="button" (click)="chosen.set(saved())" [disabled]="busy()">Discard changes</button> }
            @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          </div>
        </section>

        <section class="panel" aria-labelledby="sc-pick">
          <h2 class="panel__title" id="sc-pick">The rest of the work <em class="note">{{ count(rest().length, 'piece') }}</em></h2>
          @if (rest().length) {
            <ul class="list">
              @for (w of rest(); track w.id) {
                <li class="item">
                  <span class="item__thumb">@if (thumb(w); as src) { <img [src]="src" alt="" loading="lazy" /> }</span>
                  <span class="item__text">
                    <a [routerLink]="['/admin/work', w.id]">{{ w.title }}</a>
                    <small class="note"><span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span></small>
                  </span>
                  <span class="actions"><button class="button button--quiet button--small" type="button" (click)="pick(w.id)" [disabled]="full()"><folio-icon name="pin" />Pin</button></span>
                </li>
              }
            </ul>
            @if (full()) { <p class="note">Four pieces are pinned; unpin one to pin another.</p> }
          } @else if (work()!.length) {
            <p class="empty">Every piece is pinned.</p>
          } @else {
            <p class="empty">No work yet. Add a piece under <a routerLink="/admin/work">Work</a>, then pin it here.</p>
          }
        </section>
      }
    </div>
  `,
  styles: `
    .list { list-style: none; margin: 0; padding: 0; display: grid; }
    .item { display: grid; grid-template-columns: auto 64px minmax(0, 1fr); gap: var(--folio-space-2) var(--folio-space-3); align-items: center;
      padding-block: var(--folio-space-2); border-block-end: 1px solid var(--folio-border); }
    .item > .actions { grid-column: 1 / -1; justify-content: flex-end; }
    @media (min-width: 720px) { .item { grid-template-columns: auto 64px minmax(0, 1fr) auto; } .item > .actions { grid-column: auto; } }
    ul.list .item { grid-template-columns: 64px minmax(0, 1fr); }
    @media (min-width: 720px) { ul.list .item { grid-template-columns: 64px minmax(0, 1fr) auto; } }
    .item__pos { font-variant-numeric: tabular-nums; color: var(--folio-text-muted); inline-size: 1.5ch; }
    .item__thumb { inline-size: 64px; aspect-ratio: 4 / 3; border-radius: var(--folio-radius-1); background: var(--folio-bg); overflow: hidden; }
    .item__thumb img { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .item__text { display: grid; gap: 2px; min-inline-size: 0; }
    .item__text small { display: flex; gap: var(--folio-space-2); align-items: center; flex-wrap: wrap; }
    .panel__title em { font-style: normal; font-weight: 400; }
  `
})
export class ShowcaseEditor {
  private readonly adminApi = inject(AdminApi);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  readonly max = LIMITS.showcase;
  readonly count = count;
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

  private readonly guard = unsavedGuard(() => this.dirty(), 'the new order of the pinned work');
  askLeave() { return this.guard.ask(); }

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

  thumb(w: WorkItemSummary): string | null {
    return w.coverImage ? this.adminApi.mediaUrl(w.coverImage.storageKey) : null;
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
      this.note.set({ text: 'Saved.', bad: false });
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }
}
