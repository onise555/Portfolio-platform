import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Discipline, LANGUAGES, SiteApi, Thread, ThreadEvidence, WorkItem, reason } from './site-api';

/**
 * One throughline, edited: the claim, and the pieces that prove it in order, each with the
 * practice it proves it in, a note of up to three hundred characters, and optionally the block
 * in that piece the note points at. The API takes the whole thread on every save and holds the
 * line itself: two to twelve pieces, each cited once, across at least two practices.
 *
 * The translation is the title and the claim in the other language; the notes stay as written.
 * It cannot be read back by the owner, so the panel starts from what the public side answers
 * when the portfolio is published, and empty otherwise.
 */
@Component({
  selector: 'folio-site-thread-editor',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ thread()?.title || 'New throughline' }}</h1>
          @if (thread(); as t) { <p class="screen__lead"><a [href]="'/threads/' + t.slug" target="_blank" rel="noopener">/threads/{{ t.slug }}</a></p> }
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/threads">All throughlines</a>
          @if (thread()) { <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">Delete</button> }
        </div>
      </header>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      @if (missing()) { <p class="note note--bad">There is no throughline with this id. It may have been deleted; the list has what is left.</p> }

      <form class="panel" [formGroup]="facts" (ngSubmit)="save()" novalidate>
        <h2 class="panel__title">The claim</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">Title</span><input class="input" formControlName="title" required maxlength="80" /></label>
          <label class="field"><span class="field__label">Address <em>/threads/…</em></span><input class="input" formControlName="slug" pattern="[a-z0-9-]+" required /></label>
        </div>
        <label class="field"><span class="field__label">Claim <em>one sentence the pieces prove; up to 300 characters</em></span>
          <textarea class="input input--area" rows="2" formControlName="claim" required maxlength="300"></textarea></label>
        <label class="field" style="max-inline-size: 12rem"><span class="field__label">Order <em>lowest first</em></span><input class="input" type="number" min="0" formControlName="order" /></label>

        <div class="screen__head">
          <h2 class="panel__title">The pieces <em class="note">{{ evidence().length }} of 2 to 12, across at least two practices</em></h2>
          <button class="button button--quiet" type="button" (click)="addEvidence()" [disabled]="evidence().length >= 12">Add a piece</button>
        </div>
        @for (e of evidence(); track $index; let i = $index) {
          <div class="piece">
            <div class="row row--2">
              <label class="field"><span class="field__label">Piece</span>
                <select class="input" [value]="e.workItemId" (change)="setWork(i, asInput($event).value)">
                  <option value="" [selected]="'' === (e.workItemId)">Choose a piece…</option>
                  @for (w of work(); track w.id) { <option [value]="w.id" [selected]="w.id === (e.workItemId)">{{ w.title }}{{ w.state === 'Published' ? '' : ' (draft)' }}</option> }
                </select></label>
              <label class="field"><span class="field__label">Practice it proves it in</span>
                <select class="input" [value]="e.disciplineId" (change)="set(i, 'disciplineId', asInput($event).value)">
                  <option value="" [selected]="'' === (e.disciplineId)">Choose…</option>
                  @for (d of disciplinesFor(e.workItemId); track d.id) { <option [value]="d.id" [selected]="d.id === (e.disciplineId)">{{ d.name }}</option> }
                </select></label>
            </div>
            <label class="field"><span class="field__label">Note <em>what this piece shows; up to 300 characters</em></span>
              <input class="input" [value]="e.note" (input)="set(i, 'note', asInput($event).value)" maxlength="300" /></label>
            @if (blocksFor(e.workItemId).length) {
              <label class="field"><span class="field__label">Points at <em>a block in the piece, or the piece as a whole</em></span>
                <select class="input" [value]="e.anchorBlockId ?? ''" (change)="set(i, 'anchorBlockId', asInput($event).value || null)">
                  <option value="" [selected]="'' === (e.anchorBlockId ?? '')">The whole piece</option>
                  @for (b of blocksFor(e.workItemId); track b.id; let j = $index) { <option [value]="b.id" [selected]="b.id === (e.anchorBlockId ?? '')">{{ j + 1 }}. {{ b.type }}{{ b.title ? ': ' + b.title : '' }}</option> }
                </select></label>
            }
            <div class="actions">
              <button class="button button--quiet" type="button" (click)="move(i, -1)" [disabled]="i === 0">Up</button>
              <button class="button button--quiet" type="button" (click)="move(i, 1)" [disabled]="i === evidence().length - 1">Down</button>
              <button class="button button--danger" type="button" (click)="removeEvidence(i)">Remove</button>
            </div>
          </div>
        } @empty {
          <p class="note">No pieces yet. A throughline needs at least two, from two different practices.</p>
        }
        <div class="actions">
          <button class="button" type="submit" [disabled]="facts.invalid || busy()">{{ thread() ? 'Save' : 'Create the throughline' }}</button>
        </div>
      </form>

      @if (thread(); as t) {
        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">In {{ languageName(other()) }}</h2>
            <p class="note">The site's own language is {{ languageName(locale()) }}. The title and the claim; the notes stay as written.</p>
          </div>
          @if (translationNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <label class="field"><span class="field__label">Title</span><input class="input" [value]="tTitle()" (input)="tTitle.set(asInput($event).value)" maxlength="80" /></label>
          <label class="field"><span class="field__label">Claim</span><textarea class="input input--area" rows="2" [value]="tClaim()" (input)="tClaim.set(asInput($event).value)" maxlength="300"></textarea></label>
          <div class="actions">
            <button class="button" type="button" (click)="saveTranslation()" [disabled]="!tTitle() || !tClaim() || busy()">Save the {{ languageName(other()) }} text</button>
            <button class="button button--danger" type="button" (click)="removeTranslation()" [disabled]="busy()">Remove the {{ languageName(other()) }} text</button>
          </div>
        </section>
      }
    </div>
  `,
  styles: `.piece { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }`
})
export class ThreadEditor {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });

  readonly thread = signal<Thread | null>(null);
  readonly missing = signal(false);
  readonly locale = signal('en');
  readonly other = computed(() => LANGUAGES.find(l => l !== this.locale()) ?? 'ka');
  readonly evidence = signal<ThreadEvidence[]>([]);
  readonly work = signal<WorkItem[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly translationNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly tTitle = signal('');
  readonly tClaim = signal('');

  readonly facts = this.fb.group({
    title: ['', [Validators.required, Validators.maxLength(80)]],
    slug: ['', [Validators.required, Validators.pattern(/^[a-z0-9-]+$/)]],
    claim: ['', [Validators.required, Validators.maxLength(300)]],
    order: [0, Validators.min(0)]
  });

  constructor() {
    effect(() => {
      const id = this.id();
      const portfolio = this.session.portfolio();
      if (portfolio) void this.load(portfolio.id, id);
    });
  }

  private async load(portfolioId: string, id: string | null): Promise<void> {
    try {
      const [all, disciplines] = await Promise.all([firstValueFrom(this.api.export(portfolioId)), firstValueFrom(this.api.disciplines())]);
      this.locale.set(all.portfolio.content.defaultLocale);
      this.work.set(all.work);
      this.disciplines.set(disciplines);
      if (!id) { this.thread.set(null); this.evidence.set([]); this.facts.reset(); return; }
      const t = all.threads.find(x => x.id === id) ?? null;
      this.thread.set(t);
      this.missing.set(t === null);
      if (!t) return;
      this.evidence.set(t.evidence.map(e => ({ workItemId: e.workItemId, disciplineId: e.disciplineId, note: e.note, anchorBlockId: e.anchorBlockId ?? null })));
      this.facts.reset({ title: t.title, slug: t.slug, claim: t.claim, order: t.order });
      await this.loadTranslation(t);
    } catch (e) {
      this.fail(e);
    }
  }

  private async loadTranslation(t: Thread): Promise<void> {
    const p = this.session.portfolio();
    if (!p || p.state !== 'Published') { this.tTitle.set(''); this.tClaim.set(''); return; }
    const tr = await firstValueFrom(this.api.publicThread(p.slug, t.slug, this.other()));
    const has = tr !== null && tr.language === this.other();
    this.tTitle.set(has ? tr.title : '');
    this.tClaim.set(has ? tr.claim : '');
  }

  async save(): Promise<void> {
    if (this.facts.invalid) return;
    const v = this.facts.getRawValue();
    const portfolio = this.session.portfolio();
    const t = this.thread();
    const body = { title: v.title, slug: v.slug, claim: v.claim, order: v.order, evidence: this.evidence() };
    await this.run(async () => {
      if (t) {
        await firstValueFrom(this.api.updateThread(t.id, body));
        await this.load(portfolio!.id, t.id);
        this.ok('Saved.');
      } else {
        if (!portfolio) throw { title: 'No portfolio to add to.' };
        const id = await firstValueFrom(this.api.createThread(portfolio.id, body));
        await this.router.navigate(['/admin/threads', id]);
      }
    });
  }

  async remove(): Promise<void> {
    const t = this.thread();
    if (!t || !confirm(`Delete "${t.title}"? The pieces it strings together stay.`)) return;
    await this.run(async () => { await firstValueFrom(this.api.deleteThread(t.id)); await this.router.navigate(['/admin/threads']); });
  }

  async saveTranslation(): Promise<void> {
    const t = this.thread();
    if (!t) return;
    this.translationNote.set(null);
    await this.run(async () => {
      try {
        await firstValueFrom(this.api.setThreadTranslation(t.id, this.other(), { title: this.tTitle(), claim: this.tClaim() }));
        this.translationNote.set({ text: `The ${this.languageName(this.other())} text is saved.`, bad: false });
      } catch (e) { this.translationNote.set({ text: reason(e), bad: true }); }
    });
  }

  async removeTranslation(): Promise<void> {
    const t = this.thread();
    if (!t) return;
    this.translationNote.set(null);
    await this.run(async () => {
      try {
        await firstValueFrom(this.api.deleteThreadTranslation(t.id, this.other()));
        this.tTitle.set(''); this.tClaim.set('');
        this.translationNote.set({ text: `The ${this.languageName(this.other())} text is removed.`, bad: false });
      } catch (e) { this.translationNote.set({ text: reason(e), bad: true }); }
    });
  }

  // --- the pieces ------------------------------------------------------------------------------

  addEvidence(): void { this.evidence.update(e => [...e, { workItemId: '', disciplineId: '', note: '', anchorBlockId: null }]); }
  removeEvidence(i: number): void { this.evidence.update(e => e.filter((_, j) => j !== i)); }
  set(i: number, key: 'disciplineId' | 'note' | 'anchorBlockId', value: string | null): void {
    this.evidence.update(e => e.map((x, j) => (j === i ? { ...x, [key]: value } : x)));
  }
  /** A new piece resets the practice and the anchor, which belonged to the old one. */
  setWork(i: number, workItemId: string): void {
    const only = this.disciplinesFor(workItemId);
    this.evidence.update(e => e.map((x, j) => (j === i ? { ...x, workItemId, disciplineId: only.length === 1 ? only[0].id : '', anchorBlockId: null } : x)));
  }
  move(i: number, by: number): void {
    this.evidence.update(e => {
      const next = [...e];
      const j = i + by;
      if (j < 0 || j >= next.length) return e;
      [next[i], next[j]] = [next[j], next[i]];
      return next;
    });
  }
  /** The practices a piece is filed under; all of them when the piece is not chosen yet. */
  disciplinesFor(workItemId: string): Discipline[] {
    const w = this.work().find(x => x.id === workItemId);
    const all = this.disciplines();
    return w && w.disciplineIds.length ? all.filter(d => w.disciplineIds.includes(d.id)) : all;
  }
  blocksFor(workItemId: string): { id: string; type: string; title?: string | null }[] {
    const w = this.work().find(x => x.id === workItemId);
    return (w?.blocks ?? []).filter(b => !!b.id).map(b => ({ id: b.id!, type: b.type, title: b.title }));
  }

  languageName(code: string): string { return code === 'ka' ? 'Georgian' : code === 'en' ? 'English' : code; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }
  private ok(text: string): void { this.note.set({ text, bad: false }); }
  private fail(e: unknown): void { this.note.set({ text: reason(e), bad: true }); }
}
