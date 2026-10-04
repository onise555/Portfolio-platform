import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Observable, firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { OwnerPage, SiteApi, reason, remote } from './site-api';

/**
 * The owner's pages - Now, Uses, a privacy page - published or not, and what can be done to one
 * from a list: open it, publish it, take it down, delete it. The list is read from the export,
 * because no other owner read shows a draft page. A refusal (a page with no content cannot be
 * published) is shown beside the row it belongs to.
 */
@Component({
  selector: 'folio-site-pages',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Pages</h1>
          <p class="screen__lead">The site's own pages, each at /{{ '{' }}slug{{ '}' }}. A page is on the site once it has content and is published.</p>
        </div>
        <a class="button" routerLink="/admin/pages/new">New page</a>
      </header>

      @switch (pages().state) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
        }
        @case ('ready') {
          @if (items().length) {
            <table class="table">
              <thead>
                <tr><th>Title</th><th>Kind</th><th>Shown in</th><th>Order</th><th>State</th><th></th></tr>
              </thead>
              <tbody>
                @for (p of items(); track p.id) {
                  <tr>
                    <td><a [routerLink]="['/admin/pages', p.id]">{{ p.title }}</a><br /><small class="note">/{{ p.slug }}</small></td>
                    <td>{{ p.kind }}</td>
                    <td>{{ shownIn(p) }}</td>
                    <td>{{ p.order }}</td>
                    <td><span class="state" [class.state--published]="p.state === 'Published'">{{ p.state }}</span></td>
                    <td class="actions">
                      @if (p.state === 'Published') {
                        <button class="button button--quiet" type="button" (click)="unpublish(p)" [disabled]="busy() === p.id">Take down</button>
                      } @else {
                        <button class="button button--quiet" type="button" (click)="publish(p)" [disabled]="busy() === p.id">Publish</button>
                      }
                      <button class="button button--danger" type="button" (click)="remove(p)" [disabled]="busy() === p.id">Delete</button>
                      @if (notes()[p.id]; as n) { <span class="note note--bad">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">No pages yet. Start with a new one.</p>
          }
        }
      }
    </div>
  `
})
export class PagesList {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  private readonly source = remote(() => {
    const id = this.session.portfolio()?.id;
    return id ? this.api.export(id) : null;
  });
  readonly pages = this.source.value;
  readonly items = computed<OwnerPage[]>(() => {
    const r = this.pages();
    return r.state === 'ready' ? [...r.data.pages].sort((a, b) => a.order - b.order) : [];
  });
  readonly problem = computed(() => { const r = this.pages(); return r.state === 'error' ? reason(r.problem) : ''; });
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  reload(): void { this.source.reload(); }
  shownIn(p: OwnerPage): string {
    const where = [p.showInHeader ? 'header' : '', p.showInFooter ? 'footer' : ''].filter(Boolean);
    return where.join(' and ') || 'nowhere';
  }

  async publish(p: OwnerPage): Promise<void> { await this.act(p, () => this.api.publishPage(p.id)); }
  async unpublish(p: OwnerPage): Promise<void> { await this.act(p, () => this.api.unpublishPage(p.id)); }
  async remove(p: OwnerPage): Promise<void> {
    if (!confirm(`Delete "${p.title}"? The address /${p.slug} stops answering.`)) return;
    await this.act(p, () => this.api.deletePage(p.id));
  }

  private async act(p: OwnerPage, call: () => Observable<void>): Promise<void> {
    this.busy.set(p.id);
    this.notes.update(n => ({ ...n, [p.id]: '' }));
    try {
      await firstValueFrom(call());
      this.reload();
    } catch (e) {
      this.notes.update(n => ({ ...n, [p.id]: reason(e) }));
    } finally {
      this.busy.set(null);
    }
  }
}
