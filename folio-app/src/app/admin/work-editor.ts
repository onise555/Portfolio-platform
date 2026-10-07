import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { map } from 'rxjs';
import { ApiProblem, Block, WorkItem } from '../core/api/models';
import { AdminApi, Discipline, MediaAsset } from './admin-api';
import { AdminSession } from './admin-session';
import { BlockDesign } from './shared/block-design';
import { MediaPicker } from './shared/media-picker';
import { FacetsEditor } from './work/facets/facets-editor';
import { WorkApi } from './work/work-api';
import { WorkLayoutPanel } from './work/work-layout-panel';
import { WorkSchedulePanel } from './work/work-schedule-panel';
import { WorkTagsPanel } from './work/work-tags-panel';

type BlockKind = 'RichText' | 'Media' | 'Code' | 'Metrics' | 'Decision' | 'Embed' | 'Diagram' | 'Comparison';

/**
 * One piece of work, edited. Three panels, saved separately because the API keeps them
 * separately: the basics (title, summary, when), the cover (upload, then set), and the blocks
 * (the whole list, re-sent in order - the API takes order from position, so moving a block is
 * saving the list). A new piece is created from its basics first; everything else needs an id.
 *
 * The blocks are edited as their own fields, one panel per block, not as a rich editor: a
 * RichText block is Markdown in a textarea, a Code block is a language and the code, a Metrics
 * block is rows of label and value. What a block cannot hold is not offered.
 *
 * Round two added what sits around them. The basics save is a conditional write: the read's
 * ETag goes back as If-Match, and a save that lost a race is told to read again instead of
 * overwriting. Every picture and film is chosen by thumbnail, never by id. A stored block can
 * be removed on its own, and a new block appended on its own when it is the only change, so a
 * small edit does not re-send the whole list. Below the content: the facets, the tags, the
 * piece's own layout, publishing later, and moving the piece to the bin.
 */
@Component({
  selector: 'folio-admin-work-editor',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, MediaPicker, BlockDesign, FacetsEditor, WorkTagsPanel, WorkSchedulePanel, WorkLayoutPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ item()?.title || 'New piece' }}</h1>
          @if (item(); as w) {
            <p class="screen__lead">
              <span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span>
              @if (w.publishedAt) { published {{ w.publishedAt | date: 'd MMM yyyy' }} · }
              <a [href]="'/work/' + w.slug" target="_blank" rel="noopener">/work/{{ w.slug }}</a>
            </p>
          }
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/work">All work</a>
          @if (item(); as w) {
            @if (w.state === 'Published') {
              <button class="button button--quiet" type="button" (click)="unpublish()" [disabled]="busy()">Take down</button>
              <button class="button button--quiet" type="button" (click)="archive()" [disabled]="busy()" title="Finished: off the site and out of the index, kept as it is, publishable again">Archive</button>
            } @else {
              <button class="button" type="button" (click)="publish()" [disabled]="busy()">Publish</button>
            }
          }
        </div>
      </header>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      @if (stale()) {
        <div class="actions"><button class="button button--quiet" type="button" (click)="reread()" [disabled]="busy()">Read it again</button><span class="note">Your edit to the basics is still in the form; read again, then save it once more.</span></div>
      }

      <!-- The basics -->
      <form class="panel" [formGroup]="basics" (ngSubmit)="saveBasics()" novalidate>
        <h2 class="panel__title">The piece</h2>
        <label class="field">
          <span class="field__label">Title</span>
          <input class="input" formControlName="title" required />
        </label>
        <label class="field">
          <span class="field__label">Summary <em>one or two sentences; it is the card and the index row</em></span>
          <textarea class="input input--area" formControlName="summary" rows="3" required></textarea>
        </label>
        <div class="row row--3">
          <label class="field">
            <span class="field__label">Address <em>/work/…</em></span>
            <input class="input" formControlName="slug" [readonly]="!!item()" pattern="[a-z0-9\-]+" required />
          </label>
          <label class="field">
            <span class="field__label">Started</span>
            <input class="input" type="date" formControlName="start" required />
          </label>
          <label class="field">
            <span class="field__label">Finished <em>empty means ongoing</em></span>
            <input class="input" type="date" formControlName="end" />
          </label>
        </div>
        @if (disciplines().length) {
          <div class="field">
            <span class="field__label">Practices <em>which faces show it</em></span>
            <div class="actions">
              @for (d of disciplines(); track d.id) {
                <label class="check"><input type="checkbox" [checked]="chosen().has(d.id)" (change)="toggleDiscipline(d.id)" /> {{ d.name }}</label>
              }
            </div>
          </div>
        }
        <div class="actions">
          <button class="button" type="submit" [disabled]="basics.invalid || busy()">{{ item() ? 'Save' : 'Create the piece' }}</button>
        </div>
      </form>

      @if (item(); as w) {
        <!-- The cover -->
        <section class="panel">
          <h2 class="panel__title">Cover</h2>
          @if (cover(); as c) {
            <img class="cover" [src]="url(c.storageKey)" [alt]="c.altText" />
          } @else {
            <p class="note">No cover yet. A piece cannot be published without one.</p>
          }
          <div class="row row--2">
            <label class="field">
              <span class="field__label">Picture</span>
              <input class="input" type="file" accept="image/*" (change)="pickFile($event)" />
            </label>
            <label class="field">
              <span class="field__label">Alt text <em>what is in the picture; required</em></span>
              <input class="input" [value]="alt()" (input)="alt.set(asInput($event).value)" />
            </label>
          </div>
          <div class="actions">
            <button class="button button--quiet" type="button" (click)="uploadCover()" [disabled]="!file() || !alt() || busy()">Upload and set as cover</button>
          </div>
          <div class="field">
            <span class="field__label">Or choose from the library</span>
            <folio-media-picker [value]="w.coverImageId ?? null" label="Cover" (picked)="useCover($event)" />
          </div>
        </section>

        <!-- The blocks -->
        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">Content <em class="note">{{ blocks().length }} blocks, in this order</em></h2>
            <div class="actions">
              <select class="input" style="inline-size:auto" [value]="newKind()" (change)="newKind.set(asInput($event).value)">
                <option value="RichText">Text</option>
                <option value="Media">Picture or film</option>
                <option value="Code">Code</option>
                <option value="Metrics">Numbers</option>
                <option value="Decision">Decision</option>
                <option value="Embed">Embed</option>
                <option value="Diagram">Diagram</option>
                <option value="Comparison">Before and after</option>
              </select>
              <button class="button button--quiet" type="button" (click)="addBlock()">Add block</button>
            </div>
          </div>

          @for (b of blocks(); track $index; let i = $index) {
            <div class="block">
              <div class="block__bar">
                <span class="state">{{ kindName(b.type) }}</span>
                <span class="actions">
                  @if (!b.id) {
                    <span class="note">not saved</span>
                    @if (appendable(i)) { <button class="button button--quiet" type="button" (click)="append(i)" [disabled]="busy()">Save this block</button> }
                  }
                  <button class="button button--quiet" type="button" (click)="move(i, -1)" [disabled]="i === 0">Up</button>
                  <button class="button button--quiet" type="button" (click)="move(i, 1)" [disabled]="i === blocks().length - 1">Down</button>
                  @if (b.id && removing() === b.id) {
                    <button class="button button--danger" type="button" (click)="removeStored(i)" [disabled]="busy()">Yes, remove it now</button>
                    <button class="button button--quiet" type="button" (click)="removing.set(null)">Keep it</button>
                  } @else {
                    <button class="button button--danger" type="button" (click)="b.id ? removing.set(b.id) : remove(i)">Remove</button>
                  }
                </span>
              </div>
              @switch (kind(b.type)) {
                @case ('RichText') {
                  <label class="field"><span class="field__label">Text <em>Markdown</em></span>
                    <textarea class="input input--area input--mono" rows="6" [value]="b.markdown ?? ''" (input)="set(i, 'markdown', asInput($event).value)"></textarea></label>
                }
                @case ('Media') {
                  <div class="row row--2">
                    <div class="field"><span class="field__label">Picture or film</span>
                      <folio-media-picker [value]="b.mediaId ?? null" [kinds]="['Image', 'Video']" [label]="'Media for block ' + (i + 1)" (picked)="set(i, 'mediaId', $event?.id ?? null)" /></div>
                    <label class="field"><span class="field__label">Width</span>
                      <select class="input" [value]="b.mediaLayout ?? 'Inline'" (change)="set(i, 'mediaLayout', asInput($event).value)">
                        <option value="Inline">Reading column</option><option value="Wide">Wide</option><option value="FullBleed">Edge to edge</option>
                      </select></label>
                  </div>
                  <label class="field"><span class="field__label">Caption</span>
                    <input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', asInput($event).value || null)" /></label>
                }
                @case ('Code') {
                  <div class="row row--2">
                    <label class="field"><span class="field__label">Language</span>
                      <input class="input" [value]="b.language ?? ''" (input)="set(i, 'language', asInput($event).value || null)" placeholder="csharp" /></label>
                    <label class="field"><span class="field__label">Lines to mark <em>3-5, 9</em></span>
                      <input class="input" [value]="b.highlightRange ?? ''" (input)="set(i, 'highlightRange', asInput($event).value || null)" /></label>
                  </div>
                  <label class="field"><span class="field__label">Code</span>
                    <textarea class="input input--area input--mono" rows="8" [value]="b.code ?? ''" (input)="set(i, 'code', asInput($event).value)"></textarea></label>
                  <label class="check"><input type="checkbox" [checked]="b.scrollReveal" (change)="set(i, 'scrollReveal', asInput($event).checked)" /> Reveal line by line as the reader scrolls</label>
                }
                @case ('Metrics') {
                  @for (m of b.metrics ?? []; track $index; let j = $index) {
                    <div class="row row--3">
                      <label class="field"><span class="field__label">Label</span><input class="input" [value]="m.label" (input)="setMetric(i, j, 'label', asInput($event).value)" /></label>
                      <label class="field"><span class="field__label">Value</span><input class="input" [value]="m.value" (input)="setMetric(i, j, 'value', asInput($event).value)" /></label>
                      <label class="field"><span class="field__label">Unit</span><input class="input" [value]="m.unit ?? ''" (input)="setMetric(i, j, 'unit', asInput($event).value)" /></label>
                    </div>
                  }
                  <div class="actions"><button class="button button--quiet" type="button" (click)="addMetric(i)">Add a number</button></div>
                }
                @case ('Decision') {
                  <label class="field"><span class="field__label">Title</span><input class="input" [value]="b.title ?? ''" (input)="set(i, 'title', asInput($event).value)" /></label>
                  <label class="field"><span class="field__label">Context</span><textarea class="input input--area" rows="2" [value]="b.context ?? ''" (input)="set(i, 'context', asInput($event).value)"></textarea></label>
                  <label class="field"><span class="field__label">The choice</span><textarea class="input input--area" rows="2" [value]="b.choice ?? ''" (input)="set(i, 'choice', asInput($event).value)"></textarea></label>
                  <label class="field"><span class="field__label">The cost</span><textarea class="input input--area" rows="2" [value]="b.tradeoff ?? ''" (input)="set(i, 'tradeoff', asInput($event).value)"></textarea></label>
                }
                @case ('Embed') {
                  <div class="row row--2">
                    <label class="field"><span class="field__label">Address <em>YouTube, Vimeo, CodePen, Figma</em></span><input class="input" type="url" [value]="b.url ?? ''" (input)="set(i, 'url', asInput($event).value)" /></label>
                    <label class="field"><span class="field__label">Provider</span><input class="input" [value]="b.embedProvider ?? ''" (input)="set(i, 'embedProvider', asInput($event).value || null)" placeholder="YouTube" /></label>
                  </div>
                  <label class="field"><span class="field__label">Caption</span><input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', asInput($event).value || null)" /></label>
                }
                @case ('Diagram') {
                  <label class="field"><span class="field__label">Source <em>the diagram's own text, when it has one</em></span>
                    <textarea class="input input--area input--mono" rows="4" [value]="b.diagramSource ?? ''" (input)="set(i, 'diagramSource', asInput($event).value || null)"></textarea></label>
                  <label class="field"><span class="field__label">Steps <em>one per line; each is a version of the diagram</em></span>
                    <textarea class="input input--area input--mono" rows="6" [value]="(b.steps ?? []).join('\n')" (input)="set(i, 'steps', splitLines(asInput($event).value))"></textarea></label>
                  <label class="field"><span class="field__label">Caption</span><input class="input" [value]="b.caption ?? ''" (input)="set(i, 'caption', asInput($event).value || null)" /></label>
                  <label class="check"><input type="checkbox" [checked]="b.interactive" (change)="set(i, 'interactive', asInput($event).checked)" /> The reader can step through it</label>
                }
                @case ('Comparison') {
                  <div class="row row--3">
                    <div class="field"><span class="field__label">Before</span>
                      <folio-media-picker [value]="b.beforeMediaId ?? null" [label]="'Before, block ' + (i + 1)" (picked)="set(i, 'beforeMediaId', $event?.id ?? null)" /></div>
                    <div class="field"><span class="field__label">After</span>
                      <folio-media-picker [value]="b.afterMediaId ?? null" [label]="'After, block ' + (i + 1)" (picked)="set(i, 'afterMediaId', $event?.id ?? null)" /></div>
                    <label class="field"><span class="field__label">How</span>
                      <select class="input" [value]="b.comparisonMode ?? 'Slider'" (change)="set(i, 'comparisonMode', asInput($event).value)">
                        <option value="Slider">Slider</option><option value="SideBySide">Side by side</option><option value="Toggle">Toggle</option>
                      </select></label>
                  </div>
                }
              }
              <folio-block-design [style]="b.style" [disabled]="busy()" (changed)="set(i, 'style', $event)" />
            </div>
          } @empty {
            <p class="note">No content yet. A piece cannot be published without at least one block.</p>
          }

          <div class="actions">
            <button class="button" type="button" (click)="saveBlocks()" [disabled]="busy() || !blocksDirty()">Save the content</button>
            @if (blocksDirty()) { <span class="note">Unsaved changes to the content.</span> }
          </div>
        </section>

        <folio-facets-editor [item]="w" (saved)="refresh()" />
        <folio-work-tags [item]="w" (saved)="refresh()" />
        <folio-work-layout [item]="w" (saved)="refresh()" />
        <folio-work-schedule [item]="w" (saved)="refresh()" />

        <!-- To the bin -->
        <section class="panel">
          <h2 class="panel__title">Move to the bin</h2>
          <p class="note">Hidden everywhere and out of the work list, with its references kept. It can be restored from the bin, or destroyed there for good.</p>
          <div class="actions">
            @if (confirmBin()) {
              <button class="button button--danger" type="button" (click)="toBin()" [disabled]="busy()">Yes, move {{ w.title }} to the bin</button>
              <button class="button button--quiet" type="button" (click)="confirmBin.set(false)">Keep it</button>
            } @else {
              <button class="button button--danger" type="button" (click)="confirmBin.set(true)" [disabled]="busy()">Move to the bin</button>
            }
          </div>
        </section>
      }
    </div>
  `,
  styles: `
    .cover { inline-size: min(100%, 32rem); border-radius: var(--folio-radius-2); border: 1px solid var(--folio-border); }
    .block { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .block__bar { display: flex; justify-content: space-between; align-items: center; gap: var(--folio-space-2); }
  `
})
export class WorkEditor {
  private readonly api = inject(AdminApi);
  private readonly work = inject(WorkApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });

  readonly item = signal<WorkItem | null>(null);
  /** The version the last read answered; the basics save sends it back as If-Match. */
  private etag: string | null = null;
  readonly blocks = signal<Block[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly chosen = signal(new Set<string>());
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  /** The basics save lost a race: somebody saved the piece after it was read here. */
  readonly stale = signal(false);
  readonly newKind = signal<string>('RichText');
  readonly file = signal<File | null>(null);
  readonly alt = signal('');
  /** The stored block whose removal is waiting for its second click. */
  readonly removing = signal<string | null>(null);
  readonly confirmBin = signal(false);

  readonly basics = this.fb.group({
    title: ['', Validators.required],
    summary: ['', Validators.required],
    slug: ['', [Validators.required, Validators.pattern(/^[a-z0-9-]+$/)]],
    start: ['', Validators.required],
    end: ['']
  });

  readonly cover = computed(() => {
    const w = this.item();
    if (!w?.coverImageId) return null;
    const fromItem = w.media.find(m => m.id === w.coverImageId);
    return fromItem ? { storageKey: fromItem.url, altText: fromItem.altText ?? '' } : null;
  });

  /** Whether the list on screen differs from the one stored. */
  readonly blocksDirty = computed(() => JSON.stringify(this.blocks()) !== JSON.stringify(this.item()?.blocks ?? []));

  constructor() {
    // A piece just created from a repository arrives with what the import did.
    const arrived = this.router.getCurrentNavigation()?.extras.state?.['note'];
    if (typeof arrived === 'string') this.note.set({ text: arrived, bad: false });
    effect(() => {
      const id = this.id();
      if (id) void this.load(id);
      else { this.item.set(null); this.blocks.set([]); this.basics.reset(); }
    });
    void this.loadLists();
  }

  /**
   * Reads the piece. `keepEdits` is for the panels that save on their own: their save re-reads
   * the piece, and the reading must not throw away what the owner has typed into the basics or
   * the content and not saved yet.
   */
  private async load(id: string, keepEdits = false): Promise<void> {
    try {
      const { value: w, etag } = await firstValueFrom(this.work.item(id));
      const keepBlocks = keepEdits && this.blocksDirty();
      const keepBasics = keepEdits && this.basics.dirty;
      this.etag = etag;
      this.item.set(w);
      if (!keepBlocks) this.blocks.set(w.blocks.map(b => ({ ...b })));
      if (!keepBasics) {
        this.chosen.set(new Set(w.disciplineIds));
        this.basics.reset({ title: w.title, summary: w.summary, slug: w.slug, start: w.start.slice(0, 10), end: w.end?.slice(0, 10) ?? '' });
      }
    } catch (e) {
      this.fail(e);
    }
  }

  /** A panel below saved: read the piece again and keep what is being edited up here. */
  refresh(): void {
    const w = this.item();
    if (w) void this.load(w.id, true);
  }

  /** After a lost race: the new version, with the owner's unsaved basics left in the form. */
  async reread(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.load(w.id, true);
    this.stale.set(false);
    this.note.set(null);
  }

  private async loadLists(): Promise<void> {
    try { this.disciplines.set(await firstValueFrom(this.api.disciplines())); } catch { /* the checkboxes stay away */ }
  }

  async saveBasics(): Promise<void> {
    if (this.basics.invalid) return;
    const v = this.basics.getRawValue();
    const portfolio = this.session.portfolio();
    this.stale.set(false);
    await this.run(async () => {
      if (this.item()) {
        const id = this.item()!.id;
        try {
          await firstValueFrom(this.work.updateBasics(id, { title: v.title, summary: v.summary, start: v.start, end: v.end || null }, this.etag));
        } catch (e) {
          if ((e as ApiProblem).code === 'concurrency.version_mismatch') this.stale.set(true);
          throw e;
        }
        await firstValueFrom(this.api.setDisciplines(id, [...this.chosen()]));
        this.basics.markAsPristine();
        await this.load(id, true);
        this.ok('Saved.');
      } else {
        if (!portfolio) throw { title: 'No portfolio to add to.' };
        const created = await firstValueFrom(this.api.createWork(portfolio.id, {
          title: v.title, summary: v.summary, slug: v.slug, start: v.start, end: v.end || null, disciplineIds: [...this.chosen()]
        }));
        await this.router.navigate(['/admin/work', created.id]);
      }
    });
  }

  async saveBlocks(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(async () => {
      const count = await firstValueFrom(this.api.replaceBlocks(w.id, this.blocks()));
      await this.load(w.id);
      this.ok(`Saved, ${count} blocks.`);
    });
  }

  /** A new block can go on its own when it is last and nothing else in the list has changed. */
  appendable(i: number): boolean {
    const list = this.blocks();
    const stored = this.item()?.blocks ?? [];
    return i === list.length - 1 && !list[i].id && JSON.stringify(list.slice(0, -1)) === JSON.stringify(stored);
  }

  async append(i: number): Promise<void> {
    const w = this.item();
    const b = this.blocks()[i];
    if (!w || !b) return;
    await this.run(async () => {
      const count = await firstValueFrom(this.work.appendBlock(w.id, b));
      await this.load(w.id);
      this.ok(`The block is saved; ${count} in all.`);
    });
  }

  /**
   * A stored block, removed on the server at once. Edits to the other blocks stay on screen: the
   * server closes the gap, and the list here does the same.
   */
  async removeStored(i: number): Promise<void> {
    const w = this.item();
    const b = this.blocks()[i];
    if (!w || !b?.id) return;
    const blockId = b.id;
    const clean = !this.blocksDirty();
    await this.run(async () => {
      const count = await firstValueFrom(this.work.removeBlock(w.id, blockId));
      this.removing.set(null);
      if (clean) {
        await this.load(w.id);
      } else {
        this.blocks.update(list => list.filter(x => x.id !== blockId));
        this.item.update(x => (x ? { ...x, blocks: x.blocks.filter(y => y.id !== blockId) } : x));
      }
      this.ok(`The block is removed; ${count} left.`);
    });
  }

  async toBin(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(async () => {
      await firstValueFrom(this.work.delete(w.id));
      await this.router.navigate(['/admin/work/bin']);
    });
  }

  async uploadCover(): Promise<void> {
    const w = this.item();
    const f = this.file();
    if (!w || !f) return;
    await this.run(async () => {
      const asset = await firstValueFrom(this.api.upload(f, this.alt()));
      await firstValueFrom(this.api.setCover(w.id, asset.id));
      await this.load(w.id, true);
      this.file.set(null);
      this.ok('The cover is set.');
    });
  }

  async useCover(m: MediaAsset | null): Promise<void> {
    const w = this.item();
    if (!w || !m) return;
    await this.run(async () => {
      await firstValueFrom(this.api.setCover(w.id, m.id));
      await this.load(w.id, true);
      this.ok('The cover is set.');
    });
  }

  async publish(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(async () => { await firstValueFrom(this.api.publish(w.id)); await this.load(w.id, true); this.ok('Published.'); });
  }

  async unpublish(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(async () => { await firstValueFrom(this.api.unpublish(w.id)); await this.load(w.id, true); this.ok('Taken down.'); });
  }

  /**
   * Files a published piece away as finished. Unlike "Take down" it does not become a draft to
   * come back to, and unlike the bin it is not on its way out; Publish brings it back.
   */
  async archive(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(async () => { await firstValueFrom(this.api.archive(w.id)); await this.load(w.id, true); this.ok('Archived. Publish brings it back.'); });
  }

  // --- blocks -----------------------------------------------------------------------------------

  addBlock(): void {
    const type = this.newKind();
    const empty: Block = { type, scrollReveal: false, interactive: false };
    if (type === 'Metrics') empty.metrics = [{ label: '', value: '', unit: null }];
    if (type === 'Media') empty.mediaLayout = 'Inline';
    if (type === 'Comparison') empty.comparisonMode = 'Slider';
    this.blocks.update(b => [...b, empty]);
  }

  remove(i: number): void { this.blocks.update(b => b.filter((_, j) => j !== i)); }

  move(i: number, by: number): void {
    this.blocks.update(b => {
      const next = [...b];
      const j = i + by;
      if (j < 0 || j >= next.length) return b;
      [next[i], next[j]] = [next[j], next[i]];
      return next;
    });
  }

  set(i: number, key: keyof Block, value: unknown): void {
    this.blocks.update(b => b.map((x, j) => (j === i ? { ...x, [key]: value } : x)));
  }

  setMetric(i: number, j: number, key: 'label' | 'value' | 'unit', value: string): void {
    this.blocks.update(b => b.map((x, k) => k === i
      ? { ...x, metrics: (x.metrics ?? []).map((m, l) => (l === j ? { ...m, [key]: key === 'unit' ? (value || null) : value } : m)) }
      : x));
  }

  addMetric(i: number): void {
    this.blocks.update(b => b.map((x, k) => (k === i ? { ...x, metrics: [...(x.metrics ?? []), { label: '', value: '', unit: null }] } : x)));
  }

  toggleDiscipline(id: string): void {
    this.chosen.update(s => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; });
  }

  pickFile(e: Event): void {
    const input = e.target as HTMLInputElement;
    this.file.set(input.files?.[0] ?? null);
  }

  // --- helpers ----------------------------------------------------------------------------------

  kind(type: string): BlockKind { return (type.charAt(0).toUpperCase() + type.slice(1)) as BlockKind; }
  kindName(type: string): string {
    const names: Record<string, string> = { RichText: 'Text', Media: 'Picture or film', Code: 'Code', Metrics: 'Numbers', Decision: 'Decision', Embed: 'Embed', Diagram: 'Diagram', Comparison: 'Before and after' };
    return names[this.kind(type)] ?? type;
  }
  url(key: string): string { return this.api.mediaUrl(key); }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  splitLines(s: string): string[] { return s.split('\n').filter(l => l.trim().length > 0); }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }

  private ok(text: string): void { this.note.set({ text, bad: false }); }
  private fail(e: unknown): void {
    const p = e as Partial<ApiProblem>;
    this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
  }
}
