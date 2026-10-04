import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AudienceApi, FeedbackAuthorExport } from './audience-api';

/**
 * An author's data request, answered by email address: everything they wrote, as the API
 * returns it and as a file to send them; or erased, with the count the API answers. Erasing
 * asks twice, because it cannot be undone.
 */
@Component({
  selector: 'folio-admin-feedback-authors',
  imports: [RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <p><a routerLink="/admin/feedback">Back to the queue</a></p>
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Authors</h1>
          <p class="screen__lead">What one author wrote, by their email address: to send them when they ask, or to erase when they ask for that.</p>
        </div>
      </header>

      <form class="panel" (submit)="$event.preventDefault(); load()">
        <label class="field">
          <span class="field__label">Email address</span>
          <input class="input" type="email" [value]="email()" (input)="email.set(asInput($event).value)" required autocomplete="off" />
        </label>
        <div class="actions">
          <button class="button" type="submit" [disabled]="!email().trim() || busy()">Find their records</button>
          @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        </div>
      </form>

      @if (result(); as x) {
        <section class="panel">
          <header class="screen__head">
            <h2 class="panel__title">{{ x.count }} {{ x.count === 1 ? 'record' : 'records' }} for {{ x.email }}</h2>
            <div class="actions">
              <button class="button button--quiet" type="button" (click)="download(x)">Download as JSON</button>
              <button class="button button--danger" type="button" (click)="erase()" [disabled]="busy()">{{ confirming() ? 'Erase for good' : 'Erase everything' }}</button>
            </div>
          </header>
          @if (x.entries.length) {
            <table class="table">
              <thead><tr><th>Kind</th><th>Status</th><th>Name</th><th>Rating</th><th>Body</th><th>Submitted</th><th>Consent</th></tr></thead>
              <tbody>
                @for (e of x.entries; track e.feedbackId) {
                  <tr>
                    <td><a [routerLink]="['/admin/feedback', e.feedbackId]">{{ e.kind }}</a>@if (e.imported) { <br /><small class="note">imported</small> }</td>
                    <td>{{ e.status }}</td>
                    <td>{{ e.displayName }}@if (e.context) { <br /><small class="note">{{ e.context }}</small> }</td>
                    <td>{{ e.rating ?? '—' }}</td>
                    <td class="body">{{ e.body }}@if (e.reply) { <br /><small class="note">Reply: {{ e.reply }}</small> }</td>
                    <td>{{ e.submittedAt | date: 'd MMM yyyy' }}</td>
                    <td>{{ e.consentedAt ? (e.consentedAt | date: 'd MMM yyyy') : '—' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          } @else { <p class="empty">Nothing under this address.</p> }
        </section>
      }
    </div>
  `,
  styles: `
    .body { max-inline-size: 36ch; }
    .table td { vertical-align: top; }
    .button { min-block-size: 44px; }
    .button:focus-visible, .input:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class FeedbackAuthors {
  private readonly api = inject(AudienceApi);
  private readonly session = inject(AdminSession);

  readonly email = signal('');
  readonly busy = signal(false);
  readonly confirming = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly result = signal<FeedbackAuthorExport | null>(null);

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  async load(): Promise<void> {
    const id = this.session.portfolio()?.id; if (!id) return;
    this.busy.set(true); this.note.set(null); this.confirming.set(false);
    try {
      this.result.set(await firstValueFrom(this.api.exportAuthor(id, this.email().trim())));
    } catch (e) { this.result.set(null); this.fail(e); } finally { this.busy.set(false); }
  }

  download(x: FeedbackAuthorExport): void {
    const blob = new Blob([JSON.stringify(x, null, 2)], { type: 'application/json' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url; a.download = `feedback-${x.email}.json`; a.click();
    URL.revokeObjectURL(url);
  }

  async erase(): Promise<void> {
    const id = this.session.portfolio()?.id; const x = this.result(); if (!id || !x) return;
    if (!this.confirming()) { this.confirming.set(true); this.note.set({ text: 'Once more to erase every record under this address; it cannot be brought back.', bad: false }); return; }
    this.busy.set(true); this.note.set(null);
    try {
      const n = await firstValueFrom(this.api.eraseAuthor(id, x.email));
      this.note.set({ text: `Erased ${n} ${n === 1 ? 'record' : 'records'}.`, bad: false });
      this.result.set(null);
    } catch (e) { this.fail(e); } finally { this.busy.set(false); this.confirming.set(false); }
  }

  private fail(e: unknown): void { const p = e as ApiProblem; this.note.set({ text: p.detail || p.title, bad: true }); }
}
