import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AccountApi } from '../account/account-api';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { allWork } from '../site/site-api';
import { RevisionTable } from './revision-table';
import { Snapshot, StudioApi, problemText } from './studio-api';

import { SectionTabs } from '../shared/section-tabs';
type Scope = 'portfolio' | 'work';

/**
 * What changed, and the way back. Two histories the API keeps apart: the portfolio's - the
 * profile, the sections, everything but the work - and each piece's, chosen from the whole work
 * list (`?work=<id>` opens one directly, so a piece's editor can link here). A version is kept on
 * every publish that changed something; twenty are kept and a named one is kept for good, which
 * is why naming one is offered on every row.
 *
 * Each history says who wrote its latest version: "you" for the signed-in owner, a name when the
 * account list can be read, and "someone else" when it cannot. Restoring is content only, and
 * the confirm step says so: the address, the publication state and (for the portfolio) the theme
 * are not undone. Themes keep their own history on the theme's page.
 */
@Component({
  selector: 'folio-admin-revisions',
  imports: [SectionTabs, RevisionTable, RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Version history</h1>
          <p class="screen__lead">A version is kept each time you publish a change. Restoring brings back the words and blocks; the address, whether it is published and the theme stay as they are.</p>
        </div>
      </header>
      <folio-admin-tabs />

      <section class="panel">
        <h2 class="panel__title">The profile and sections</h2>
        @if (portfolioError(); as e) {
          <p class="note note--bad" role="alert">{{ e }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="retryPortfolio()">Try again</button></div>
        } @else if (portfolioLoaded()) {
          @if (portfolioRevisions()[0]; as latest) {
            <p class="note">The latest, version {{ latest.revision }}, is what the site shows now - written {{ latest.createdAt | date: 'd MMM yyyy, HH:mm' }} by {{ author(latest) }}.</p>
          }
          @if (portfolioNote(); as n) { <p class="note note--ok" role="status">{{ n }}</p> }
          <folio-revision-table [snapshots]="portfolioRevisions()" [labelled]="true" [busy]="busy()" [errors]="errors()"
            restoreNote="Replaces the profile and sections with this version."
            emptyText="No versions yet. One is kept each time you publish a change to the profile or sections."
            (restore)="restore('portfolio', $event)" (label)="label('portfolio', $event.snapshot, $event.label)" />
        } @else {
          <p class="empty">Loading…</p>
        }
      </section>

      <section class="panel">
        <h2 class="panel__title">A piece</h2>
        @if (workError(); as e) {
          <p class="note note--bad" role="alert">{{ e }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="retryWork()">Try again</button></div>
        } @else if (!workLoaded()) {
          <p class="empty">Loading…</p>
        } @else if (work().length) {
          <label class="field"><span class="field__label">Piece</span>
            <select class="input" (change)="pick(val($event))">
              <option value="" [selected]="!workId()">Choose a piece…</option>
              @for (w of work(); track w.id) { <option [value]="w.id" [selected]="w.id === workId()">{{ w.title }}{{ w.state === 'Published' ? '' : ' (' + w.state.toLowerCase() + ')' }}</option> }
            </select></label>
        } @else {
          <p class="empty">No pieces yet. A piece's versions appear here once it has been published.</p>
        }
        @if (workId(); as id) {
          <p class="field__help">Restoring brings back its words and blocks; its address, state and publication date stay. <a [routerLink]="['/admin/work', id]">Open the piece</a></p>
          @if (revisionsError(); as e) {
            <p class="note note--bad" role="alert">{{ e }}</p>
            <div class="actions"><button class="button button--quiet" type="button" (click)="pick(id)">Try again</button></div>
          } @else if (workRevisionsLoaded()) {
            @if (workRevisions()[0]; as latest) {
              <p class="note">The latest, version {{ latest.revision }}, is what the site shows now - written {{ latest.createdAt | date: 'd MMM yyyy, HH:mm' }} by {{ author(latest) }}.</p>
            }
            @if (workNote(); as n) { <p class="note note--ok" role="status">{{ n }}</p> }
            <folio-revision-table [snapshots]="workRevisions()" [labelled]="true" [busy]="busy()" [errors]="errors()"
              restoreNote="Replaces this piece's words and blocks with this version."
              emptyText="No versions of this piece yet. One is kept each time you publish a change to it."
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
  private readonly accounts = inject(AccountApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly portfolioRevisions = signal<Snapshot[]>([]);
  readonly portfolioLoaded = signal(false);
  readonly portfolioError = signal<string | null>(null);
  readonly portfolioNote = signal<string | null>(null);

  readonly work = signal<WorkItemSummary[]>([]);
  readonly workLoaded = signal(false);
  readonly workError = signal<string | null>(null);
  readonly workRevisions = signal<Snapshot[]>([]);
  readonly workRevisionsLoaded = signal(false);
  readonly revisionsError = signal<string | null>(null);
  readonly workNote = signal<string | null>(null);

  /** The piece whose history is open, from `?work=`. */
  readonly workId = toSignal(this.route.queryParamMap.pipe(map(p => p.get('work'))), { initialValue: null as string | null });

  readonly busy = signal<string | null>(null);
  readonly errors = signal<Record<string, string>>({});

  /** Account names by id, when the account list can be read; only an administrator may. */
  private readonly people = signal<Map<string, string>>(new Map());

  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) {
        void this.loadPortfolio(id);
        void this.loadWork(id);
      }
    });
    effect(() => {
      const id = this.workId();
      untracked(() => { if (id) void this.loadWorkRevisions(id); });
    });
    void this.loadPeople();
  }

  /** "you", the account's name, or "someone else" when it cannot be told. */
  author(s: Snapshot): string {
    if (s.authorId === this.session.user()?.userId) return 'you';
    return this.people().get(s.authorId) ?? 'someone else';
  }

  retryPortfolio(): void { const id = this.portfolioId(); if (id) void this.loadPortfolio(id); }
  retryWork(): void { const id = this.portfolioId(); if (id) void this.loadWork(id); }

  private async loadPeople(): Promise<void> {
    try {
      const users = await firstValueFrom(this.accounts.users());
      this.people.set(new Map(users.map(u => [u.id, u.displayName])));
    } catch { /* not an administrator: names other than "you" stay unknown */ }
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
      const all = await allWork(this.admin, id);
      this.work.set([...all].sort((a, b) => a.title.localeCompare(b.title)));
      this.workLoaded.set(true);
    } catch (e) {
      this.workError.set(problemText(e));
    }
  }

  pick(id: string): void {
    this.workNote.set(null);
    if (id === this.workId()) { if (id) void this.loadWorkRevisions(id); return; }
    void this.router.navigate([], { relativeTo: this.route, queryParams: { work: id || null }, replaceUrl: true });
  }

  private async loadWorkRevisions(id: string): Promise<void> {
    this.revisionsError.set(null);
    this.workRevisionsLoaded.set(false);
    this.workRevisions.set([]);
    try {
      const list = await firstValueFrom(this.api.workRevisions(id));
      if (this.workId() === id) {
        this.workRevisions.set(list);
        this.workRevisionsLoaded.set(true);
      }
    } catch (e) {
      this.revisionsError.set(problemText(e));
    }
  }

  async restore(scope: Scope, s: Snapshot): Promise<void> {
    await this.act(scope, s, async (portfolioId, workId) => {
      if (scope === 'portfolio') await firstValueFrom(this.api.restorePortfolioRevision(portfolioId, s.id));
      else if (workId) await firstValueFrom(this.api.restoreWorkRevision(workId, s.id));
      return `Version ${s.revision} is back.`;
    });
  }

  async label(scope: Scope, s: Snapshot, label: string | null): Promise<void> {
    await this.act(scope, s, async (portfolioId, workId) => {
      if (scope === 'portfolio') await firstValueFrom(this.api.labelPortfolioRevision(portfolioId, s.id, label));
      else if (workId) await firstValueFrom(this.api.labelWorkRevision(workId, s.id, label));
      return label ? `Version ${s.revision} is named “${label}” and kept for good.` : `Version ${s.revision} has no name now.`;
    });
  }

  private async act(scope: Scope, s: Snapshot, work: (portfolioId: string, workId: string | null) => Promise<string>): Promise<void> {
    const portfolioId = this.portfolioId();
    if (!portfolioId) return;
    const workId = this.workId();
    this.busy.set(s.id);
    this.errors.update(e => ({ ...e, [s.id]: '' }));
    (scope === 'portfolio' ? this.portfolioNote : this.workNote).set(null);
    try {
      const done = await work(portfolioId, workId);
      if (scope === 'portfolio') await this.loadPortfolio(portfolioId);
      else if (workId) await this.loadWorkRevisions(workId);
      (scope === 'portfolio' ? this.portfolioNote : this.workNote).set(done);
    } catch (e) {
      this.errors.update(x => ({ ...x, [s.id]: problemText(e) }));
    } finally {
      this.busy.set(null);
    }
  }

  val(e: Event): string { return (e.target as HTMLSelectElement).value; }
}
