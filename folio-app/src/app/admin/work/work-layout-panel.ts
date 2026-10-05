import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { SchemaBrowser, SchemaDoc } from '../shared/schema-browser';
import { LayoutSpec, SpecPreset, WorkApi, WorkItemDto } from './work-api';

/**
 * This piece's own layout - the composition engine's LayoutSpec, set on one case study instead of
 * the preset every case study shares. Most pieces have none, and clearing one hands the piece
 * back to the preset.
 *
 * It is edited as the JSON the API holds, exactly as the section designs are, with two helps:
 * a saved layout preset can be loaded as the starting point, and the composition schema the API
 * publishes is beside the box, browsable, with every primitive and enum value it accepts. The
 * screen checks only that the box is JSON with a primitive; the API checks the rest and its
 * refusal names the field.
 */
@Component({
  selector: 'folio-work-layout',
  imports: [SchemaBrowser],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Layout of this piece</h2>
      <p class="note">{{ item().customLayout ? 'This piece has its own layout: ' + item().customLayout!.primitive + '.' : 'None: the case-study preset decides.' }}</p>

      @if (layoutPresets().length) {
        <div class="actions">
          <select class="input" style="inline-size:auto" aria-label="Saved layout to start from" (change)="picked.set(asSelect($event).value)">
            <option value="" [selected]="!picked()">Start from a saved layout…</option>
            @for (p of layoutPresets(); track p.id) { <option [value]="p.id" [selected]="p.id === picked()">{{ p.name }}</option> }
          </select>
          <button class="button button--quiet" type="button" (click)="usePreset()" [disabled]="!picked()">Load it into the box</button>
        </div>
      }

      <label class="field"><span class="field__label">LayoutSpec <em>JSON; empty clears it</em></span>
        <textarea class="input input--area input--mono" rows="10" spellcheck="false" [value]="text()" (input)="text.set(asArea($event).value)" placeholder='{ "primitive": "Stack" }'></textarea></label>
      @if (parseError(); as e) { <p class="note note--bad">{{ e }}</p> }

      <details class="ref" (toggle)="openReference($event)">
        <summary class="field__label">What a layout can say <em>from the API’s composition schema</em></summary>
        @if (schema(); as s) {
          <folio-schema-browser [doc]="s" root="LayoutSpecDto" />
        } @else if (schemaError(); as e) {
          <p class="note note--bad">{{ e }}</p>
        } @else {
          <p class="note">Reading the schema…</p>
        }
      </details>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="save()" [disabled]="busy() || !!parseError() || !changed()">Save the layout</button>
        @if (item().customLayout) {
          <button class="button button--quiet" type="button" (click)="clear()" [disabled]="busy()">Clear it, use the preset</button>
        }
      </div>
    </section>
  `,
  styles: `
    .ref summary { cursor: pointer; }
    .ref[open] { display: grid; gap: var(--folio-space-2); }
  `
})
export class WorkLayoutPanel {
  private readonly api = inject(WorkApi);
  private readonly session = inject(AdminSession);

  readonly item = input.required<WorkItemDto>();
  readonly saved = output<void>();

  readonly text = signal('');
  readonly presets = signal<SpecPreset[]>([]);
  readonly picked = signal('');
  readonly schema = signal<SchemaDoc | null>(null);
  readonly schemaError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly layoutPresets = computed(() => this.presets().filter(p => p.kind === 'Layout'));
  private readonly stored = computed(() => pretty(this.item().customLayout ?? null));
  readonly changed = computed(() => this.text().trim() !== this.stored().trim());
  readonly parsed = computed<{ value: LayoutSpec | null } | { error: string }>(() => {
    const t = this.text().trim();
    if (!t) return { value: null };
    try {
      const v = JSON.parse(t) as LayoutSpec;
      if (!v || typeof v !== 'object' || Array.isArray(v)) return { error: 'A layout is one JSON object.' };
      if (typeof v.primitive !== 'string' || !v.primitive) return { error: 'A layout needs its "primitive": Stack, Grid, Masonry and so on.' };
      return { value: v };
    } catch (e) {
      return { error: `That is not JSON yet: ${(e as Error).message}` };
    }
  });
  readonly parseError = computed(() => { const p = this.parsed(); return 'error' in p ? p.error : null; });

  constructor() {
    effect(() => this.text.set(this.stored()));
    void this.loadPresets();
  }

  usePreset(): void {
    const p = this.presets().find(x => x.id === this.picked());
    if (!p) return;
    try { this.text.set(pretty(JSON.parse(p.spec))); } catch { this.text.set(p.spec); }
  }

  async save(): Promise<void> {
    const p = this.parsed();
    if ('error' in p) return;
    await this.run(p.value, p.value ? 'The layout is saved.' : 'Cleared: the preset decides.');
  }

  async clear(): Promise<void> { await this.run(null, 'Cleared: the preset decides.'); }

  openReference(e: Event): void {
    if (!(e.target as HTMLDetailsElement).open || this.schema()) return;
    firstValueFrom(this.api.compositionSchema()).then(
      s => this.schema.set(s),
      (p: Partial<ApiProblem>) => this.schemaError.set(`The schema could not be read: ${p.detail || p.title}`));
  }

  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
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

  private async loadPresets(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    try { this.presets.set(await firstValueFrom(this.api.presets(id))); } catch { /* no presets offered; the box still works */ }
  }
}

function pretty(v: unknown): string { return v === null || v === undefined ? '' : JSON.stringify(v, null, 2); }
