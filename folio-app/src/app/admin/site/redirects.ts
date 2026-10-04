import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Redirect, SiteApi, reason, remote } from './site-api';

/**
 * Where an old address goes. One row per redirect: the path that used to answer, the path that
 * answers now, whether browsers may remember it (301) or should ask again (302), and how often
 * it has been followed. Edited in place and saved per row; a slug change writes its own row here
 * without asking.
 */
@Component({
  selector: 'folio-site-redirects',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Redirects</h1>
          <p class="screen__lead">Old addresses and where they go. A 301 is remembered by browsers for a long time; a 302 is asked again each time.</p>
        </div>
      </header>

      <form class="panel" (submit)="create($event)">
        <h2 class="panel__title">New redirect</h2>
        <div class="row row--3">
          <label class="field"><span class="field__label">From <em>/old-path</em></span><input class="input" [value]="draft().fromPath" (input)="setDraft('fromPath', asInput($event).value)" required placeholder="/projects/old" /></label>
          <label class="field"><span class="field__label">To <em>/new-path or a full address</em></span><input class="input" [value]="draft().toPath" (input)="setDraft('toPath', asInput($event).value)" required placeholder="/work/new" /></label>
          <label class="field"><span class="field__label">How</span>
            <select class="input" [value]="draft().statusCode" (change)="setDraft('statusCode', asInput($event).value)">
              <option value="301" [selected]="301 === (draft().statusCode)">301, permanent</option>
              <option value="302" [selected]="302 === (draft().statusCode)">302, for now</option>
            </select></label>
        </div>
        <div class="actions">
          <button class="button" type="submit" [disabled]="!draft().fromPath || !draft().toPath || busy() === 'new'">Add</button>
          @if (notes()['new']; as n) { <span class="note note--bad">{{ n }}</span> }
        </div>
      </form>

      @switch (list().state) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
        }
        @case ('ready') {
          @if (rows().length) {
            <table class="table">
              <thead><tr><th>From</th><th>To</th><th>How</th><th>Followed</th><th>Since</th><th></th></tr></thead>
              <tbody>
                @for (r of rows(); track r.id) {
                  <tr>
                    <td><input class="input input--mono" [value]="r.fromPath" (input)="setRow(r.id, 'fromPath', asInput($event).value)" aria-label="From" /></td>
                    <td><input class="input input--mono" [value]="r.toPath" (input)="setRow(r.id, 'toPath', asInput($event).value)" aria-label="To" /></td>
                    <td><select class="input" [value]="r.statusCode" (change)="setRow(r.id, 'statusCode', asInput($event).value)" aria-label="How">
                      <option value="301" [selected]="301 === (r.statusCode)">301</option><option value="302" [selected]="302 === (r.statusCode)">302</option>
                    </select></td>
                    <td>{{ r.hitCount }}</td>
                    <td>{{ r.createdAt | date: 'd MMM yyyy' }}</td>
                    <td class="actions">
                      <button class="button button--quiet" type="button" (click)="save(r)" [disabled]="busy() === r.id">Save</button>
                      <button class="button button--danger" type="button" (click)="remove(r)" [disabled]="busy() === r.id">Delete</button>
                      @if (notes()[r.id]; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">No redirects. Every old address answers 404 until one is added here.</p>
          }
        }
      }
    </div>
  `,
  styles: `.table .input { min-block-size: 36px; padding-block: 0; }`
})
export class Redirects {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  private readonly source = remote(() => { const id = this.session.portfolio()?.id; return id ? this.api.redirects(id) : null; });
  readonly list = this.source.value;
  readonly edits = signal<Record<string, Partial<Redirect>>>({});
  readonly rows = computed<Redirect[]>(() => {
    const r = this.list();
    const edits = this.edits();
    return r.state === 'ready' ? r.data.map(x => ({ ...x, ...edits[x.id] })) : [];
  });
  readonly problem = computed(() => { const r = this.list(); return r.state === 'error' ? reason(r.problem) : ''; });
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});
  readonly draft = signal({ fromPath: '', toPath: '', statusCode: 301 });

  reload(): void { this.edits.set({}); this.source.reload(); }

  setDraft(key: 'fromPath' | 'toPath' | 'statusCode', value: string): void {
    this.draft.update(d => ({ ...d, [key]: key === 'statusCode' ? Number(value) : value }));
  }
  setRow(id: string, key: 'fromPath' | 'toPath' | 'statusCode', value: string): void {
    this.edits.update(e => ({ ...e, [id]: { ...e[id], [key]: key === 'statusCode' ? Number(value) : value } }));
  }

  async create(e: Event): Promise<void> {
    e.preventDefault();
    const portfolio = this.session.portfolio();
    if (!portfolio) return;
    await this.act('new', () => this.api.createRedirect(portfolio.id, this.draft()), () => {
      this.draft.set({ fromPath: '', toPath: '', statusCode: 301 });
      this.reload();
    });
  }

  async save(r: Redirect): Promise<void> {
    await this.act(r.id, () => this.api.updateRedirect(r.id, { fromPath: r.fromPath, toPath: r.toPath, statusCode: r.statusCode }), () => {
      this.edits.update(e => { const { [r.id]: _, ...rest } = e; return rest; });
      this.source.reload();
      this.notes.update(n => ({ ...n, [r.id]: 'Saved.' }));
    });
  }

  async remove(r: Redirect): Promise<void> {
    if (!confirm(`Delete the redirect from ${r.fromPath}? That address answers 404 afterwards.`)) return;
    await this.act(r.id, () => this.api.deleteRedirect(r.id), () => this.reload());
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async act(key: string, call: () => Observable<unknown>, then: () => void): Promise<void> {
    this.busy.set(key);
    this.notes.update(n => ({ ...n, [key]: '' }));
    try { await firstValueFrom(call()); then(); } catch (e) { this.notes.update(n => ({ ...n, [key]: reason(e) })); } finally { this.busy.set(null); }
  }
}
