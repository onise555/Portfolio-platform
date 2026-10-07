import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { LIMITS, SiteApi, SpecPreset, problemText } from './site-api';
import { AdminEnums } from '../shared/enums';

const KINDS = ['Layout', 'Motion', 'Card', 'Style'] as const;

interface Draft { name: string; kind: string; spec: string; }

/**
 * Saved pieces of composition: a layout, a motion, a card or a style, named and kept so a good
 * arrangement can be reused instead of set again by hand.
 *
 * A preset is a name, a kind and a spec - the composition as JSON text. The API stores the text
 * as written (up to twenty thousand characters) and does not check it against a shape, so this
 * screen checks only that it is JSON. The kind is fixed once created, because a layout preset
 * that became a motion preset would carry a payload nothing could read; an edit changes the
 * name and the spec. Applying a preset copies its values, so deleting one never breaks the
 * section it was applied to - which is why delete asks only once more, not with a warning.
 */
@Component({
  selector: 'folio-admin-presets',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Presets</h1>
          <p class="screen__lead">Named layouts, motions, cards and styles, kept as JSON to reuse.</p>
        </div>
      </header>

      <form class="panel" (submit)="$event.preventDefault(); create()" novalidate aria-labelledby="ps-new">
        <h2 class="panel__title" id="ps-new">New preset</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">Name <em>{{ draft().name.length }}/{{ maxName }}</em></span>
            <input class="input" [value]="draft().name" (input)="patch({ name: asInput($event).value })" [attr.maxlength]="maxName" /></label>
          <label class="field"><span class="field__label">Kind <em>fixed once saved</em></span>
            <select class="input" (change)="patch({ kind: asSelect($event).value })">
              @for (k of kinds; track k) { <option [value]="k" [selected]="k === draft().kind">{{ k }}</option> }
            </select></label>
        </div>
        <label class="field"><span class="field__label">Spec <em>JSON · {{ draft().spec.length }}/{{ maxSpec }}</em></span>
          <textarea class="input input--area input--mono" rows="8" spellcheck="false" [value]="draft().spec" (input)="patch({ spec: asTextarea($event).value })" [attr.maxlength]="maxSpec"></textarea></label>
        @if (createError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
        <div class="actions"><button class="button" type="submit" [disabled]="busy() === 'new'">Save the preset</button></div>
      </form>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (list() === null) {
        <p class="empty">Loading…</p>
      } @else {
        @for (p of list(); track p.id) {
          <section class="panel" [attr.aria-label]="p.name">
            @if (editing() === p.id) {
              <div class="row row--2">
                <label class="field"><span class="field__label">Name</span>
                  <input class="input" [value]="edit().name" (input)="patchEdit({ name: asInput($event).value })" [attr.maxlength]="maxName" /></label>
                <div class="field"><span class="field__label">Kind</span><span class="note">{{ p.kind }}</span></div>
              </div>
              <label class="field"><span class="field__label">Spec <em>JSON · {{ edit().spec.length }}/{{ maxSpec }}</em></span>
                <textarea class="input input--area input--mono" rows="10" spellcheck="false" [value]="edit().spec" (input)="patchEdit({ spec: asTextarea($event).value })" [attr.maxlength]="maxSpec"></textarea></label>
              <div class="actions">
                <button class="button" type="button" (click)="update(p)" [disabled]="busy() === p.id">Save</button>
                <button class="button button--quiet" type="button" (click)="editing.set(null)">Cancel</button>
              </div>
            } @else {
              <div class="screen__head">
                <div>
                  <strong>{{ p.name }}</strong> <span class="state">{{ p.kind }}</span>
                  <p class="note">Saved {{ p.createdAt | date: 'd MMM yyyy' }}</p>
                </div>
                <div class="actions">
                  @if (deleting() === p.id) {
                    <button class="button button--danger" type="button" (click)="remove(p)" [disabled]="busy() === p.id">Yes, delete</button>
                    <button class="button button--quiet" type="button" (click)="deleting.set(null)">Keep</button>
                  } @else {
                    <button class="button button--quiet" type="button" (click)="startEdit(p)">Edit</button>
                    <button class="button button--danger" type="button" (click)="deleting.set(p.id)">Delete</button>
                  }
                </div>
              </div>
              <details><summary class="field__label">Spec</summary><pre class="spec">{{ show(p.spec) }}</pre></details>
            }
            @if (rowErrors()[p.id]; as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
          </section>
        } @empty {
          <p class="empty">No presets yet.</p>
        }
      }
    </div>
  `,
  styles: `
    .spec { margin: var(--folio-space-2) 0 0; padding: var(--folio-space-3); background: var(--folio-bg); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; word-break: break-word; max-block-size: 24rem; overflow: auto; }
    details summary { cursor: pointer; }
  `
})
export class PresetsScreen {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  /** The domain's preset kinds, from `/public/enums`; the build's copy until it answers. */
  get kinds() { return this.enums.values('SpecPresetKind', KINDS); }
  readonly maxName = LIMITS.presetName;
  readonly maxSpec = LIMITS.presetSpec;

  readonly list = signal<SpecPreset[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal<string | null>(null);

  readonly draft = signal<Draft>({ name: '', kind: 'Layout', spec: '' });
  readonly createError = signal<string | null>(null);

  readonly editing = signal<string | null>(null);
  readonly edit = signal<Draft>({ name: '', kind: '', spec: '' });
  readonly deleting = signal<string | null>(null);
  readonly rowErrors = signal<Record<string, string>>({});

  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
  }

  reload(): void {
    const id = this.portfolioId();
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      this.list.set(await firstValueFrom(this.api.presets(id)));
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  patch(p: Partial<Draft>): void { this.draft.update(d => ({ ...d, ...p })); this.createError.set(null); }
  patchEdit(p: Partial<Draft>): void { this.edit.update(d => ({ ...d, ...p })); }

  async create(): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    const d = this.draft();
    const problem = check(d);
    if (problem) { this.createError.set(problem); return; }
    this.busy.set('new');
    this.createError.set(null);
    try {
      await firstValueFrom(this.api.createPreset(id, { name: d.name.trim(), kind: d.kind, spec: d.spec.trim() }));
      this.draft.set({ name: '', kind: d.kind, spec: '' });
      await this.load(id);
    } catch (e) {
      this.createError.set(problemText(e));
    } finally {
      this.busy.set(null);
    }
  }

  startEdit(p: SpecPreset): void {
    this.deleting.set(null);
    this.editing.set(p.id);
    this.edit.set({ name: p.name, kind: p.kind, spec: this.show(p.spec) });
    this.setRowError(p.id, '');
  }

  async update(p: SpecPreset): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    const d = this.edit();
    const problem = check(d);
    if (problem) { this.setRowError(p.id, problem); return; }
    await this.act(p, async () => {
      // The kind travels because the request type has it; the API keeps the one it was created with.
      await firstValueFrom(this.api.updatePreset(p.id, { name: d.name.trim(), kind: p.kind, spec: d.spec.trim() }));
      this.editing.set(null);
      await this.load(id);
    });
  }

  async remove(p: SpecPreset): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    await this.act(p, async () => {
      await firstValueFrom(this.api.deletePreset(p.id));
      this.deleting.set(null);
      await this.load(id);
    });
  }

  /** Stored JSON is shown indented; anything that is not JSON is shown as it was stored. */
  show(spec: string): string {
    try { return JSON.stringify(JSON.parse(spec), null, 2); } catch { return spec; }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
  asTextarea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }

  private async act(p: SpecPreset, work: () => Promise<void>): Promise<void> {
    this.busy.set(p.id);
    this.setRowError(p.id, '');
    try { await work(); } catch (e) { this.setRowError(p.id, problemText(e)); } finally { this.busy.set(null); }
  }

  private setRowError(id: string, text: string): void {
    this.rowErrors.update(m => ({ ...m, [id]: text }));
  }
}

function check(d: Draft): string | null {
  const name = d.name.trim();
  if (!name || name.length > LIMITS.presetName) return `A name is required (max ${LIMITS.presetName} characters).`;
  const spec = d.spec.trim();
  if (!spec || spec.length > LIMITS.presetSpec) return `A preset needs a spec (max ${LIMITS.presetSpec} characters).`;
  try { JSON.parse(spec); } catch { return 'The spec is not valid JSON.'; }
  return null;
}
