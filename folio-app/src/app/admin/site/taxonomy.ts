import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable, firstValueFrom, map } from 'rxjs';
import { AdminSession } from '../admin-session';
import { SiteApi, WorkItemSummary, inUse, reason, remote } from './site-api';

type Tab = 'disciplines' | 'technologies' | 'tools' | 'tags';

/** One row of any of the four lists, flattened to the fields the row editor shows. */
interface Row { id: string; name: string; slug: string; category: string; order: number; websiteUrl: string; icon: string }

const TECH_CATEGORIES = ['Language', 'Framework', 'Database', 'Cloud', 'DevOps', 'Testing', 'Ai', 'Other'];
const TOOL_CATEGORIES = ['AiVideo', 'AiImage', 'VideoEditing', 'Design', 'Audio', 'Other'];

/**
 * The vocabulary the whole site is filed under: the practices (disciplines), the technologies
 * the skills and the code name, the tools the films and designs name, and the tags. Four tabs,
 * one table each, edited in place: change a row and save it, or delete it - which the API
 * refuses with a count while anything still refers to it, and the count is shown beside the
 * row. Under the tags, a panel to file a piece: its practices and its tags, saved together.
 */
@Component({
  selector: 'folio-site-taxonomy',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Vocabulary</h1>
          <p class="screen__lead">What the work, the skills and the faces are filed under. Nothing here can be deleted while something still uses it.</p>
        </div>
      </header>

      <nav class="tabs" aria-label="Vocabulary">
        <a routerLink="/admin/taxonomy" [queryParams]="{ tab: 'disciplines' }" [class.on]="tab() === 'disciplines'">Practices</a>
        <a routerLink="/admin/taxonomy" [queryParams]="{ tab: 'technologies' }" [class.on]="tab() === 'technologies'">Technologies</a>
        <a routerLink="/admin/taxonomy" [queryParams]="{ tab: 'tools' }" [class.on]="tab() === 'tools'">Tools</a>
        <a routerLink="/admin/taxonomy" [queryParams]="{ tab: 'tags' }" [class.on]="tab() === 'tags'">Tags</a>
      </nav>

      <form class="panel" (submit)="create($event)">
        <h2 class="panel__title">New {{ singular() }}</h2>
        <div class="row row--3">
          <label class="field"><span class="field__label">Name</span><input class="input" [value]="draft().name" (input)="setDraft('name', asInput($event).value)" required /></label>
          <label class="field"><span class="field__label">Slug <em>{{ tab() === 'disciplines' ? 'required' : 'empty makes one from the name' }}</em></span><input class="input" [value]="draft().slug" (input)="setDraft('slug', asInput($event).value)" pattern="[a-z0-9-]*" [required]="tab() === 'disciplines'" /></label>
          @if (tab() === 'disciplines') {
            <label class="field"><span class="field__label">Order</span><input class="input" type="number" min="0" [value]="draft().order" (input)="setDraft('order', asInput($event).value)" /></label>
          } @else if (tab() !== 'tags') {
            <label class="field"><span class="field__label">Category</span>
              <select class="input" [value]="draft().category" (change)="setDraft('category', asInput($event).value)">
                @for (c of categories(); track c) { <option [value]="c" [selected]="c === (draft().category)">{{ c }}</option> }
              </select></label>
          }
        </div>
        <div class="actions">
          <button class="button" type="submit" [disabled]="!draft().name || busy() === 'new'">Add</button>
          @if (notes()['new']; as n) { <span class="note note--bad">{{ n }}</span> }
        </div>
      </form>

      @switch (list().state) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
        }
        @case ('ready') {
          @if (rows().length) {
            <table class="table">
              <thead>
                <tr>
                  <th>Name</th><th>Slug</th>
                  @if (tab() === 'disciplines') { <th>Order</th> }
                  @if (tab() === 'technologies' || tab() === 'tools') { <th>Category</th><th>Website</th><th>Icon</th> }
                  <th></th>
                </tr>
              </thead>
              <tbody>
                @for (r of rows(); track r.id) {
                  <tr>
                    <td><input class="input" [value]="r.name" (input)="setRow(r.id, 'name', asInput($event).value)" aria-label="Name" /></td>
                    <td><input class="input" [value]="r.slug" (input)="setRow(r.id, 'slug', asInput($event).value)" pattern="[a-z0-9-]*" aria-label="Slug" /></td>
                    @if (tab() === 'disciplines') {
                      <td><input class="input" type="number" min="0" style="inline-size: 5rem" [value]="r.order" (input)="setRow(r.id, 'order', asInput($event).value)" aria-label="Order" /></td>
                    }
                    @if (tab() === 'technologies' || tab() === 'tools') {
                      <td><select class="input" [value]="r.category" (change)="setRow(r.id, 'category', asInput($event).value)" aria-label="Category">
                        @for (c of categories(); track c) { <option [value]="c" [selected]="c === (r.category)">{{ c }}</option> }
                      </select></td>
                      <td><input class="input" type="url" [value]="r.websiteUrl" (input)="setRow(r.id, 'websiteUrl', asInput($event).value)" placeholder="https://" aria-label="Website" /></td>
                      <td><input class="input" style="inline-size: 7rem" [value]="r.icon" (input)="setRow(r.id, 'icon', asInput($event).value)" placeholder="dotnet" aria-label="Icon" /></td>
                    }
                    <td class="actions">
                      <button class="button button--quiet" type="button" (click)="save(r)" [disabled]="busy() === r.id">Save</button>
                      <button class="button button--danger" type="button" (click)="remove(r)" [disabled]="busy() === r.id">Delete</button>
                      @if (notes()[r.id]; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">Nothing here yet.</p>
          }
        }
      }

      @if (tab() === 'tags' || tab() === 'disciplines') {
        <section class="panel">
          <h2 class="panel__title">File a piece</h2>
          <p class="note">Which practices show a piece, and which tags it carries. Both are saved together.</p>
          <label class="field"><span class="field__label">Piece</span>
            <select class="input" [value]="piece()" (change)="pickPiece(asInput($event).value)">
              <option value="" [selected]="'' === (piece())">Choose a piece…</option>
              @for (w of work(); track w.id) { <option [value]="w.id" [selected]="w.id === (piece())">{{ w.title }}</option> }
            </select></label>
          @if (piece()) {
            <div class="field"><span class="field__label">Practices</span>
              <div class="actions">
                @for (d of allDisciplines(); track d.id) { <label class="check"><input type="checkbox" [checked]="pieceDisciplines().has(d.id)" (change)="togglePiece('d', d.id)" /> {{ d.name }}</label> }
              </div>
            </div>
            <div class="field"><span class="field__label">Tags</span>
              <div class="actions">
                @for (t of allTags(); track t.id) { <label class="check"><input type="checkbox" [checked]="pieceTags().has(t.id)" (change)="togglePiece('t', t.id)" /> {{ t.name }}</label> }
                @if (!allTags().length) { <span class="note">No tags yet.</span> }
              </div>
            </div>
            <div class="actions">
              <button class="button" type="button" (click)="savePiece()" [disabled]="busy() === 'piece'">Save the filing</button>
              @if (notes()['piece']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          }
        </section>
      }
    </div>
  `,
  styles: `
    .tabs { display: flex; gap: var(--folio-space-1); border-block-end: 1px solid var(--folio-border); }
    .tabs a { padding: var(--folio-space-2) var(--folio-space-3); min-block-size: 44px; display: inline-flex; align-items: center; text-decoration: none; color: var(--folio-text-muted); border-block-end: 2px solid transparent; margin-block-end: -1px; }
    .tabs a.on { color: var(--folio-text); border-block-end-color: var(--folio-text); font-weight: 500; }
    .tabs a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
    .table .input { min-block-size: 36px; padding-block: 0; }
  `
})
export class Taxonomy {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);

  readonly tab = toSignal(this.route.queryParamMap.pipe(map(q => (q.get('tab') ?? 'disciplines') as Tab)), { initialValue: 'disciplines' as Tab });
  readonly singular = computed(() => ({ disciplines: 'practice', technologies: 'technology', tools: 'tool', tags: 'tag' })[this.tab()]);
  readonly categories = computed(() => (this.tab() === 'technologies' ? TECH_CATEGORIES : TOOL_CATEGORIES));

  private readonly source = remote<Row[]>(() => {
    switch (this.tab()) {
      case 'disciplines': return this.api.disciplines().pipe(map(xs => xs.map(d => this.row(d.id, d.name, d.slug, '', d.order))));
      case 'technologies': return this.api.technologies().pipe(map(xs => xs.map(t => this.row(t.id, t.name, '', t.category, 0, t.websiteUrl ?? '', t.icon ?? ''))));
      case 'tools': return this.api.tools().pipe(map(xs => xs.map(t => this.row(t.id, t.name, '', t.category))));
      case 'tags': return this.api.tags().pipe(map(xs => xs.map(t => this.row(t.id, t.name, t.slug))));
    }
  });
  readonly list = this.source.value;
  readonly edits = signal<Record<string, Partial<Row>>>({});
  readonly rows = computed<Row[]>(() => {
    const r = this.list();
    const edits = this.edits();
    return r.state === 'ready' ? r.data.map(x => ({ ...x, ...edits[x.id] })) : [];
  });
  readonly problem = computed(() => { const r = this.list(); return r.state === 'error' ? reason(r.problem) : ''; });
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});
  readonly draft = signal<Row>(this.row('', '', '', 'Other'));

  // --- filing a piece ---
  private readonly workSource = remote(() => { const id = this.session.portfolio()?.id; return id ? this.api.work(id) : null; });
  readonly work = computed<WorkItemSummary[]>(() => { const r = this.workSource.value(); return r.state === 'ready' ? r.data : []; });
  private readonly disciplinesSource = remote(() => this.api.disciplines());
  private readonly tagsSource = remote(() => this.api.tags());
  readonly allDisciplines = computed(() => { const r = this.disciplinesSource.value(); return r.state === 'ready' ? r.data : []; });
  readonly allTags = computed(() => { const r = this.tagsSource.value(); return r.state === 'ready' ? r.data : []; });
  readonly piece = signal('');
  readonly pieceDisciplines = signal(new Set<string>());
  readonly pieceTags = signal(new Set<string>());

  reload(): void { this.edits.set({}); this.source.reload(); this.disciplinesSource.reload(); this.tagsSource.reload(); }

  setDraft(key: keyof Row, value: string): void {
    this.draft.update(d => ({ ...d, [key]: key === 'order' ? Number(value) || 0 : value }));
  }
  setRow(id: string, key: keyof Row, value: string): void {
    this.edits.update(e => ({ ...e, [id]: { ...e[id], [key]: key === 'order' ? Number(value) || 0 : value } }));
  }

  async create(e: Event): Promise<void> {
    e.preventDefault();
    const d = this.draft();
    const slug = d.slug || null;
    await this.act('new', () => {
      switch (this.tab()) {
        case 'disciplines': return this.api.createDiscipline({ name: d.name, slug: d.slug, order: d.order });
        case 'technologies': return this.api.createTechnology({ name: d.name, slug, category: d.category });
        case 'tools': return this.api.createTool({ name: d.name, slug, category: d.category });
        case 'tags': return this.api.createTag({ name: d.name, slug });
      }
    }, () => { this.draft.set(this.row('', '', '', this.categories()[0])); this.reload(); });
  }

  async save(r: Row): Promise<void> {
    const slug = r.slug || null;
    const presentation = { websiteUrl: r.websiteUrl || null, icon: r.icon || null };
    await this.act(r.id, async () => {
      switch (this.tab()) {
        case 'disciplines': await firstValueFrom(this.api.updateDiscipline(r.id, { name: r.name, slug: r.slug, order: r.order })); break;
        case 'technologies':
          await firstValueFrom(this.api.updateTechnology(r.id, { name: r.name, slug, category: r.category }));
          await firstValueFrom(this.api.setTechnologyPresentation(r.id, presentation));
          break;
        case 'tools':
          await firstValueFrom(this.api.updateTool(r.id, { name: r.name, slug, category: r.category }));
          await firstValueFrom(this.api.setToolPresentation(r.id, presentation));
          break;
        case 'tags': await firstValueFrom(this.api.updateTag(r.id, { name: r.name, slug })); break;
      }
    }, () => { this.edits.update(e => { const { [r.id]: _, ...rest } = e; return rest; }); this.source.reload(); this.notes.update(n => ({ ...n, [r.id]: 'Saved.' })); });
  }

  async remove(r: Row): Promise<void> {
    if (!confirm(`Delete "${r.name}"?`)) return;
    await this.act(r.id, () => {
      switch (this.tab()) {
        case 'disciplines': return this.api.deleteDiscipline(r.id);
        case 'technologies': return this.api.deleteTechnology(r.id);
        case 'tools': return this.api.deleteTool(r.id);
        case 'tags': return this.api.deleteTag(r.id);
      }
    }, () => this.reload(), true);
  }

  pickPiece(id: string): void {
    this.piece.set(id);
    const w = this.work().find(x => x.id === id);
    this.pieceDisciplines.set(new Set(w?.disciplineIds ?? []));
    this.pieceTags.set(new Set(w?.tagIds ?? []));
  }
  togglePiece(which: 'd' | 't', id: string): void {
    const target = which === 'd' ? this.pieceDisciplines : this.pieceTags;
    target.update(s => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; });
  }
  async savePiece(): Promise<void> {
    const id = this.piece();
    if (!id) return;
    await this.act('piece', async () => {
      await firstValueFrom(this.api.setWorkDisciplines(id, [...this.pieceDisciplines()]));
      await firstValueFrom(this.api.setWorkTags(id, [...this.pieceTags()]));
    }, () => { this.workSource.reload(); this.notes.update(n => ({ ...n, piece: 'Saved.' })); });
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private row(id: string, name: string, slug = '', category = '', order = 0, websiteUrl = '', icon = ''): Row {
    return { id, name, slug, category, order, websiteUrl, icon };
  }

  private async act(key: string, call: () => Observable<unknown> | Promise<unknown>, then: () => void, deleting = false): Promise<void> {
    this.busy.set(key);
    this.notes.update(n => ({ ...n, [key]: '' }));
    try {
      const r = call();
      await (r instanceof Promise ? r : firstValueFrom(r));
      then();
    } catch (e) {
      this.notes.update(n => ({ ...n, [key]: deleting ? inUse(e) : reason(e) }));
    } finally {
      this.busy.set(null);
    }
  }
}
