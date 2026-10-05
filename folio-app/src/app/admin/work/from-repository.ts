import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Brand } from 'design';
import { ApiProblem } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { Discipline, RepositoryDraft, Technology, WorkApi } from './work-api';

/**
 * A piece of software from its repository, in two steps: the address in, a draft out - title,
 * address, summary, start, the stack from its languages, the README as the first block, the
 * homepage as the live link - and then the owner's corrections and their yes.
 *
 * Reading creates nothing. The draft is the owner's to change: every field the confirm takes is
 * editable here, the stack can lose a language or gain a technology from the vocabulary, and the
 * practices are ticked as for any piece. What the host said is worth knowing - a missing README,
 * an archived repository - is listed as it came. The confirm goes through the same commands a
 * piece made by hand does, so a slug already in use is the ordinary refusal; names the vocabulary
 * does not have are created under Other, and the result says how many.
 */
@Component({
  selector: 'folio-admin-from-repository',
  imports: [RouterLink, DatePipe, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">From a repository</h1>
          <p class="screen__lead">A GitHub address in, a draft of the piece out. Nothing is created until you confirm.</p>
        </div>
        <a class="button button--quiet" routerLink="/admin/work">All work</a>
      </header>

      <form class="panel" (submit)="$event.preventDefault(); read()">
        <label class="field"><span class="field__label">Repository</span>
          <input class="input" type="url" required [value]="address()" (input)="address.set(asInput($event).value)" placeholder="https://github.com/owner/name" /></label>
        @if (readNote(); as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
        <div class="actions"><button class="button" type="submit" [disabled]="busy() || !address().trim()">{{ busy() && !draft() ? 'Reading…' : 'Read it' }}</button></div>
      </form>

      @if (draft(); as d) {
        <section class="panel">
          <h2 class="panel__title">The draft</h2>
          <p class="note">{{ d.stars }} stars · {{ d.forks }} forks@if (d.pushedAt) { · last pushed {{ d.pushedAt | date: 'd MMM yyyy' }} }</p>
          @for (w of d.warnings; track w) { <p class="note note--bad">{{ w }}</p> }

          <div class="row row--2">
            <label class="field"><span class="field__label">Title</span>
              <input class="input" [value]="d.title" (input)="patch({ title: asInput($event).value })" /></label>
            <label class="field"><span class="field__label">Address <em>/work/…</em></span>
              <input class="input" pattern="[a-z0-9\-]+" [value]="d.slug" (input)="patch({ slug: asInput($event).value })" /></label>
          </div>
          <label class="field"><span class="field__label">Summary</span>
            <textarea class="input input--area" rows="3" [value]="d.summary" (input)="patch({ summary: asArea($event).value })"></textarea></label>
          <div class="row row--3">
            <label class="field"><span class="field__label">Repository</span>
              <input class="input" type="url" [value]="d.repositoryUrl" (input)="patch({ repositoryUrl: asInput($event).value })" /></label>
            <label class="field"><span class="field__label">Started</span>
              <input class="input" type="date" [value]="d.start" (input)="patch({ start: asInput($event).value })" /></label>
            <label class="field"><span class="field__label">Live</span>
              <input class="input" type="url" [value]="d.liveUrl ?? ''" (input)="patch({ liveUrl: asInput($event).value || null })" /></label>
          </div>

          <div class="field">
            <span class="field__label">Stack <em>matched to the vocabulary by name; new names are created under Other</em></span>
            <ul class="stack">
              @for (t of d.technologies; track t) {
                <li class="chip">
                  <folio-brand [icon]="known(t)?.icon ?? null" [name]="t" />
                  <span>{{ t }}</span>
                  @if (!known(t)) { <small class="note">new</small> }
                  <button type="button" class="chip__x" (click)="dropTech(t)" [attr.aria-label]="'Remove ' + t">×</button>
                </li>
              } @empty { <li class="note">No languages found.</li> }
            </ul>
            @if (addable().length) {
              <div class="actions">
                <select class="input" style="inline-size:auto" aria-label="Technology to add" (change)="addTech(asSelect($event))">
                  <option value="" selected>Add a technology…</option>
                  @for (t of addable(); track t.id) { <option [value]="t.name">{{ t.name }}</option> }
                </select>
              </div>
            }
          </div>

          @if (disciplines().length) {
            <div class="field">
              <span class="field__label">Practices <em>which faces show it</em></span>
              <div class="actions">
                @for (x of disciplines(); track x.id) {
                  <label class="check"><input type="checkbox" [checked]="chosen().has(x.id)" (change)="toggle(x.id)" /> {{ x.name }}</label>
                }
              </div>
            </div>
          }

          <label class="field"><span class="field__label">First block <em>the README, Markdown as written; empty adds no block</em></span>
            <textarea class="input input--area input--mono" rows="12" [value]="d.body ?? ''" (input)="patch({ body: asArea($event).value || null })"></textarea></label>

          @if (confirmNote(); as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
          <div class="actions">
            <button class="button" type="button" (click)="confirm()" [disabled]="busy() || !d.title.trim() || !d.slug.trim()">Create the piece</button>
            <button class="button button--quiet" type="button" (click)="draft.set(null)" [disabled]="busy()">Start again</button>
          </div>
        </section>
      }
    </div>
  `,
  styles: `
    .stack { list-style: none; margin: 0; padding: 0; display: flex; flex-wrap: wrap; gap: var(--folio-space-1); }
    .chip { display: inline-flex; align-items: center; gap: var(--folio-space-1); padding: 2px 2px 2px var(--folio-space-1); border: 1px solid var(--folio-border); border-radius: 999px; background: var(--folio-bg); font-size: var(--folio-step--1); --brand-size: 20px; }
    .chip__x { font: inherit; inline-size: 28px; block-size: 28px; border: 0; border-radius: 999px; background: none; color: var(--folio-text-muted); cursor: pointer; }
    .chip__x:hover { color: var(--folio-accent); }
  `
})
export class FromRepository {
  private readonly api = inject(WorkApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);

  readonly address = signal('');
  readonly draft = signal<RepositoryDraft | null>(null);
  readonly technologies = signal<Technology[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly chosen = signal(new Set<string>());
  readonly busy = signal(false);
  readonly readNote = signal<string | null>(null);
  readonly confirmNote = signal<string | null>(null);

  readonly addable = computed(() => {
    const have = new Set((this.draft()?.technologies ?? []).map(t => t.toLowerCase()));
    return [...this.technologies()].filter(t => !have.has(t.name.toLowerCase())).sort((a, b) => a.name.localeCompare(b.name));
  });

  constructor() { void this.loadVocabulary(); }

  async read(): Promise<void> {
    const portfolio = this.session.portfolio()?.id;
    if (!portfolio) { this.readNote.set('There is no portfolio to add the piece to yet.'); return; }
    this.busy.set(true);
    this.readNote.set(null);
    try {
      this.draft.set(await firstValueFrom(this.api.draftFromRepository(portfolio, this.address().trim())));
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.readNote.set(p.detail || p.title || 'The repository could not be read.');
    } finally { this.busy.set(false); }
  }

  async confirm(): Promise<void> {
    const portfolio = this.session.portfolio()?.id;
    const d = this.draft();
    if (!portfolio || !d) return;
    this.busy.set(true);
    this.confirmNote.set(null);
    try {
      const made = await firstValueFrom(this.api.confirmRepositoryDraft(portfolio, d, [...this.chosen()]));
      await this.router.navigate(['/admin/work', made.workItemId], {
        state: { note: `Created from the repository: ${made.technologies} technologies (${made.technologiesCreated} new, filed under Other), ${made.blocks} block${made.blocks === 1 ? '' : 's'}.` }
      });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.confirmNote.set(p.detail || p.title || 'The piece could not be created.');
    } finally { this.busy.set(false); }
  }

  patch(change: Partial<RepositoryDraft>): void { this.draft.update(d => (d ? { ...d, ...change } : d)); }
  known(name: string): Technology | undefined { return this.technologies().find(t => t.name.toLowerCase() === name.toLowerCase()); }
  dropTech(name: string): void { this.patch({ technologies: (this.draft()?.technologies ?? []).filter(t => t !== name) }); }
  addTech(select: HTMLSelectElement): void {
    if (select.value) this.patch({ technologies: [...(this.draft()?.technologies ?? []), select.value] });
    select.value = '';
  }
  toggle(id: string): void { this.chosen.update(s => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; }); }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private async loadVocabulary(): Promise<void> {
    try { this.technologies.set(await firstValueFrom(this.api.technologies())); } catch { /* names still go through; marks do not show */ }
    try { this.disciplines.set(await firstValueFrom(this.admin.disciplines())); } catch { /* no practices offered */ }
  }
}
