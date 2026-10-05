import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { WorkApi, WorkSummary } from './work-api';

type Note = { text: string; bad: boolean };

/**
 * The bin: pieces taken off the site and out of the work list, kept so a mistake is not final.
 *
 * A binned piece is hidden everywhere and keeps its references - the media it uses cannot be
 * deleted while it is here. Restoring puts it back in the state it went in with, published or
 * not; its place in the showcase is not restored, because that is an arrangement the owner makes
 * again. Destroying is the second delete: the piece is gone and what it referred to is released.
 * It asks twice.
 */
@Component({
  selector: 'folio-admin-work-bin',
  imports: [DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Bin</h1>
          <p class="screen__lead">Pieces taken out of the work list. Restore one, or destroy it for good.</p>
        </div>
        <a class="button button--quiet" routerLink="/admin/work">All work</a>
      </header>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      @if (items(); as list) {
        @if (list.length) {
          <table class="table">
            <thead><tr><th>Piece</th><th>Was</th><th>Binned</th><th></th></tr></thead>
            <tbody>
              @for (w of list; track w.id) {
                <tr>
                  <td><strong>{{ w.title }}</strong><br /><span class="note">/work/{{ w.slug }}</span></td>
                  <td><span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span></td>
                  <td>{{ w.deletedAt ? (w.deletedAt | date: 'd MMM yyyy, HH:mm') : '—' }}</td>
                  <td>
                    <div class="actions">
                      <button class="button button--quiet" type="button" (click)="restore(w)" [disabled]="busy()">Restore</button>
                      @if (confirming() === w.id) {
                        <button class="button button--danger" type="button" (click)="destroy(w)" [disabled]="busy()">Yes, destroy {{ w.title }}</button>
                        <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
                      } @else {
                        <button class="button button--danger" type="button" (click)="confirming.set(w.id)" [disabled]="busy()">Destroy</button>
                      }
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">The bin is empty.</p>
        }
      } @else if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `
})
export class WorkBin {
  private readonly api = inject(WorkApi);
  private readonly session = inject(AdminSession);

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
    await this.act(() => this.api.delete(w.id), `${w.title} is destroyed.`);
    this.confirming.set(null);
  }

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
