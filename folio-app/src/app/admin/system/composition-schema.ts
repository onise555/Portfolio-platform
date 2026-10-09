import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { SchemaBrowser, SchemaDoc } from '../shared/schema-browser';
import { SystemApi } from './system-api';

import { SectionTabs } from '../shared/section-tabs';
/** The five specs a section or a block carries, in the order a designer reaches for them. */
const ROOTS = [
  { def: 'LayoutSpecDto', label: 'Layout', about: 'How the children are arranged: stack, grid, carousel, orbit, scene…' },
  { def: 'MotionSpecDto', label: 'Motion', about: 'What moves, when, and what a reader who asked for less motion sees instead.' },
  { def: 'StyleSpecDto', label: 'Style', about: 'Tag, type step, colour roles, spacing, radius, shadow, width, alignment.' },
  { def: 'LensSpecDto', label: 'Lens', about: 'Who it is for: recruiter, engineer, client - and how loudly.' },
  { def: 'BlockStyleDto', label: 'Block style', about: 'A block’s variant, emphasis and bleed, with its own motion, style and lens.' }
] as const;

/**
 * The composition language as the API defines it, readable: the JSON Schema it publishes for the
 * layout, motion, style and lens specs, one at a time, every property with its type, its range
 * and the values an enum allows. The same document the JSON boxes on Sections, Presets and the
 * work editor's layout are checked against - it is derived from the API's own OpenAPI document,
 * so it cannot drift from what the API accepts. The raw document can be downloaded for an editor.
 */
@Component({
  selector: 'folio-admin-composition-schema',
  imports: [SectionTabs, SchemaBrowser],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Composition schema</h1>
          <p class="screen__lead">What a layout, a motion, a style and a lens can say, as the API checks it.</p>
        </div>
        @if (doc()) { <button class="button button--quiet" type="button" (click)="download()">Download the JSON Schema</button> }
      </header>
      <folio-admin-tabs />

      <div class="actions" role="tablist" aria-label="Which spec">
        @for (r of roots; track r.def) {
          <button type="button" class="button" [class.button--quiet]="root() !== r.def" role="tab" [attr.aria-selected]="root() === r.def" (click)="root.set(r.def)">{{ r.label }}</button>
        }
      </div>
      <p class="note">{{ current().about }}</p>

      @if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else if (doc(); as d) {
        <section class="panel">
          <h2 class="panel__title">{{ current().label }} <em class="note">{{ current().def }}</em></h2>
          <folio-schema-browser [doc]="d" [root]="root()" />
        </section>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `.panel__title em { font-size: var(--folio-step--1); font-weight: 400; font-style: normal; font-family: var(--folio-font-mono); }`
})
export class CompositionSchema {
  private readonly api = inject(SystemApi);

  readonly roots = ROOTS;
  readonly root = signal<string>('LayoutSpecDto');
  readonly doc = signal<SchemaDoc | null>(null);
  readonly problem = signal<string | null>(null);
  readonly current = computed(() => ROOTS.find(r => r.def === this.root()) ?? ROOTS[0]);

  constructor() { this.load(); }

  load(): void {
    this.problem.set(null);
    firstValueFrom(this.api.compositionSchema()).then(v => this.doc.set(v), (e: Partial<ApiProblem>) =>
      this.problem.set(e.detail || e.title || 'The schema could not be read.'));
  }

  download(): void {
    const url = URL.createObjectURL(new Blob([JSON.stringify(this.doc(), null, 2)], { type: 'application/schema+json' }));
    const a = document.createElement('a');
    a.href = url;
    a.download = 'folio-composition.schema.json';
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}
