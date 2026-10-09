import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked, viewChild, viewChildren } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { HistoryApi, type Award } from './history-api';
import { HISTORY_STYLES, LoadState, RowTools, SaveBar } from './history-parts';
import { ListEditor, RowErrors, Unsaved, date, nullable, only, problemText, required, webUrl } from './list-editor';

import { SectionTabs } from '../shared/section-tabs';
interface AwardRow {
  key: number;
  title: string;
  issuer: string;
  receivedOn: string;
  note: string;
  url: string;
}

/**
 * One piece's awards, edited in place under its row on the Awards screen.
 *
 * Read from the piece itself, because the work list does not carry them, and only when the
 * owner opens it. The server keeps awards newest first whatever order they are sent in, so
 * there is no moving rows here: after a save the rows settle into the order the page will
 * show. The issuer is required on the same terms as the title - an award nobody named is a
 * claim nobody can check.
 */
/** One list of awards, edited in place: the same rows for a piece's awards and for the owner's own. */
const AWARDS_TEMPLATE = `
    <div class="awards">
      <folio-load-state [editor]="this" />
      @if (phase() === 'ready') {
        <ol class="entries">
          @for (r of rows(); track r.key; let i = $index) {
            <li class="entry">
              <div class="entry__head">
                <p class="entry__name"><span class="entry__n">{{ i + 1 }}</span><span>{{ r.title || 'New award' }}{{ r.issuer ? ' · ' + r.issuer : '' }}</span></p>
                <folio-row-tools [editor]="this" [index]="i" [key]="r.key" [movable]="false" />
              </div>
              <div class="row row--2">
                <label class="field"><span class="field__label">Title</span>
                  <input class="input" [value]="r.title" (input)="patch(i, { title: val($event) })" maxlength="120" required />
                  @if (err(i, 'title'); as e) { <p class="field-error">{{ e }}</p> }</label>
                <label class="field"><span class="field__label">Issuer <em>who gave it</em></span>
                  <input class="input" [value]="r.issuer" (input)="patch(i, { issuer: val($event) })" maxlength="120" required />
                  @if (err(i, 'issuer'); as e) { <p class="field-error">{{ e }}</p> }</label>
              </div>
              <div class="row row--3">
                <label class="field"><span class="field__label">Link <em>optional - the announcement or the jury page</em></span>
                  <input class="input" type="url" inputmode="url" [value]="r.url" (input)="patch(i, { url: val($event) })" placeholder="https://" />
                  @if (err(i, 'url'); as e) { <p class="field-error">{{ e }}</p> }</label>
                <label class="field"><span class="field__label">Received on</span>
                  <input class="input" type="date" [value]="r.receivedOn" (input)="patch(i, { receivedOn: val($event) })" required />
                  @if (err(i, 'receivedOn'); as e) { <p class="field-error">{{ e }}</p> }</label>
              </div>
              <label class="field"><span class="field__label">Note <em>which category, out of how many - {{ r.note.length }} / 300</em></span>
                <textarea class="input input--area" rows="2" [value]="r.note" (input)="patch(i, { note: val($event) })" maxlength="300"></textarea>
                @if (err(i, 'note'); as e) { <p class="field-error">{{ e }}</p> }</label>
            </li>
          } @empty {
            <li class="empty">{{ emptyText }}</li>
          }
        </ol>
        <folio-save-bar [editor]="this" label="the awards" />
      }
    </div>
`;

@Component({
  selector: 'folio-work-awards',
  imports: [RowTools, LoadState, SaveBar],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  styles: HISTORY_STYLES,
  template: AWARDS_TEMPLATE
})
export class WorkAwards extends ListEditor<Award, AwardRow> {
  private readonly history = inject(HistoryApi);

  readonly workItemId = input.required<string>();

  readonly max = 12;
  readonly emptyText = 'No awards on this piece.';
  readonly noun = 'award';
  readonly plural = 'awards';

  protected source(): string { return this.workItemId(); }

  protected async fetch(workItemId: string): Promise<Award[]> {
    return (await firstValueFrom(this.history.workItem(workItemId))).awards;
  }

  protected persist(workItemId: string, entries: Award[]): Promise<void> {
    return firstValueFrom(this.history.replaceAwards(workItemId, entries));
  }

  /** Newest first, as the server stores them; ties keep the order they were sent in. */
  protected override settle(rows: AwardRow[]): AwardRow[] {
    return [...rows].sort((a, b) => b.receivedOn.localeCompare(a.receivedOn));
  }

  protected toRow(d: Award): Omit<AwardRow, 'key'> {
    return { title: d.title, issuer: d.issuer, receivedOn: d.receivedOn, note: d.note ?? '', url: d.url ?? '' };
  }

  protected toDto(r: AwardRow): Award {
    return { title: r.title.trim(), issuer: r.issuer.trim(), receivedOn: r.receivedOn, note: nullable(r.note), url: nullable(r.url) };
  }

  protected blank(): Omit<AwardRow, 'key'> {
    return { title: '', issuer: '', receivedOn: '', note: '', url: '' };
  }

  protected check(r: AwardRow): RowErrors {
    return only({
      title: required(r.title, 120, 'Title'),
      issuer: required(r.issuer, 120, 'Issuer'),
      receivedOn: date(r.receivedOn, 'The date received'),
      note: r.note.trim().length > 300 ? 'The note is at most 300 characters.' : undefined,
      url: webUrl(r.url)
    });
  }
}

/**
 * The owner's own awards - a scholarship, a jury prize for a body of work - which name no piece.
 * The same rows as a piece's awards, saved to the portfolio; the public Awards section and the
 * CV list them beside the pieces' own.
 */
@Component({
  selector: 'folio-portfolio-awards',
  imports: [RowTools, LoadState, SaveBar],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  styles: HISTORY_STYLES,
  template: AWARDS_TEMPLATE
})
export class PortfolioAwards extends ListEditor<Award, AwardRow> {
  private readonly history = inject(HistoryApi);

  readonly portfolioId = input.required<string>();

  readonly max = 20;
  readonly emptyText = 'No awards of your own yet.';
  readonly noun = 'award';
  readonly plural = 'awards';

  protected source(): string { return this.portfolioId(); }

  protected fetch(portfolioId: string): Promise<Award[]> {
    return firstValueFrom(this.history.portfolioAwards(portfolioId));
  }

  protected persist(portfolioId: string, entries: Award[]): Promise<void> {
    return firstValueFrom(this.history.replacePortfolioAwards(portfolioId, entries));
  }

  /** Newest first, as the server stores them; ties keep the order they were sent in. */
  protected override settle(rows: AwardRow[]): AwardRow[] {
    return [...rows].sort((a, b) => b.receivedOn.localeCompare(a.receivedOn));
  }

  protected toRow(d: Award): Omit<AwardRow, 'key'> {
    return { title: d.title, issuer: d.issuer, receivedOn: d.receivedOn, note: d.note ?? '', url: d.url ?? '' };
  }

  protected toDto(r: AwardRow): Award {
    return { title: r.title.trim(), issuer: r.issuer.trim(), receivedOn: r.receivedOn, note: nullable(r.note), url: nullable(r.url) };
  }

  protected blank(): Omit<AwardRow, 'key'> {
    return { title: '', issuer: '', receivedOn: '', note: '', url: '' };
  }

  protected check(r: AwardRow): RowErrors {
    return only({
      title: required(r.title, 120, 'Title'),
      issuer: required(r.issuer, 120, 'Issuer'),
      receivedOn: date(r.receivedOn, 'The date received'),
      note: r.note.trim().length > 300 ? 'The note is at most 300 characters.' : undefined,
      url: webUrl(r.url)
    });
  }
}

/**
 * Awards live on the work they were given for, not on the portfolio: a prize names a piece.
 * So this screen is the owner's work, every piece, published or not, and each one opens to its
 * own list of awards with its own Save.
 *
 * A piece's awards are read only when it is opened - the work list does not carry them - and
 * an opened piece stays alive when it is closed, so closing it never throws away an edit.
 * Leaving the screen with any piece unsaved asks first, naming the pieces.
 */
@Component({
  selector: 'folio-admin-awards',
  imports: [SectionTabs, WorkAwards, PortfolioAwards, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  styles: [HISTORY_STYLES, `
    .own { display: grid; gap: var(--folio-space-2); margin-block-end: var(--folio-space-5); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .own__title { margin: 0; font-size: var(--folio-step-1); }
    .pieces { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-2); }
    .piece { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .piece--open { border-color: var(--folio-text); }
    .piece__head { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--folio-space-2); }
    .piece__title { margin: 0; display: grid; gap: 0.1em; min-inline-size: 0; }
    .piece__title a { font-weight: 500; }
    .ask { position: sticky; inset-block-start: 0; z-index: 2; display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-accent); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
  `],
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Awards</h1>
          <p class="screen__lead">Prizes belong to the piece they were given for; the ones that name no piece are your own. Each list shows newest first.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (leaving(); as answer) {
        <div class="ask" role="alert">
          <p class="note note--bad">Unsaved awards on {{ unsavedTitles() }}. Leave and lose them?</p>
          <div class="actions">
            <button type="button" class="button button--danger" (click)="answer(true)">Yes, leave</button>
            <button type="button" class="button button--quiet" (click)="answer(false)">Stay</button>
          </div>
        </div>
      }

      @switch (phase()) {
        @case ('loading') { <p class="empty" role="status">Reading the work…</p> }
        @case ('failed') {
          <div class="actions" role="alert">
            <p class="note note--bad">{{ problem() }}</p>
            <button type="button" class="button button--quiet" (click)="retry()">Try again</button>
          </div>
        }
        @default {
          @if (session.portfolio()?.id; as pid) {
            <section class="own" aria-labelledby="own-awards">
              <h2 class="own__title" id="own-awards">Your own</h2>
              <p class="note">A scholarship, a jury prize for a body of work - awards that name no single piece.</p>
              <folio-portfolio-awards [portfolioId]="pid" />
            </section>
          }
          <ul class="pieces">
            @for (w of work(); track w.id) {
              @let isOpen = open().includes(w.id);
              <li class="piece" [class.piece--open]="isOpen">
                <div class="piece__head">
                  <p class="piece__title">
                    <a [routerLink]="['/admin/work', w.id]">{{ w.title }}</a>
                    <small class="note">/work/{{ w.slug }}</small>
                  </p>
                  <div class="actions">
                    @if (unsavedIds().includes(w.id)) { <span class="state">Unsaved changes</span> }
                    <span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span>
                    <button type="button" class="button button--quiet" (click)="toggle(w.id)" [attr.aria-expanded]="isOpen" [attr.aria-controls]="'awards-' + w.id">{{ isOpen ? 'Close' : 'Edit awards' }}</button>
                  </div>
                </div>
                @if (opened().includes(w.id)) {
                  <folio-work-awards [id]="'awards-' + w.id" [workItemId]="w.id" [hidden]="!isOpen" />
                }
              </li>
            } @empty {
              <li class="empty">No work yet. Awards are given to a piece, so start with <a routerLink="/admin/work/new">a new piece</a>.</li>
            }
          </ul>
        }
      }
    </div>
  `
})
export class AwardsScreen implements Unsaved {
  private readonly admin = inject(AdminApi);
  readonly session = inject(AdminSession);

  readonly phase = signal<'loading' | 'ready' | 'failed'>('loading');
  readonly problem = signal<string | null>(null);
  readonly work = signal<WorkItemSummary[]>([]);
  /** Shown now. */
  readonly open = signal<string[]>([]);
  /** Ever opened - kept alive so closing a piece keeps its edits. */
  readonly opened = signal<string[]>([]);
  readonly leaving = signal<((leave: boolean) => void) | null>(null);

  private readonly editors = viewChildren(WorkAwards);
  private readonly own = viewChild(PortfolioAwards);
  readonly unsavedIds = computed(() => this.editors().filter(e => e.dirty()).map(e => e.workItemId()));
  readonly unsavedTitles = computed(() => {
    const ids = this.unsavedIds();
    const titles = this.work().filter(w => ids.includes(w.id)).map(w => w.title);
    if (this.own()?.dirty()) titles.unshift('your own awards');
    return titles.join(', ');
  });

  constructor() {
    effect(() => {
      const id = this.session.portfolio()?.id;
      if (id) untracked(() => void this.load(id));
    });
  }

  toggle(id: string): void {
    this.open.update(o => (o.includes(id) ? o.filter(x => x !== id) : [...o, id]));
    this.opened.update(o => (o.includes(id) ? o : [...o, id]));
  }

  retry(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.load(id);
  }

  askLeave(): boolean | Promise<boolean> {
    if (!this.unsavedIds().length && !this.own()?.dirty()) return true;
    return new Promise<boolean>(resolve => this.leaving.set(leave => {
      this.leaving.set(null);
      resolve(leave);
    }));
  }

  private async load(portfolioId: string): Promise<void> {
    this.phase.set('loading');
    this.problem.set(null);
    try {
      const all: WorkItemSummary[] = [];
      for (let page = 1; ; page++) {
        const p = await firstValueFrom(this.admin.work(portfolioId, page, 100));
        all.push(...p.items);
        if (!p.hasNext) break;
      }
      this.work.set(all);
      this.phase.set('ready');
    } catch (e) {
      this.problem.set(problemText(e));
      this.phase.set('failed');
    }
  }
}
