import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AudienceLens, SectionKind } from '../../core/api/models';
import { AdminApi, Discipline } from '../admin-api';
import { AdminSession } from '../admin-session';
import { CardSpec, LIMITS, LayoutSpec, MotionSpec, Section, SiteApi, SpecPreset, StyleSpec, Tag, normaliseSlug, problemText } from './site-api';
import { AdminEnums } from '../shared/enums';

const KINDS: readonly SectionKind[] = [
  'About', 'Skills', 'Work', 'Experience', 'Education', 'Testimonials', 'Contact', 'Languages', 'Certificates', 'Awards'
];
const LENSES: readonly AudienceLens[] = ['Recruiter', 'Engineer', 'Client'];
const FACETS = ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance'] as const;
const EMPHASES = ['Normal', 'Muted', 'Strong'] as const;

/** Which public page hosts a kind: Home hosts these, About hosts everything but Work. */
const ON_HOME: readonly string[] = ['Work', 'About', 'Skills', 'Testimonials', 'Contact'];

type DesignPart = 'layout' | 'motion' | 'style' | 'card';

interface Row {
  uid: number;
  kind: string;
  key: string;
  /** The key the API holds this section under; null for a section added here. */
  savedKey: string | null;
  isVisible: boolean;
  title: string;
  facets: string[];
  disciplineIds: string[];
  tagIds: string[];
  visibleTo: string[];
  emphasis: string;
  layout: LayoutSpec | null;
  motion: MotionSpec | null;
  style: StyleSpec | null;
  card: CardSpec | null;
  /** The design as editable JSON, and what it was when loaded. */
  text: Record<DesignPart, string>;
  error: string | null;
}

let nextUid = 1;

/**
 * The bands of the public site, in order: what each is, what it is called, whether it shows,
 * who it is for, and - for a Work band - which pieces it holds.
 *
 * The list is the whole of `sections` and is saved whole, because that is how the API takes it:
 * order comes from position, keys must be unique and at least one section must be visible for the
 * site to be published. Home hosts Work, About, Skills, Testimonials and Contact; the About page
 * hosts every kind but Work; each row says which.
 *
 * The audience lens and the filter are sent every time, because they are edited here. The design
 * - layout, motion, style and the card the section's items are drawn on - is the composition
 * system's and is offered as its own JSON, exactly as the API holds it. It is sent only when it
 * was changed, or when the section's key changed (the API carries an unsent design over by key);
 * otherwise it is left out and the server keeps it. A saved part is taken off with its own
 * "Remove" - one request, not a save - and a preset is applied to a saved section the same way.
 */
@Component({
  selector: 'folio-admin-sections',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Sections</h1>
          <p class="screen__lead">The bands of Home and About, top to bottom. Saved as one list.</p>
        </div>
        @if (rows()) {
          <div class="actions">
            <select class="input input--narrow" (change)="addKind.set(asSelect($event).value)" aria-label="Kind of section to add">
              @for (k of kinds; track k) { <option [value]="k" [selected]="k === addKind()">{{ k }}</option> }
            </select>
            <button class="button button--quiet" type="button" (click)="add()">Add a section</button>
          </div>
        }
      </header>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (rows(); as list) {
        @for (r of list; track r.uid; let i = $index, first = $first, last = $last) {
          <section class="panel sec" [class.sec--off]="!r.isVisible" [attr.aria-label]="(r.title || r.kind) + ' section'">
            <div class="sec__head">
              <span class="sec__n">{{ i + 1 }}</span>
              <strong>{{ r.title || r.kind }}</strong>
              <span class="note">{{ hostOf(r.kind) }}</span>
              <span class="sec__tools actions">
                <button class="button button--quiet" type="button" (click)="move(i, -1)" [disabled]="first" [attr.aria-label]="'Move ' + (r.title || r.kind) + ' up'">Up</button>
                <button class="button button--quiet" type="button" (click)="move(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + (r.title || r.kind) + ' down'">Down</button>
                <label class="check"><input type="checkbox" [checked]="r.isVisible" (change)="set(i, { isVisible: asInput($event).checked })" /> Shown</label>
              </span>
            </div>

            <div class="row row--3">
              <label class="field"><span class="field__label">Title <em>empty uses the kind's own</em></span>
                <input class="input" [value]="r.title" [placeholder]="r.kind" (input)="set(i, { title: asInput($event).value })" /></label>
              <label class="field"><span class="field__label">Kind</span>
                <select class="input" (change)="set(i, { kind: asSelect($event).value })">
                  @for (k of kinds; track k) { <option [value]="k" [selected]="k === r.kind">{{ k }}</option> }
                </select></label>
              <label class="field"><span class="field__label">Key <em>#{{ norm(r.key) || '…' }}</em></span>
                <input class="input input--mono" [value]="r.key" (input)="set(i, { key: asInput($event).value })" /></label>
            </div>

            <fieldset class="sec__set">
              <legend class="field__label">For <em>none ticked: everyone</em></legend>
              <div class="actions">
                @for (l of lenses; track l) {
                  <label class="check"><input type="checkbox" [checked]="r.visibleTo.includes(l)" (change)="toggle(i, 'visibleTo', l)" /> {{ l }}</label>
                }
                <label class="check">Emphasis
                  <select class="input input--narrow" (change)="set(i, { emphasis: asSelect($event).value })">
                    <option value="" [selected]="!r.emphasis">As designed</option>
                    @for (e of emphases; track e) { <option [value]="e" [selected]="e === r.emphasis">{{ e }}</option> }
                  </select>
                </label>
              </div>
            </fieldset>

            @if (r.kind === 'Work' || r.facets.length || r.disciplineIds.length || r.tagIds.length) {
              <fieldset class="sec__set">
                <legend class="field__label">Pieces in this band <em>nothing ticked: all published work</em></legend>
                <div class="actions">
                  @for (f of facets; track f) {
                    <label class="check"><input type="checkbox" [checked]="r.facets.includes(f)" (change)="toggle(i, 'facets', f)" /> {{ f }}</label>
                  }
                </div>
                @if (disciplines().length) {
                  <div class="actions">
                    @for (d of disciplines(); track d.id) {
                      <label class="check"><input type="checkbox" [checked]="r.disciplineIds.includes(d.id)" (change)="toggle(i, 'disciplineIds', d.id)" /> {{ d.name }}</label>
                    }
                  </div>
                }
                @if (tags().length) {
                  <div class="actions">
                    @for (t of tags(); track t.id) {
                      <label class="check"><input type="checkbox" [checked]="r.tagIds.includes(t.id)" (change)="toggle(i, 'tagIds', t.id)" /> #{{ t.name }}</label>
                    }
                  </div>
                }
                @if (tagsError(); as te) { <p class="note note--bad">Tags could not be read: {{ te }}</p> }
              </fieldset>
            }

            <details class="sec__design">
              <summary class="field__label">Design <em>{{ designSummary(r) }}</em></summary>
              <p class="field__help">The section's composition as the API holds it, the shape the composition schema documents. Left as it is, it is kept; emptying a box keeps it too. "Remove" takes a saved part off at once.</p>
              @if (r.savedKey && presets().length) {
                <div class="actions">
                  <select class="input input--narrow" aria-label="Preset to apply" (change)="choosePreset(r.savedKey, asSelect($event).value)">
                    <option value="">Apply a preset…</option>
                    @for (p of presets(); track p.id) { <option [value]="p.id" [selected]="presetChoice()[r.savedKey] === p.id">{{ p.name }} ({{ p.kind }})</option> }
                  </select>
                  <button class="button button--quiet" type="button" (click)="applyPreset(i)" [disabled]="busy() || !presetChoice()[r.savedKey]">Apply</button>
                </div>
              }
              @for (part of parts; track part) {
                <label class="field"><span class="field__label">{{ part }}</span>
                  <textarea class="input input--area input--mono" rows="5" [value]="r.text[part]" (input)="setText(i, part, asTextarea($event).value)" spellcheck="false"></textarea></label>
                @if (r.savedKey && r[part]) {
                  <div class="actions"><button class="button button--quiet" type="button" (click)="clearPart(i, part)" [disabled]="busy()">Remove the {{ part }}</button></div>
                }
              }
            </details>

            @if (r.error) { <p class="note note--bad" role="alert">{{ r.error }}</p> }

            <div class="actions">
              @if (removing() === r.uid) {
                <button class="button button--danger" type="button" (click)="remove(i)">Yes, remove {{ r.title || r.kind }}</button>
                <button class="button button--quiet" type="button" (click)="removing.set(null)">Keep it</button>
              } @else {
                <button class="button button--danger" type="button" (click)="removing.set(r.uid)">Remove</button>
              }
            </div>
          </section>
        } @empty {
          <p class="empty">No sections. The API needs at least one; add one above.</p>
        }

        @if (noneVisible()) { <p class="note note--bad">No section is shown: the site cannot be published like this.</p> }
        @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        <div class="actions">
          <button class="button" type="button" (click)="save()" [disabled]="busy() || !list.length">Save the sections</button>
          <button class="button button--quiet" type="button" (click)="reload()" [disabled]="busy()">Discard changes</button>
        </div>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .sec__head { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2) var(--folio-space-3); }
    .sec__n { font-family: var(--folio-font-mono); font-size: var(--folio-step--1); color: var(--folio-text-muted); min-inline-size: 1.5em; }
    .sec__tools { margin-inline-start: auto; }
    .sec--off { opacity: 0.7; }
    .sec__set { border: 0; padding: 0; margin: 0; display: grid; gap: var(--folio-space-1); }
    .sec__design summary { cursor: pointer; }
    .sec__design[open] { display: grid; gap: var(--folio-space-2); }
    .input--narrow { inline-size: auto; min-block-size: 32px; padding-block: 0; }
  `
})
export class SectionsEditor {
  private readonly enums = inject(AdminEnums);
  private readonly adminApi = inject(AdminApi);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  /** The domain's section kinds, from `/public/enums`; the build's copy until it answers. */
  get kinds() { return this.enums.values('SectionKind', KINDS); }
  readonly lenses = LENSES;
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get facets() { return this.enums.values('FacetKind', FACETS); }
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get emphases() { return this.enums.values('Emphasis', EMPHASES); }
  readonly parts: readonly DesignPart[] = ['layout', 'motion', 'style', 'card'];
  readonly presets = signal<SpecPreset[]>([]);
  /** The preset chosen for each saved section, by key. */
  readonly presetChoice = signal<Record<string, string>>({});

  readonly rows = signal<Row[] | null>(null);
  readonly disciplines = signal<Discipline[]>([]);
  readonly tags = signal<Tag[]>([]);
  readonly tagsError = signal<string | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly removing = signal<number | null>(null);
  readonly addKind = signal<string>('Work');

  /** Saving is allowed, but publishing needs one shown section, so say it before it bites. */
  readonly noneVisible = computed(() => { const r = this.rows(); return !!r && r.length > 0 && !r.some(x => x.isVisible); });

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
    this.note.set(null);
    this.removing.set(null);
    try {
      const [admin, disciplines] = await Promise.all([
        firstValueFrom(this.adminApi.portfolio(id)),
        firstValueFrom(this.adminApi.disciplines())
      ]);
      this.disciplines.set([...disciplines].sort((a, b) => a.order - b.order));
      this.rows.set([...admin.content.sections].sort((a, b) => a.order - b.order).map(s => toRow(s)));
    } catch (e) {
      this.loadError.set(problemText(e));
      return;
    }
    try {
      this.tags.set(await firstValueFrom(this.api.tags()));
      this.tagsError.set(null);
    } catch (e) {
      this.tagsError.set(problemText(e));
    }
    try { this.presets.set(await firstValueFrom(this.api.presets(id))); } catch { /* no presets offered */ }
  }

  choosePreset(key: string, presetId: string): void {
    this.presetChoice.update(c => ({ ...c, [key]: presetId }));
  }

  /** Applies the chosen preset to the section as saved; unsaved edits elsewhere in the list are kept on screen. */
  async applyPreset(i: number): Promise<void> {
    const id = this.portfolioId();
    const r = this.rows()?.[i];
    const presetId = r?.savedKey ? this.presetChoice()[r.savedKey] : null;
    if (!id || !r?.savedKey || !presetId) return;
    await this.partCall(i, () => this.api.applyPreset(id, r.savedKey!, presetId), 'The preset is applied.');
  }

  async clearPart(i: number, part: DesignPart): Promise<void> {
    const id = this.portfolioId();
    const r = this.rows()?.[i];
    if (!id || !r?.savedKey) return;
    await this.partCall(i, () => this.api.clearSectionPart(id, r.savedKey!, part), `The ${part} is removed; the section falls back to its kind's own.`);
  }

  /** One part-level request, then the section re-read so the boxes show what the API now holds. */
  private async partCall(i: number, call: () => ReturnType<SiteApi['applyPreset']>, done: string): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    this.busy.set(true);
    this.note.set(null);
    try {
      await firstValueFrom(call());
      const admin = await firstValueFrom(this.adminApi.portfolio(id));
      const key = this.rows()?.[i]?.savedKey;
      const fresh = admin.content.sections.find(s => s.key === key);
      if (fresh) this.rows.update(list => list?.map((x, j) => (j === i ? { ...toRow(fresh), uid: x.uid } : x)) ?? list);
      this.note.set({ text: done, bad: false });
    } catch (e) {
      this.set(i, { error: problemText(e) });
    } finally {
      this.busy.set(false);
    }
  }

  add(): void {
    const kind = this.addKind();
    const taken = new Set((this.rows() ?? []).map(r => normaliseSlug(r.key)));
    let key = kind.toLowerCase();
    for (let n = 2; taken.has(key); n++) key = `${kind.toLowerCase()}-${n}`;
    this.rows.update(list => [...(list ?? []), toRow({ kind, key, order: list?.length ?? 0, isVisible: true }, null)]);
  }

  move(i: number, by: -1 | 1): void {
    this.rows.update(list => {
      if (!list) return list;
      const j = i + by;
      if (j < 0 || j >= list.length) return list;
      const next = [...list];
      [next[i], next[j]] = [next[j], next[i]];
      return next;
    });
  }

  remove(i: number): void {
    this.rows.update(list => list?.filter((_, j) => j !== i) ?? list);
    this.removing.set(null);
  }

  set(i: number, patch: Partial<Row>): void {
    this.rows.update(list => list?.map((r, j) => (j === i ? { ...r, ...patch, error: null } : r)) ?? list);
  }

  setText(i: number, part: DesignPart, value: string): void {
    this.rows.update(list => list?.map((r, j) => (j === i ? { ...r, text: { ...r.text, [part]: value }, error: null } : r)) ?? list);
  }

  toggle(i: number, field: 'visibleTo' | 'facets' | 'disciplineIds' | 'tagIds', value: string): void {
    this.rows.update(list => list?.map((r, j) => {
      if (j !== i) return r;
      const now = r[field];
      return { ...r, [field]: now.includes(value) ? now.filter(v => v !== value) : [...now, value], error: null };
    }) ?? list);
  }

  async save(): Promise<void> {
    const id = this.portfolioId();
    const list = this.rows();
    if (!id || !list) return;
    this.note.set(null);

    const built = this.build(list);
    if (!built) {
      this.note.set({ text: 'Some sections need fixing first; each says why.', bad: true });
      return;
    }

    this.busy.set(true);
    try {
      await firstValueFrom(this.api.replaceSections(id, built));
      await this.load(id);
      this.note.set({ text: 'The sections are saved.', bad: false });
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }

  /** Builds the payload, marking each row that cannot be sent. Null when any row failed. */
  private build(list: Row[]): Section[] | null {
    const seen = new Map<string, number>();
    const errors: (string | null)[] = list.map(() => null);
    const out: Section[] = [];

    list.forEach((r, i) => {
      const key = normaliseSlug(r.key);
      if (key.length < LIMITS.slugMin) errors[i] = `The key needs at least ${LIMITS.slugMin} latin letters, digits or hyphens.`;
      else if (key.length > LIMITS.slugMax) errors[i] = `The key is at most ${LIMITS.slugMax} characters.`;
      else if (seen.has(key)) errors[i] = `The key "${key}" is already used by section ${seen.get(key)! + 1}.`;
      seen.set(key, i);

      const keyMoved = r.savedKey !== key;
      const design: Partial<Record<DesignPart, unknown>> = {};
      for (const part of this.parts) {
        const loaded = r[part];
        const text = r.text[part].trim();
        if (text === pretty(loaded).trim() || text === '') {
          // Unchanged (or emptied, which the API cannot express): leave it out unless the key moved.
          design[part] = keyMoved ? loaded : null;
          continue;
        }
        try {
          design[part] = JSON.parse(text);
        } catch {
          errors[i] ??= `The ${part} is not valid JSON.`;
        }
      }

      out.push({
        kind: r.kind,
        key,
        order: i,
        isVisible: r.isVisible,
        title: r.title.trim() || null,
        filter: { facets: r.facets, disciplineIds: r.disciplineIds, tagIds: r.tagIds },
        lens: { visibleTo: r.visibleTo, emphasis: r.emphasis || null },
        layout: (design.layout ?? null) as LayoutSpec | null,
        motion: (design.motion ?? null) as MotionSpec | null,
        style: (design.style ?? null) as StyleSpec | null,
        card: (design.card ?? null) as CardSpec | null
      });
    });

    this.rows.set(list.map((r, i) => ({ ...r, error: errors[i] })));
    return errors.every(e => e === null) ? out : null;
  }

  hostOf(kind: string): string {
    return kind === 'Work' ? 'on Home' : ON_HOME.includes(kind) ? 'on Home and About' : 'on About';
  }

  designSummary(r: Row): string {
    const bits = [
      r.layout ? `layout ${r.layout.primitive}` : null,
      r.motion ? `motion ${r.motion.trigger}` : null,
      r.style ? `style ${r.style.tag}` : null,
      r.card ? `card ${r.card.shell}` : null
    ].filter(Boolean);
    return bits.length ? bits.join(' · ') : 'none set';
  }

  norm(key: string): string { return normaliseSlug(key); }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
  asTextarea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
}

function toRow(s: Pick<Section, 'kind' | 'key' | 'order' | 'isVisible'> & Partial<Section>, savedKey: string | null = s.key): Row {
  const layout = s.layout ?? null;
  const motion = s.motion ?? null;
  const style = s.style ?? null;
  const card = s.card ?? null;
  return {
    uid: nextUid++,
    kind: s.kind,
    key: s.key,
    savedKey,
    isVisible: s.isVisible,
    title: s.title ?? '',
    facets: [...(s.filter?.facets ?? [])],
    disciplineIds: [...(s.filter?.disciplineIds ?? [])],
    tagIds: [...(s.filter?.tagIds ?? [])],
    visibleTo: [...(s.lens?.visibleTo ?? [])],
    emphasis: s.lens?.emphasis ?? '',
    layout, motion, style, card,
    text: { layout: pretty(layout), motion: pretty(motion), style: pretty(style), card: pretty(card) },
    error: null
  };
}

function pretty(v: unknown): string {
  return v == null ? '' : JSON.stringify(v, null, 2);
}
