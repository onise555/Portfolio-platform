import { Icon } from 'design';
import { AdminConfirm } from '../shared/confirm';
import { RowMenu, RowMenuItem } from '../shared/ui/row-menu';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { Brand } from 'design';
import { TaxonomyApi, Usage } from './taxonomy-api';
import { TaxonomyForm } from './taxonomy-form';
import {
  Draft, FieldProblem, KindKey, Row, categoryLabel, inUseCount, kindSpec, problemText, routeMissing, slugify, toFieldProblem, usageKind, usageLink
} from './taxonomy-kinds';
import { AdminEnums } from '../shared/enums';
import { count } from '../shared/plural';
import { UnsavedPrompt } from '../shared/unsaved';

/** What is open under a row: where it is used, or the merge into another entry. */
type Panel = { id: string; mode: 'usages' | 'merge' } | null;
/** One entry's usages as read: the list, still reading, or why not. */
type Usages = Usage[] | 'reading' | { error: string; missing: boolean };

/**
 * One vocabulary as a table: every entry the API lists, searched and filtered, added and corrected
 * in place, deleted only after a second, explicit yes.
 *
 * Editing an entry reads it fresh first, so the form starts from what is stored now and not from
 * a list that may be minutes old. A save sends only what changed: the name, address and category
 * as one call, the site and icon as another, because the API keeps them apart.
 *
 * Practices are ordered with Up and Down; the move is saved at once, renumbering the list so the
 * stored order is simply the order shown. An entry still in use cannot be deleted: the refusal
 * says how many places name it and offers the two ways out - see where (each place a link into
 * the admin), or merge it into another entry of the same kind, which moves every reference and
 * then removes it. Both read routes the server is still gaining; until it has them, each says so
 * rather than failing quietly.
 */
@Component({
  selector: 'folio-taxonomy-table',
  imports: [TaxonomyForm, Brand, RouterLink, Icon, RowMenu],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="tx" [attr.aria-label]="spec().label">
      <div class="screen__head">
        <p class="screen__lead">{{ spec().lead }}</p>
        @if (!adding()) {
          <button class="button" type="button" (click)="startAdd()" [disabled]="rows() === null || busy()">Add a {{ spec().singular }}</button>
        }
      </div>

      @if (flash(); as f) { <p class="note note--ok" role="status">{{ f }}</p> }

      @if (adding(); as draft) {
        <div class="panel">
          <h2 class="panel__title">New {{ spec().singular }}</h2>
          <folio-taxonomy-form [spec]="spec()" [initial]="draft" mode="add" [busy]="busy()" [problem]="addProblem()"
                               (save)="add($event)" (cancel)="cancelAdd()" (dirtyChange)="addDirty.set($event)" />
        </div>
      }

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else if (rows(); as list) {
        @if (list.length) {
          <div class="tx__filters">
            <input class="input" type="search" [value]="query()" (input)="query.set(text($event))" [attr.aria-label]="'Search ' + spec().label.toLowerCase()"
                   [placeholder]="'Search ' + spec().label.toLowerCase() + '…'" />
            @if (spec().categories; as cats) {
              <select class="input" (change)="category.set(text($event))" aria-label="Category">
                <option value="" [selected]="!category()">Every category</option>
                @for (c of cats; track c) { <option [value]="c" [selected]="c === category()">{{ label(c) }}</option> }
              </select>
            }
          </div>
          <p class="note">
            @if (shown().length === list.length) { {{ count(list.length, spec().singular, spec().label.toLowerCase()) }} }
            @else { {{ shown().length }} of {{ count(list.length, spec().singular, spec().label.toLowerCase()) }} }
            @if (unused(); as n) { · {{ n }} unused }
            @if (spec().hasOrder && filtering()) { · clear the search to reorder }
          </p>

          @if (shown().length) {
            <div class="tx__scroll">
              <table class="table">
                <thead>
                  <tr>
                    @if (spec().hasOrder) { <th class="tx__num">#</th> }
                    <th>Name</th>
                    @if (spec().categories) { <th>Category</th> }
                    @if (places()) { <th class="tx__used">Used in</th> }
                    <th><span class="tx__hidden">Actions</span></th>
                  </tr>
                </thead>
                <tbody>
                  @for (r of shown(); track r.id; let first = $first, last = $last, i = $index) {
                    @if (editingId() === r.id && editDraft(); as draft) {
                      <tr class="tx__editing">
                        <td [attr.colspan]="columns()">
                          <folio-taxonomy-form [spec]="spec()" [initial]="draft" mode="edit" [busy]="busy()" [problem]="editProblem()"
                                               (save)="save($event)" (cancel)="closeEdit()" (dirtyChange)="editDirty.set($event)" />
                        </td>
                      </tr>
                    } @else {
                      <tr>
                        @if (spec().hasOrder) { <td class="tx__num cell--desk">{{ i + 1 }}</td> }
                        <td class="cell--lead">
                          <span class="tx__who" [class.tx__who--mark]="spec().hasPresentation">
                            @if (spec().hasPresentation) { <span class="tx__mark"><folio-brand [icon]="r.icon" [name]="r.name" /></span> }
                            <span class="tx__words">
                              <b class="tx__name">{{ r.name }}</b>
                              <span class="tx__meta"><span class="tx__mono">{{ r.slug }}</span>@if (r.websiteUrl) { · <a class="tx__site" [href]="r.websiteUrl" target="_blank" rel="noopener noreferrer">{{ host(r.websiteUrl) }}</a> }</span>
                            </span>
                          </span>
                        </td>
                        @if (spec().categories) { <td>{{ label(r.category) }}</td> }
                        @if (places(); as p) {
                          <td class="tx__used">
                            <span class="tx__lbl" aria-hidden="true">Used in</span>
                            <button class="tx__count" type="button" (click)="togglePanel(r, 'usages')" [attr.aria-expanded]="isOpen(r, 'usages')"
                                    [attr.aria-label]="'Where ' + r.name + ' is used'">
                              @if (p[r.id]; as n) { {{ count(n, 'place') }} } @else { <span class="tx__unused">Unused</span> }
                            </button>
                          </td>
                        }
                        <td>
                          <div class="actions tx__actions">
                            @if (spec().hasOrder && !filtering()) {
                              <button class="ibtn ibtn--small" type="button" (click)="move(r, -1)" [disabled]="first || busy()" [attr.aria-label]="'Move ' + r.name + ' up'"><folio-icon name="chevron-up" /></button>
                              <button class="ibtn ibtn--small" type="button" (click)="move(r, 1)" [disabled]="last || busy()" [attr.aria-label]="'Move ' + r.name + ' down'"><folio-icon name="chevron-down" /></button>
                            }
                            <button class="button button--quiet button--small tx__usedbtn" type="button" (click)="togglePanel(r, 'usages')" [attr.aria-expanded]="isOpen(r, 'usages')">Used in…</button>
                            <folio-row-menu [label]="'Actions for ' + r.name" [items]="menuOf(r, list.length)" />
                          </div>
                          @if (inUse()[r.id]; as n) {
                            <p class="note note--bad" role="alert">
                              Not deleted: still used in {{ n > 0 ? count(n, 'place') : 'some places' }}. Take it off those first, or merge it into another {{ spec().singular }}.
                            </p>
                          }
                          @if (rowNotes()[r.id]; as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
                        </td>
                      </tr>
                      @if (panel()?.id === r.id) {
                        <tr class="tx__panel">
                          <td [attr.colspan]="columns()">
                            @if (panel()!.mode === 'usages') {
                              <h3 class="tx__sub">Where “{{ r.name }}” is used</h3>
                              @switch (usageState(r.id)) {
                                @case ('reading') { <p class="empty">Reading…</p> }
                                @case ('list') {
                                  @if (usageList(r.id); as items) {
                                    @if (items.length) {
                                      <ul class="tx__uses">
                                        @for (u of items; track u.kind + u.id) {
                                          <li><span class="note">{{ kindWord(u) }}</span>
                                            @if (link(u); as to) { <a [routerLink]="to">{{ u.title }}</a> } @else { {{ u.title }} }</li>
                                        }
                                      </ul>
                                    } @else {
                                      <p class="empty">Not used anywhere: it can be deleted.</p>
                                    }
                                  }
                                }
                                @default {
                                  <p class="note" [class.note--bad]="!usageMissing(r.id)">{{ usageError(r.id) }}</p>
                                  @if (!usageMissing(r.id)) { <button class="button button--quiet" type="button" (click)="readUsages(r.id, true)">Try again</button> }
                                }
                              }
                            } @else {
                              <h3 class="tx__sub">Merge “{{ r.name }}” into another {{ spec().singular }}</h3>
                              <p class="field__help">Everything that names “{{ r.name }}” will name the one you pick instead, and “{{ r.name }}” is deleted. Use it for duplicates such as “JS” and “JavaScript”.</p>
                              <label class="field"><span class="field__label">Merge into</span>
                                <select class="input" (change)="mergeInto.set(text($event))">
                                  <option value="" [selected]="!mergeInto()">Choose a {{ spec().singular }}…</option>
                                  @for (o of mergeOptions(r); track o.id) { <option [value]="o.id" [selected]="o.id === mergeInto()">{{ o.name }}</option> }
                                </select></label>
                              @if (mergeInto(); as into) {
                                <p class="note">
                                  @if (usageList(r.id); as items) {
                                    {{ count(items.length, 'reference') }} will move to “{{ nameOf(into) }}”, then “{{ r.name }}” is deleted. This cannot be undone.
                                  } @else {
                                    Every reference will move to “{{ nameOf(into) }}”, then “{{ r.name }}” is deleted. This cannot be undone.
                                  }
                                </p>
                                <div class="actions">
                                  <button class="button button--danger" type="button" (click)="merge(r, into)" [disabled]="busy()">Yes, merge into “{{ nameOf(into) }}”</button>
                                  <button class="button button--quiet" type="button" (click)="closePanel()" [disabled]="busy()">Cancel</button>
                                </div>
                              }
                              @if (mergeNote(); as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
                            }
                          </td>
                        </tr>
                      }
                    }
                  }
                </tbody>
              </table>
            </div>
          } @else {
            <p class="empty">Nothing matches. <button class="button button--quiet" type="button" (click)="clearFilters()">Clear the search</button></p>
          }
        } @else {
          <p class="empty">No {{ spec().label.toLowerCase() }} yet. Add the first one with the button above.</p>
        }
      } @else {
        <p class="empty">Loading…</p>
      }
    </section>
  `,
  styles: `
    .tx { display: grid; gap: var(--folio-space-3); }
    .tx__filters { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .tx__filters .input { inline-size: auto; flex: 1 1 14rem; }
    .tx__filters select.input { flex: 0 1 14rem; }
    .tx__scroll { overflow-x: auto; }
    .tx__who.tx__who--mark { grid-template-columns: auto minmax(0, 1fr); column-gap: 12px; align-items: center; }
    .tx__words { display: grid; gap: 2px; min-inline-size: 0; }
    .tx__mark { display: inline-flex; }
    .tx__num { inline-size: 1%; font-variant-numeric: tabular-nums; color: var(--folio-text-muted); }
    .tx__mono { font-family: var(--folio-font-mono); font-size: 12.5px; }
    .tx__who { display: grid; gap: 2px; min-inline-size: 0; }
    .tx__name { font-weight: 600; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .tx__meta { font-size: 13px; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .tx__site { color: inherit; text-decoration: none; }
    .tx__site:hover { color: var(--folio-accent); }
    .tx__used { white-space: nowrap; font-variant-numeric: tabular-nums; }
    .tx__lbl { display: none; }
    .tx__count { padding: 0; border: 0; background: none; font: inherit; color: var(--folio-text); cursor: pointer; text-align: start; }
    .tx__count:hover { color: var(--folio-accent); }
    .tx__count:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: 4px; }
    .tx__unused { color: var(--folio-text-faint); }
    /* The phone's card: the name heads it with the arrows and the menu beside it; the count below
       opens the places, so the separate "Used in…" button stays on the desk. */
    @container admin-screen (max-width: 600px) {
      .tx__lbl {
        display: inline; margin-inline-end: 8px;
        font-family: var(--folio-font-mono); font-size: 11px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint);
      }
      .tx__usedbtn { display: none; }
      .tx__actions { gap: 4px; }
    }
    .tx__actions { justify-content: flex-end; }
    .tx__editing > td, .tx__panel > td { padding: var(--folio-space-3); background: var(--folio-bg); }
    .tx__panel > td { display: table-cell; }
    .tx__sub { font-size: var(--folio-step-0); font-weight: 500; margin: 0 0 var(--folio-space-2); }
    .tx__uses { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-1); }
    .tx__uses li { display: flex; gap: var(--folio-space-2); align-items: baseline; }
    .tx__uses .note { min-inline-size: 7rem; }
    .tx__hidden { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
  `
})
export class TaxonomyTable implements OnInit {
  private readonly api = inject(TaxonomyApi);
  private readonly prompt = inject(UnsavedPrompt);

  readonly kind = input.required<KindKey>();
  private readonly enums = inject(AdminEnums);
  readonly spec = computed(() => kindSpec(this.api, this.kind(), this.enums));
  readonly count = count;

  readonly rows = signal<Row[] | null>(null);
  readonly loadError = signal<string | null>(null);
  /** How many places hold each entry, by id; null while unread, or when the server could not say. */
  readonly places = signal<Record<string, number> | null>(null);
  /** Entries nothing uses - the ones a delete is allowed for; null when the counts are not known. */
  readonly unused = computed(() => {
    const p = this.places();
    const list = this.rows();
    return p && list ? list.filter(r => !p[r.id]).length || null : null;
  });
  /** The list's length each time it is read, for the count on this kind's tab. */
  readonly sized = output<number>();
  readonly busy = signal(false);
  readonly flash = signal<string | null>(null);

  readonly query = signal('');
  readonly category = signal('');
  readonly filtering = computed(() => !!this.query().trim() || !!this.category());
  readonly shown = computed(() => {
    const q = this.query().trim().toLowerCase();
    const c = this.category();
    return (this.rows() ?? []).filter(r =>
      (!c || r.category === c) && (!q || r.name.toLowerCase().includes(q) || (r.slug ?? '').includes(q)));
  });

  readonly adding = signal<Draft | null>(null);
  readonly addProblem = signal<FieldProblem | null>(null);
  readonly addDirty = signal(false);

  readonly openingId = signal<string | null>(null);
  readonly editingId = signal<string | null>(null);
  readonly editDraft = signal<Draft | null>(null);
  readonly editProblem = signal<FieldProblem | null>(null);
  readonly editDirty = signal(false);
  /** The entry as stored when the editor opened: what a save is compared against. */
  private editOriginal: Row | null = null;

  readonly rowNotes = signal<Record<string, string>>({});
  /** Entries a delete was refused for, with the count the API gave. */
  readonly inUse = signal<Record<string, number>>({});

  readonly panel = signal<Panel>(null);
  readonly usages = signal<Record<string, Usages>>({});
  readonly mergeInto = signal('');
  readonly mergeNote = signal<string | null>(null);

  /** An open form with changes - the screen asks before it is thrown away. */
  readonly dirty = computed(() => (this.adding() !== null && this.addDirty()) || (this.editingId() !== null && this.editDirty()));

  readonly columns = computed(() => {
    const s = this.spec();
    return 2 + (s.hasOrder ? 1 : 0) + (s.categories ? 1 : 0) + (this.places() ? 1 : 0);
  });

  ngOnInit(): void { void this.load(); }

  async load(): Promise<void> {
    this.loadError.set(null);
    try {
      const list = await firstValueFrom(this.spec().list());
      this.rows.set(list);
      this.sized.emit(list.length);
      void this.readPlaces();
    } catch (e) {
      this.rows.set(null);
      this.loadError.set(problemText(e));
    }
  }

  /** The number beside every row, read again with the list so a merge or a delete shows at once. */
  private async readPlaces(): Promise<void> {
    try {
      const counts = await firstValueFrom(this.api.usageCounts(this.kind()));
      this.places.set(Object.fromEntries(counts.map(c => [c.id, c.places])));
    } catch {
      this.places.set(null);
    }
  }

  label(c: string | null): string { return categoryLabel(c); }
  text(e: Event): string { return (e.target as HTMLInputElement | HTMLSelectElement).value; }
  host(url: string): string {
    try { return new URL(url).host.replace(/^www\./, ''); } catch { return url; }
  }
  nameOf(id: string): string { return this.rows()?.find(r => r.id === id)?.name ?? ''; }
  clearFilters(): void { this.query.set(''); this.category.set(''); }

  // --- add ------------------------------------------------------------------------------------

  async startAdd(): Promise<void> {
    if (!(await this.discardOpen())) return;
    const s = this.spec();
    const orders = (this.rows() ?? []).map(r => r.order ?? 0);
    this.closeEdit();
    this.flash.set(null);
    this.addProblem.set(null);
    this.addDirty.set(false);
    this.adding.set({
      name: '', slug: '', slugTouched: false,
      category: this.category() || (s.categories?.[0] ?? ''),
      // A new practice goes last; Up and Down place it.
      order: s.hasOrder ? (orders.length ? Math.max(...orders) + 1 : 0) : 0,
      icon: '', websiteUrl: '', markId: null
    });
  }

  cancelAdd(): void {
    this.adding.set(null);
    this.addDirty.set(false);
  }

  async add(d: Draft): Promise<void> {
    const s = this.spec();
    const draft = { ...d, slug: slugify(d.slug) };
    this.busy.set(true);
    this.addProblem.set(null);
    let id: string;
    try {
      id = await firstValueFrom(s.create(draft));
    } catch (e) {
      this.addProblem.set(toFieldProblem(e));
      this.busy.set(false);
      return;
    }

    // The entry exists now. If its site or icon is refused, open it for editing with the
    // refusal on the field, rather than leaving the owner a form for something already added.
    if (s.present && (draft.icon.trim() || draft.websiteUrl.trim())) {
      try {
        await firstValueFrom(s.present(id, draft));
      } catch (e) {
        this.cancelAdd();
        await this.load();
        this.editOriginal = {
          id, name: draft.name.trim(), slug: draft.slug || slugify(draft.name), category: draft.category || null,
          order: s.hasOrder ? draft.order : null, icon: null, websiteUrl: null, markId: null
        };
        this.editDraft.set({ ...draft, slugTouched: true });
        this.editProblem.set(toFieldProblem(e));
        this.editingId.set(id);
        this.flash.set(`Added “${draft.name.trim()}”, but its icon or website was not saved.`);
        this.busy.set(false);
        return;
      }
    }

    this.cancelAdd();
    this.flash.set(`Added “${draft.name.trim()}”.`);
    await this.load();
    this.busy.set(false);
  }

  // --- edit -----------------------------------------------------------------------------------

  async openEdit(r: Row): Promise<void> {
    if (!(await this.discardOpen())) return;
    this.cancelAdd();
    this.closePanel();
    this.flash.set(null);
    this.clearNote(r.id);
    this.openingId.set(r.id);
    try {
      const fresh = await firstValueFrom(this.spec().get(r.id));
      this.editOriginal = fresh;
      this.editProblem.set(null);
      this.editDirty.set(false);
      this.editDraft.set({
        name: fresh.name,
        slug: fresh.slug ?? slugify(fresh.name),
        // A stored address that the name would not produce was chosen by hand: keep it.
        slugTouched: fresh.slug !== null && fresh.slug !== slugify(fresh.name),
        category: fresh.category ?? '',
        order: fresh.order ?? 0,
        icon: fresh.icon ?? '',
        websiteUrl: fresh.websiteUrl ?? '',
        markId: fresh.markId ?? null
      });
      this.editingId.set(r.id);
    } catch (e) {
      this.setNote(r.id, problemText(e));
      if ((e as Partial<ApiProblem>).code?.endsWith('not_found')) await this.load();
    } finally {
      this.openingId.set(null);
    }
  }

  closeEdit(): void {
    this.editingId.set(null);
    this.editDraft.set(null);
    this.editProblem.set(null);
    this.editDirty.set(false);
    this.editOriginal = null;
  }

  async save(d: Draft): Promise<void> {
    const id = this.editingId();
    const was = this.editOriginal;
    if (!id || !was) return;
    const s = this.spec();
    const draft = { ...d, slug: slugify(d.slug) };
    const name = draft.name.trim();
    const slug = draft.slug || slugify(name);

    const basicsChanged = name !== was.name || slug !== was.slug || (s.categories !== null && draft.category !== was.category);
    const presentationChanged = !!s.present
      && (draft.icon.trim() !== (was.icon ?? '') || draft.websiteUrl.trim() !== (was.websiteUrl ?? '')
          || (draft.markId ?? null) !== (was.markId ?? null));

    if (!basicsChanged && !presentationChanged) { this.closeEdit(); return; }

    this.busy.set(true);
    this.editProblem.set(null);
    try {
      if (basicsChanged) {
        await firstValueFrom(s.update(id, { ...draft, order: was.order ?? 0 }));
        // Saved: a failure in the second call must not resend this one.
        this.editOriginal = { ...was, name, slug, category: s.categories ? draft.category : null };
      }
      if (presentationChanged && s.present) await firstValueFrom(s.present(id, draft));
      this.closeEdit();
      this.flash.set(`Saved “${name}”.`);
      await this.load();
    } catch (e) {
      this.editProblem.set(toFieldProblem(e));
      if (basicsChanged && this.editOriginal !== was) await this.load();
    } finally {
      this.busy.set(false);
    }
  }

  // --- order ----------------------------------------------------------------------------------

  /**
   * Moves an entry one place and saves at once: the whole list, in its new order, in one call,
   * so the stored order is the order shown and nothing else about any entry is touched.
   */
  async move(r: Row, by: -1 | 1): Promise<void> {
    const list = [...(this.rows() ?? [])];
    const i = list.findIndex(x => x.id === r.id);
    const j = i + by;
    if (i < 0 || j < 0 || j >= list.length) return;
    [list[i], list[j]] = [list[j], list[i]];
    const previous = this.rows();
    this.rows.set(list.map((x, n) => ({ ...x, order: n })));
    this.busy.set(true);
    this.flash.set(null);
    this.clearNote(r.id);
    try {
      await firstValueFrom(this.spec().reorder(list.map(x => x.id)));
    } catch (e) {
      this.rows.set(previous);
      this.setNote(r.id, `Not moved: ${problemText(e)}`);
      await this.load();
    } finally {
      this.busy.set(false);
    }
  }

  // --- where used, and merging ----------------------------------------------------------------

  isOpen(r: Row, mode: 'usages' | 'merge'): boolean { const p = this.panel(); return p?.id === r.id && p.mode === mode; }

  togglePanel(r: Row, mode: 'usages' | 'merge'): void {
    if (this.isOpen(r, mode)) { this.closePanel(); return; }
    this.mergeInto.set('');
    this.mergeNote.set(null);
    this.panel.set({ id: r.id, mode });
    // A merge says how many references move, so it reads the usages too.
    void this.readUsages(r.id);
  }

  closePanel(): void {
    this.panel.set(null);
    this.mergeInto.set('');
    this.mergeNote.set(null);
  }

  async readUsages(id: string, again = false): Promise<void> {
    const have = this.usages()[id];
    if (have && have !== 'reading' && Array.isArray(have) && !again) return;
    this.usages.update(u => ({ ...u, [id]: 'reading' }));
    try {
      const list = await firstValueFrom(this.spec().usages(id));
      this.usages.update(u => ({ ...u, [id]: list }));
    } catch (e) {
      const missing = routeMissing(e);
      this.usages.update(u => ({
        ...u, [id]: { error: missing ? 'The list of places needs a server update that is not installed yet.' : problemText(e), missing }
      }));
    }
  }

  usageState(id: string): 'reading' | 'list' | 'error' {
    const u = this.usages()[id];
    return u === 'reading' || u === undefined ? 'reading' : Array.isArray(u) ? 'list' : 'error';
  }
  usageList(id: string): Usage[] | null { const u = this.usages()[id]; return Array.isArray(u) ? u : null; }
  usageError(id: string): string { const u = this.usages()[id]; return u && typeof u === 'object' && !Array.isArray(u) ? u.error : ''; }
  usageMissing(id: string): boolean { const u = this.usages()[id]; return !!u && typeof u === 'object' && !Array.isArray(u) && u.missing; }
  link(u: Usage): string[] | null { return usageLink(u); }
  kindWord(u: Usage): string { return usageKind(u); }

  mergeOptions(r: Row): Row[] {
    return (this.rows() ?? []).filter(x => x.id !== r.id).sort((a, b) => a.name.localeCompare(b.name));
  }

  async merge(r: Row, intoId: string): Promise<void> {
    const into = this.nameOf(intoId);
    const moved = this.usageList(r.id)?.length ?? null;
    this.busy.set(true);
    this.mergeNote.set(null);
    try {
      await firstValueFrom(this.spec().merge(r.id, intoId));
      this.closePanel();
      this.inUse.update(m => { const { [r.id]: _, ...rest } = m; return rest; });
      this.usages.update(m => { const { [r.id]: _, [intoId]: __, ...rest } = m; return rest; });
      this.flash.set(`Merged “${r.name}” into “${into}”${moved !== null ? `; ${count(moved, 'reference')} moved` : ''}.`);
      await this.load();
    } catch (e) {
      this.mergeNote.set(routeMissing(e) ? 'Merging needs a server update that is not installed yet.' : problemText(e));
    } finally {
      this.busy.set(false);
    }
  }

  // --- delete ---------------------------------------------------------------------------------

  /** The row's "⋯": edit it, merge it into another, delete it - the last after a question. */
  menuOf(r: Row, total: number): RowMenuItem[] {
    return [
      { label: this.openingId() === r.id ? 'Opening…' : 'Edit', run: () => void this.openEdit(r), disabled: this.busy() || this.openingId() !== null },
      { label: 'Merge into another…', run: () => this.togglePanel(r, 'merge'), disabled: total < 2 },
      this.deleteItem(r)
    ];
  }

  /** Delete, held back while something still uses the entry: the menu says where to go instead. */
  private deleteItem(r: Row): RowMenuItem {
    const n = this.places()?.[r.id] ?? 0;
    return n > 0
      ? { label: `Delete: used in ${count(n, 'place')}`, danger: true, divider: true, disabled: true }
      : { label: 'Delete', danger: true, divider: true, disabled: this.busy(), run: () => void this.confirmDelete(r) };
  }

  private readonly confirm = inject(AdminConfirm);

  private async confirmDelete(r: Row): Promise<void> {
    this.flash.set(null);
    this.clearNote(r.id);
    this.closePanel();
    const yes = await this.confirm.ask({
      title: `Delete “${r.name}”?`,
      text: 'Nothing on the site uses it, so nothing else changes. This cannot be undone.',
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove(r);
  }

  async remove(r: Row): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(this.spec().remove(r.id));
      this.flash.set(`Deleted “${r.name}”.`);
      await this.load();
    } catch (e) {
      const n = inUseCount(e);
      if (n !== null) this.inUse.update(m => ({ ...m, [r.id]: n }));
      else this.setNote(r.id, problemText(e));
    } finally {
      this.busy.set(false);
    }
  }

  /** Before an action that closes the open form: asks when the form has changes. */
  private async discardOpen(): Promise<boolean> {
    return this.dirty() ? this.prompt.ask('the changes in the open form') : true;
  }

  private setNote(id: string, text: string): void { this.rowNotes.update(n => ({ ...n, [id]: text })); }
  private clearNote(id: string): void {
    this.rowNotes.update(n => { const { [id]: _, ...rest } = n; return rest; });
    this.inUse.update(n => { const { [id]: _, ...rest } = n; return rest; });
  }
}
