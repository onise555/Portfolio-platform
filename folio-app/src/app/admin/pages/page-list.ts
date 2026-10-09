import { Icon } from 'design';
import { AdminConfirm } from '../shared/confirm';
import { RowMenu, RowMenuItem } from '../shared/ui/row-menu';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { count } from '../shared/plural';
import { OwnerPage, PAGE_KINDS, PagesApi } from './pages-api';

import { SectionTabs } from '../shared/section-tabs';
/**
 * The standing pages - privacy, imprint, uses, now, and anything else - drafts included, in
 * the owner's order. From the list a page can be opened, published, taken down or deleted;
 * a refusal (publishing an empty page, say) is shown on the row it belongs to.
 *
 * The order the site links them in is the order here, changed with Up and Down rather than by
 * typing numbers: a move re-numbers only the pages whose place changed, each with the version it
 * was read at, so a move never overwrites an edit made elsewhere. The list is read again after
 * every change rather than patched locally.
 */
@Component({
  selector: 'folio-admin-page-list',
  imports: [SectionTabs, RouterLink, Icon, RowMenu],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Pages</h1>
          <p class="screen__lead">
            @if (pages(); as list) { {{ countOf(list.length) }}. } A page is on the site once it has content and is published; header and footer decide where it is linked.
          </p>
        </div>
        <a class="button" routerLink="/admin/pages/new">New page</a>
      </header>
      <folio-admin-tabs />

      @if (problem(); as p) {
        <div class="actions" role="alert">
          <p class="note note--bad">{{ p }}</p>
          <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
        </div>
      }

      @if (pages(); as list) {
        @if (list.length) {
          <table class="table">
            <thead>
              <tr><th>Title</th><th>Kind</th><th>State</th><th>Linked from</th><th>Place</th><th></th></tr>
            </thead>
            <tbody>
              @for (p of list; track p.id; let i = $index, first = $first, last = $last) {
                <tr>
                  <td><a [routerLink]="['/admin/pages', p.id]">{{ p.title }}</a><br /><small class="note">/{{ p.slug }}</small></td>
                  <td>{{ kindName(p.kind) }}</td>
                  <td><span class="state" [class.state--published]="p.state === 'Published'">{{ p.state }}</span></td>
                  <td>{{ placement(p) }}</td>
                  <td>
                    <span class="actions order">
                      <button class="ibtn ibtn--small" type="button" (click)="move(i, -1)" [disabled]="first || moving()" [attr.aria-label]="'Move ' + p.title + ' up'"><folio-icon name="chevron-up" /></button>
                      <button class="ibtn ibtn--small" type="button" (click)="move(i, 1)" [disabled]="last || moving()" [attr.aria-label]="'Move ' + p.title + ' down'"><folio-icon name="chevron-down" /></button>
                    </span>
                  </td>
                  <td>
                    <div class="actions row-end">
                      <a class="button button--quiet button--small" [routerLink]="['/admin/pages', p.id]">Edit</a>
                      <folio-row-menu [label]="'Actions for ' + p.title" [items]="menuOf(p)" />
                    </div>
                    @if (notes()[p.id]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">No pages yet. A site that collects names and emails needs at least a privacy notice - start with a new page.</p>
        }
        @if (moveNote(); as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
      } @else if (!problem()) {
        <p class="empty" role="status">Reading the pages…</p>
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
  readonly notes = signal<Record<string, string>>({});
  readonly moving = signal(false);
  readonly moveNote = signal<string | null>(null);
  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
  }

  private async load(portfolioId: string): Promise<void> {
    try {
      const pages = await firstValueFrom(this.api.pages(portfolioId));
      this.pages.set([...pages].sort((a, b) => a.order - b.order || a.title.localeCompare(b.title)));
      this.problem.set(null);
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'The pages could not be read.');
    }
  }

  async publish(p: OwnerPage): Promise<void> { await this.act(p, () => firstValueFrom(this.api.publishPage(p.id))); }
  async unpublish(p: OwnerPage): Promise<void> { await this.act(p, () => firstValueFrom(this.api.unpublishPage(p.id))); }
  async remove(p: OwnerPage): Promise<void> { await this.act(p, () => firstValueFrom(this.api.deletePage(p.id))); }

  retry(): void { const id = this.portfolioId(); if (id) void this.load(id); }

  /**
   * Moves a page one place and numbers the list 0, 1, 2… in its new order. Only the pages whose
   * number changes are written, each read first for its version, so the save names it.
   */
  async move(i: number, by: -1 | 1): Promise<void> {
    const list = [...(this.pages() ?? [])];
    const j = i + by;
    const portfolioId = this.portfolioId();
    if (j < 0 || j >= list.length || !portfolioId) return;
    [list[i], list[j]] = [list[j], list[i]];
    this.moving.set(true);
    this.moveNote.set(null);
    try {
      for (const [n, p] of list.entries()) {
        if (p.order === n) continue;
        const { value, etag } = await firstValueFrom(this.api.page(p.id));
        await firstValueFrom(this.api.updatePage(p.id, {
          title: value.title, slug: value.slug, order: n, showInHeader: value.showInHeader, showInFooter: value.showInFooter,
          metaTitle: value.seo.metaTitle ?? null, metaDescription: value.seo.metaDescription ?? null, ogImageId: value.seo.ogImageId ?? null
        }, etag));
      }
    } catch (e) {
      const p = e as ApiProblem;
      this.moveNote.set(`The new order was not saved in full: ${p.detail || p.title}`);
    } finally {
      await this.load(portfolioId);
      this.moving.set(false);
    }
  }

  countOf(n: number): string { return count(n, 'page'); }

  private readonly confirm = inject(AdminConfirm);

  /** The row's "⋯": see it on the site, put it up or take it down, delete it - the last asked first. */
  menuOf(p: OwnerPage): RowMenuItem[] {
    const busy = this.busy() === p.id;
    return [
      { label: 'Open on the site', href: '/' + p.slug, disabled: p.state !== 'Published' },
      p.state === 'Published'
        ? { label: 'Take it down', run: () => void this.unpublish(p), disabled: busy }
        : { label: 'Publish', run: () => void this.publish(p), disabled: busy },
      { label: 'Delete this page…', danger: true, divider: true, disabled: busy, run: () => void this.askRemove(p) }
    ];
  }

  private async askRemove(p: OwnerPage): Promise<void> {
    const yes = await this.confirm.ask({
      title: `Delete “${p.title}”?`,
      text: `The page and its translations go for good, and /${p.slug} answers “not found”. Taking it down instead keeps it to put back.`,
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove(p);
  }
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
      if (portfolioId) await this.load(portfolioId);
    } catch (e) {
      const problem = e as ApiProblem;
      this.notes.update(n => ({ ...n, [p.id]: problem.detail || problem.title }));
    } finally {
      this.busy.set(null);
    }
  }
}
