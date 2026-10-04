import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { Observable, firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Remote, RemoteNote, load, loading, ready, say } from './remote';
import { Snapshot, SystemApi, Theme, WorkSummary } from './system-api';

type Subject = 'portfolio' | 'work' | 'theme';

/**
 * What was published before: the portfolio's revisions, a piece's, a theme's. A revision is
 * written on every publish that changed something; twenty are kept, labelled ones for good.
 * Restore puts the content back - not the slug, the state or the date, the API says - through
 * the ordinary rules, so a theme restore cannot bring back a contrast failure.
 *
 * One screen, three subjects: `/admin/revisions` is the portfolio, `/admin/revisions/work/:id`
 * a piece, `/admin/revisions/theme/:id` a theme. The pickers at the top move between them.
 */
@Component({
  selector: 'folio-admin-revisions',
  imports: [DatePipe, DecimalPipe, RouterLink, RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Revisions</h1>
          <p class="screen__lead">Every publish that changed something. Twenty are kept; a labelled one is kept for good. Restoring puts the content back, not the slug, the state or the date.</p>
        </div>
      </header>

      <nav class="pick" aria-label="What to look at">
        <a class="pick__link" routerLink="/admin/revisions" [class.on]="subject() === 'portfolio'">The portfolio</a>
        <label class="field field--inline">
          <span class="field__label">A piece</span>
          <select class="input" (change)="go('work', val($event))" aria-label="A piece">
            <option value="" [selected]="subject() !== 'work'">Choose…</option>
            @for (w of ready(work()) ?? []; track w.id) { <option [value]="w.id" [selected]="subject() === 'work' && w.id === id()">{{ w.title }}</option> }
          </select>
        </label>
        <label class="field field--inline">
          <span class="field__label">A theme</span>
          <select class="input" (change)="go('theme', val($event))" aria-label="A theme" [disabled]="(ready(themes()) ?? []).length === 0">
            <option value="" [selected]="subject() !== 'theme'">{{ (ready(themes()) ?? []).length ? 'Choose…' : 'No themes yet' }}</option>
            @for (t of ready(themes()) ?? []; track t.id) { <option [value]="t.id" [selected]="subject() === 'theme' && t.id === id()">{{ t.name }}</option> }
          </select>
        </label>
      </nav>

      <section class="panel">
        <h2 class="panel__title">{{ title() }}</h2>
        <folio-remote-note [remote]="list()" what="the revisions" (retry)="reload()" />
        @if (ready(list()); as rows) {
          @if (rows.length) {
            <table class="table">
              <thead><tr><th>Revision</th><th>Label</th><th>Written</th><th>Size</th><th></th></tr></thead>
              <tbody>
                @for (s of rows; track s.id) {
                  <tr>
                    <td>{{ s.revision }}</td>
                    <td>
                      @if (subject() === 'theme') {
                        {{ s.label || '—' }}
                      } @else {
                        <div class="label">
                          <input class="input" [value]="labels()[s.id] ?? s.label ?? ''" (input)="setLabel(s.id, val($event))" placeholder="Unlabelled" [attr.aria-label]="'Label for revision ' + s.revision" />
                          <button class="button button--quiet" type="button" (click)="saveLabel(s)" [disabled]="busy() || (labels()[s.id] ?? s.label ?? '') === (s.label ?? '')">Save</button>
                        </div>
                      }
                    </td>
                    <td>{{ s.createdAt | date: 'd MMM yyyy, HH:mm' }}</td>
                    <td>{{ s.payloadBytes / 1024 | number: '1.0-1' }} KB</td>
                    <td class="actions">
                      <button class="button button--danger" type="button" (click)="restore(s)" [disabled]="busy()">Restore</button>
                      @if (notes()[s.id]; as n) { <span class="note" [class.note--bad]="n !== 'Restored.' && n !== 'Labelled.'" [class.note--ok]="n === 'Restored.' || n === 'Labelled.'" role="status">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            @if (subject() === 'theme') { <p class="note">A theme's revisions can be restored; the API offers no label for them.</p> }
          } @else {
            <p class="empty">No revision yet. One is written on the first publish that changes something.</p>
          }
        }
      </section>
    </div>
  `,
  styles: `
    .pick { display: flex; flex-wrap: wrap; gap: var(--folio-space-4); align-items: center; }
    .pick__link { display: inline-flex; align-items: center; min-block-size: 44px; padding: 0 var(--folio-space-3); border-radius: var(--folio-radius-2); text-decoration: none; color: var(--folio-text-muted); border: 1px solid var(--folio-border); }
    .pick__link.on { color: var(--folio-text); border-color: var(--folio-text); font-weight: 500; }
    .pick__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .field--inline { grid-auto-flow: column; align-items: center; gap: var(--folio-space-2); }
    .field--inline .input { inline-size: auto; min-inline-size: 12rem; }
    .label { display: flex; gap: var(--folio-space-2); align-items: center; min-inline-size: 16rem; }
    .label .input { min-block-size: 40px; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class Revisions {
  private readonly api = inject(SystemApi);
  private readonly router = inject(Router);
  private readonly session = inject(AdminSession);
  private readonly portfolioId = this.session.portfolio()?.id ?? '';

  private readonly route = inject(ActivatedRoute);
  /** From the route: `subject` is the route's data, `id` the path's. */
  readonly subject = toSignal(this.route.data.pipe(map(d => (d['subject'] as Subject | undefined) ?? 'portfolio')), { initialValue: 'portfolio' as Subject });
  readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id') ?? '')), { initialValue: '' });

  readonly ready = ready;
  readonly list = signal<Remote<Snapshot[]>>(loading);
  readonly work = signal<Remote<WorkSummary[]>>(loading);
  readonly themes = signal<Remote<Theme[]>>(loading);
  readonly labels = signal<Record<string, string | undefined>>({});
  readonly notes = signal<Record<string, string>>({});
  readonly busy = signal(false);

  readonly title = computed(() => {
    switch (this.subject()) {
      case 'work': return ready(this.work())?.find(w => w.id === this.id())?.title ?? 'The piece';
      case 'theme': return ready(this.themes())?.find(t => t.id === this.id())?.name ?? 'The theme';
      default: return 'The portfolio';
    }
  });

  constructor() {
    void load(this.work, pluck(this.api.work(this.portfolioId)));
    void load(this.themes, this.api.themes(this.portfolioId));
    // The same component serves every subject; a change of route is a change of list.
    effect(() => {
      this.subject();
      this.id();
      this.reload();
    });
  }

  reload(): void {
    this.labels.set({});
    this.notes.set({});
    void load(this.list, this.source());
  }

  private source(): Observable<Snapshot[]> {
    switch (this.subject()) {
      case 'work': return this.api.workRevisions(this.id());
      case 'theme': return this.api.themeRevisions(this.id());
      default: return this.api.portfolioRevisions(this.portfolioId);
    }
  }

  val(e: Event): string { return (e.target as HTMLSelectElement).value; }

  go(subject: Subject, id: string): void {
    if (!id) return;
    void this.router.navigate(['/admin/revisions', subject, id]);
  }

  setLabel(id: string, text: string): void {
    this.labels.update(l => ({ ...l, [id]: text }));
  }

  async saveLabel(s: Snapshot): Promise<void> {
    const label = (this.labels()[s.id] ?? '').trim() || null;
    const call = this.subject() === 'work'
      ? this.api.labelWorkRevision(this.id(), s.id, label)
      : this.api.labelPortfolioRevision(this.portfolioId, s.id, label);
    if (await this.act(s.id, call)) {
      await load(this.list, this.source());
      this.labels.update(l => { const { [s.id]: _, ...rest } = l; return rest; });
      this.note(s.id, 'Labelled.');
    }
  }

  async restore(s: Snapshot): Promise<void> {
    if (!confirm(`Restore revision ${s.revision}? The current content is replaced; the slug, the state and the date stay.`)) return;
    const call = this.subject() === 'work'
      ? this.api.restoreWorkRevision(this.id(), s.id)
      : this.subject() === 'theme'
        ? this.api.restoreThemeRevision(this.id(), s.id)
        : this.api.restorePortfolioRevision(this.portfolioId, s.id);
    if (await this.act(s.id, call)) this.note(s.id, 'Restored.');
  }

  private async act(key: string, call: Observable<void>): Promise<boolean> {
    this.busy.set(true);
    this.note(key, '');
    try { await firstValueFrom(call); return true; }
    catch (e) { this.note(key, say(e)); return false; }
    finally { this.busy.set(false); }
  }
  private note(key: string, text: string): void {
    this.notes.update(n => ({ ...n, [key]: text }));
  }
}

function pluck(page: Observable<{ items: WorkSummary[] }>): Observable<WorkSummary[]> {
  return new Observable<WorkSummary[]>(sub => page.subscribe({ next: p => sub.next(p.items), error: e => sub.error(e), complete: () => sub.complete() }));
}
