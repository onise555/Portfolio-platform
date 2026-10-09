import { AdminConfirm } from '../shared/confirm';
import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { AdminCrumb } from '../shared/crumb';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, Discipline } from '../admin-api';
import { AdminSession } from '../admin-session';
import { WorkItemSummary } from '../../core/api/models';
import { unsavedGuard } from '../shared/unsaved';
import { allWork } from '../site/site-api';
import { Block, PagesApi, Thread, ThreadEvidence, blockGist } from './pages-api';

type Note = { text: string; bad: boolean };
type Draft = { slug: string; title: string; claim: string; order: number };
type Proof = { workItemId: string; disciplineId: string; note: string; anchorBlockId: string | null };

// The domain's limits (Thread, ThreadEvidence, Slug), checked here so the form says what is
// wrong before the API has to.
const MAX_TITLE = 80;
const MAX_CLAIM = 300;
const MAX_NOTE = 300;
const MIN_EVIDENCE = 2;
const MAX_EVIDENCE = 12;

/**
 * One throughline, edited - or, at `threads/new`, created. A thread is a skill, a one-sentence
 * claim, and the proofs: each a piece of work, the practice it is being read as here, a note
 * saying what it proves, and optionally the block of the case study the reader should land on.
 *
 * The whole thread is saved at once, evidence included, because the API refuses a partial edit:
 * removing one proof could leave the thread in a single practice, which it is not allowed to be.
 * The same rules the domain holds - two to twelve proofs, each work cited once, at least two
 * distinct practices, every proof with a note - are checked as the owner types, and Save stays
 * off until they hold. The practice offered for a proof is one of that piece's own practices.
 *
 * The pieces come from the work list, not the whole portfolio export; a piece's blocks - for
 * "land on" - are read when it is chosen for a proof. A throughline has no draft: saving puts it
 * on the site, and the button says so. Its place among the others is set with Up and Down on the
 * list. Leaving with unsaved changes asks first.
 */
@Component({
  selector: 'folio-admin-thread-editor',
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ isNew() ? 'New throughline' : (thread()?.title || 'Throughline') }}</h1>
          <p class="screen__lead">A skill, claimed once and proved in more than one practice.</p>
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/threads">All throughlines</a>
          @if (thread()) {
            <button class="button button--danger" type="button" (click)="askRemove()" [disabled]="busy()">Delete</button>
          }
        </div>
      </header>

      @if (loadProblem(); as p) {
        <div class="actions" role="alert">
          <p class="note note--bad">{{ p }}</p>
          <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
        </div>
      }
      @if (headNote(); as n) { <p class="note note--bad" role="alert">{{ n }}</p> }

      @if (ready()) {
        <section class="panel">
          <h2 class="panel__title">The claim</h2>
          <div class="row row--2">
            <label class="field"><span class="field__label">Title <em>the skill, as a heading; {{ draft().title.length }} of {{ maxTitle }}</em></span>
              <input class="input" [value]="draft().title" (input)="setDraft('title', text($event))" [attr.maxlength]="maxTitle" placeholder="Pipelines" /></label>
            <label class="field"><span class="field__label">Address <em>lower-case letters, digits, hyphens; 3 to 80</em></span>
              <input class="input" [value]="draft().slug" (input)="setDraft('slug', text($event))" maxlength="80" /></label>
          </div>
          <label class="field"><span class="field__label">Claim <em>one sentence saying what the work proves; {{ draft().claim.length }} of {{ maxClaim }}</em></span>
            <textarea class="input input--area" rows="3" [value]="draft().claim" (input)="setDraft('claim', text($event))" [attr.maxlength]="maxClaim"></textarea></label>
        </section>

        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">Evidence <em class="note">{{ proofs().length }} of {{ minEvidence }} to {{ maxEvidence }}, from {{ practiceCount() }} practices</em></h2>
            <button class="button button--quiet" type="button" (click)="addProof()" [disabled]="proofs().length >= maxEvidence || !work().length">Add a proof</button>
          </div>
          @if (!work().length) { <p class="note">There is no work to cite yet. A throughline is proved by pieces of work.</p> }

          @for (e of proofs(); track $index; let i = $index) {
            <div class="proof">
              <div class="row row--2">
                <label class="field"><span class="field__label">Work</span>
                  <select class="input" [value]="e.workItemId" (change)="setWork(i, text($event))">
                    <option value="" [selected]="!e.workItemId">Choose a piece…</option>
                    @for (w of work(); track w.id) { <option [value]="w.id" [selected]="w.id === e.workItemId">{{ w.title }}{{ w.state === 'Published' ? '' : ' (' + w.state + ')' }}</option> }
                  </select></label>
                <label class="field"><span class="field__label">Read as <em>the practice this proof stands for</em></span>
                  <select class="input" [value]="e.disciplineId" (change)="setProof(i, 'disciplineId', text($event))" [disabled]="!e.workItemId">
                    <option value="" [selected]="!e.disciplineId">Choose a practice…</option>
                    @for (d of practicesFor(e.workItemId); track d.id) { <option [value]="d.id" [selected]="d.id === e.disciplineId">{{ d.name }}</option> }
                  </select></label>
              </div>
              <label class="field"><span class="field__label">What it proves <em>{{ e.note.length }} of {{ maxNote }}</em></span>
                <textarea class="input input--area" rows="2" [value]="e.note" (input)="setProof(i, 'note', text($event))" [attr.maxlength]="maxNote"></textarea></label>
              <div class="actions actions--split">
                <label class="field field--grow"><span class="field__label">Land on <em>the block of the case study that supports it</em></span>
                  <select class="input" [value]="e.anchorBlockId ?? ''" (change)="setProof(i, 'anchorBlockId', text($event) || null)" [disabled]="!e.workItemId">
                    <option value="" [selected]="!e.anchorBlockId">The top of the case study</option>
                    @for (b of anchorsFor(e.workItemId); track b.id) { <option [value]="b.id" [selected]="b.id === e.anchorBlockId">{{ b.label }}</option> }
                  </select></label>
                <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeProof(i)" aria-label="Remove"><folio-icon name="trash" /></button>
              </div>
            </div>
          } @empty {
            <p class="empty">No proofs yet. Add at least two, from two different practices.</p>
          }
        </section>

        <section class="panel">
          @if (problems().length) {
            <ul class="problems">
              @for (p of problems(); track p) { <li class="note">{{ p }}</li> }
            </ul>
          }
          @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <p class="note">Throughlines have no draft: saving puts this one on the site straight away.</p>
          <div class="actions">
            <button class="button" type="button" (click)="save()" [disabled]="problems().length > 0 || busy() || (!isNew() && !dirty())">{{ isNew() ? 'Create the throughline' : 'Save the throughline' }}</button>
            @if (!isNew() && dirty()) { <span class="note">Unsaved changes.</span> }
          </div>
        </section>
      } @else if (missing()) {
        <p class="empty">There is no throughline with this id in the portfolio. It may have been deleted.</p>
      } @else if (!loadProblem()) {
        <p class="empty" role="status">Reading the throughline…</p>
      }
    </div>
  `,
  styles: `
    .proof { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .actions--split { align-items: end; }
    .field--grow { flex: 1 1 16rem; }
    .problems { margin: 0; padding-inline-start: 1.2em; display: grid; gap: var(--folio-space-1); }
  `
})
export class ThreadEditor {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly api = inject(PagesApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });
  readonly isNew = computed(() => this.id() === 'new');

  readonly maxTitle = MAX_TITLE;
  readonly maxClaim = MAX_CLAIM;
  readonly maxNote = MAX_NOTE;
  readonly minEvidence = MIN_EVIDENCE;
  readonly maxEvidence = MAX_EVIDENCE;

  readonly thread = signal<Thread | null>(null);
  readonly work = signal<WorkItemSummary[]>([]);
  /** Each cited piece's blocks, read when it is first chosen; "land on" lists them. */
  private readonly blocksOf = signal<Record<string, Block[] | 'reading'>>({});
  readonly disciplines = signal<Discipline[]>([]);
  readonly draft = signal<Draft>({ slug: '', title: '', claim: '', order: 0 });
  readonly proofs = signal<Proof[]>([]);
  readonly loaded = signal(false);
  readonly missing = signal(false);
  readonly loadProblem = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<Note | null>(null);
  readonly headNote = signal<string | null>(null);

  readonly ready = computed(() => this.loaded() && (this.isNew() || this.thread() !== null));

  /** Whether the form differs from the throughline as read (or, when new, holds anything). */
  readonly dirty = computed(() => {
    const t = this.thread();
    const d = this.draft();
    const proofs = this.proofs();
    if (!t) return this.isNew() && (!!d.title.trim() || !!d.claim.trim() || proofs.length > 0);
    return d.title !== t.title || d.claim !== t.claim || d.slug !== t.slug
      || JSON.stringify(proofs) !== JSON.stringify(t.evidence.map(e => ({ workItemId: e.workItemId, disciplineId: e.disciplineId, note: e.note, anchorBlockId: e.anchorBlockId ?? null })));
  });
  private done = false;
  private readonly guard = unsavedGuard(() => !this.done && this.dirty(), 'your unsaved changes to this throughline');
  askLeave() { return this.guard.ask(); }
  readonly practiceCount = computed(() => new Set(this.proofs().map(p => p.disciplineId).filter(Boolean)).size);

  /** What stands between the form and a save the API would accept, in the domain's words. */
  readonly problems = computed(() => {
    const d = this.draft();
    const proofs = this.proofs();
    const out: string[] = [];
    if (!d.title.trim()) out.push('The throughline needs a title.');
    if (d.title.trim().length > MAX_TITLE) out.push(`The title is at most ${MAX_TITLE} characters.`);
    if (!d.claim.trim()) out.push('The throughline needs a claim.');
    if (d.claim.trim().length > MAX_CLAIM) out.push(`The claim is at most ${MAX_CLAIM} characters.`);
    if (!/^[a-z0-9-]{3,80}$/.test(d.slug.trim())) out.push('The address is 3 to 80 lower-case letters, digits or hyphens.');
    if (!Number.isInteger(d.order) || d.order < 0) out.push('The order is a whole number, 0 or more.');
    if (proofs.length < MIN_EVIDENCE || proofs.length > MAX_EVIDENCE) out.push(`A throughline carries between ${MIN_EVIDENCE} and ${MAX_EVIDENCE} proofs.`);
    if (proofs.some(p => !p.workItemId || !p.disciplineId)) out.push('Every proof needs a piece of work and the practice it is read as.');
    if (proofs.some(p => !p.note.trim() || p.note.trim().length > MAX_NOTE)) out.push(`Every proof needs a note saying what it proves (at most ${MAX_NOTE} characters).`);
    const cited = proofs.map(p => p.workItemId).filter(Boolean);
    if (new Set(cited).size !== cited.length) out.push('One piece of work may be cited once in a throughline.');
    if (proofs.length >= MIN_EVIDENCE && this.practiceCount() < 2) out.push('A throughline has to be proved in at least two practices.');
    return out;
  });

  /** The top bar names this item, not the route's generic title. */
  private readonly crumbs = inject(AdminCrumb);

  constructor() {
    effect(() => this.crumbs.set(this.isNew() ? null : this.thread()?.title));
    effect(() => {
      const id = this.id();
      const portfolio = this.session.portfolio()?.id;
      if (id && portfolio) untracked(() => void this.load(portfolio, id));
    });
  }

  retry(): void {
    const id = this.id();
    const portfolio = this.session.portfolio()?.id;
    if (id && portfolio) void this.load(portfolio, id);
  }

  private async load(portfolioId: string, id: string): Promise<void> {
    this.loadProblem.set(null);
    try {
      const [work, disciplines, threads] = await Promise.all([
        allWork(this.admin, portfolioId),
        firstValueFrom(this.admin.disciplines()),
        firstValueFrom(this.api.threads(portfolioId))
      ]);
      this.disciplines.set([...disciplines].sort((a, b) => a.order - b.order));
      this.work.set([...work].sort((a, b) => a.title.localeCompare(b.title)));
      if (id === 'new') {
        this.thread.set(null);
        this.missing.set(false);
        this.draft.set({ slug: '', title: '', claim: '', order: threads.reduce((m, t) => Math.max(m, t.order + 1), 0) });
        this.proofs.set([]);
      } else {
        const t = threads.find(x => x.id === id) ?? null;
        this.missing.set(!t);
        this.thread.set(t);
        if (t) {
          this.draft.set({ slug: t.slug, title: t.title, claim: t.claim, order: t.order });
          this.proofs.set(t.evidence.map(e => ({ workItemId: e.workItemId, disciplineId: e.disciplineId, note: e.note, anchorBlockId: e.anchorBlockId ?? null })));
          for (const e of t.evidence) void this.readBlocks(e.workItemId);
        }
      }
      this.loaded.set(true);
    } catch (e) {
      const p = e as ApiProblem;
      this.loadProblem.set(`The throughline could not be read: ${p.detail || p.title || 'the server did not answer'}`);
    }
  }

  /** A piece's blocks, read once, for the "land on" list. */
  private async readBlocks(workItemId: string): Promise<void> {
    if (!workItemId || this.blocksOf()[workItemId]) return;
    this.blocksOf.update(m => ({ ...m, [workItemId]: 'reading' }));
    try {
      const w = await firstValueFrom(this.admin.workItem(workItemId));
      this.blocksOf.update(m => ({ ...m, [workItemId]: w.blocks }));
    } catch {
      this.blocksOf.update(m => { const n = { ...m }; delete n[workItemId]; return n; });
    }
  }

  // --- editing --------------------------------------------------------------------------------

  setDraft<K extends keyof Draft>(key: K, value: Draft[K]): void { this.draft.update(d => ({ ...d, [key]: value })); }

  addProof(): void { this.proofs.update(p => [...p, { workItemId: '', disciplineId: '', note: '', anchorBlockId: null }]); }
  removeProof(i: number): void { this.proofs.update(p => p.filter((_, j) => j !== i)); }

  setProof<K extends keyof Proof>(i: number, key: K, value: Proof[K]): void {
    this.proofs.update(p => p.map((x, j) => (j === i ? { ...x, [key]: value } : x)));
  }

  /** A new piece brings its own practices and blocks, so the old choice of either is dropped. */
  setWork(i: number, workItemId: string): void {
    const offered = this.practicesFor(workItemId);
    this.proofs.update(p => p.map((x, j) => j === i
      ? { ...x, workItemId, anchorBlockId: null, disciplineId: offered.some(d => d.id === x.disciplineId) ? x.disciplineId : (offered.length === 1 ? offered[0].id : '') }
      : x));
    void this.readBlocks(workItemId);
  }

  /** The practices a piece belongs to; all of them when the piece names none yet. */
  practicesFor(workItemId: string): Discipline[] {
    const w = this.work().find(x => x.id === workItemId);
    if (!w) return [];
    const own = this.disciplines().filter(d => w.disciplineIds.includes(d.id));
    return own.length ? own : this.disciplines();
  }

  anchorsFor(workItemId: string): { id: string; label: string }[] {
    const blocks = this.blocksOf()[workItemId];
    return (Array.isArray(blocks) ? blocks : []).filter(b => !!b.id).map((b, i) => ({ id: b.id as string, label: `${i + 1}. ${blockGist(b)}` }));
  }

  // --- saving ---------------------------------------------------------------------------------

  async save(): Promise<void> {
    if (this.problems().length) return;
    const portfolio = this.session.portfolio()?.id;
    const d = this.draft();
    const evidence: ThreadEvidence[] = this.proofs().map(p => ({
      workItemId: p.workItemId, disciplineId: p.disciplineId, note: p.note.trim(), anchorBlockId: p.anchorBlockId
    }));
    const body = { slug: d.slug.trim(), title: d.title.trim(), claim: d.claim.trim(), order: d.order, evidence };
    await this.run(async () => {
      const t = this.thread();
      if (t) {
        await firstValueFrom(this.api.updateThread(t.id, body));
        if (portfolio) await this.load(portfolio, t.id);
        this.note.set({ text: 'Saved. It is live on the site.', bad: false });
      } else {
        if (!portfolio) throw { title: 'No portfolio to add to.' };
        const id = await firstValueFrom(this.api.createThread(portfolio, body));
        this.done = true;
        await this.router.navigate(['/admin/threads', id]);
        this.done = false;
      }
    });
  }

  async askRemove(): Promise<void> {
    const yes = await this.dialog.ask({
      title: `Delete “${this.thread()?.title}”?`,
      text: 'The claim and its proofs go for good; the pieces it pointed at are not touched.',
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove();
  }

  async remove(): Promise<void> {
    const t = this.thread();
    if (!t) return;
    this.busy.set(true);
    this.headNote.set(null);
    try {
      await firstValueFrom(this.api.deleteThread(t.id));
      this.done = true;
      await this.router.navigate(['/admin/threads']);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.headNote.set(p.detail || p.title || 'The throughline was not deleted.');
    } finally {
      this.busy.set(false);
    }
  }

  text(e: Event): string { return (e.target as HTMLInputElement).value; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally {
      this.busy.set(false);
    }
  }
}
