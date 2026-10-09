import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi, CvLensSettings, CvSectionSetting } from '../admin-api';
import { AdminSession } from '../admin-session';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { allWork, problemText } from '../site/site-api';

import { SectionTabs } from '../shared/section-tabs';
type Lens = 'Recruiter' | 'Engineer' | 'Client';

const LENSES: readonly { lens: Lens; name: string; who: string }[] = [
  { lens: 'Recruiter', name: 'For a recruiter', who: 'one page: results, stack, dates' },
  { lens: 'Engineer', name: 'For an engineer', who: 'depth: repositories and decisions' },
  { lens: 'Client', name: 'For a client', who: 'outcomes: media and design first' }
];

/** The parts a CV is made of, in the order the server prints them until the owner says otherwise. */
const PART_NAMES: Record<string, string> = {
  Summary: 'Summary', Experience: 'Experience', Projects: 'Selected work', Education: 'Education',
  Certificates: 'Certificates', Skills: 'Skills', Languages: 'Languages', Awards: 'Awards'
};

interface Draft {
  headline: string;
  sections: CvSectionSetting[];
  projects: string[];
  attachPdfToFirstAnswer: boolean;
}

/**
 * How each CV is shaped, one lens at a time. The site decides what the CV says from the same
 * records the pages read; this decides what it shows: a headline written for this reader, the
 * parts and their order, the pieces to put forward (picked from the owner's own work, never
 * typed), and whether the PDF rides along with the first answer to a request. Nothing here can
 * put a word on the CV that is not on the site.
 *
 * Every lens is answered by the server, shaped or default, so no tab is ever empty; a lens the
 * owner never touched prints everything in the record's own order. Each lens saves on its own.
 */
@Component({
  selector: 'folio-admin-cv-settings',
  imports: [SectionTabs, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">The CV, per reader</h1>
          <p class="screen__lead">One record, three readers. Each lens has its own headline, its own order of parts and the pieces it puts first. Nothing here invents a line the site does not have.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (!loaded()) {
        <p class="empty">Reading the CV settings…</p>
      } @else {
        <nav class="tabs" aria-label="Who the CV is for">
          @for (l of lenses; track l.lens) {
            <button type="button" class="tab" [class.tab--on]="lens() === l.lens" [attr.aria-pressed]="lens() === l.lens" (click)="lens.set(l.lens)">
              {{ l.name }}@if (dirtyLenses().includes(l.lens)) { <span class="tab__dot" aria-label="unsaved"></span> }
            </button>
          }
        </nav>
        @let d = draft();
        <p class="note">{{ who() }}. <a [routerLink]="['/cv']" [queryParams]="{ lens: lens() }" target="_blank" rel="noopener">See this CV on the site</a></p>

        <section class="panel">
          <h2 class="panel__title">Headline <em class="note">for this reader; empty keeps the profile's own</em></h2>
          <input class="input" [value]="d.headline" (input)="patch({ headline: asInput($event).value })" maxlength="120" placeholder="e.g. Backend engineer who ships films" />
          <label class="check" style="margin-block-start: var(--folio-space-2)">
            <input type="checkbox" [checked]="d.attachPdfToFirstAnswer" (change)="patch({ attachPdfToFirstAnswer: asInput($event).checked })" />
            Attach the PDF to the first answer when someone requests this CV
          </label>
        </section>

        <section class="panel" aria-labelledby="cv-parts">
          <h2 class="panel__title" id="cv-parts">The parts, in print order <em class="note">switch one off to leave it out</em></h2>
          <ol class="list">
            @for (s of d.sections; track s.section; let i = $index, first = $first, last = $last) {
              <li class="item">
                <span class="item__pos">{{ i + 1 }}</span>
                <label class="check item__text"><input type="checkbox" [checked]="s.visible" (change)="toggleSection(i, asInput($event).checked)" /> {{ partName(s.section) }}</label>
                <span class="actions">
                  <button class="button button--quiet" type="button" (click)="moveSection(i, -1)" [disabled]="first" [attr.aria-label]="'Move ' + partName(s.section) + ' up'">Up</button>
                  <button class="button button--quiet" type="button" (click)="moveSection(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + partName(s.section) + ' down'">Down</button>
                </span>
              </li>
            }
          </ol>
        </section>

        <section class="panel" aria-labelledby="cv-pieces">
          <h2 class="panel__title" id="cv-pieces">Pieces put forward <em class="note">{{ d.projects.length }} of at most {{ max }}; none means the lens makes its own cut</em></h2>
          @if (d.projects.length) {
            <ol class="list">
              @for (id of d.projects; track id; let i = $index, first = $first, last = $last) {
                <li class="item">
                  <span class="item__pos">{{ i + 1 }}</span>
                  @if (byId().get(id); as w) {
                    <span class="item__thumb">@if (thumb(w); as src) { <img [src]="src" alt="" loading="lazy" /> }</span>
                    <span class="item__text">
                      <a [routerLink]="['/admin/work', w.id]">{{ w.title }}</a>
                      <small class="note"><span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span>@if (w.state !== 'Published') { not on the CV until published }</small>
                    </span>
                  } @else {
                    <span class="item__thumb"></span>
                    <span class="item__text note note--bad">A piece that is no longer in the work list</span>
                  }
                  <span class="actions">
                    <button class="button button--quiet" type="button" (click)="moveProject(i, -1)" [disabled]="first">Up</button>
                    <button class="button button--quiet" type="button" (click)="moveProject(i, 1)" [disabled]="last">Down</button>
                    <button class="button button--quiet" type="button" (click)="dropProject(id)">Remove</button>
                  </span>
                </li>
              }
            </ol>
          } @else {
            <p class="empty">No pick: the lens chooses - a recruiter gets four across every practice, the others get everything.</p>
          }
          @if (rest().length) {
            <h3 class="sub">The rest of the work <em class="note">{{ count(rest().length, 'piece') }}</em></h3>
            <ul class="list">
              @for (w of rest(); track w.id) {
                <li class="item item--pick">
                  <span class="item__thumb">@if (thumb(w); as src) { <img [src]="src" alt="" loading="lazy" /> }</span>
                  <span class="item__text"><a [routerLink]="['/admin/work', w.id]">{{ w.title }}</a>
                    <small class="note"><span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span></small></span>
                  <span class="actions"><button class="button button--quiet" type="button" (click)="pickProject(w.id)" [disabled]="full()">Put forward</button></span>
                </li>
              }
            </ul>
          }
        </section>

        <div class="actions actions--bar">
          <button class="button" type="button" (click)="save()" [disabled]="busy() || !dirty()">Save for {{ lensName() }}</button>
          @if (dirty()) { <button class="button button--quiet" type="button" (click)="discard()" [disabled]="busy()">Discard changes</button> }
          @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        </div>
      }
    </div>
  `,
  styles: `
    .tabs { display: flex; flex-wrap: wrap; gap: var(--folio-space-1); margin-block-end: var(--folio-space-3); }
    .tab { position: relative; padding: 8px 14px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-control); background: var(--folio-surface); color: var(--folio-text); cursor: pointer; font: inherit; }
    .tab--on { border-color: var(--folio-text); font-weight: 500; }
    .tab__dot { display: inline-block; inline-size: 8px; block-size: 8px; margin-inline-start: 8px; border-radius: 50%; background: var(--folio-accent); vertical-align: middle; }
    .list { list-style: none; margin: 0; padding: 0; display: grid; }
    .item { display: grid; grid-template-columns: auto minmax(0, 1fr); gap: var(--folio-space-2) var(--folio-space-3); align-items: center; padding-block: var(--folio-space-2); border-block-end: 1px solid var(--folio-border); }
    .item > .actions { grid-column: 1 / -1; justify-content: flex-end; }
    .item--pick { grid-template-columns: 64px minmax(0, 1fr); }
    @media (min-width: 720px) {
      .item { grid-template-columns: auto minmax(0, 1fr) auto; }
      .item > .actions { grid-column: auto; }
      ol.list .item:has(.item__thumb) { grid-template-columns: auto 64px minmax(0, 1fr) auto; }
      .item--pick { grid-template-columns: 64px minmax(0, 1fr) auto; }
    }
    .item__pos { font-variant-numeric: tabular-nums; color: var(--folio-text-muted); inline-size: 1.5ch; }
    .item__thumb { inline-size: 64px; aspect-ratio: 4 / 3; border-radius: var(--folio-radius-1); background: var(--folio-bg); overflow: hidden; }
    .item__thumb img { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .item__text { display: grid; gap: 2px; min-inline-size: 0; }
    .item__text small { display: flex; gap: var(--folio-space-2); align-items: center; flex-wrap: wrap; }
    .sub { margin: var(--folio-space-4) 0 var(--folio-space-2); font-size: var(--folio-step-0); }
    .sub em, .panel__title em { font-style: normal; font-weight: 400; }
    .actions--bar { position: sticky; inset-block-end: 0; padding-block: var(--folio-space-2); background: var(--folio-bg); }
  `
})
export class CvSettingsScreen {
  private readonly api = inject(AdminApi);
  private readonly session = inject(AdminSession);

  readonly lenses = LENSES;
  readonly max = 8;
  readonly count = count;

  readonly lens = signal<Lens>('Recruiter');
  readonly work = signal<WorkItemSummary[]>([]);
  readonly saved = signal<Record<string, Draft> | null>(null);
  readonly drafts = signal<Record<string, Draft>>({});
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly loaded = computed(() => this.saved() !== null);
  readonly draft = computed(() => this.drafts()[this.lens()]);
  readonly lensName = computed(() => LENSES.find(l => l.lens === this.lens())!.name.replace('For ', ''));
  readonly who = computed(() => LENSES.find(l => l.lens === this.lens())!.who);
  readonly byId = computed(() => new Map(this.work().map(w => [w.id, w])));
  readonly rest = computed(() => this.work().filter(w => !this.draft()?.projects.includes(w.id)));
  readonly full = computed(() => (this.draft()?.projects.length ?? 0) >= this.max);
  readonly dirtyLenses = computed(() => {
    const saved = this.saved();
    if (!saved) return [];
    return LENSES.map(l => l.lens).filter(l => JSON.stringify(this.drafts()[l]) !== JSON.stringify(saved[l]));
  });
  readonly dirty = computed(() => this.dirtyLenses().includes(this.lens()));

  private readonly guard = unsavedGuard(() => this.dirtyLenses().length > 0, () => `the CV for ${this.dirtyLenses().join(', ')}`);
  askLeave() { return this.guard.ask(); }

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
      const [settings, work] = await Promise.all([firstValueFrom(this.api.cvSettings(id)), allWork(this.api, id)]);
      const byLens: Record<string, Draft> = {};
      for (const l of settings.lenses) {
        byLens[l.lens] = { headline: l.headline ?? '', sections: l.sections.map(s => ({ ...s })), projects: [...l.projects], attachPdfToFirstAnswer: l.attachPdfToFirstAnswer };
      }
      this.work.set(work);
      this.saved.set(byLens);
      this.drafts.set(structuredClone(byLens));
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  partName(section: string): string { return PART_NAMES[section] ?? section; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  thumb(w: WorkItemSummary): string | null { return w.coverImage ? this.api.mediaUrl(w.coverImage.storageKey) : null; }

  patch(change: Partial<Draft>): void {
    this.drafts.update(all => ({ ...all, [this.lens()]: { ...all[this.lens()], ...change } }));
    this.note.set(null);
  }

  toggleSection(i: number, visible: boolean): void {
    this.patch({ sections: this.draft().sections.map((s, j) => (j === i ? { ...s, visible } : s)) });
  }

  moveSection(i: number, by: -1 | 1): void {
    const next = [...this.draft().sections];
    const j = i + by;
    if (j < 0 || j >= next.length) return;
    [next[i], next[j]] = [next[j], next[i]];
    this.patch({ sections: next });
  }

  pickProject(id: string): void {
    if (this.full() || this.draft().projects.includes(id)) return;
    this.patch({ projects: [...this.draft().projects, id] });
  }

  dropProject(id: string): void { this.patch({ projects: this.draft().projects.filter(x => x !== id) }); }

  moveProject(i: number, by: -1 | 1): void {
    const next = [...this.draft().projects];
    const j = i + by;
    if (j < 0 || j >= next.length) return;
    [next[i], next[j]] = [next[j], next[i]];
    this.patch({ projects: next });
  }

  discard(): void {
    const saved = this.saved();
    if (!saved) return;
    this.drafts.update(all => ({ ...all, [this.lens()]: structuredClone(saved[this.lens()]) }));
    this.note.set(null);
  }

  async save(): Promise<void> {
    const id = this.portfolioId();
    const lens = this.lens();
    const d = this.draft();
    if (!id || !d) return;
    this.busy.set(true);
    this.note.set(null);
    try {
      const body: CvLensSettings = {
        headline: d.headline.trim() || null,
        sections: d.sections,
        projects: d.projects,
        attachPdfToFirstAnswer: d.attachPdfToFirstAnswer
      };
      await firstValueFrom(this.api.updateCvSettings(id, lens, body));
      this.saved.update(s => ({ ...(s ?? {}), [lens]: structuredClone({ ...d, headline: d.headline.trim() }) }));
      this.drafts.update(all => ({ ...all, [lens]: { ...d, headline: d.headline.trim() } }));
      this.note.set({ text: `Saved the CV for ${this.lensName()}.`, bad: false });
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }
}
