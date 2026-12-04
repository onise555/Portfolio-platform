import { AdminConfirm } from '../shared/confirm';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SectionKind } from '../../core/api/models';
import { AdminApi, Discipline } from '../admin-api';
import { AdminSession } from '../admin-session';
import { CardSpec, LIMITS, LayoutSpec, MotionSpec, Section, SiteApi, SpecPreset, StyleSpec, Tag, normaliseSlug, problemText } from './site-api';
import { AdminEnums } from '../shared/enums';
import { ChipOption, ChipPicker } from '../shared/chip-picker';
import { CardSpecForm } from '../shared/composition/card-spec-form';
import { CompositionPreview } from '../shared/composition/composition-preview';
import { LayoutSpecForm } from '../shared/composition/layout-spec-form';
import { LensSpecForm } from '../shared/composition/lens-spec-form';
import { MotionSpecForm } from '../shared/composition/motion-spec-form';
import { SaveAsPreset } from '../shared/composition/save-as-preset';
import {
  LensSpec, SectionPart, SpecKind, cardIssues, cardSummary, completeSpec, layoutIssues, layoutSummary, motionIssues,
  motionSummary, partAbsence, sameJson, styleIssues, styleSummary
} from '../shared/composition/spec-kit';
import { StyleSpecForm } from '../shared/composition/style-spec-form';
import { Icon, IconName } from 'design';

import { SectionTabs } from '../shared/section-tabs';
const KINDS: readonly SectionKind[] = [
  'About', 'Skills', 'Work', 'Experience', 'Education', 'Testimonials', 'Contact', 'Languages', 'Certificates', 'Awards'
];
const FACETS = ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance'] as const;

/**
 * Where a kind is drawn on the public site: Work on Home; the parts of the person on Home (its
 * profile) and in full on About; About is About's opening (and the bio Home quotes); Contact
 * closes About, as the footer closes every page.
 */
const ON_HOME_AND_ABOUT: readonly string[] = ['Experience', 'Education', 'Certificates', 'Awards', 'Skills', 'Languages', 'Testimonials'];

type DesignPart = SectionPart;
type Design = { layout: LayoutSpec | null; motion: MotionSpec | null; style: StyleSpec | null; card: CardSpec | null };

const PART_KIND: Record<DesignPart, SpecKind> = { layout: 'Layout', motion: 'Motion', style: 'Style', card: 'Card' };
const PART_NAME: Record<DesignPart, string> = { layout: 'Layout', motion: 'Motion', style: 'Style', card: 'Card' };

interface Row {
  uid: number;
  kind: string;
  key: string;
  /** The key the API holds this section under; null for a section added here. */
  savedKey: string | null;
  /** The owner set the key by hand; until then a new section's key follows its title. */
  keyEdited: boolean;
  /** The key's field is open for editing. */
  keyOpen: boolean;
  isVisible: boolean;
  title: string;
  facets: string[];
  disciplineIds: string[];
  tagIds: string[];
  lens: LensSpec;
  /** The faces (profession slugs) it is shown on; empty is every face. */
  faces: string[];
  /** The design as the API holds it. */
  saved: Design;
  /** The design as edited here, sent with the next save. */
  draft: Design;
  error: string | null;
}

let nextUid = 1;

/**
 * The bands of the public site, in order: what each is, what it is called, whether it shows,
 * who it is for, and - for a Work band - which pieces it holds.
 *
 * The list is the whole of `sections` and is saved whole, because that is how the API takes it:
 * order comes from position, keys must be unique and at least one section must be visible for the
 * site to be published. Home draws Work and the parts of the person (its profile); About draws
 * every part in full, with the About section as its opening and Contact at its close; each row
 * says where.
 *
 * The audience lens and the filter are sent every time, because they are edited here. The design
 * - layout, motion, style and the card the section's items are drawn on - is edited with the
 * shared composition forms, and like everything else on the screen it is a draft until "Save the
 * sections": applying a preset fills the form, "None" empties it, and either can be discarded. A
 * part is sent only when it changed, or when the section's key changed (the API carries an
 * unsent part over by key); a part the owner set to None cannot be said in that payload - the API
 * reads an absent part as "keep" - so it is taken off with the part-level request right after the
 * list is saved. Parts a kind does not draw are not offered: About has no list to lay out and no
 * cards. A section with any design part set is drawn by the composition engine as designed; one
 * with none is drawn the way the page draws its kind.
 *
 * A section's key is its anchor on the page (`#work`). A new section's key follows its title until
 * the owner edits it; a saved section keeps its key, because links to it already exist.
 *
 * A portfolio with several faces reads the list as one face's Home (the sheet's "Home ·
 * Fullstack"): choose the face above the list and each row's switch says whether the band shows
 * there - off on one face keeps it on the others, on adds this face. "Every face" is the plain
 * list, where the switch shows or hides a band everywhere. The faces a band is on are also in
 * its form, and a band on every face names none.
 */
@Component({
  selector: 'folio-admin-sections',
  imports: [SectionTabs, Icon, ChipPicker, CardSpecForm, CompositionPreview, LayoutSpecForm, LensSpecForm, MotionSpecForm, SaveAsPreset, StyleSpecForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/composition/composition.css'],
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Layout</h1>
          <p class="screen__lead">The order of Home and About, what each section shows and how. Saved as one list.</p>
        </div>
        @if (rows()) {
          <div class="actions">
            <a class="button button--quiet" [href]="face() ? '/?as=' + face() : '/'" target="_blank" rel="noopener">Preview as a visitor <folio-icon name="external" /></a>
            <button class="button" type="button" (click)="save()" [disabled]="busy() || !rows()?.length">Save order</button>
          </div>
        }
      </header>
      <folio-admin-tabs />

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (rows(); as list) {
        <div class="lay" [class.lay--open]="open()">
          <section class="panel lay__list" aria-label="The sections, in order">
            <div class="lay__h">
              <div class="lay__hl">
                <h2 class="panel__title">Home and About</h2>
                @if (faces().length > 1) {
                  <select class="input lay__face" aria-label="The face whose Home this is" (change)="face.set(asSelect($event).value)">
                    <option value="" [selected]="!face()">Every face</option>
                    @for (p of faces(); track p.slug) { <option [value]="p.slug" [selected]="p.slug === face()">{{ p.title }}</option> }
                  </select>
                }
              </div>
              <span class="meta">{{ list.length }} {{ list.length === 1 ? 'section' : 'sections' }}</span>
            </div>
            @for (r of list; track r.uid; let i = $index, first = $first, last = $last) {
              <div class="lay__row" [class.lay__row--on]="selIndex() === i" [class.lay__row--off]="!shownHere(r)">
                <span class="lay__n" aria-hidden="true">{{ i + 1 }}</span>
                <span class="lay__t" aria-hidden="true"><folio-icon [name]="icon(r.kind)" /></span>
                <div class="lay__w">
                  <b>{{ r.title || r.kind }}</b>
                  <span>{{ hostOf(r.kind) }}@if (facesLine(r); as f) { · {{ f }} }{{ r.isVisible ? '' : ' · hidden' }}@if (designSummary(r) !== 'none set') { · {{ designSummary(r) }} }</span>
                  @if (r.error) { <span class="lay__err" role="alert">{{ r.error }}</span> }
                </div>
                <div class="lay__tools">
                  <label class="check check--switch" [attr.aria-label]="'Show ' + (r.title || r.kind) + (faceTitle() ? ' on ' + faceTitle() : '')"><input type="checkbox" [checked]="shownHere(r)" (change)="showHere(i, asInput($event).checked)" /></label>
                  <button class="ibtn ibtn--small" type="button" (click)="shift(i, -1)" [disabled]="first" [attr.aria-label]="'Move ' + (r.title || r.kind) + ' up'"><folio-icon name="chevron-up" /></button>
                  <button class="ibtn ibtn--small" type="button" (click)="shift(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + (r.title || r.kind) + ' down'"><folio-icon name="chevron-down" /></button>
                  <button class="button button--quiet button--small" type="button" (click)="select(i)" [attr.aria-pressed]="selIndex() === i">Edit</button>
                </div>
              </div>
            } @empty {
              <p class="empty">No sections. The site needs at least one; add one below.</p>
            }
            <div class="lay__add">
              <select class="input" (change)="addKind.set(asSelect($event).value)" aria-label="Kind of section to add">
                @for (k of kinds; track k) { <option [value]="k" [selected]="k === addKind()">{{ k }}</option> }
              </select>
              <button class="button button--quiet button--small" type="button" (click)="add(); select(list.length)"><folio-icon name="plus" />Add a section</button>
            </div>
          </section>

          @if (selIndex() >= 0 && list[selIndex()]; as r) {
            @let i = selIndex();
            <section class="panel sec" [attr.aria-label]="(r.title || r.kind) + ' section'">
              <div class="lay__h">
                <h2 class="panel__title">{{ r.title || r.kind }}</h2>
                <button class="ibtn ibtn--small" type="button" (click)="select(-1)" aria-label="Close the section's form"><folio-icon name="close" /></button>
              </div>
            <div class="row row--2">
              <label class="field"><span class="field__label">Title <em>empty uses the kind's own</em></span>
                <input class="input" [value]="r.title" [placeholder]="r.kind" (input)="setTitle(i, asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Kind</span>
                <select class="input" (change)="setKind(i, asSelect($event).value)">
                  @for (k of kinds; track k) { <option [value]="k" [selected]="k === r.kind">{{ k }}</option> }
                </select></label>
            </div>
            @if (r.keyOpen) {
              <div class="actions">
                <label class="field"><span class="field__label">Link <em>#{{ norm(r.key) || '…' }}{{ r.savedKey ? ' · links to the old one stop working' : '' }}</em></span>
                  <input class="input input--mono" [value]="r.key" (input)="set(i, { key: asInput($event).value, keyEdited: true })" /></label>
                <button class="button button--quiet" type="button" (click)="set(i, { keyOpen: false })">Done</button>
              </div>
            } @else {
              <div class="actions">
                <span class="note">Link: #{{ norm(r.key) || '…' }}</span>
                <button class="button button--quiet" type="button" (click)="set(i, { keyOpen: true })" [attr.aria-label]="'Edit the link of ' + (r.title || r.kind)">Edit</button>
              </div>
            }

            @if (faces().length > 1) {
              <fieldset class="sec__set">
                <legend class="field__label">Faces <em>the Homes it is on</em></legend>
                <div class="actions">
                  @for (p of faces(); track p.slug) {
                    @let on = !r.faces.length || r.faces.includes(p.slug);
                    <label class="check"><input type="checkbox" [checked]="on" [disabled]="on && onFaces(r) === 1"
                      (change)="toggleFace(i, p.slug)" /> {{ p.title }}</label>
                  }
                </div>
              </fieldset>
            }

            <folio-lens-spec-form [spec]="r.lens" (specChange)="setLens(i, $event)" [nullable]="false" emphasisLabel="Emphasis" emphasisNone="As designed" />

            @if (r.kind === 'Work' || r.facets.length || r.disciplineIds.length || r.tagIds.length) {
              <fieldset class="sec__set">
                <legend class="field__label">Pieces in this band <em>nothing chosen: all published work</em></legend>
                <div class="actions">
                  @for (f of facets; track f) {
                    <label class="check"><input type="checkbox" [checked]="r.facets.includes(f)" (change)="toggle(i, 'facets', f)" /> {{ f }}</label>
                  }
                </div>
                @if (disciplineOptions().length) {
                  <div class="field"><span class="field__label">Disciplines</span>
                    <folio-chip-picker [options]="disciplineOptions()" [value]="r.disciplineIds" (changed)="set(i, { disciplineIds: $event })" label="Disciplines" empty="Any discipline." /></div>
                }
                @if (tagOptions().length) {
                  <div class="field"><span class="field__label">Tags</span>
                    <folio-chip-picker [options]="tagOptions()" [value]="r.tagIds" (changed)="set(i, { tagIds: $event })" label="Tags" empty="Any tag." /></div>
                }
                @if (tagsError(); as te) { <p class="note note--bad">Tags could not be read: {{ te }}</p> }
              </fieldset>
            }

            <details class="sec__design">
              <summary class="field__label">Design <em>{{ designSummary(r) }}</em></summary>
              <p class="field__help">{{ designHelp(r.kind) }} Changes here are saved with the sections.</p>
              @if (presets().length) {
                <div class="actions">
                  <select class="input input--narrow" aria-label="Preset to apply" (change)="choosePreset(r.uid, asSelect($event).value)">
                    <option value="" [selected]="!presetChoice()[r.uid]">Apply a preset…</option>
                    @for (p of presets(); track p.id) { <option [value]="p.id" [selected]="presetChoice()[r.uid] === p.id">{{ p.name }} ({{ p.kind }})</option> }
                  </select>
                  <button class="button button--quiet" type="button" (click)="applyPreset(i)" [disabled]="!presetChoice()[r.uid]">Apply</button>
                </div>
              }
              @for (part of parts; track part) {
                <details class="spec__disclose sec__part">
                  <summary class="field__label">{{ partName[part] }} <em>{{ partLine(r, part) }}</em></summary>
                  <div class="spec spec__nested">
                    @if (absence(r.kind, part); as why) {
                      <p class="note">{{ why }}</p>
                      @if (r.draft[part]) {
                        <div class="actions"><button class="button button--quiet" type="button" (click)="setPart(i, part, null)">Remove the {{ part }} it still carries</button></div>
                      }
                    } @else {
                      @switch (part) {
                        @case ('layout') { <folio-layout-spec-form [spec]="r.draft.layout" (specChange)="setPart(i, 'layout', $event)" noneText="No layout of its own: the kind's default arrangement." addText="Give it a layout" /> }
                        @case ('motion') { <folio-motion-spec-form [spec]="r.draft.motion" (specChange)="setPart(i, 'motion', $event)" noneText="No motion: the band rests where it is drawn." addText="Give it motion" /> }
                        @case ('style') { <folio-style-spec-form [spec]="r.draft.style" (specChange)="setPart(i, 'style', $event)" noneText="No style of its own: the theme decides." addText="Give it a style" /> }
                        @case ('card') { <folio-card-spec-form [spec]="r.draft.card" (specChange)="setPart(i, 'card', $event)" noneText="No card of its own: the standard card." addText="Design the card" /> }
                      }
                      @if (partChanged(r, part)) {
                        <div class="actions">
                          <span class="note">{{ r.draft[part] ? 'Changed' : 'Removed' }}; saved with the sections.</span>
                          <button class="button button--quiet" type="button" (click)="setPart(i, part, r.saved[part])">Undo</button>
                        </div>
                      }
                      <folio-save-as-preset [kind]="partKind[part]" [spec]="r.draft[part]" (saved)="loadPresets()" />
                    }
                  </div>
                </details>
              }
              <div class="actions">
                <button class="button button--quiet" type="button" (click)="togglePreview(r.uid)" [attr.aria-expanded]="previewing().has(r.uid)">{{ previewing().has(r.uid) ? 'Hide the preview' : 'Preview this section' }}</button>
              </div>
              @if (previewing().has(r.uid)) { <folio-composition-preview [section]="previewOf(r)" /> }
            </details>

            @if (r.error) { <p class="note note--bad" role="alert">{{ r.error }}</p> }

            <div class="actions">
              <button class="button button--danger" type="button" (click)="askRemove(i, r.title || r.kind)">Remove</button>
            </div>
            </section>
          }
        </div>

        @if (noneVisible()) { <p class="note note--bad">No section is shown: the site cannot be published like this.</p> }
        @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        <div class="actions">
          <button class="button" type="button" (click)="save()" [disabled]="busy() || !list.length">Save order</button>
          <button class="button button--quiet" type="button" (click)="reload()" [disabled]="busy()">Discard changes</button>
        </div>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    /* The sections beside the one being edited: 7/12 and 5/12 when the screen has the room. */
    .lay { display: grid; gap: 16px; align-items: start; }
    @container admin-screen (min-width: 900px) { .lay--open { grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); } }
    .lay__list { gap: 0; }
    .lay__h { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding-block-end: 8px; }
    .lay__hl { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 10px; min-inline-size: 0; }
    .lay__face { inline-size: auto; min-block-size: 36px; block-size: 36px; padding-block: 0; font-size: 14px; }
    .lay__row { display: grid; grid-template-columns: 18px 36px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding-block: 10px; border-block-start: 1px solid var(--folio-border); }
    .lay__row--on { box-shadow: inset 3px 0 0 var(--folio-accent); padding-inline-start: 8px; }
    .lay__row--off .lay__w b { color: var(--folio-text-muted); }
    .lay__n { font-family: var(--folio-font-mono); font-size: 11.5px; color: var(--folio-text-faint); text-align: end; }
    .lay__t { display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px; border: 1px solid var(--folio-edge); border-radius: 9px; font-size: 16px; color: var(--folio-text-title); }
    .lay__w { display: grid; min-inline-size: 0; }
    .lay__w b { font-size: 14px; font-weight: 600; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .lay__w span { font-size: 12.5px; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .lay__w .lay__err { color: var(--admin-danger); }
    .lay__tools { display: flex; align-items: center; gap: 4px; }
    .lay__tools .check { min-block-size: 32px; margin-inline-end: 6px; }
    .lay__add { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; padding-block-start: 12px; border-block-start: 1px solid var(--folio-border); }
    .lay__add .input { inline-size: auto; min-block-size: 36px; block-size: 36px; }
    /* Under a finger the list's selects are 44, as every field is; 36 is the sheet's for a mouse. */
    @media (pointer: coarse) { .lay__add .input, .lay__face { min-block-size: 44px; block-size: 44px; } }
    @container admin-screen (max-width: 600px) {
      .lay__row { grid-template-columns: 36px minmax(0, 1fr); }
      .lay__n { display: none; }
      .lay__tools { grid-column: 2; }
    }
    .sec__set { border: 0; padding: 0; margin: 0; display: grid; gap: var(--folio-space-2); }
    .sec__design summary { cursor: pointer; }
    .sec__design[open] { display: grid; gap: var(--folio-space-2); }
    .input--narrow { inline-size: auto; min-block-size: 32px; padding-block: 0; }
  `
})
export class SectionsEditor {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly enums = inject(AdminEnums);
  private readonly adminApi = inject(AdminApi);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  /** The domain's section kinds, from `/public/enums`; the build's copy until it answers. */
  get kinds() { return this.enums.values('SectionKind', KINDS); }
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get facets() { return this.enums.values('FacetKind', FACETS); }
  readonly parts: readonly DesignPart[] = ['layout', 'motion', 'style', 'card'];
  /** The section open in the panel; -1 for none. */
  readonly selIndex = signal(0);

  select(i: number): void { this.selIndex.set(i); }

  /** Whether a section is open beside the list - one that still exists. */
  readonly open = computed(() => this.selIndex() >= 0 && !!this.rows()?.[this.selIndex()]);

  /** Moves a section, and the open one moves with it. */
  shift(i: number, by: -1 | 1): void {
    this.move(i, by);
    const sel = this.selIndex();
    if (sel === i) this.selIndex.set(i + by);
    else if (sel === i + by) this.selIndex.set(i);
  }

  icon(kind: string): IconName {
    const map: Record<string, IconName> = {
      About: 'user', Skills: 'wrench', Work: 'folder', Experience: 'briefcase', Education: 'graduation', Testimonials: 'quote',
      Contact: 'mail', Languages: 'languages', Certificates: 'certificate', Awards: 'award'
    };
    return map[kind] ?? 'layout';
  }
  readonly partName = PART_NAME;
  readonly partKind = PART_KIND;
  readonly presets = signal<SpecPreset[]>([]);
  /** The preset chosen for each row, by its uid. */
  readonly presetChoice = signal<Record<number, string>>({});

  readonly rows = signal<Row[] | null>(null);
  /** The portfolio's faces, and the one whose Home the list is read as ('' is every face). */
  readonly faces = signal<{ slug: string; title: string }[]>([]);
  readonly face = signal('');
  readonly faceTitle = computed(() => this.faces().find(p => p.slug === this.face())?.title ?? '');
  readonly disciplines = signal<Discipline[]>([]);
  readonly tags = signal<Tag[]>([]);
  readonly tagsError = signal<string | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly removing = signal<number | null>(null);
  readonly addKind = signal<string>('Work');
  /** The rows whose preview is open, by uid; a preview reads the public site, so it is built only on request. */
  readonly previewing = signal<ReadonlySet<number>>(new Set());
  private readonly previews = new WeakMap<Row, Section>();

  readonly disciplineOptions = computed<ChipOption[]>(() => this.disciplines().map(d => ({ id: d.id, name: d.name })));
  readonly tagOptions = computed<ChipOption[]>(() => this.tags().map(t => ({ id: t.id, name: `#${t.name}` })));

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
    this.presetChoice.set({});
    try {
      const [admin, disciplines] = await Promise.all([
        firstValueFrom(this.adminApi.portfolio(id)),
        firstValueFrom(this.adminApi.disciplines())
      ]);
      this.disciplines.set([...disciplines].sort((a, b) => a.order - b.order));
      this.faces.set((admin.content.professions ?? []).map(p => ({ slug: p.slug, title: p.shortLabel || p.title })));
      if (this.face() && !this.faces().some(p => p.slug === this.face())) this.face.set('');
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
    await this.loadPresets();
  }

  async loadPresets(): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    try { this.presets.set(await firstValueFrom(this.api.presets(id))); } catch { /* no presets offered */ }
  }

  choosePreset(uid: number, presetId: string): void {
    this.presetChoice.update(c => ({ ...c, [uid]: presetId }));
  }

  /**
   * Puts the chosen preset into the part its kind names, on screen only: the section is saved with
   * the rest of the list, and "Undo" or "Discard changes" takes it back. Every other unsaved edit
   * to the section stays as it is.
   */
  applyPreset(i: number): void {
    const r = this.rows()?.[i];
    const preset = r ? this.presets().find(p => p.id === this.presetChoice()[r.uid]) : null;
    if (!r || !preset) return;
    let raw: unknown = null;
    try { raw = JSON.parse(preset.spec); } catch { /* reported below */ }
    const spec = completeSpec(preset.kind, raw);
    const part = (Object.keys(PART_KIND) as DesignPart[]).find(p => PART_KIND[p] === preset.kind);
    if (!spec || !part) {
      this.set(i, { error: `The preset "${preset.name}" is not readable as a ${preset.kind.toLowerCase()}.` });
      return;
    }
    const why = partAbsence(r.kind, part);
    this.setPart(i, part, spec as Design[typeof part]);
    this.note.set({ text: `"${preset.name}" is in the ${part} of ${r.title || r.kind}; save the sections to keep it.${why ? ' ' + why : ''}`, bad: false });
  }

  /** A new band, at the end - on the face being read when one is chosen, else on every face. */
  add(): void {
    const kind = this.addKind();
    const key = this.uniqueKey(kind, -1);
    const faces = this.face() ? this.normFaces([this.face()]) : [];
    this.rows.update(list => [...(list ?? []), { ...toRow({ kind, key, order: list?.length ?? 0, isVisible: true }, null), faces }]);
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

  async askRemove(i: number, name: string): Promise<void> {
    const yes = await this.dialog.ask({
      title: `Remove “${name}”?`,
      text: 'The section leaves the page when the layout is saved; what it showed stays where it is kept.',
      yes: 'Remove', danger: true
    });
    if (yes) this.remove(i);
  }

  remove(i: number): void {
    this.rows.update(list => list?.filter((_, j) => j !== i) ?? list);
    this.removing.set(null);
  }

  set(i: number, patch: Partial<Row>): void {
    this.rows.update(list => list?.map((r, j) => (j === i ? { ...r, ...patch, error: patch.error ?? null } : r)) ?? list);
  }

  /** A new section's link follows its title (or its kind) until the owner edits the link; a saved one keeps its own. */
  setTitle(i: number, title: string): void {
    const r = this.rows()?.[i];
    if (!r) return;
    this.set(i, { title, ...(r.savedKey === null && !r.keyEdited ? { key: this.uniqueKey(title || r.kind, i) } : {}) });
  }

  setKind(i: number, kind: string): void {
    const r = this.rows()?.[i];
    if (!r) return;
    this.set(i, { kind, ...(r.savedKey === null && !r.keyEdited && !r.title ? { key: this.uniqueKey(kind, i) } : {}) });
  }

  /** Whether the band shows on the face being read - or anywhere, with every face chosen. */
  shownHere(r: Row): boolean {
    const f = this.face();
    return r.isVisible && (!f || !r.faces.length || r.faces.includes(f));
  }

  /**
   * The row's switch. With every face chosen it shows or hides the band everywhere; with one face
   * chosen it adds or takes away that face only - and a band taken off its last face is hidden.
   */
  showHere(i: number, on: boolean): void {
    const f = this.face();
    const r = this.rows()?.[i];
    if (!r) return;
    if (!f) { this.set(i, { isVisible: on }); return; }
    const all = this.faces().map(p => p.slug);
    if (on) {
      if (!r.isVisible) { this.set(i, { isVisible: true, faces: all.length > 1 ? [f] : [] }); return; }
      this.set(i, { faces: this.normFaces([...r.faces, f]) });
      return;
    }
    const left = (r.faces.length ? r.faces : all).filter(x => x !== f);
    this.set(i, left.length ? { faces: this.normFaces(left) } : { isVisible: false, faces: [] });
  }

  /** A face ticked or unticked in the band's form; the last one stays - the switch hides a band. */
  toggleFace(i: number, slug: string): void {
    const r = this.rows()?.[i];
    if (!r) return;
    const all = this.faces().map(p => p.slug);
    const now = r.faces.length ? r.faces : all;
    const next = now.includes(slug) ? now.filter(x => x !== slug) : [...now, slug];
    if (!next.length) return;
    this.set(i, { faces: this.normFaces(next) });
  }

  /** How many faces the band is on. */
  onFaces(r: Row): number { return r.faces.length || this.faces().length; }

  /** "AI filmmaker only", "Fullstack, Unity only" - nothing when it is on every face. */
  facesLine(r: Row): string {
    if (!r.faces.length || this.faces().length < 2) return '';
    return `${this.faces().filter(p => r.faces.includes(p.slug)).map(p => p.title).join(', ')} only`;
  }

  /** In the faces' own order; every face is said as none. */
  private normFaces(list: string[]): string[] {
    const all = this.faces().map(p => p.slug);
    const set = new Set(list);
    const ordered = all.filter(s => set.has(s));
    return ordered.length >= all.length ? [] : ordered;
  }

  setLens(i: number, lens: LensSpec | null): void {
    this.set(i, { lens: lens ?? { visibleTo: [], emphasis: null } });
  }

  setPart(i: number, part: DesignPart, spec: Design[DesignPart]): void {
    this.rows.update(list => list?.map((r, j) => (j === i ? { ...r, draft: { ...r.draft, [part]: spec }, error: null } : r)) ?? list);
  }

  toggle(i: number, field: 'facets', value: string): void {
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
      await firstValueFrom(this.api.replaceSections(id, built.sections));
      // The parts set to None: the list's payload can only keep them, so they come off one by one.
      for (const c of built.clears) await firstValueFrom(this.api.clearSectionPart(id, c.key, c.part));
      await this.load(id);
      this.note.set({ text: 'The sections are saved.', bad: false });
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }

  /** Builds the payload and the parts to take off after it, marking each row that cannot be sent. Null when any row failed. */
  private build(list: Row[]): { sections: Section[]; clears: { key: string; part: DesignPart }[] } | null {
    const seen = new Map<string, number>();
    const errors: (string | null)[] = list.map(() => null);
    const out: Section[] = [];
    const clears: { key: string; part: DesignPart }[] = [];

    list.forEach((r, i) => {
      const key = normaliseSlug(r.key);
      if (key.length < LIMITS.slugMin) errors[i] = `The link needs at least ${LIMITS.slugMin} latin letters, digits or hyphens.`;
      else if (key.length > LIMITS.slugMax) errors[i] = `The link is at most ${LIMITS.slugMax} characters.`;
      else if (seen.has(key)) errors[i] = `The link "#${key}" is already used by section ${seen.get(key)! + 1}.`;
      seen.set(key, i);

      const keyMoved = r.savedKey !== key;
      const send: Partial<Design> = {};
      for (const part of this.parts) {
        const draft = r.draft[part];
        const issue = issuesOf(part, draft)[0];
        if (issue) errors[i] ??= `${PART_NAME[part]}: ${issue}`;
        // Unchanged parts stay out so the server keeps them - unless the key moved, which would lose them.
        send[part] = (!sameJson(draft, r.saved[part]) || keyMoved ? draft : null) as never;
        if (!draft && r.saved[part] && !keyMoved) clears.push({ key, part });
      }

      out.push({
        kind: r.kind,
        key,
        order: i,
        isVisible: r.isVisible,
        title: r.title.trim() || null,
        filter: { facets: r.facets, disciplineIds: r.disciplineIds, tagIds: r.tagIds },
        lens: { visibleTo: r.lens.visibleTo ?? [], emphasis: r.lens.emphasis || null },
        faces: r.faces,
        layout: send.layout ?? null,
        motion: send.motion ?? null,
        style: send.style ?? null,
        card: send.card ?? null
      });
    });

    this.rows.set(list.map((r, i) => ({ ...r, error: errors[i] })));
    return errors.every(e => e === null) ? { sections: out, clears } : null;
  }

  /** A key no other row has, from a title or a kind: "work", then "work-2". */
  private uniqueKey(from: string, self: number): string {
    const taken = new Set((this.rows() ?? []).filter((_, j) => j !== self).map(r => normaliseSlug(r.key)));
    let base = normaliseSlug(from).slice(0, LIMITS.slugMax - 4);
    if (base.length < LIMITS.slugMin) base = normaliseSlug(`${base}-section`).replace(/^-/, '') || 'section';
    let key = base;
    for (let n = 2; taken.has(key); n++) key = `${base}-${n}`;
    return key;
  }

  togglePreview(uid: number): void {
    this.previewing.update(set => {
      const next = new Set(set);
      if (next.has(uid)) next.delete(uid); else next.add(uid);
      return next;
    });
  }

  /** The row as the public site would receive it, with the design as drafted. One object per row state, so the preview redraws only on a change. */
  previewOf(r: Row): Section {
    let s = this.previews.get(r);
    if (!s) {
      s = {
        kind: r.kind, key: normaliseSlug(r.key) || 'preview', order: 0, isVisible: true, title: r.title.trim() || null,
        filter: { facets: r.facets, disciplineIds: r.disciplineIds, tagIds: r.tagIds },
        lens: { visibleTo: r.lens.visibleTo ?? [], emphasis: r.lens.emphasis || null },
        layout: r.draft.layout, motion: r.draft.motion, style: r.draft.style, card: r.draft.card
      };
      this.previews.set(r, s);
    }
    return s;
  }

  hostOf(kind: string): string {
    return kind === 'Work' ? 'on Home' : kind === 'About' ? "About's opening" : ON_HOME_AND_ABOUT.includes(kind) ? 'on Home and About' : 'on About';
  }

  absence(kind: string, part: DesignPart): string | null { return partAbsence(kind, part); }

  /** What a design does to this kind on the site: without one the page draws it its own way; with one, as designed. */
  designHelp(kind: string): string {
    return kind === 'About'
      ? 'How the bio at the top of About looks and moves. Without a style or motion it is drawn as the site draws it.'
      : 'How this band is arranged, how it moves and how it looks. With any of these set, the band is drawn as designed here; with none, the page draws it its own way.';
  }
  partChanged(r: Row, part: DesignPart): boolean { return !sameJson(r.draft[part], r.saved[part]); }

  partLine(r: Row, part: DesignPart): string {
    const d = r.draft;
    const line = part === 'layout' ? layoutSummary(d.layout) : part === 'motion' ? motionSummary(d.motion)
      : part === 'style' ? styleSummary(d.style) : cardSummary(d.card);
    const why = partAbsence(r.kind, part);
    return why ? `not used by ${r.kind}` : `${line}${this.partChanged(r, part) ? ' · unsaved' : ''}`;
  }

  designSummary(r: Row): string {
    const bits = this.parts
      .filter(p => r.draft[p] && !partAbsence(r.kind, p))
      .map(p => `${p}${this.partChanged(r, p) ? '*' : ''}`);
    const removed = this.parts.filter(p => !r.draft[p] && r.saved[p]);
    return [bits.length ? bits.join(' · ') : 'none set', removed.length ? `removing ${removed.join(', ')}` : null].filter(Boolean).join(' · ');
  }

  norm(key: string): string { return normaliseSlug(key); }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
}

function issuesOf(part: DesignPart, spec: unknown): string[] {
  switch (part) {
    case 'layout': return layoutIssues(spec as LayoutSpec | null);
    case 'motion': return motionIssues(spec as MotionSpec | null);
    case 'style': return styleIssues(spec as StyleSpec | null);
    default: return cardIssues(spec as CardSpec | null);
  }
}

function toRow(s: Pick<Section, 'kind' | 'key' | 'order' | 'isVisible'> & Partial<Section>, savedKey: string | null = s.key): Row {
  const saved: Design = { layout: s.layout ?? null, motion: s.motion ?? null, style: s.style ?? null, card: s.card ?? null };
  return {
    uid: nextUid++,
    kind: s.kind,
    key: s.key,
    savedKey,
    keyEdited: false,
    keyOpen: false,
    isVisible: s.isVisible,
    title: s.title ?? '',
    facets: [...(s.filter?.facets ?? [])],
    disciplineIds: [...(s.filter?.disciplineIds ?? [])],
    tagIds: [...(s.filter?.tagIds ?? [])],
    lens: { visibleTo: [...(s.lens?.visibleTo ?? [])], emphasis: s.lens?.emphasis ?? null },
    faces: [...(s.faces ?? [])],
    saved,
    draft: { ...saved },
    error: null
  };
}
