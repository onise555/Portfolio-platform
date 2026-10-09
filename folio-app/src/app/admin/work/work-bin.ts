import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { WorkApi, WorkSummary } from './work-api';

import { SectionTabs } from '../shared/section-tabs';
type Note = { text: string; bad: boolean };

/**
 * The bin: pieces taken off the site and out of the work list, kept so a mistake is not final.
 *
 * A binned piece is hidden everywhere and keeps its references - the media it uses cannot be
 * deleted while it is here. Restoring puts it back in the state it went in with, published or
 * not; its place in the showcase is not restored, because that is an arrangement the owner makes
 * again. "Delete for good" is the second delete: the piece is gone and what it referred to is
 * released. It asks twice. Each row shows the cover and the summary, so the owner knows which
 * piece it was before restoring or deleting it.
 */
@Component({
  selector: 'folio-admin-work-bin',
  imports: [SectionTabs, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Bin</h1>
          <p class="screen__lead">Pieces moved out of the work list. Restore one, or delete it for good.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      @if (items(); as list) {
        @if (list.length) {
          <table class="table">
            <thead><tr><th></th><th>Piece</th><th>Was</th><th>Moved here</th><th></th></tr></thead>
            <tbody>
              @for (w of list; track w.id) {
                <tr>
                  <td class="thumb">
                    @if (w.coverImage; as c) { <img [src]="url(c.storageKey)" [alt]="c.altText ?? ''" loading="lazy" width="64" height="48" /> }
                  </td>
                  <td><strong>{{ w.title }}</strong><br /><span class="note">{{ w.summary }}</span></td>
                  <td><span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span></td>
                  <td>{{ w.deletedAt ? (w.deletedAt | date: 'd MMM yyyy, HH:mm') : '—' }}</td>
                  <td>
                    <div class="actions">
                      <button class="button button--quiet" type="button" (click)="restore(w)" [disabled]="busy()">Restore</button>
                      @if (confirming() === w.id) {
                        <span class="note note--bad">This cannot be undone.</span>
                        <button class="button button--danger" type="button" (click)="destroy(w)" [disabled]="busy()">Yes, delete {{ w.title }} for good</button>
                        <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
                      } @else {
                        <button class="button button--danger" type="button" (click)="confirming.set(w.id)" [disabled]="busy()">Delete for good</button>
                      }
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">The bin is empty. A piece moved to the bin from the work list waits here until it is restored or deleted.</p>
        }
      } @else if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else {
        <p class="empty" role="status">Reading the bin…</p>
      }
    </div>
  `,
  styles: `
    .thumb { inline-size: 64px; }
    .thumb img { display: block; inline-size: 64px; block-size: 48px; object-fit: cover; border-radius: var(--folio-radius-1); border: 1px solid var(--folio-border); }
  `
})
export class WorkBin {
  private readonly api = inject(WorkApi);
  private readonly session = inject(AdminSession);
  private readonly admin = inject(AdminApi);

  readonly items = signal<WorkSummary[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly confirming = signal<string | null>(null);
  readonly note = signal<Note | null>(null);

  constructor() { void this.load(); }

  async load(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) { this.loadError.set('There is no portfolio yet, so there is no bin.'); return; }
    this.loadError.set(null);
    try { this.items.set(await firstValueFrom(this.api.bin(id))); } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.loadError.set(p.detail || p.title || 'The bin could not be read.');
    }
  }

  async restore(w: WorkSummary): Promise<void> {
    await this.act(() => this.api.restore(w.id), `${w.title} is back in the work list${w.state === 'Published' ? ', and on the site' : ''}.`);
  }

  async destroy(w: WorkSummary): Promise<void> {
    await this.act(() => this.api.delete(w.id), `${w.title} is deleted for good.`);
    this.confirming.set(null);
  }

  url(key: string): string { return this.admin.mediaUrl(key); }

  private async act(call: () => ReturnType<WorkApi['restore']>, done: string): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await firstValueFrom(call());
      this.note.set({ text: done, bad: false });
      await this.load();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally { this.busy.set(false); }
  }
}
