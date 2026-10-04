import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Remote, RemoteNote, load, loading, ready, say } from './remote';
import { FeedbackAuthorExport, SystemApi } from './system-api';

/** One named definition of the composition schema, as the screen lists it. */
interface Def { name: string; description: string; enums: { field: string; values: string[] }[]; fields: string[] }

/**
 * Two things to take away. The export: everything held for the portfolio as one JSON
 * document, downloaded to keep or to move elsewhere. The composition schema: the layout,
 * motion, style and lens specifications a section or block carries, as the JSON Schema the API
 * derives from its own OpenAPI document - read-only here, listed by definition with the enum
 * values an editor would autocomplete, and the raw document underneath.
 */
@Component({
  selector: 'folio-admin-export',
  imports: [RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Export and schemas</h1>
          <p class="screen__lead">Everything held for the portfolio as one document, and the composition schema the editor follows.</p>
        </div>
      </header>

      <section class="panel">
        <h2 class="panel__title">Export</h2>
        <p class="note">Profile, work, bin, media, feedback, share links with their view logs, throughlines, pages, redirects, presets, themes, settings, revisions and the audit log. Media files themselves are not inside; their addresses are.</p>
        <div class="actions">
          <button class="button" type="button" (click)="download()" [disabled]="busy()">{{ busy() ? 'Preparing…' : 'Download the export as JSON' }}</button>
          @if (exportNote(); as n) { <span class="note" [class.note--bad]="!n.startsWith('Saved')" [class.note--ok]="n.startsWith('Saved')" role="status">{{ n }}</span> }
        </div>
      </section>

      <section class="panel">
        <h2 class="panel__title">One feedback author's data</h2>
        <p class="note">For a subject access request: everything held about the person behind an email address, as JSON. Holding nothing is an answer too.</p>
        <form class="actions" (submit)="author($event)">
          <label class="field grow">
            <span class="field__label">Email address</span>
            <input class="input" type="email" [value]="authorEmail()" (input)="authorEmail.set(val($event))" required />
          </label>
          <button class="button" type="submit" [disabled]="busy() || !authorEmail().trim()">Look up and download</button>
        </form>
        @if (authorNote(); as n) { <p class="note" [class.note--bad]="!n.startsWith('Saved') && !n.startsWith('Nothing')" [class.note--ok]="n.startsWith('Saved') || n.startsWith('Nothing')" role="status">{{ n }}</p> }
      </section>

      <section class="panel">
        <h2 class="panel__title">Composition schema</h2>
        <folio-remote-note [remote]="schema()" what="the schema" (retry)="loadSchema()" />
        @if (ready(schema()); as raw) {
          @if (parsed(); as p) {
            <p class="note">{{ p.title }}@if (p.id) { · <code>{{ p.id }}</code>}. {{ p.description }}</p>
            @for (d of p.defs; track d.name) {
              <details class="def">
                <summary><strong>{{ d.name }}</strong> <span class="note">{{ d.fields.length }} fields</span></summary>
                @if (d.description) { <p class="note">{{ d.description }}</p> }
                <p class="fields">{{ d.fields.join(', ') }}</p>
                @for (e of d.enums; track e.field) {
                  <p class="enum"><span class="enum__field">{{ e.field }}</span> @for (v of e.values; track v) { <span class="state">{{ v }}</span> }</p>
                }
              </details>
            }
          }
          <details class="raw">
            <summary>The document itself ({{ raw.length }} characters)</summary>
            <pre>{{ raw }}</pre>
          </details>
        }
      </section>
    </div>
  `,
  styles: `
    code { font-family: var(--folio-font-mono); font-size: 0.95em; }
    .def { border-block-end: 1px solid var(--folio-border); padding-block: var(--folio-space-1); }
    .def summary, .raw summary { cursor: pointer; min-block-size: 44px; display: flex; align-items: center; gap: var(--folio-space-2); }
    .def summary:focus-visible, .raw summary:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .fields { margin: 0 0 var(--folio-space-2); font-family: var(--folio-font-mono); font-size: var(--folio-step--1); overflow-wrap: anywhere; }
    .enum { margin: 0 0 var(--folio-space-2); display: flex; flex-wrap: wrap; gap: var(--folio-space-1); align-items: center; font-size: var(--folio-step--1); }
    .enum__field { font-family: var(--folio-font-mono); margin-inline-end: var(--folio-space-1); }
    .raw pre { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; overflow-wrap: anywhere; max-block-size: 32rem; overflow: auto; padding: var(--folio-space-3); background: var(--folio-bg); border-radius: var(--folio-radius-2); }
    .grow { flex: 1 1 16rem; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class Export {
  private readonly api = inject(SystemApi);
  private readonly session = inject(AdminSession);

  readonly ready = ready;
  readonly busy = signal(false);
  readonly exportNote = signal('');
  readonly schema = signal<Remote<string>>(loading);
  readonly authorEmail = signal('');
  readonly authorNote = signal('');

  readonly parsed = computed(() => {
    const raw = ready(this.schema());
    if (!raw) return null;
    try {
      const doc = JSON.parse(raw) as { title?: string; $id?: string; description?: string; $defs?: Record<string, unknown> };
      const defs: Def[] = Object.entries(doc.$defs ?? {}).map(([name, d]) => describe(name, d as Record<string, unknown>));
      return { title: doc.title ?? 'Composition', id: doc.$id ?? '', description: doc.description ?? '', defs };
    } catch {
      return null;
    }
  });

  constructor() { this.loadSchema(); }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }

  async author(e: Event): Promise<void> {
    e.preventDefault();
    const p = this.session.portfolio();
    const email = this.authorEmail().trim();
    if (!p || !email) return;
    this.busy.set(true);
    this.authorNote.set('');
    try {
      const doc: FeedbackAuthorExport = await firstValueFrom(this.api.feedbackAuthor(p.id, email));
      if (doc.count === 0) { this.authorNote.set(`Nothing is held about ${email}.`); return; }
      const name = `folio-author-${email.replace(/[^a-z0-9]+/gi, '-')}.json`;
      save(name, doc);
      this.authorNote.set(`Saved as ${name}: ${doc.count} ${doc.count === 1 ? 'entry' : 'entries'}.`);
    } catch (err) {
      this.authorNote.set(say(err));
    } finally {
      this.busy.set(false);
    }
  }

  loadSchema(): void { void load(this.schema, this.api.compositionSchema()); }

  async download(): Promise<void> {
    const p = this.session.portfolio();
    if (!p) return;
    this.busy.set(true);
    this.exportNote.set('');
    try {
      const doc = await firstValueFrom(this.api.export(p.id));
      const name = `folio-${p.slug}-${new Date().toISOString().slice(0, 10)}.json`;
      save(name, doc);
      this.exportNote.set(`Saved as ${name}: ${doc.work.length} pieces, ${doc.media.length} media, ${doc.audit.length} audit entries.`);
    } catch (e) {
      this.exportNote.set(say(e));
    } finally {
      this.busy.set(false);
    }
  }
}

/** Hands the browser a JSON file to keep. */
function save(name: string, doc: unknown): void {
  const blob = new Blob([JSON.stringify(doc, null, 2)], { type: 'application/json' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

/** A definition's fields and, for every enum-typed one, its values; nested one level for arrays. */
function describe(name: string, d: Record<string, unknown>): Def {
  const props = (d['properties'] as Record<string, Record<string, unknown>> | undefined) ?? {};
  const enums: Def['enums'] = [];
  for (const [field, p] of Object.entries(props)) {
    const values = enumOf(p) ?? enumOf((p['items'] as Record<string, unknown> | undefined) ?? {});
    if (values) enums.push({ field, values });
  }
  return { name, description: (d['description'] as string | undefined) ?? '', enums, fields: Object.keys(props) };
}
function enumOf(p: Record<string, unknown>): string[] | null {
  const direct = p['enum'];
  if (Array.isArray(direct)) return direct.map(String);
  const one = (p['oneOf'] ?? p['anyOf'] ?? p['allOf']) as Record<string, unknown>[] | undefined;
  if (one) for (const x of one) { const e = x['enum']; if (Array.isArray(e)) return e.map(String); }
  return null;
}
