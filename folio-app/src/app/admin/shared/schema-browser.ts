import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** A JSON Schema document as the API serves it: definitions under `$defs`. */
export interface SchemaDoc {
  title?: string;
  description?: string;
  $defs?: Record<string, SchemaNode>;
}

export interface SchemaNode {
  type?: string | string[];
  description?: string;
  enum?: unknown[];
  format?: string;
  $ref?: string;
  allOf?: SchemaNode[];
  oneOf?: SchemaNode[];
  anyOf?: SchemaNode[];
  items?: SchemaNode;
  properties?: Record<string, SchemaNode>;
  required?: string[];
  minimum?: number;
  maximum?: number;
  minLength?: number;
  maxLength?: number;
  default?: unknown;
}

interface Row { name: string; type: string; required: boolean; values: string[]; note: string | null; ref: string | null; }

/** The definition a node points at, through `allOf`/`oneOf` wrappers and array items. */
export function refOf(n: SchemaNode | undefined): string | null {
  if (!n) return null;
  const direct = n.$ref ?? n.allOf?.find(x => x.$ref)?.$ref ?? n.oneOf?.find(x => x.$ref)?.$ref ?? n.anyOf?.find(x => x.$ref)?.$ref;
  if (direct) return direct.replace(/^#\/\$defs\//, '');
  return n.items ? refOf(n.items) : null;
}

function typeOf(n: SchemaNode): string {
  const ref = refOf(n);
  const t = Array.isArray(n.type) ? n.type.filter(x => x !== 'null').join(' | ') : n.type;
  if (t === 'array' || n.items) return `list of ${ref ?? (n.items ? typeOf(n.items) : 'values')}`;
  if (ref) return ref.replace(/Dto$/, '');
  return [t ?? 'any', n.format].filter(Boolean).join(', ');
}

function noteOf(n: SchemaNode): string | null {
  const bits: string[] = [];
  if (n.minimum !== undefined || n.maximum !== undefined) bits.push(`${n.minimum ?? '…'} to ${n.maximum ?? '…'}`);
  if (n.maxLength !== undefined) bits.push(`up to ${n.maxLength} characters`);
  if (n.default !== undefined) bits.push(`default ${JSON.stringify(n.default)}`);
  if (n.description) bits.push(n.description);
  return bits.length ? bits.join('; ') : null;
}

/**
 * A JSON Schema read as a reference, not as JSON: one definition at a time, each property with
 * its type, whether it is required, the values an enum allows and any range, and a property that
 * is itself a definition opening in place. A definition already open higher up is named rather
 * than opened again, because the composition language refers to itself (a responsive override
 * carries a layout).
 */
@Component({
  selector: 'folio-schema-browser',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @if (node(); as n) {
      @if (n.description && depth() === 0) { <p class="note">{{ n.description }}</p> }
      <dl class="props">
        @for (r of rows(); track r.name) {
          <div class="prop">
            <dt><code>{{ r.name }}</code>@if (r.required) { <span class="req">required</span> }</dt>
            <dd>
              <span class="type">{{ r.type }}</span>
              @if (r.values.length) { <span class="values">@for (v of r.values; track v) { <code>{{ v }}</code> }</span> }
              @if (r.note) { <span class="note">{{ r.note }}</span> }
              @if (r.ref && !trail().includes(r.ref) && depth() < 6) {
                <details class="nested">
                  <summary>What a {{ r.ref.replace('Dto', '') }} holds</summary>
                  <folio-schema-browser [doc]="doc()" [root]="r.ref" [depth]="depth() + 1" [trail]="trailHere()" />
                </details>
              } @else if (r.ref) {
                <span class="note">the {{ r.ref.replace('Dto', '') }} described above</span>
              }
            </dd>
          </div>
        } @empty {
          <p class="note">No properties.</p>
        }
      </dl>
    } @else {
      <p class="note note--bad">The schema has no definition named {{ root() }}.</p>
    }
  `,
  styles: `
    .props { margin: 0; display: grid; gap: var(--folio-space-1); font-size: var(--folio-step--1); min-inline-size: 0; }
    .prop { display: grid; gap: var(--folio-space-1); padding-block: var(--folio-space-1); border-block-end: 1px solid var(--folio-border); min-inline-size: 0; }
    .prop > * { min-inline-size: 0; overflow-wrap: anywhere; }
    @container admin-screen (min-width: 720px) { .prop { grid-template-columns: minmax(8rem, 14rem) minmax(0, 1fr); } }
    dt { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: baseline; }
    dt code, .values code { font-family: var(--folio-font-mono); font-size: 0.95em; }
    dd { margin: 0; display: grid; gap: var(--folio-space-1); }
    .req { font-size: 12px; color: var(--folio-accent); }
    .type { color: var(--folio-text); }
    .values { display: flex; flex-wrap: wrap; gap: var(--folio-space-1); }
    .values code { padding: 0 0.4em; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-1); background: var(--folio-bg); }
    .nested { padding-inline-start: var(--folio-space-3); border-inline-start: 2px solid var(--folio-border); min-inline-size: 0; }
    .nested summary { position: relative; cursor: pointer; color: var(--folio-text-muted); }
    .nested summary::after { content: ""; position: absolute; inset: var(--folio-hit-block) var(--folio-hit-inline); }
    .nested[open] summary { margin-block-end: var(--folio-space-2); }
  `
})
export class SchemaBrowser {
  readonly doc = input.required<SchemaDoc>();
  /** The definition to show, by its name under `$defs`: `LayoutSpecDto`. */
  readonly root = input.required<string>();
  readonly depth = input(0);
  /** The definitions open above this one. */
  readonly trail = input<string[]>([]);

  readonly node = computed(() => this.doc().$defs?.[this.root()] ?? null);
  readonly trailHere = computed(() => [...this.trail(), this.root()]);
  readonly rows = computed<Row[]>(() => {
    const n = this.node();
    if (!n?.properties) return [];
    const required = new Set(n.required ?? []);
    return Object.entries(n.properties).map(([name, p]) => {
      const values = p.enum ?? p.items?.enum ?? [];
      return { name, type: typeOf(p), required: required.has(name), values: values.map(v => String(v)), note: noteOf(p), ref: refOf(p) };
    });
  });
}
