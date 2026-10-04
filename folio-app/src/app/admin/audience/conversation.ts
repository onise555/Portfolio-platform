import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { AdminSession } from '../admin-session';
import { AudienceApi } from './audience-api';
import { RemoteState, remote } from './remote';
import { Transcript } from './transcript';

/**
 * One transcript, as the owner reads it: every turn, the action waiting if there is one with
 * what it would do, the outcome if one ran, and what the assistant cited. Read only: the
 * session key that could confirm or reject belongs to whoever is talking, not to the reader.
 */
@Component({
  selector: 'folio-admin-conversation',
  imports: [RouterLink, DatePipe, RemoteState, Transcript],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <p><a routerLink="/admin/conversations">Back to the conversations</a></p>
      @let r = item.value();
      @switch (r.state) {
        @case ('ready') {
          <header class="screen__head">
            <div>
              <h1 class="screen__title">{{ r.value.face }}</h1>
              <p class="screen__lead">{{ r.value.turns.length }} turns, kept until {{ r.value.expiresAt | date: 'd MMM yyyy, HH:mm' }}.</p>
            </div>
            @if (r.value.pending) { <span class="state">action waiting on the visitor</span> }
          </header>
          <folio-transcript [conversation]="r.value" />
        }
        @case ('error') { <folio-remote-state [problem]="r.problem" (retry)="item.reload()" /> }
        @default { <folio-remote-state /> }
      }
    </div>
  `
})
export class ConversationView {
  private readonly api = inject(AudienceApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null });
  readonly item = remote(
    () => ({ portfolioId: this.session.portfolio()?.id, id: this.id() }),
    ({ portfolioId, id }) => (portfolioId && id ? this.api.conversation(portfolioId, id) : null)
  );
}
