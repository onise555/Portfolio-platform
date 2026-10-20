import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { CompositionPreview } from '../shared/composition/composition-preview';
import { LayoutSpecForm } from '../shared/composition/layout-spec-form';
import { SaveAsPreset } from '../shared/composition/save-as-preset';
import { completeSpec, layoutIssues, sameJson } from '../shared/composition/spec-kit';
import { LayoutSpec, SpecPreset, WorkApi, WorkItemDto } from './work-api';

/**
 * This piece's own layout - the composition engine's LayoutSpec, set on one case study instead of
 * the reading column every case study has. Most pieces have none, and clearing one hands the piece
 * back to the column.
 *
 * It is edited with the layout form the section editor and the presets use: the arrangement,
 * its options, and the screen sizes at which it changes. A saved layout preset can be loaded as
 * the starting point, and the layout on screen can be kept as a new preset. Nothing is saved
 * until "Save the layout"; "None" in the form followed by a save clears it, as the clear button
 * does at once.
 */
@Component({
  selector: 'folio-work-layout',
  imports: [CompositionPreview, LayoutSpecForm, SaveAsPreset],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Layout of this piece</h2>
      <p class="note">{{ item().customLayout ? 'This piece has its own layout.' : 'None: the blocks read as one column, as on every case study.' }}</p>

      @if (layoutPresets().length) {
        <div class="actions">
          <select class="input" style="inline-size:auto" aria-label="Saved layout to start from" (change)="picked.set(asSelect($event).value)">
            <option value="" [selected]="!picked()">Start from a saved layout…</option>
            @for (p of layoutPresets(); track p.id) { <option [value]="p.id" [selected]="p.id === picked()">{{ p.name }}</option> }
          </select>
          <button class="button button--quiet" type="button" (click)="usePreset()" [disabled]="!picked()">Load it into the form</button>
        </div>
      }

      <folio-layout-spec-form [spec]="draft()" (specChange)="draft.set($event)" [disabled]="busy()"
        noneText="No layout of its own: the blocks read as one column." addText="Give this piece its own layout" />
      <folio-save-as-preset kind="Layout" [spec]="draft()" [disabled]="busy()" (saved)="loadPresets()" />
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="previewing.set(!previewing())" [attr.aria-expanded]="previewing()">{{ previewing() ? 'Hide the preview' : 'Preview the case study' }}</button>
      </div>
      @if (previewing()) { <folio-composition-preview [blocks]="item().blocks" [layout]="draft()" [media]="item().media" /> }

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="save()" [disabled]="busy() || !!issues().length || !changed()">Save the layout</button>
        @if (changed()) { <button class="button button--quiet" type="button" (click)="draft.set(stored())" [disabled]="busy()">Discard changes</button> }
        @if (item().customLayout) {
          <button class="button button--quiet" type="button" (click)="clear()" [disabled]="busy()">Clear it, read as one column</button>
        }
      </div>
    </section>
  `
})
export class WorkLayoutPanel {
  private readonly api = inject(WorkApi);
  private readonly session = inject(AdminSession);

  readonly item = input.required<WorkItemDto>();
  readonly saved = output<void>();

  readonly draft = signal<LayoutSpec | null>(null);
  readonly presets = signal<SpecPreset[]>([]);
  readonly picked = signal('');
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  /** The preview reads the public site, so it is built only when asked for. */
  readonly previewing = signal(false);

  readonly layoutPresets = computed(() => this.presets().filter(p => p.kind === 'Layout'));
  readonly stored = computed(() => this.item().customLayout ?? null);
  readonly changed = computed(() => !sameJson(this.draft(), this.stored()));
  readonly issues = computed(() => layoutIssues(this.draft()));

  constructor() {
    effect(() => this.draft.set(this.stored()));
    void this.loadPresets();
  }

  /** The preset's layout, made whole, as the starting point; a preset that is not readable as a layout is said so. */
  usePreset(): void {
    const p = this.presets().find(x => x.id === this.picked());
    if (!p) return;
    let raw: unknown = null;
    try { raw = JSON.parse(p.spec); } catch { /* reported below */ }
    const layout = completeSpec('Layout', raw) as LayoutSpec | null;
    if (layout) { this.draft.set(layout); this.note.set(null); }
    else this.note.set({ text: `The preset "${p.name}" is not readable as a layout.`, bad: true });
  }

  async save(): Promise<void> {
    const layout = this.draft();
    await this.run(layout, layout ? 'The layout is saved.' : 'Cleared: the preset decides.');
  }

  async clear(): Promise<void> { await this.run(null, 'Cleared: the preset decides.'); }

  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private async run(layout: LayoutSpec | null, done: string): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await firstValueFrom(this.api.setLayout(this.item().id, layout));
      this.note.set({ text: done, bad: false });
      this.saved.emit();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally { this.busy.set(false); }
  }

  async loadPresets(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    try { this.presets.set(await firstValueFrom(this.api.presets(id))); } catch { /* no presets offered; the form still works */ }
  }
}
