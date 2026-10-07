import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { Brand } from 'design';
import { TaxonomyApi } from './taxonomy-api';
import { TaxonomyForm } from './taxonomy-form';
import { Draft, FieldProblem, KindKey, Row, categoryLabel, kindSpec, problemText, slugify, toFieldProblem } from './taxonomy-kinds';
import { AdminEnums } from '../shared/enums';

/**
 * One vocabulary as a table: every entry the API lists, added and corrected in place, deleted
 * only after a second, explicit yes.
 *
 * Editing an entry reads it fresh first, so the form starts from what is stored now and not from
 * a list that may be minutes old. A save sends only what changed: the name, address and category
 * (or order) as one call, the site and icon key as another, because the API keeps them apart - and
 * for a technology or a tool, whose stored address the API does not return, the first call is
 * only made when one of those three was touched, so changing an icon never rewrites an address.
 * A delete the API refuses because the entry is still named somewhere says where it stands
 * ("Used in 3 places") beside the row, since the fix is elsewhere and the owner has to go there.
 */
@Component({
  selector: 'folio-taxonomy-table',
  imports: [TaxonomyForm, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="tx" [attr.aria-label]="spec().label">
      <div class="screen__head">
        <p class="screen__lead">{{ spec().lead }}</p>
        @if (!adding()) {
          <button class="button" type="button" (click)="startAdd()" [disabled]="rows() === null">Add a {{ spec().singular }}</button>
        }
      </div>

      @if (flash(); as f) { <p class="note note--ok" role="status">{{ f }}</p> }

      @if (adding(); as draft) {
        <div class="panel">
          <h2 class="panel__title">New {{ spec().singular }}</h2>
          <folio-taxonomy-form [spec]="spec()" [initial]="draft" mode="add" [busy]="busy()" [problem]="addProblem()"
                               (save)="add($event)" (cancel)="adding.set(null)" />
        </div>
      }

      @if (loadError(); as e) {
        <div class="actions">
          <p class="note note--bad" role="alert">{{ e }}</p>
          <button class="button button--quiet" type="button" (click)="load()">Try again</button>
        </div>
      } @else if (rows(); as list) {
        @if (list.length) {
          <div class="tx__scroll">
            <table class="table">
              <thead>
                <tr>
                  @if (spec().presentationReadable) { <th class="tx__mark"><span class="tx__hidden">Mark</span></th> }
                  @if (spec().hasOrder) { <th class="tx__num">Order</th> }
                  <th>Name</th>
                  @if (spec().slugReadable) { <th>Address</th> }
                  @if (spec().categories) { <th>Category</th> }
                  @if (spec().presentationReadable) { <th>Site</th> }
                  <th><span class="tx__hidden">Actions</span></th>
                </tr>
              </thead>
              <tbody>
                @for (r of list; track r.id) {
                  @if (editingId() === r.id && editDraft(); as draft) {
                    <tr class="tx__editing">
                      <td [attr.colspan]="columns()">
                        <folio-taxonomy-form [spec]="spec()" [initial]="draft" mode="edit" [busy]="busy()" [problem]="editProblem()"
                                             (save)="save($event)" (cancel)="closeEdit()" />
                      </td>
                    </tr>
                  } @else {
                    <tr>
                      @if (spec().presentationReadable) { <td class="tx__mark"><folio-brand [icon]="r.icon" [name]="r.name" /></td> }
                      @if (spec().hasOrder) { <td class="tx__num">{{ r.order }}</td> }
                      <td>
                        {{ r.name }}
                        @if (spec().presentationReadable) {
                          <br /><small class="note tx__mono">{{ r.icon ? 'icon: ' + r.icon : 'no icon key' }}</small>
                        }
                      </td>
                      @if (spec().slugReadable) { <td class="tx__mono">{{ r.slug }}</td> }
                      @if (spec().categories) { <td>{{ label(r.category) }}</td> }
                      @if (spec().presentationReadable) {
                        <td>
                          @if (r.websiteUrl) { <a [href]="r.websiteUrl" target="_blank" rel="noopener noreferrer">{{ host(r.websiteUrl) }}</a> } @else { — }
                        </td>
                      }
                      <td>
                        <div class="actions tx__actions">
                          @if (confirmId() === r.id) {
                            <span class="note">Delete “{{ r.name }}”?</span>
                            <button class="button button--danger" type="button" (click)="remove(r)" [disabled]="busy()">Yes, delete</button>
                            <button class="button button--quiet" type="button" (click)="confirmId.set(null)" [disabled]="busy()">Keep</button>
                          } @else {
                            <button class="button button--quiet" type="button" (click)="openEdit(r)" [disabled]="busy() || openingId() !== null">
                              {{ openingId() === r.id ? 'Opening…' : 'Edit' }}
                            </button>
                            <button class="button button--danger" type="button" (click)="askDelete(r)" [disabled]="busy()">Delete</button>
                          }
                        </div>
                        @if (rowNotes()[r.id]; as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
                      </td>
                    </tr>
                  }
                }
              </tbody>
            </table>
          </div>
          @if (!spec().slugReadable || (spec().hasPresentation && !spec().presentationReadable)) {
            <p class="field__help">{{ unreadable() }}</p>
          }
        } @else {
          <p class="empty">No {{ spec().label.toLowerCase() }} yet. Add the first one.</p>
        }
      } @else {
        <p class="empty">Loading…</p>
      }
    </section>
  `,
  styles: `
    .tx { display: grid; gap: var(--folio-space-3); }
    .tx__scroll { overflow-x: auto; }
    .tx__mark { inline-size: 1%; }
    .tx__num { inline-size: 1%; font-variant-numeric: tabular-nums; }
    .tx__mono { font-family: var(--folio-font-mono); }
    .tx__actions { justify-content: flex-end; flex-wrap: nowrap; }
    .tx__editing > td { padding: var(--folio-space-3); background: var(--folio-surface); }
    .tx__hidden { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
  `
})
export class TaxonomyTable implements OnInit {
  private readonly api = inject(TaxonomyApi);

  readonly kind = input.required<KindKey>();
  private readonly enums = inject(AdminEnums);
  readonly spec = computed(() => kindSpec(this.api, this.kind(), this.enums));

  readonly rows = signal<Row[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly flash = signal<string | null>(null);

  readonly adding = signal<Draft | null>(null);
  readonly addProblem = signal<FieldProblem | null>(null);

  readonly openingId = signal<string | null>(null);
  readonly editingId = signal<string | null>(null);
  readonly editDraft = signal<Draft | null>(null);
  readonly editProblem = signal<FieldProblem | null>(null);
  /** The entry as stored when the editor opened: what a save is compared against. */
  private editOriginal: Row | null = null;

  readonly confirmId = signal<string | null>(null);
  readonly rowNotes = signal<Record<string, string>>({});

  readonly columns = computed(() => {
    const s = this.spec();
    return 2 + (s.presentationReadable ? 2 : 0) + (s.hasOrder ? 1 : 0) + (s.slugReadable ? 1 : 0) + (s.categories ? 1 : 0);
  });

  readonly unreadable = computed(() => {
    const s = this.spec();
    const missing = ['address', ...(s.hasPresentation && !s.presentationReadable ? ['site', 'icon key'] : [])];
    return `The API does not list a ${s.singular}'s ${missing.join(', ').replace(/, ([^,]*)$/, ' and $1')}, so they are not shown here; Edit can still set them.`;
  });

  ngOnInit(): void { void this.load(); }

  async load(): Promise<void> {
    this.loadError.set(null);
    try {
      this.rows.set(await firstValueFrom(this.spec().list()));
    } catch (e) {
      this.rows.set(null);
      this.loadError.set(problemText(e));
    }
  }

  label(c: string | null): string { return categoryLabel(c); }

  host(url: string): string {
    try { return new URL(url).host.replace(/^www\./, ''); } catch { return url; }
  }

  // --- add ------------------------------------------------------------------------------------

  startAdd(): void {
    const s = this.spec();
    const orders = (this.rows() ?? []).map(r => r.order ?? 0);
    this.closeEdit();
    this.flash.set(null);
    this.addProblem.set(null);
    this.adding.set({
      name: '', slug: '', slugTouched: false,
      category: s.categories?.[0] ?? '',
      order: s.hasOrder ? (orders.length ? Math.max(...orders) + 1 : 0) : 0,
      icon: '', websiteUrl: '', presentationTouched: false
    });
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
        this.adding.set(null);
        await this.load();
        this.editOriginal = {
          id, name: draft.name.trim(), slug: s.slugReadable ? draft.slug : null, category: draft.category || null,
          order: s.hasOrder ? draft.order : null, icon: null, websiteUrl: null
        };
        this.editDraft.set({ ...draft, slugTouched: true, presentationTouched: true });
        this.editProblem.set(toFieldProblem(e));
        this.editingId.set(id);
        this.flash.set(`Added “${draft.name.trim()}”, but its site or icon was not saved.`);
        this.busy.set(false);
        return;
      }
    }

    this.adding.set(null);
    this.flash.set(`Added “${draft.name.trim()}”.`);
    await this.load();
    this.busy.set(false);
  }

  // --- edit -----------------------------------------------------------------------------------

  async openEdit(r: Row): Promise<void> {
    this.adding.set(null);
    this.confirmId.set(null);
    this.flash.set(null);
    this.clearNote(r.id);
    this.openingId.set(r.id);
    try {
      const fresh = await firstValueFrom(this.spec().get(r.id));
      this.editOriginal = fresh;
      this.editProblem.set(null);
      this.editDraft.set({
        name: fresh.name,
        slug: fresh.slug ?? slugify(fresh.name),
        // A stored address that the name would not produce was chosen by hand: keep it.
        slugTouched: fresh.slug !== null && fresh.slug !== slugify(fresh.name),
        category: fresh.category ?? '',
        order: fresh.order ?? 0,
        icon: fresh.icon ?? '',
        websiteUrl: fresh.websiteUrl ?? '',
        presentationTouched: false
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
    this.editOriginal = null;
  }

  async save(d: Draft): Promise<void> {
    const id = this.editingId();
    const was = this.editOriginal;
    if (!id || !was) return;
    const s = this.spec();
    const draft = { ...d, slug: slugify(d.slug) };
    const name = draft.name.trim();

    const basicsChanged = name !== was.name
      || (s.categories !== null && draft.category !== was.category)
      || (s.hasOrder && draft.order !== was.order)
      || (s.slugReadable
        ? (draft.slug || slugify(name)) !== was.slug
        : d.slugTouched);
    const presentationChanged = !!s.present && (s.presentationReadable
      ? draft.icon.trim() !== (was.icon ?? '') || draft.websiteUrl.trim() !== (was.websiteUrl ?? '')
      : draft.presentationTouched);

    if (!basicsChanged && !presentationChanged) { this.closeEdit(); return; }

    this.busy.set(true);
    this.editProblem.set(null);
    try {
      if (basicsChanged) {
        await firstValueFrom(s.update(id, draft));
        // Saved: a failure in the second call must not resend this one.
        this.editOriginal = { ...was, name, slug: s.slugReadable ? (draft.slug || slugify(name)) : null,
          category: s.categories ? draft.category : null, order: s.hasOrder ? draft.order : null };
        this.editDraft.set({ ...d, slugTouched: false });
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

  // --- delete ---------------------------------------------------------------------------------

  askDelete(r: Row): void {
    this.flash.set(null);
    this.clearNote(r.id);
    this.confirmId.set(r.id);
  }

  async remove(r: Row): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(this.spec().remove(r.id));
      this.confirmId.set(null);
      this.flash.set(`Deleted “${r.name}”.`);
      await this.load();
    } catch (e) {
      this.confirmId.set(null);
      this.setNote(r.id, problemText(e));
    } finally {
      this.busy.set(false);
    }
  }

  private setNote(id: string, text: string): void { this.rowNotes.update(n => ({ ...n, [id]: text })); }
  private clearNote(id: string): void { this.rowNotes.update(n => { const { [id]: _, ...rest } = n; return rest; }); }
}
