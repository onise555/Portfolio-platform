import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { OwnerPage, PAGE_KINDS, PagesApi } from './pages-api';

/**
 * The standing pages - privacy, imprint, uses, now, and anything else - drafts included, in
 * the owner's order. From the list a page can be opened, published, taken down or deleted;
 * a refusal (publishing an empty page, say) is shown on the row it belongs to.
 *
 * The rows come from the portfolio export, the one owner route that returns draft pages, so
 * the list is read once on arrival and again after every change rather than patched locally.
 */
@Component({
  selector: 'folio-admin-page-list',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Pages</h1>
          <p class="screen__lead">
            @if (pages(); as list) { {{ list.length }} pages. } A page is on the site once it has content and is published; header and footer decide where it is linked.
          </p>
        </div>
        <a class="button" routerLink="/admin/pages/new">New page</a>
      </header>

      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }

      @if (pages(); as list) {
        @if (list.length) {
          <table class="table">
            <thead>
              <tr><th>Title</th><th>Kind</th><th>State</th><th>Linked from</th><th>Order</th><th></th></tr>
            </thead>
            <tbody>
              @for (p of list; track p.id) {
                <tr>
                  <td><a [routerLink]="['/admin/pages', p.id]">{{ p.title }}</a><br /><small class="note">address: {{ p.slug }}</small></td>
                  <td>{{ kindName(p.kind) }}</td>
                  <td><span class="state" [class.state--published]="p.state === 'Published'">{{ p.state }}</span></td>
                  <td>{{ placement(p) }}</td>
                  <td>{{ p.order }}</td>
                  <td>
                    <div class="actions">
                      @if (p.state === 'Published') {
                        <button class="button button--quiet" type="button" (click)="unpublish(p)" [disabled]="busy() === p.id">Take down</button>
                      } @else {
                        <button class="button button--quiet" type="button" (click)="publish(p)" [disabled]="busy() === p.id">Publish</button>
                      }
                      @if (confirming() === p.id) {
                        <button class="button button--danger" type="button" (click)="remove(p)" [disabled]="busy() === p.id">Yes, delete</button>
                        <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep</button>
                      } @else {
                        <button class="button button--danger" type="button" (click)="confirming.set(p.id)" [disabled]="busy() === p.id">Delete</button>
                      }
                    </div>
                    @if (notes()[p.id]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">No pages yet. A site that collects names and emails needs at least a privacy notice.</p>
        }
      } @else if (!problem()) {
        <p class="empty">Loading…</p>
      }
    </div>
  `
})
export class PageList {
  private readonly api = inject(PagesApi);
  private readonly session = inject(AdminSession);

  readonly pages = signal<OwnerPage[] | null>(null);
  readonly problem = signal<string | null>(null);
  readonly busy = signal<string | null>(null);
  readonly confirming = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});
  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
  }

  private async load(portfolioId: string): Promise<void> {
    try {
      const content = await firstValueFrom(this.api.content(portfolioId));
      this.pages.set([...content.pages].sort((a, b) => a.order - b.order || a.title.localeCompare(b.title)));
      this.problem.set(null);
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'The pages could not be read.');
    }
  }

  async publish(p: OwnerPage): Promise<void> { await this.act(p, () => firstValueFrom(this.api.publishPage(p.id))); }
  async unpublish(p: OwnerPage): Promise<void> { await this.act(p, () => firstValueFrom(this.api.unpublishPage(p.id))); }
  async remove(p: OwnerPage): Promise<void> { await this.act(p, () => firstValueFrom(this.api.deletePage(p.id))); }

  kindName(kind: string): string { return PAGE_KINDS.find(k => k.value === kind)?.name ?? kind; }

  placement(p: OwnerPage): string {
    const where = [p.showInHeader ? 'Header' : '', p.showInFooter ? 'Footer' : ''].filter(Boolean);
    return where.length ? where.join(', ') : 'Not linked';
  }

  private async act(p: OwnerPage, call: () => Promise<void>): Promise<void> {
    const portfolioId = this.portfolioId();
    this.busy.set(p.id);
    this.notes.update(n => ({ ...n, [p.id]: '' }));
    try {
      await call();
      this.confirming.set(null);
      if (portfolioId) await this.load(portfolioId);
    } catch (e) {
      const problem = e as ApiProblem;
      this.notes.update(n => ({ ...n, [p.id]: problem.detail || problem.title }));
    } finally {
      this.busy.set(null);
    }
  }
}
