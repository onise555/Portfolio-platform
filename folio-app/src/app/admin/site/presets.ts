import { AdminConfirm } from '../shared/confirm';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { LIMITS, SiteApi, SpecPreset, problemText } from './site-api';
import { AdminEnums } from '../shared/enums';
import { CardSpecForm } from '../shared/composition/card-spec-form';
import { JsonPeek } from '../shared/composition/json-peek';
import { LayoutSpecForm } from '../shared/composition/layout-spec-form';
import { MotionSpecForm } from '../shared/composition/motion-spec-form';
import {
  AnySpec, CardSpec, LayoutSpec, MotionSpec, StyleSpec, cardIssues, completeSpec, defaultFor, layoutIssues, motionIssues,
  styleIssues, summaryFor
} from '../shared/composition/spec-kit';
import { StyleSpecForm } from '../shared/composition/style-spec-form';

import { SectionTabs } from '../shared/section-tabs';
const KINDS = ['Layout', 'Motion', 'Card', 'Style'] as const;

interface Draft { name: string; kind: string; spec: AnySpec; }

/**
 * Saved pieces of composition: a layout, a motion, a card or a style, named and kept so a good
 * arrangement can be reused instead of set again by hand.
 *
 * A preset is a name, a kind and a spec. The spec is edited with the same form the section, block
 * and work editors use for that kind, and stored as the JSON the API applies; the API keeps the
 * text as given (up to twenty thousand characters) and checks its shape only when the preset is
 * applied, so this screen checks it against the domain's rules before saving. Choosing another
 * kind for a new preset starts that kind's form afresh - a layout's values mean nothing to a
 * motion. The kind is fixed once created, because a layout preset that became a motion preset
 * would carry a payload nothing could read; an edit changes the name and the spec. Applying a
 * preset copies its values, so deleting one never breaks the section it was applied to - which
 * is why delete asks only once more, not with a warning.
 *
 * A stored spec that cannot be read as its kind (hand-written before this form existed) opens on
 * the kind's default and says so; saving replaces it.
 */
@Component({
  selector: 'folio-admin-presets',
  imports: [SectionTabs, DatePipe, CardSpecForm, JsonPeek, LayoutSpecForm, MotionSpecForm, StyleSpecForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Saved styles</h1>
          <p class="screen__lead">Named layouts, motions, cards and styles, kept to reuse on any section.</p>
        </div>
      </header>
      <folio-admin-tabs />

      <form class="panel" (submit)="$event.preventDefault(); create()" novalidate aria-labelledby="ps-new">
        <h2 class="panel__title" id="ps-new">New preset</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">Name <em>{{ draft().name.length }}/{{ maxName }}</em></span>
            <input class="input" [value]="draft().name" (input)="patch({ name: asInput($event).value })" [attr.maxlength]="maxName" /></label>
          <label class="field"><span class="field__label">Kind <em>fixed once saved</em></span>
            <select class="input" (change)="setKind(asSelect($event).value)">
              @for (k of kinds; track k) { <option [value]="k" [selected]="k === draft().kind">{{ k }}</option> }
            </select></label>
        </div>
        @switch (draft().kind) {
          @case ('Motion') { <folio-motion-spec-form [spec]="asMotion(draft().spec)" (specChange)="setSpec($event)" [clearable]="false" /> }
          @case ('Card') { <folio-card-spec-form [spec]="asCard(draft().spec)" (specChange)="setSpec($event)" [clearable]="false" /> }
          @case ('Style') { <folio-style-spec-form [spec]="asStyle(draft().spec)" (specChange)="setSpec($event)" [clearable]="false" /> }
          @default { <folio-layout-spec-form [spec]="asLayout(draft().spec)" (specChange)="setSpec($event)" [clearable]="false" /> }
        }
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
              @if (unreadable()) { <p class="note note--bad">The stored spec could not be read as a {{ p.kind.toLowerCase() }}; the form starts from the default, and saving replaces it.</p> }
              @switch (p.kind) {
                @case ('Motion') { <folio-motion-spec-form [spec]="asMotion(edit().spec)" (specChange)="setEditSpec($event)" [clearable]="false" /> }
                @case ('Card') { <folio-card-spec-form [spec]="asCard(edit().spec)" (specChange)="setEditSpec($event)" [clearable]="false" /> }
                @case ('Style') { <folio-style-spec-form [spec]="asStyle(edit().spec)" (specChange)="setEditSpec($event)" [clearable]="false" /> }
                @default { <folio-layout-spec-form [spec]="asLayout(edit().spec)" (specChange)="setEditSpec($event)" [clearable]="false" /> }
              }
              <div class="actions">
                <button class="button" type="button" (click)="update(p)" [disabled]="busy() === p.id">Save</button>
                <button class="button button--quiet" type="button" (click)="editing.set(null)">Cancel</button>
              </div>
            } @else {
              <div class="screen__head">
                <div>
                  <strong>{{ p.name }}</strong> <span class="state">{{ p.kind }}</span>
                  <p class="note">{{ line(p) }}</p>
                  <p class="note">Saved {{ p.createdAt | date: 'd MMM yyyy' }}</p>
                </div>
                <div class="actions">
                  <button class="button button--quiet button--small" type="button" (click)="startEdit(p)">Edit</button>
                    <button class="button button--danger button--small" type="button" (click)="askRemove(p)" [disabled]="busy() === p.id">Delete</button>
                </div>
              </div>
              <folio-json-peek [value]="stored(p)" />
            }
            @if (rowErrors()[p.id]; as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
          </section>
        } @empty {
          <p class="empty">No presets yet.</p>
        }
      }
    </div>
  `
})
export class PresetsScreen {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly enums = inject(AdminEnums);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  /** The domain's preset kinds, from `/public/enums`; the build's copy until it answers. */
  get kinds() { return this.enums.values('SpecPresetKind', KINDS); }
  readonly maxName = LIMITS.presetName;

  readonly list = signal<SpecPreset[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal<string | null>(null);

  readonly draft = signal<Draft>({ name: '', kind: 'Layout', spec: defaultFor('Layout') });
  readonly createError = signal<string | null>(null);

  readonly editing = signal<string | null>(null);
  readonly edit = signal<Draft>({ name: '', kind: 'Layout', spec: defaultFor('Layout') });
  readonly unreadable = signal(false);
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

  /** Another kind starts from that kind's default; nothing of the previous kind's spec carries over. */
  setKind(kind: string): void { this.patch({ kind, spec: defaultFor(kind) }); }

  /** The forms never clear here (no "None"), so a null is ignored rather than stored. */
  setSpec(spec: AnySpec | null): void { if (spec) this.patch({ spec }); }
  setEditSpec(spec: AnySpec | null): void { if (spec) this.patchEdit({ spec }); }

  async create(): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    const d = this.draft();
    const problem = check(d);
    if (problem) { this.createError.set(problem); return; }
    this.busy.set('new');
    this.createError.set(null);
    try {
      await firstValueFrom(this.api.createPreset(id, { name: d.name.trim(), kind: d.kind, spec: JSON.stringify(d.spec) }));
      this.draft.set({ name: '', kind: d.kind, spec: defaultFor(d.kind) });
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
    const spec = completeSpec(p.kind, parse(p.spec));
    this.unreadable.set(!spec);
    this.edit.set({ name: p.name, kind: p.kind, spec: spec ?? defaultFor(p.kind) });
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
      await firstValueFrom(this.api.updatePreset(p.id, { name: d.name.trim(), kind: p.kind, spec: JSON.stringify(d.spec) }));
      this.editing.set(null);
      await this.load(id);
    });
  }

  async askRemove(p: SpecPreset): Promise<void> {
    const yes = await this.dialog.ask({
      title: `Delete “${p.name}”?`,
      text: 'Sections that used it keep what they have; it is no longer offered to pick.',
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove(p);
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

  /** What a saved preset does, in a line. */
  line(p: SpecPreset): string {
    const spec = completeSpec(p.kind, parse(p.spec));
    return spec ? summaryFor(p.kind, spec) : `Not readable as a ${p.kind.toLowerCase()}.`;
  }

  /** The stored spec for the read-only view: parsed when it is JSON, the text as stored when not. */
  stored(p: SpecPreset): unknown { return parse(p.spec) ?? p.spec; }

  asLayout(s: AnySpec): LayoutSpec { return s as LayoutSpec; }
  asMotion(s: AnySpec): MotionSpec { return s as MotionSpec; }
  asCard(s: AnySpec): CardSpec { return s as CardSpec; }
  asStyle(s: AnySpec): StyleSpec { return s as StyleSpec; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private async act(p: SpecPreset, work: () => Promise<void>): Promise<void> {
    this.busy.set(p.id);
    this.setRowError(p.id, '');
    try { await work(); } catch (e) { this.setRowError(p.id, problemText(e)); } finally { this.busy.set(null); }
  }

  private setRowError(id: string, text: string): void {
    this.rowErrors.update(m => ({ ...m, [id]: text }));
  }
}

function parse(text: string): unknown {
  try { return JSON.parse(text); } catch { return null; }
}

/** The name, the size the API allows, and the domain's own rules for the kind - refused here rather than when applied. */
function check(d: Draft): string | null {
  const name = d.name.trim();
  if (!name || name.length > LIMITS.presetName) return `A name is required (max ${LIMITS.presetName} characters).`;
  if (JSON.stringify(d.spec).length > LIMITS.presetSpec) return `This preset is too large (max ${LIMITS.presetSpec} characters).`;
  const issues = d.kind === 'Motion' ? motionIssues(d.spec as MotionSpec)
    : d.kind === 'Card' ? cardIssues(d.spec as CardSpec)
    : d.kind === 'Style' ? styleIssues(d.spec as StyleSpec)
    : layoutIssues(d.spec as LayoutSpec);
  return issues.length ? `Fix this first: ${issues[0]}` : null;
}
