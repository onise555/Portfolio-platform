import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Icon, IconName } from 'design';
import { ApiProblem } from '../../../core/api/models';
import { CodeFacetForm } from './code-facet-form';
import { DesignFacetForm } from './design-facet-form';
import { FilmFacetForm } from './film-facet-form';
import { GalleryFacetForm } from './gallery-facet-form';
import { GameFacetForm } from './game-facet-form';
import { ProvenanceFacetForm } from './provenance-facet-form';
import { SequenceFacetForm } from './sequence-facet-form';
import {
  CodeFacet, DesignFacet, Discipline, FACET_ABOUT, FACET_KINDS, FacetDto, FacetKind, FacetsApi, FilmFacet, GalleryFacet,
  GameFacet, ProvenanceFacet, SequenceFacet, Technology, Tool, WorkItemDto, payloadKey
} from './facets-api';

/** Each kind's draft, in the wire shape. */
interface Drafts {
  Code?: CodeFacet; Game?: GameFacet; Film?: FilmFacet; Sequence?: SequenceFacet;
  Gallery?: GalleryFacet; Design?: DesignFacet; Provenance?: ProvenanceFacet;
}
type Note = { text: string; bad: boolean };

/**
 * What kind of work a piece is - its facets - edited beside its basics.
 *
 * A piece carries any of the seven: a game can have its storyboard and the record of how its art
 * was generated as well. Each facet is its own form and its own save, because the API takes one
 * facet per call and a refusal names the facet it belongs to; saving one never sends another.
 * Unsaved edits survive the piece being read again after another panel saves - only the facet
 * just saved is replaced by what the server stored. Removing a facet asks twice; removing one
 * that was never saved just drops the draft.
 *
 * Every id in a facet is chosen from a list the API offers: technologies and tools from the
 * vocabulary (technologies by their marks), disciplines by name, every picture and film from the
 * library by thumbnail. A required picture that has not been chosen is caught here, before the
 * request, because an empty id is a malformed request rather than a rule the domain can explain.
 */
@Component({
  selector: 'folio-facets-editor',
  imports: [Icon, CodeFacetForm, GameFacetForm, FilmFacetForm, SequenceFacetForm, GalleryFacetForm, DesignFacetForm, ProvenanceFacetForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  template: `
    <section class="panel">
      <div class="screen__head">
        <div>
          <h2 class="panel__title">What kind of work it is</h2>
          <p class="note">The facets decide how the case study is laid out and what the filters find it by. A piece can carry several.</p>
        </div>
      </div>
      @if (vocabProblem(); as p) { <p class="note note--bad" role="alert">The vocabulary could not be read: {{ p }}</p> }

      @for (k of shown(); track k) {
        <section class="facet" [attr.aria-labelledby]="'facet-' + k">
          <header class="facet__head">
            <h3 class="facet__title" [id]="'facet-' + k"><folio-icon [name]="icon(k)" /> {{ k }}</h3>
            <span class="state" [class.state--published]="stateOf(k) === 'Saved'">{{ stateOf(k) }}</span>
          </header>
          <p class="note">{{ about[k] }}</p>

          @switch (k) {
            @case ('Code') { @if (drafts().Code; as d) { <folio-code-facet-form [value]="d" [technologies]="technologies()" (changed)="edit('Code', $event)" /> } }
            @case ('Game') { @if (drafts().Game; as d) { <folio-game-facet-form [value]="d" (changed)="edit('Game', $event)" /> } }
            @case ('Film') { @if (drafts().Film; as d) { <folio-film-facet-form [value]="d" [tools]="tools()" (changed)="edit('Film', $event)" /> } }
            @case ('Sequence') { @if (drafts().Sequence; as d) { <folio-sequence-facet-form [value]="d" (changed)="edit('Sequence', $event)" /> } }
            @case ('Gallery') { @if (drafts().Gallery; as d) { <folio-gallery-facet-form [value]="d" (changed)="edit('Gallery', $event)" /> } }
            @case ('Design') { @if (drafts().Design; as d) { <folio-design-facet-form [value]="d" [disciplines]="disciplines()" [tools]="tools()" (changed)="edit('Design', $event)" /> } }
            @case ('Provenance') { @if (drafts().Provenance; as d) { <folio-provenance-facet-form [value]="d" (changed)="edit('Provenance', $event)" /> } }
          }

          @if (notes()[k]; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions">
            <button class="button" type="button" (click)="save(k)" [disabled]="busy() || stateOf(k) === 'Saved'">Save {{ k.toLowerCase() }}</button>
            @if (isDirty(k) && isStored(k)) { <button class="button button--quiet" type="button" (click)="discard(k)" [disabled]="busy()">Discard changes</button> }
            @if (confirming() === k) {
              <button class="button button--danger" type="button" (click)="remove(k)" [disabled]="busy()">Yes, remove the {{ k.toLowerCase() }} facet</button>
              <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
            } @else {
              <button class="button button--danger" type="button" (click)="askRemove(k)" [disabled]="busy()">Remove</button>
            }
          </div>
        </section>
      } @empty {
        <p class="empty">No facets yet. Add the one that says what this piece is.</p>
      }

      @if (addable().length) {
        <div class="actions">
          <select class="input" style="inline-size:auto" aria-label="Facet to add" (change)="adding.set(valueOf($event))">
            <option value="" [selected]="!adding()">Add a facet…</option>
            @for (k of addable(); track k) { <option [value]="k" [selected]="adding() === k">{{ k }} - {{ about[k] }}</option> }
          </select>
          <button class="button button--quiet" type="button" (click)="add()" [disabled]="!adding()">Add</button>
        </div>
      }
    </section>
  `,
  styles: `
    .facet { display: grid; gap: var(--folio-space-3); padding-block-start: var(--folio-space-4); border-block-start: 1px solid var(--folio-border); }
    .facet__head { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2); }
    .facet__title { margin: 0; font-size: var(--folio-step-1); display: inline-flex; align-items: center; gap: var(--folio-space-2); }
    .facet__title folio-icon { color: var(--folio-accent); }
  `
})
export class FacetsEditor {
  private readonly api = inject(FacetsApi);

  readonly item = input.required<WorkItemDto>();
  /** A facet was stored or removed; the host reads the piece again. */
  readonly saved = output<void>();

  readonly about = FACET_ABOUT;

  readonly technologies = signal<Technology[]>([]);
  readonly tools = signal<Tool[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly vocabProblem = signal<string | null>(null);

  readonly drafts = signal<Drafts>({});
  private readonly dirty = signal(new Set<FacetKind>());
  readonly notes = signal<Partial<Record<FacetKind, Note>>>({});
  readonly busy = signal(false);
  readonly confirming = signal<FacetKind | null>(null);
  readonly adding = signal<string>('');

  /** The kinds the server holds for this piece. */
  private readonly stored = computed(() => new Set(this.item().facets.map(f => kindOf(f.type)).filter((k): k is FacetKind => !!k)));
  /** The kinds with a form open: stored ones and new ones not yet saved, in the canonical order. */
  readonly shown = computed(() => FACET_KINDS.filter(k => this.drafts()[k] !== undefined));
  readonly addable = computed(() => FACET_KINDS.filter(k => this.drafts()[k] === undefined));

  /** Saved, and waiting for the host's fresh read of the piece to replace their drafts. */
  private readonly justSaved = new Set<FacetKind>();

  constructor() {
    // Every read of the piece replaces the drafts it holds - except the ones being edited. A
    // facet just saved keeps its draft until this read arrives, so it does not flicker back to
    // the old stored values, or vanish if it is new, in between.
    effect(() => {
      const facets = this.item().facets;
      untracked(() => {
        const dirty = new Set([...this.dirty()].filter(k => !this.justSaved.has(k)));
        this.justSaved.clear();
        this.dirty.set(dirty);
        this.drafts.update(now => {
          const next: Drafts = {};
          for (const k of FACET_KINDS) {
            const f = facets.find(x => kindOf(x.type) === k);
            const value = dirty.has(k) ? now[k] : f ? structuredClone(f[payloadKey(k)]) : undefined;
            if (value) (next as Record<string, unknown>)[k] = value;
          }
          return next;
        });
      });
    });
    void this.loadVocabulary();
  }

  stateOf(k: FacetKind): 'Saved' | 'Unsaved changes' | 'Not saved yet' {
    if (this.isDirty(k) && this.justSaved.has(k)) return 'Saved';
    return !this.isStored(k) ? 'Not saved yet' : this.isDirty(k) ? 'Unsaved changes' : 'Saved';
  }
  isStored(k: FacetKind): boolean { return this.stored().has(k); }
  isDirty(k: FacetKind): boolean { return this.dirty().has(k); }

  edit<K extends FacetKind>(k: K, value: NonNullable<Drafts[K]>): void {
    this.drafts.update(d => ({ ...d, [k]: value }));
    this.justSaved.delete(k);
    this.dirty.update(s => new Set(s).add(k));
    this.notes.update(n => ({ ...n, [k]: undefined }));
  }

  add(): void {
    const k = this.adding() as FacetKind;
    if (!FACET_KINDS.includes(k)) return;
    this.edit(k, this.blank(k) as never);
    this.adding.set('');
  }

  /** Back to what the server holds. */
  discard(k: FacetKind): void {
    const f = this.item().facets.find(x => kindOf(x.type) === k);
    if (!f) { this.drop(k); return; }
    this.dirty.update(s => { const n = new Set(s); n.delete(k); return n; });
    this.drafts.update(d => ({ ...d, [k]: structuredClone(f[payloadKey(k)]) }));
    this.notes.update(n => ({ ...n, [k]: undefined }));
  }

  askRemove(k: FacetKind): void {
    if (!this.isStored(k)) { this.drop(k); return; }
    this.confirming.set(k);
  }

  async save(k: FacetKind): Promise<void> {
    const draft = this.drafts()[k];
    if (!draft) return;
    const built = toPayload(k, draft);
    if ('error' in built) { this.say(k, built.error, true); return; }
    await this.run(k, async () => {
      await firstValueFrom(this.api.set(this.item().id, built.facet));
      this.justSaved.add(k);
      this.say(k, `The ${k.toLowerCase()} facet is saved.`, false);
      this.saved.emit();
    });
  }

  async remove(k: FacetKind): Promise<void> {
    await this.run(k, async () => {
      await firstValueFrom(this.api.remove(this.item().id, k));
      this.confirming.set(null);
      this.drop(k);
      this.saved.emit();
    });
  }

  icon(k: FacetKind): IconName { return k.toLowerCase() as IconName; }
  valueOf(e: Event): string { return (e.target as HTMLSelectElement).value; }

  private drop(k: FacetKind): void {
    this.dirty.update(s => { const n = new Set(s); n.delete(k); return n; });
    this.drafts.update(d => { const n = { ...d }; delete n[k]; return n; });
    this.notes.update(n => ({ ...n, [k]: undefined }));
  }

  private blank(k: FacetKind): NonNullable<Drafts[FacetKind]> {
    switch (k) {
      case 'Code': return { technologyIds: [] } satisfies CodeFacet;
      case 'Game': return { engine: '', platforms: [], status: 'Prototype', inputs: [], stores: [], systems: [] } satisfies GameFacet;
      case 'Film': return { format: 'ShortFilm', role: 'Director', toolIds: [], subtitles: [], credits: [] } satisfies FilmFacet;
      case 'Sequence': return { panels: [], aspect: { width: 16, height: 9 } } satisfies SequenceFacet;
      case 'Gallery': return { items: [] } satisfies GalleryFacet;
      case 'Design': return { disciplineId: this.disciplines()[0]?.id ?? '', toolIds: [], deliverables: [] } satisfies DesignFacet;
      case 'Provenance': return { steps: [] } satisfies ProvenanceFacet;
    }
  }

  private async loadVocabulary(): Promise<void> {
    const [t, o, d] = await Promise.allSettled([
      firstValueFrom(this.api.technologies()), firstValueFrom(this.api.tools()), firstValueFrom(this.api.disciplines())
    ]);
    if (t.status === 'fulfilled') this.technologies.set(t.value);
    if (o.status === 'fulfilled') this.tools.set(o.value);
    if (d.status === 'fulfilled') this.disciplines.set([...d.value].sort((a, b) => a.order - b.order));
    const failed = [t, o, d].find(r => r.status === 'rejected') as PromiseRejectedResult | undefined;
    if (failed) { const p = failed.reason as Partial<ApiProblem>; this.vocabProblem.set(p.detail || p.title || 'unknown error'); }
  }

  private async run(k: FacetKind, work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.notes.update(n => ({ ...n, [k]: undefined }));
    try { await work(); } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.say(k, p.detail || p.title || 'That did not go through.', true);
    } finally { this.busy.set(false); }
  }

  private say(k: FacetKind, text: string, bad: boolean): void { this.notes.update(n => ({ ...n, [k]: { text, bad } })); }
}

/** "code" and "Code" are the same kind; anything else is not a kind this editor knows. */
function kindOf(type: string): FacetKind | null {
  return FACET_KINDS.find(k => k.toLowerCase() === type.toLowerCase()) ?? null;
}

/**
 * The draft as the PUT takes it: orders from positions, the fields only a read carries dropped
 * (system names, panel count, resolved media), and the one thing the form cannot leave to the
 * domain - a required id nobody chose - refused here with the panel or row it belongs to.
 */
function toPayload(k: FacetKind, d: NonNullable<Drafts[FacetKind]>): { facet: FacetDto } | { error: string } {
  switch (k) {
    case 'Code': {
      const c = d as CodeFacet;
      return { facet: { type: k, code: { technologyIds: c.technologyIds, repositoryUrl: c.repositoryUrl ?? null, liveUrl: c.liveUrl ?? null,
        packageUrl: c.packageUrl ?? null, myRole: c.myRole ?? null, teamSize: c.teamSize ?? null, stats: c.stats ?? null } } };
    }
    case 'Game': {
      const g = d as GameFacet;
      const { systemNames: _names, ...rest } = g;
      return { facet: { type: k, game: { ...rest, stores: (g.stores ?? []).filter(s => s.url),
        systems: (g.systems ?? []).map((s, i) => ({ order: i, name: s.name, problem: s.problem, approach: s.approach,
          language: s.language ?? null, snippet: s.snippet ?? null, sourceUrl: s.sourceUrl ?? null, clipId: s.clipId ?? null })) } } };
    }
    case 'Film':
      return { facet: { type: k, film: d as FilmFacet } };
    case 'Sequence': {
      const q = d as SequenceFacet;
      const blank = q.panels.findIndex(p => !p.imageId);
      if (blank >= 0) return { error: `Panel ${blank + 1} needs its drawing.` };
      return { facet: { type: k, sequence: { aspect: q.aspect, frameRate: q.frameRate ?? null, boardNote: q.boardNote ?? null,
        panels: q.panels.map((p, i) => ({ order: i, imageId: p.imageId, shotNumber: p.shotNumber, slugline: p.slugline ?? null,
          action: p.action ?? null, dialogue: p.dialogue ?? null, cameraNote: p.cameraNote ?? null, lensMm: p.lensMm ?? null,
          durationMs: p.durationMs ?? null, out: p.out ?? null, deliveredShotId: p.deliveredShotId ?? null })) } } };
    }
    case 'Gallery': {
      const l = d as GalleryFacet;
      return { facet: { type: k, gallery: { layout: l.layout ?? null, items: l.items.map((x, i) => ({ order: i, mediaId: x.mediaId, caption: x.caption ?? null })) } } };
    }
    case 'Design': {
      const g = d as DesignFacet;
      if (!g.disciplineId) return { error: 'Choose the discipline first.' };
      return { facet: { type: k, design: g } };
    }
    case 'Provenance': {
      const v = d as ProvenanceFacet;
      return { facet: { type: k, provenance: { summary: v.summary ?? null, steps: v.steps.map((s, i) => ({ ...s, order: i })) } } };
    }
  }
}
