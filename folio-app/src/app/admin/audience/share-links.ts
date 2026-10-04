import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AudienceApi, ShareLink } from './audience-api';
import { RemoteState, remote } from './remote';
import { WorkNames } from './work-names';

/**
 * Every link the owner has made for one reader: what it is called, through which lens, which
 * pieces it puts first, when it was made and when it stops working, how many times it was
 * opened. A link can be revoked from the row; the token itself is shown once, when the link is
 * made, and never again.
 */
@Component({
  selector: 'folio-admin-share-links',
  imports: [RouterLink, DatePipe, RemoteState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Share links</h1>
          <p class="screen__lead">The portfolio tailored for one reader: a lens, a few pieces first, a word of introduction. Each link counts its readers.</p>
        </div>
        <a class="button" routerLink="/admin/share-links/new">New link</a>
      </header>

      @let r = links.value();
      @switch (r.state) {
        @case ('ready') {
          @if (r.value.length) {
            <table class="table">
              <thead><tr><th>Label</th><th>Lens</th><th>Puts first</th><th>Made</th><th>Expires</th><th>Views</th><th>State</th><th></th></tr></thead>
              <tbody>
                @for (l of r.value; track l.id) {
                  <tr [class.row--off]="!l.isActive">
                    <td>
                      <a [routerLink]="['/admin/share-links', l.id]">{{ l.label }}</a>
                      @if (l.privateNote) { <br /><small class="note">{{ l.privateNote }}</small> }
                      @if (l.includesDrafts) { <br /><small class="note">includes drafts</small> }
                    </td>
                    <td>{{ l.lens }}</td>
                    <td>
                      @if (l.highlighted.length) {
                        @for (id of l.highlighted; track id) { <span class="piece">{{ names.title(id) || 'a piece no longer listed' }}</span> }
                      } @else { <span class="note">—</span> }
                      @if (l.scopedTo) { <br /><small class="note">only {{ names.title(l.scopedTo) || 'one piece' }}</small> }
                    </td>
                    <td>{{ l.createdAt | date: 'd MMM yyyy' }}</td>
                    <td>{{ l.expiresAt | date: 'd MMM yyyy' }}</td>
                    <td>{{ l.viewCount }}@if (l.lastViewedAt) { <br /><small class="note">last {{ l.lastViewedAt | date: 'd MMM' }}</small> }</td>
                    <td>
                      @if (l.revokedAt) { <span class="state">revoked</span> }
                      @else if (l.isActive) { <span class="state state--published">active</span> }
                      @else { <span class="state">expired</span> }
                    </td>
                    <td class="actions">
                      @if (l.isActive) {
                        <button class="button button--quiet" type="button" (click)="revoke(l)" [disabled]="busy() === l.id">Revoke</button>
                      }
                      @if (notes()[l.id]; as n) { <span class="note note--bad">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else { <p class="empty">No links yet. Make one for the next person you write to.</p> }
        }
        @case ('error') { <folio-remote-state [problem]="r.problem" (retry)="links.reload()" /> }
        @default { <folio-remote-state /> }
      }
    </div>
  `,
  styles: `
    .table td { vertical-align: top; }
    .row--off td { color: var(--folio-text-muted); }
    .piece { display: block; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class ShareLinks {
  private readonly api = inject(AudienceApi);
  private readonly session = inject(AdminSession);
  readonly names = inject(WorkNames);

  readonly links = remote(() => this.session.portfolio()?.id, id => (id ? this.api.shareLinks(id) : null));
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  async revoke(l: ShareLink): Promise<void> {
    this.busy.set(l.id);
    this.notes.update(n => ({ ...n, [l.id]: '' }));
    try {
      await firstValueFrom(this.api.revokeShareLink(l.id));
      this.links.reload();
    } catch (e) {
      const p = e as ApiProblem;
      this.notes.update(n => ({ ...n, [l.id]: p.detail || p.title }));
    } finally { this.busy.set(null); }
  }
}
