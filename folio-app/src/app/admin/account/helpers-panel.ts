import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import { ApiProblem } from '../../core/api/models';
import { problemText } from '../../core/api/portfolio-api';
import type { components } from '../../core/api/schema';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { AdminConfirm } from '../shared/confirm';

type Helper = components['schemas']['CollaboratorDto'];

/**
 * Who helps on the portfolio (docs/ROLES.md) - the owner's to decide. Someone who helps makes and
 * edits drafts and adds pictures to the library; they cannot publish, and never see the Inbox,
 * the visits or the settings. They are added by the email of an account whose role is
 * Collaborator - accounts are made on the Users screen, never here - and removed with one ask.
 */
@Component({
  selector: 'folio-account-helpers',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    <section class="panel" aria-labelledby="helpers-title">
      <div class="fset__h"><h2 class="fset__t" id="helpers-title">Who helps on this portfolio</h2><span class="fset__a">Drafts only</span></div>
      <p class="field__help">They make and edit drafts and add pictures to your library, and mark a draft ready when it is done - you publish it. They never see the Inbox, the visits or the settings.</p>
      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
      @if (helpers(); as list) {
        @if (list.length) {
          <ul class="helpers">
            @for (h of list; track h.userId) {
              <li class="helpers__r">
                <span class="helpers__w"><b>{{ h.displayName }}</b><span>{{ h.email }} · since {{ since(h.addedAt) }}</span></span>
                <button class="button button--quiet button--small" type="button" (click)="remove(h)" [disabled]="busy()">Remove</button>
              </li>
            }
          </ul>
        } @else {
          <p class="note">Nobody helps yet.</p>
        }
      } @else if (!problem()) {
        <div class="act__skel" role="status" aria-label="Reading"><span class="skeleton"></span></div>
      }
      <form class="helpers__add" (submit)="$event.preventDefault(); add()">
        <label class="field"><span class="field__label">Email of their account <em>its role is Collaborator</em></span>
          <input class="input" type="email" autocomplete="off" [value]="email()" (input)="email.set(text($event))" [disabled]="busy()" /></label>
        <button class="button button--quiet" type="submit" [disabled]="busy() || !email().trim()">Let them help</button>
      </form>
      @if (done(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }
    </section>
  `,
  styles: `
    .helpers { list-style: none; margin: 0; padding: 0; display: grid; }
    .helpers__r { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding-block: 10px; border-block-start: 1px solid var(--folio-border); }
    .helpers__r:first-child { border-block-start: 0; }
    .helpers__w { display: grid; gap: 2px; min-inline-size: 0; }
    .helpers__w b { font-weight: 600; color: var(--folio-text-title); }
    .helpers__w span { font-size: 13px; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .helpers__add { display: grid; grid-template-columns: minmax(0, 1fr) auto; align-items: end; gap: 10px; }
    @container admin-screen (max-width: 600px) { .helpers__add { grid-template-columns: minmax(0, 1fr); } }
  `
})
export class HelpersPanel {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_ORIGIN) + '/api/v1';
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly dialog = inject(AdminConfirm);

  readonly helpers = signal<Helper[] | null>(null);
  readonly email = signal('');
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);
  readonly done = signal<string | null>(null);

  constructor() { void this.read(); }

  private async read(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    try {
      this.helpers.set((await firstValueFrom(this.admin.portfolio(id))).collaborators ?? []);
    } catch (e) {
      this.problem.set(problemText(e as ApiProblem, 'Who helps could not be read just now.'));
    }
  }

  async add(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const email = this.email().trim();
    if (!id || !email || this.busy()) return;
    await this.act(async () => {
      await firstValueFrom(this.http.post<void>(`${this.base}/portfolios/${id}/collaborators`, { email }));
      this.email.set('');
      this.done.set(`${email} can help now.`);
    });
  }

  async remove(h: Helper): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    const yes = await this.dialog.ask({
      title: `Stop ${h.displayName} helping?`,
      text: 'Their drafts and pictures stay - they were yours all along. They can no longer open the portfolio.',
      yes: 'Stop them helping', danger: true
    });
    if (!yes) return;
    await this.act(async () => {
      await firstValueFrom(this.http.delete<void>(`${this.base}/portfolios/${id}/collaborators/${h.userId}`));
      this.done.set(`${h.displayName} no longer helps.`);
    });
  }

  since(iso: string): string {
    return new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
  }

  text(e: Event): string { return (e.target as HTMLInputElement).value; }

  private async act(run: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    this.done.set(null);
    try {
      await run();
      await this.read();
    } catch (e) {
      this.problem.set(problemText(e as ApiProblem));
    } finally {
      this.busy.set(false);
    }
  }
}
