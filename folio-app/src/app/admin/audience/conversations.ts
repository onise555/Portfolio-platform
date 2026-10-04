import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AdminSession } from '../admin-session';
import { AudienceApi } from './audience-api';
import { RemoteState, remote } from './remote';

/**
 * What the assistant was asked, by whom it cannot say: a conversation is a session, not a
 * person. Each row is one, with its face (the visitor's assistant or the owner's copilot), its
 * first question, how many turns it ran and whether an action is still waiting to be confirmed.
 * Transcripts expire with the session; the list shows what is still kept.
 */
@Component({
  selector: 'folio-admin-conversations',
  imports: [RouterLink, DatePipe, RemoteState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Conversations</h1>
          <p class="screen__lead">What the assistant was asked and what it answered, while the session that asked still exists.</p>
        </div>
        <a class="button" routerLink="/admin/conversations/copilot">Open the copilot</a>
      </header>

      @let r = list.value();
      @switch (r.state) {
        @case ('ready') {
          @if (r.value.length) {
            <table class="table">
              <thead><tr><th>Started</th><th>Face</th><th>First question</th><th class="num">Turns</th><th>Last activity</th><th>Expires</th><th></th></tr></thead>
              <tbody>
                @for (c of r.value; track c.id) {
                  <tr>
                    <td>{{ c.startedAt | date: 'd MMM, HH:mm' }}</td>
                    <td>{{ c.face }}</td>
                    <td class="q"><a [routerLink]="['/admin/conversations', c.id]">{{ c.firstQuestion || '(no question yet)' }}</a></td>
                    <td class="num">{{ c.turns }}</td>
                    <td>{{ c.lastActivityAt | date: 'd MMM, HH:mm' }}</td>
                    <td>{{ c.expiresAt | date: 'd MMM, HH:mm' }}</td>
                    <td>@if (c.hasPending) { <span class="state">action waiting</span> }</td>
                  </tr>
                }
              </tbody>
            </table>
          } @else { <p class="empty">No conversations kept. Ask the copilot something, or wait for a visitor to.</p> }
        }
        @case ('error') { <folio-remote-state [problem]="r.problem" (retry)="list.reload()" /> }
        @default { <folio-remote-state /> }
      }
    </div>
  `,
  styles: `
    .q { max-inline-size: 36ch; }
    .num { text-align: end; font-variant-numeric: tabular-nums; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class Conversations {
  private readonly api = inject(AudienceApi);
  private readonly session = inject(AdminSession);
  readonly list = remote(() => this.session.portfolio()?.id, id => (id ? this.api.conversations(id, 100) : null));
}
