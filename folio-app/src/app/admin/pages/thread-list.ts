import { Icon } from 'design';
import { AdminConfirm } from '../shared/confirm';
import { RowMenu, RowMenuItem } from '../shared/ui/row-menu';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, Discipline } from '../admin-api';
import { AdminSession } from '../admin-session';
import { count } from '../shared/plural';
import { PagesApi, Thread } from './pages-api';

import { SectionTabs } from '../shared/section-tabs';
/**
 * The throughlines: one skill each, claimed once and proved in at least two practices. The
 * list shows the claim and which practices its evidence spans, because that span is what makes
 * a thread a thread rather than a tag. Deleting one asks twice; nothing else refers to a thread,
 * so nothing else changes when it goes.
 *
 * Their order on the site is the order here, changed with Up and Down; a move re-numbers only
 * the throughlines whose place changed. There is no draft state: a saved throughline is live.
 */
@Component({
  selector: 'folio-admin-thread-list',
  imports: [SectionTabs, RouterLink, Icon, RowMenu],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Throughlines</h1>
          <p class="screen__lead">
            @if (threads(); as list) { {{ countOf(list.length) }}. } Each one is a skill, proved by work from at least two practices. Saved ones are on the site at once.
          </p>
        </div>
        <a class="button" routerLink="/admin/threads/new">New throughline</a>
      </header>
      <folio-admin-tabs />

      @if (problem(); as p) {
        <div class="actions" role="alert">
          <p class="note note--bad">{{ p }}</p>
          <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
        </div>
      }

      @if (threads(); as list) {
        @if (list.length) {
          <table class="table">
            <thead>
              <tr><th>Title and claim</th><th>Practices</th><th>Proofs</th><th>Place</th><th></th></tr>
            </thead>
            <tbody>
              @for (t of list; track t.id; let i = $index, first = $first, last = $last) {
                <tr>
                  <td><a [routerLink]="['/admin/threads', t.id]">{{ t.title }}</a><br /><small class="note">{{ t.claim }}</small></td>
                  <td>{{ practices(t) }}</td>
                  <td>{{ t.evidence.length }}</td>
                  <td>
                    <span class="actions order">
                      <button class="ibtn ibtn--small" type="button" (click)="move(i, -1)" [disabled]="first || moving()" [attr.aria-label]="'Move ' + t.title + ' up'"><folio-icon name="chevron-up" /></button>
                      <button class="ibtn ibtn--small" type="button" (click)="move(i, 1)" [disabled]="last || moving()" [attr.aria-label]="'Move ' + t.title + ' down'"><folio-icon name="chevron-down" /></button>
                    </span>
                  </td>
                  <td>
                    <div class="actions row-end">
                      <a class="button button--quiet button--small" [routerLink]="['/admin/threads', t.id]">Edit</a>
                      <folio-row-menu [label]="'Actions for ' + t.title" [items]="menuOf(t)" />
                    </div>
                    @if (notes()[t.id]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">No throughlines yet. Name a skill your work proves in more than one practice - start with a new throughline.</p>
        }
        @if (moveNote(); as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
      } @else if (!problem()) {
        <p class="empty" role="status">Reading the throughlines…</p>
      }
    </div>
  `
})
export class ThreadList {
  private readonly api = inject(PagesApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);

  readonly threads = signal<Thread[] | null>(null);
  readonly disciplines = signal<Discipline[]>([]);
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
    void firstValueFrom(this.admin.disciplines()).then(d => this.disciplines.set(d), () => { /* ids stay unnamed */ });
  }

  private async load(portfolioId: string): Promise<void> {
    try {
      const threads = await firstValueFrom(this.api.threads(portfolioId));
      this.threads.set([...threads].sort((a, b) => a.order - b.order || a.title.localeCompare(b.title)));
      this.problem.set(null);
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'The throughlines could not be read.');
    }
  }

  retry(): void { const id = this.portfolioId(); if (id) void this.load(id); }

  /** Moves one place and numbers the list 0, 1, 2… in its new order, writing only what changed. */
  async move(i: number, by: -1 | 1): Promise<void> {
    const list = [...(this.threads() ?? [])];
    const j = i + by;
    const portfolioId = this.portfolioId();
    if (j < 0 || j >= list.length || !portfolioId) return;
    [list[i], list[j]] = [list[j], list[i]];
    this.moving.set(true);
    this.moveNote.set(null);
    try {
      for (const [n, t] of list.entries()) {
        if (t.order === n) continue;
        await firstValueFrom(this.api.updateThread(t.id, { slug: t.slug, title: t.title, claim: t.claim, order: n,
          evidence: t.evidence.map(e => ({ workItemId: e.workItemId, disciplineId: e.disciplineId, note: e.note, anchorBlockId: e.anchorBlockId ?? null })) }));
      }
    } catch (e) {
      const p = e as ApiProblem;
      this.moveNote.set(`The new order was not saved in full: ${p.detail || p.title}`);
    } finally {
      await this.load(portfolioId);
      this.moving.set(false);
    }
  }

  countOf(n: number): string { return count(n, 'throughline'); }

  private readonly confirm = inject(AdminConfirm);

  /** The row's "⋯": see it on the site, or delete it after a question. */
  menuOf(t: Thread): RowMenuItem[] {
    return [
      { label: 'Open on the site', href: '/threads/' + t.slug },
      { label: 'Delete this throughline…', danger: true, divider: true, disabled: this.busy() === t.id, run: () => void this.askRemove(t) }
    ];
  }

  private async askRemove(t: Thread): Promise<void> {
    const yes = await this.confirm.ask({
      title: `Delete “${t.title}”?`,
      text: `The claim and its ${t.evidence.length === 1 ? 'proof go' : t.evidence.length + ' proofs go'} for good; the pieces it pointed at are not touched.`,
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove(t);
  }

  practices(t: Thread): string {
    const ids = [...new Set(t.evidence.map(e => e.disciplineId))];
    return ids.map(id => this.disciplines().find(d => d.id === id)?.name ?? '…').join(', ');
  }

  async remove(t: Thread): Promise<void> {
    const portfolioId = this.portfolioId();
    this.busy.set(t.id);
    this.notes.update(n => ({ ...n, [t.id]: '' }));
    try {
      await firstValueFrom(this.api.deleteThread(t.id));
      if (portfolioId) await this.load(portfolioId);
    } catch (e) {
      const p = e as ApiProblem;
      this.notes.update(n => ({ ...n, [t.id]: p.detail || p.title }));
    } finally {
      this.busy.set(null);
    }
  }
}
