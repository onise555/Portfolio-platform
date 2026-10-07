import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { RevisionTable } from './revision-table';
import { Snapshot, StudioApi, problemText } from './studio-api';

type Scope = 'portfolio' | 'work';

/**
 * What changed, and the way back. Two histories the API keeps apart: the portfolio's - the
 * profile, the sections, everything but the work - and each piece's, chosen from the work
 * list. A revision is written on every publish that changed something; twenty are kept and a
 * labelled one is kept forever, which is why naming one is offered on every row.
 *
 * Restoring is content only, and the confirm step says so: the slug, the publication state and
 * (for the portfolio) the theme are not undone. Themes have their own history on the theme's
 * page. After a restore or a label the history is read again, because the restore itself may
 * have written a new revision.
 */
@Component({
  selector: 'folio-admin-revisions',
  imports: [RevisionTable, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">History</h1>
          <p class="screen__lead">Every publish that changed something, and the way back to it. Restoring brings back content only.</p>
        </div>
      </header>

      <section class="panel">
        <h2 class="panel__title">The portfolio</h2>
        <p class="field__help">The profile and the sections. The address, whether it is published and its theme stay as they are.</p>
        @if (portfolioError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
        @if (portfolioNote(); as n) { <p class="note note--ok" role="status">{{ n }}</p> }
        @if (portfolioLoaded()) {
          <folio-revision-table [snapshots]="portfolioRevisions()" [labelled]="true" [busy]="busy()" [errors]="errors()"
            restoreNote="Replaces the profile and sections with this revision."
            (restore)="restore('portfolio', $event)" (label)="label('portfolio', $event.snapshot, $event.label)" />
        } @else if (!portfolioError()) {
          <p class="empty">Loading…</p>
        }
      </section>

      <section class="panel">
        <h2 class="panel__title">A piece</h2>
        @if (workError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
        @if (work().length) {
          <label class="field"><span class="field__label">Piece</span>
            <select class="input" [value]="workId() ?? ''" (change)="pick(asSelect($event).value)">
              <option value="" [selected]="!workId()">Choose a piece…</option>
              @for (w of work(); track w.id) { <option [value]="w.id" [selected]="w.id === workId()">{{ w.title }} ({{ w.state }})</option> }
            </select></label>
        } @else if (workLoaded()) {
          <p class="empty">No pieces yet, so no history of one.</p>
        }
        @if (workId(); as id) {
          <p class="field__help">Its blocks and words. The slug, the state and the publication date are not undone. <a [routerLink]="['/admin/work', id]">Open the piece</a></p>
          @if (workNote(); as n) { <p class="note note--ok" role="status">{{ n }}</p> }
          @if (workRevisionsLoaded()) {
            <folio-revision-table [snapshots]="workRevisions()" [labelled]="true" [busy]="busy()" [errors]="errors()"
              restoreNote="Replaces this piece's content with this revision."
              (restore)="restore('work', $event)" (label)="label('work', $event.snapshot, $event.label)" />
          } @else {
            <p class="empty">Loading…</p>
          }
        }
      </section>
    </div>
  `
})
export class Revisions {
  private readonly api = inject(StudioApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);

  readonly portfolioRevisions = signal<Snapshot[]>([]);
  readonly portfolioLoaded = signal(false);
  readonly portfolioError = signal<string | null>(null);
  readonly portfolioNote = signal<string | null>(null);

  readonly work = signal<WorkItemSummary[]>([]);
  readonly workLoaded = signal(false);
  readonly workError = signal<string | null>(null);
  readonly workId = signal<string | null>(null);
  readonly workRevisions = signal<Snapshot[]>([]);
  readonly workRevisionsLoaded = signal(false);
  readonly workNote = signal<string | null>(null);

  readonly busy = signal<string | null>(null);
  readonly errors = signal<Record<string, string>>({});

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) {
        void this.loadPortfolio(p.id);
        void this.loadWork(p.id);
      }
    });
  }

  private async loadPortfolio(id: string): Promise<void> {
    this.portfolioError.set(null);
    try {
      this.portfolioRevisions.set(await firstValueFrom(this.api.portfolioRevisions(id)));
      this.portfolioLoaded.set(true);
    } catch (e) {
      this.portfolioError.set(problemText(e));
    }
  }

  private async loadWork(id: string): Promise<void> {
    this.workError.set(null);
    try {
      const page = await firstValueFrom(this.admin.work(id, 1, 200));
      this.work.set(page.items);
    } catch (e) {
      this.workError.set(problemText(e));
    } finally {
      this.workLoaded.set(true);
    }
  }

  async pick(id: string): Promise<void> {
    this.workId.set(id || null);
    this.workNote.set(null);
    this.workRevisions.set([]);
    this.workRevisionsLoaded.set(false);
    if (id) await this.loadWorkRevisions(id);
  }

  private async loadWorkRevisions(id: string): Promise<void> {
    this.workError.set(null);
    try {
      const list = await firstValueFrom(this.api.workRevisions(id));
      if (this.workId() === id) {
        this.workRevisions.set(list);
        this.workRevisionsLoaded.set(true);
      }
    } catch (e) {
      this.workError.set(problemText(e));
    }
  }

  async restore(scope: Scope, s: Snapshot): Promise<void> {
    await this.act(scope, s, async (portfolioId, workId) => {
      if (scope === 'portfolio') await firstValueFrom(this.api.restorePortfolioRevision(portfolioId, s.id));
      else if (workId) await firstValueFrom(this.api.restoreWorkRevision(workId, s.id));
      return `Revision #${s.revision} is back.`;
    });
  }

  async label(scope: Scope, s: Snapshot, label: string | null): Promise<void> {
    await this.act(scope, s, async (portfolioId, workId) => {
      if (scope === 'portfolio') await firstValueFrom(this.api.labelPortfolioRevision(portfolioId, s.id, label));
      else if (workId) await firstValueFrom(this.api.labelWorkRevision(workId, s.id, label));
      return label ? `Revision #${s.revision} is labelled "${label}" and kept.` : `Revision #${s.revision} has no label now.`;
    });
  }

  private async act(scope: Scope, s: Snapshot, work: (portfolioId: string, workId: string | null) => Promise<string>): Promise<void> {
    const portfolioId = this.session.portfolio()?.id;
    if (!portfolioId) return;
    const workId = this.workId();
    this.busy.set(s.id);
    this.errors.update(e => ({ ...e, [s.id]: '' }));
    (scope === 'portfolio' ? this.portfolioNote : this.workNote).set(null);
    try {
      const done = await work(portfolioId, workId);
      (scope === 'portfolio' ? this.portfolioNote : this.workNote).set(done);
      if (scope === 'portfolio') await this.loadPortfolio(portfolioId);
      else if (workId) await this.loadWorkRevisions(workId);
    } catch (e) {
      this.errors.update(x => ({ ...x, [s.id]: problemText(e) }));
    } finally {
      this.busy.set(null);
    }
  }

  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
}
