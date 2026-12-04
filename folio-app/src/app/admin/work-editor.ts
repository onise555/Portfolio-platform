import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, WritableSignal, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map, startWith } from 'rxjs';
import { Icon } from 'design';
import { API_ORIGIN } from '../core/api/api-origin';
import { ApiProblem, Block, WorkItem } from '../core/api/models';
import { AdminConfirm } from './shared/confirm';
import { AdminCrumb } from './shared/crumb';
import { AdminNav } from './shared/nav';
import { AdminApi, Discipline, MediaAsset } from './admin-api';
import { AdminSession } from './admin-session';
import { WorkAwards } from './history/awards-screen';
import { BlockEditor } from './shared/content/block-editor';
import { languageName } from './shared/enums';
import { MediaPicker } from './shared/media-picker';
import { count } from './shared/plural';
import { unsavedGuard } from './shared/unsaved';
import { normaliseSlug } from './site/site-api';
import { FacetsEditor } from './work/facets/facets-editor';
import { WorkAddressPanel } from './work/work-address-panel';
import { WorkApi } from './work/work-api';
import { WorkHistoryPanel } from './work/work-history-panel';
import { WorkLayoutPanel } from './work/work-layout-panel';
import { WorkPin } from './work/work-pin';
import { WorkSchedulePanel } from './work/work-schedule-panel';
import { WorkTagsPanel } from './work/work-tags-panel';

type Phase = 'new' | 'loading' | 'ready' | 'failed';
type EditorTab = 'content' | 'facets' | 'layout' | 'seo' | 'awards' | 'translations' | 'history';
type Note = { text: string; bad: boolean };

/**
 * One piece of work, edited. The panels are saved separately because the API keeps them
 * separately: the basics (title, summary, when, practices), the cover, the content (the blocks,
 * in order), what kind of work it is, its tags, its layout, its address and search text, its
 * awards. A new piece is created from its basics first; everything else needs an id.
 *
 * Every panel's unsaved work survives every other panel's save: a save re-reads the piece, and
 * the re-read replaces only what was just saved - the basics after a basics save, the blocks
 * after a content save - and leaves alone what is still being edited. Leaving the piece, or
 * closing the tab, with anything unsent in any panel asks first.
 *
 * The basics save is a conditional write: the read's ETag goes back as If-Match, and a save that
 * lost a race is told to read again instead of overwriting. The content is saved as cheaply as
 * the change allows - one block appended, stored blocks removed, or the whole list re-sent.
 *
 * Around the piece: publishing now or later, pinning it to the front page, a private preview
 * while it is a draft, its earlier revisions and the way back, and moving it to the bin.
 */
@Component({
  selector: 'folio-admin-work-editor',
  imports: [ReactiveFormsModule, RouterLink, Icon, MediaPicker, BlockEditor, FacetsEditor, WorkTagsPanel, WorkSchedulePanel, WorkLayoutPanel,
    WorkAddressPanel, WorkPin, WorkAwards, WorkHistoryPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      @if (item(); as w) {
        <!-- The editor's bar (the sheet, section 16): the piece, where it stands, the three things done most. -->
        <header class="ed__bar">
          <div class="ed__who">
            <h1 class="ed__title">{{ w.title }}</h1>
            <span [class]="'state ' + stateClass(w)">{{ stateLabel(w) }}</span>
            @if (savedAt(); as at) { <span class="meta ed__saved">Saved {{ ago(at) }}</span> }
            @else if (unsavedCount()) { <span class="meta ed__saved ed__saved--due">{{ unsavedCount() }} unsaved</span> }
          </div>
          <div class="ed__acts">
            @if (session.helping()) {
              <!-- docs/ROLES.md: someone who helps saves drafts and hands them over; the owner publishes. -->
              @if (w.state === 'Published') { <a class="button button--quiet" [href]="'/work/' + w.slug" target="_blank" rel="noopener">View <folio-icon name="external" /></a> }
              @if (!locked()) {
                <button class="button button--quiet" type="button" (click)="preview()" [disabled]="busy()">Preview</button>
                <button class="button button--quiet" type="button" (click)="saveAll()" [disabled]="busy() || (!basicsDirty() && !blocksDirty())">Save</button>
                @if (w.readyAt) {
                  <button class="button" type="button" (click)="handOver(false)" [disabled]="busy()"><folio-icon name="check" />With the owner - take back</button>
                } @else {
                  <button class="button" type="button" (click)="handOver(true)" [disabled]="busy()">Mark ready for the owner</button>
                }
              }
            } @else if (w.state === 'Published') {
              <a class="button button--quiet" [href]="'/work/' + w.slug" target="_blank" rel="noopener">View <folio-icon name="external" /></a>
              <button class="button" type="button" (click)="saveAll()" [disabled]="busy() || (!basicsDirty() && !blocksDirty())">Save</button>
            } @else {
              <button class="button button--quiet" type="button" (click)="preview()" [disabled]="busy()">Preview</button>
              <button class="button button--quiet" type="button" (click)="saveAll()" [disabled]="busy() || (!basicsDirty() && !blocksDirty())">Save</button>
              <button class="button" type="button" (click)="publish()" [disabled]="busy()">{{ w.state === 'Archived' ? 'Publish again' : 'Publish' }}</button>
            }
          </div>
        </header>
        <nav class="tabs ed__tabs" aria-label="Parts of the piece">
          @for (t of tabs(); track t.key) {
            <button type="button" class="tabs__tab" [class.on]="tab() === t.key" [attr.aria-current]="tab() === t.key ? 'page' : null" (click)="show(t.key)">
              {{ t.label }}@if (t.badge) { <small>{{ t.badge }}</small> }@if (t.dirty) { <i class="ed__dot" aria-label="unsaved"></i> }
            </button>
          }
        </nav>
      } @else {
        <header class="screen__head">
          <div>
            <h1 class="screen__title">{{ heading() }}</h1>
            <p class="screen__lead">Its title, a line about it and when it was made. The cover, the content and the rest come next.</p>
          </div>
        </header>
      }

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      @if (stale()) {
        <div class="actions"><button class="button button--quiet" type="button" (click)="reread()" [disabled]="busy()">Read it again</button><span class="note">Somebody saved this piece after you opened it. Your edit is still in the form; read again, then save it once more.</span></div>
      }

      @if (locked()) {
        <p class="note" role="status">Only the owner changes a piece that is published, scheduled or archived. You can read it here, or duplicate it from the Work list as a new draft.</p>
      }

      @switch (phase()) {
        @case ('loading') { <p class="empty" role="status">Reading the piece…</p> }
        @case ('failed') {
          <div class="actions" role="alert">
            <p class="note note--bad">{{ loadProblem() }}</p>
            <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
          </div>
        }
        @default {
          <!-- Read only for someone who helps when the piece is not a draft: nothing in it can be pressed or typed into. -->
          <div class="ed" [class.ed--new]="!item()" [attr.inert]="locked() ? '' : null">
            <div class="ed__main">
              <!-- Every part stays on the page, hidden when its tab is not open, so its unsaved work survives a change of tab. -->
              <div class="ed__part" [hidden]="!!item() && tab() !== 'content'">
                <form class="panel" [formGroup]="basics" (ngSubmit)="saveBasics()" novalidate>
                  <div class="panel__h"><h2 class="panel__title">The piece</h2><span class="panel__aside">The card and the index row</span></div>
                  <label class="field">
                    <span class="field__label">Title</span>
                    <input class="input" formControlName="title" required (input)="followTitle()" />
                  </label>
                  <label class="field">
                    <span class="field__label">Summary <em>one or two sentences</em></span>
                    <textarea class="input input--area" formControlName="summary" rows="3" required></textarea>
                  </label>
                  <div class="row" [class.row--3]="!item()" [class.row--2]="!!item()">
                    @if (!item()) {
                      <label class="field">
                        <span class="field__label">Address <em>/work/{{ basics.controls.slug.value || '…' }}</em></span>
                        <input class="input input--mono" formControlName="slug" required (input)="slugTouched = true" spellcheck="false" />
                      </label>
                    }
                    <label class="field">
                      <span class="field__label">Started</span>
                      <input class="input" type="date" formControlName="start" required />
                    </label>
                    <label class="field">
                      <span class="field__label">Finished <em>empty means ongoing</em></span>
                      <input class="input" type="date" formControlName="end" />
                    </label>
                  </div>
                  @if (disciplines().length) {
                    <fieldset class="field picks">
                      <legend class="field__label">Practices <em>which faces of the portfolio show it</em></legend>
                      <div class="checks">
                        @for (d of disciplines(); track d.id) {
                          <label class="check"><input type="checkbox" [checked]="chosen().has(d.id)" (change)="toggleDiscipline(d.id)" /> {{ d.name }}</label>
                        }
                      </div>
                    </fieldset>
                  }
                  @if (basicsNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                  <div class="actions">
                    <button class="button" type="submit" [disabled]="basics.invalid || busy() || (!!item() && !basicsDirty())">{{ item() ? 'Save the piece' : 'Create the piece' }}</button>
                    @if (item() && basicsDirty()) { <span class="note">Unsaved changes.</span> }
                  </div>
                </form>

                @if (item(); as w) {
                  <section class="panel">
                    <div class="panel__h"><h2 class="panel__title">Cover</h2><span class="panel__aside">Picked from the library</span></div>
                    @if (cover(); as c) {
                      <img class="cover" [src]="c.url" [alt]="c.altText" />
                    } @else {
                      <p class="note">No cover yet. A piece cannot be published without one.</p>
                    }
                    <folio-media-picker [value]="w.coverImageId ?? null" label="Cover" (picked)="useCover($event)" />
                    @if (coverNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                  </section>

                  <section class="panel">
                    <div class="panel__h"><h2 class="panel__title">Content</h2><span class="panel__aside">In the order it reads</span></div>
                    <folio-block-editor [(blocks)]="blocks" [stored]="w.blocks" [disabled]="busy()" emptyText="No content yet. A piece cannot be published without at least one block." />
                    @if (contentNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                    <div class="actions">
                      <button class="button" type="button" (click)="saveBlocks()" [disabled]="busy() || !blocksDirty()">Save the content</button>
                      @if (blocksDirty()) {
                        <span class="note">Unsaved changes to the content.</span>
                        <button class="button button--quiet" type="button" (click)="undoBlocks()" [disabled]="busy()">Undo</button>
                      }
                    </div>
                  </section>

                  <folio-work-tags [item]="w" (saved)="refresh()" />
                }
              </div>

              @if (item(); as w) {
                <div class="ed__part" [hidden]="tab() !== 'facets'"><folio-facets-editor [item]="w" (saved)="refresh()" /></div>
                <div class="ed__part" [hidden]="tab() !== 'layout'"><folio-work-layout [item]="w" (saved)="refresh()" /></div>
                <div class="ed__part" [hidden]="tab() !== 'seo'"><folio-work-address [item]="w" (saved)="refresh()" /></div>
                <div class="ed__part" [hidden]="tab() !== 'awards'">
                  <section class="panel">
                    <div class="panel__h"><h2 class="panel__title">Awards</h2><span class="panel__aside">Newest first on its page</span></div>
                    <p class="note">Prizes this piece was given. They show on its page, newest first.</p>
                    <folio-work-awards [workItemId]="w.id" />
                  </section>
                </div>
                <div class="ed__part" [hidden]="tab() !== 'translations'">
                  <section class="panel">
                    <div class="panel__h"><h2 class="panel__title">Translations</h2></div>
                    @if (translated().length) {
                      <p class="note">Its title and summary are translated into {{ translated().join(', ') }}.</p>
                    } @else {
                      <p class="note">Not translated. Where a translation is missing, visitors read it in {{ language(w.primaryLanguage) }}.</p>
                    }
                    <p class="note">A translation covers the title, the summary and the content blocks; what is left untranslated is shown in the original.</p>
                    <div class="actions"><a class="button button--quiet" routerLink="/admin/translations" [queryParams]="{ work: w.id }">Translate this piece</a></div>
                  </section>
                </div>
                <div class="ed__part" [hidden]="tab() !== 'history'">
                  <folio-work-history [workItemId]="w.id" [beforeRestore]="beforeRestore" (restored)="afterRestore()" />
                </div>
              }
            </div>

            @if (item(); as w) {
              <aside class="ed__rail" aria-label="About this piece">
                @if (session.helping()) {
                <section class="rail__box">
                  <div class="rail__h"><h2>Hand-over</h2><span [class]="'state ' + stateClass(w)">{{ stateLabel(w) }}</span></div>
                  @if (w.readyAt) {
                    <p class="rail__p">With the owner since {{ since(w.readyAt) }}, ready to publish.</p>
                  } @else {
                    <p class="rail__p">When it reads well, mark it ready: the owner sees it in their Overview and publishes it.</p>
                  }
                </section>
                } @else {
                <section class="rail__box">
                  <div class="rail__h"><h2>Publish</h2><span [class]="'state ' + stateClass(w)">{{ w.state === 'Published' ? 'Live' : stateLabel(w) }}</span></div>
                  @if (w.state === 'Published') {
                    <p class="rail__p">{{ publishedLine(w) }}</p>
                    <button class="button button--quiet button--small" type="button" (click)="unpublish()" [disabled]="busy()">Take down</button>
                    <button class="button button--quiet button--small" type="button" (click)="archive()" [disabled]="busy()">Archive</button>
                    <p class="rail__hint">Take down makes it a draft again; Archive files it away as finished. Both take it off the site.</p>
                  } @else if (w.state === 'Archived') {
                    <p class="rail__p">Finished and off the site, kept as it is.</p>
                  } @else {
                    @if (w.readyAt) {
                      <!-- docs/ROLES.md: a draft someone handed over - publish it, or send it back for more work. -->
                      <p class="rail__p">Handed over as ready, {{ since(w.readyAt) }}.</p>
                      <button class="button button--quiet button--small" type="button" (click)="handOver(false)" [disabled]="busy()">Send it back</button>
                    }
                    <p class="rail__p">{{ needsLine(w) }}</p>
                    @if (!w.facets.length) { <button class="link" type="button" (click)="show('facets')">Choose what kind of work it is</button> }
                    <folio-work-schedule [item]="w" (saved)="refresh()" />
                  }
                </section>

                <section class="rail__box">
                  <div class="rail__h"><h2>Front page</h2></div>
                  <folio-work-pin [workItemId]="w.id" [detail]="true" />
                </section>
                }

                <section class="rail__box">
                  <div class="rail__h"><h2>Address</h2></div>
                  <div class="rail__addr">
                    <code>/work/{{ w.slug }}</code>
                    <button class="ibtn ibtn--small" type="button" (click)="copyAddress(w.slug)" [attr.aria-label]="copied() ? 'Copied' : 'Copy the address'"><folio-icon [name]="copied() ? 'check' : 'copy'" /></button>
                  </div>
                  <button class="link" type="button" (click)="show('seo')">Change it, and the search text</button>
                </section>

                <section class="rail__box">
                  <div class="rail__h"><h2>Preview & copies</h2></div>
                  @if (w.state !== 'Published') {
                    <button class="button button--quiet button--small" type="button" (click)="preview()" [disabled]="busy()">Preview link · one day</button>
                  }
                  <button class="button button--quiet button--small" type="button" (click)="duplicate()" [disabled]="busy()">Duplicate</button>
                  <button class="button button--danger button--small" type="button" (click)="toBin()" [disabled]="busy()"><folio-icon name="trash" />Move to the bin</button>
                </section>
              </aside>
            }
          </div>
        }
      }
    </div>
  `,
  styles: `
    /* The bar: under the top bar, it stays while the piece scrolls. */
    .ed__bar {
      position: sticky; inset-block-start: 56px; z-index: 20;
      display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 12px 16px;
      margin-block: -8px -12px; padding-block: 8px 12px;
      background: color-mix(in oklab, var(--folio-bg) 92%, transparent); backdrop-filter: blur(12px); -webkit-backdrop-filter: blur(12px);
    }
    .ed__who { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; min-inline-size: 0; }
    .ed__title { margin: 0; font-size: 22px; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .ed__saved--due { color: var(--admin-warn); }
    .ed__acts { display: flex; flex-wrap: wrap; gap: 8px; }
    .ed__tabs { display: flex; flex-wrap: wrap; gap: 2px; border-block-end: 1px solid var(--folio-border); }
    .ed__tabs .tabs__tab {
      position: relative; display: inline-flex; align-items: center; gap: 6px; block-size: 40px; padding: 0 12px;
      border: 0; background: none; font: inherit; color: var(--folio-text-muted); font-size: 14px; font-weight: 500; cursor: pointer; white-space: nowrap;
    }
    .ed__tabs .tabs__tab:first-child { padding-inline-start: 8px; }
    .ed__tabs .tabs__tab small { font-family: var(--folio-font-mono); font-size: 11px; color: var(--folio-text-faint); }
    .ed__tabs .tabs__tab:hover, .ed__tabs .tabs__tab.on { color: var(--folio-text-title); }
    .ed__tabs .tabs__tab.on::after { content: ""; position: absolute; inset-inline: 10px; inset-block-end: -1px; block-size: 2px; border-radius: 2px; background: var(--folio-text-title); }
    .ed__tabs .tabs__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; border-radius: 6px; }
    .ed__dot { inline-size: 6px; block-size: 6px; border-radius: 50%; background: var(--admin-warn); }

    /* The piece beside its rail: 1fr + 300 when the screen has the room, one column under it. */
    .ed { display: grid; grid-template-columns: minmax(0, 1fr); gap: 16px; align-items: start; }
    @container admin-screen (min-width: 900px) { .ed:not(.ed--new) { grid-template-columns: minmax(0, 1fr) 300px; } }
    .ed__main, .ed__part { display: grid; gap: 16px; min-inline-size: 0; }
    .ed__part[hidden] { display: none; }
    .panel__h { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 4px 12px; }
    .panel__aside { font-size: 13px; color: var(--folio-text-muted); }

    .ed__rail { display: grid; gap: 12px; min-inline-size: 0; }
    @container admin-screen (min-width: 900px) { .ed__rail { position: sticky; inset-block-start: 128px; } }
    .rail__box { display: grid; gap: 10px; padding: 16px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface); }
    .rail__box .button { inline-size: 100%; justify-content: center; }
    .rail__h { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
    .rail__h h2 { margin: 0; font-size: 14.5px; font-weight: 600; color: var(--folio-text-title); }
    .rail__p { margin: 0; font-size: 14px; line-height: 1.5; color: var(--folio-text-muted); }
    .rail__hint { margin: 0; font-size: 12.5px; line-height: 1.45; color: var(--folio-text-faint); }
    .rail__addr { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 6px 6px 6px 12px; border-radius: 10px; background: var(--folio-ground); }
    .rail__addr code { font-family: var(--folio-font-mono); font-size: 13px; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .link { position: relative; justify-self: start; padding: 0; border: 0; background: none; font: inherit; font-size: 13.5px; font-weight: 600; color: var(--folio-accent); cursor: pointer; }
    .link::after { content: ""; position: absolute; inset: var(--folio-hit-block) var(--folio-hit-inline); }
    .link:hover { color: var(--folio-text-title); }
    .link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: 4px; }

    .cover { inline-size: min(100%, 32rem); border-radius: 10px; border: 1px solid var(--folio-border); }
    .picks { border: 0; padding: 0; margin: 0; min-inline-size: 0; }
    .picks legend { padding: 0; margin-block-end: var(--folio-space-1); }
    @container admin-screen (max-width: 600px) {
      .ed__bar { inset-block-start: 56px; }
      .ed__acts { inline-size: 100%; }
      .ed__acts > * { flex: 1 1 0; }
    }
  `
})
export class WorkEditor {
  private readonly api = inject(AdminApi);
  private readonly work = inject(WorkApi);
  readonly session = inject(AdminSession);

  /** Someone who helps, on a piece that is not a draft: theirs to read, the owner's to change (docs/ROLES.md). */
  readonly locked = computed(() => {
    const w = this.item();
    return this.session.helping() && !!w && (w.state !== 'Draft' || !!w.scheduledPublishAt);
  });
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });

  readonly phase = signal<Phase>('loading');
  readonly loadProblem = signal<string | null>(null);
  readonly item = signal<WorkItem | null>(null);
  /** The version the last read answered; the basics save sends it back as If-Match. */
  private etag: string | null = null;
  readonly blocks = signal<Block[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly chosen = signal(new Set<string>());
  readonly busy = signal(false);
  /** The note for the whole piece: publishing, the bin, the preview. */
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly basicsNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly coverNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly contentNote = signal<{ text: string; bad: boolean } | null>(null);
  /** The basics save lost a race: somebody saved the piece after it was read here. */
  readonly stale = signal(false);
  /** When this session last saved a part of the piece: the bar's "Saved 2 min ago". */
  readonly savedAt = signal<number | null>(null);
  readonly copied = signal(false);
  private readonly now = signal(Date.now());
  /** The thirty days' most read pages, for the rail's "318 views in 30 days". */
  private readonly topPages = signal<{ key: string; count: number }[]>([]);
  private readonly confirm = inject(AdminConfirm);
  private readonly crumb = inject(AdminCrumb);
  private readonly nav = inject(AdminNav);
  private readonly http = inject(HttpClient);
  private readonly base = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1`;

  /** The open part of the piece, kept in the address (?tab=facets) so a link can open it. */
  readonly tab = signal<EditorTab>((this.route.snapshot.queryParamMap.get('tab') as EditorTab) || 'content');
  readonly tabs = computed(() => {
    const w = this.item();
    const langs = (w?.translations ?? []).map(l => l.toUpperCase()).join(' ');
    return [
      { key: 'content' as const, label: 'Content', badge: w ? String(w.blocks.length) : '', dirty: this.basicsDirty() || this.blocksDirty() || !!this.tags()?.changed() },
      { key: 'facets' as const, label: 'Facets', badge: w?.facets.length ? String(w.facets.length) : '', dirty: !!this.facets()?.hasUnsaved() },
      { key: 'layout' as const, label: 'Layout', badge: '', dirty: false },
      { key: 'seo' as const, label: 'SEO & address', badge: '', dirty: !!this.address()?.dirty() },
      { key: 'awards' as const, label: 'Awards', badge: w?.awards.length ? String(w.awards.length) : '', dirty: !!this.awards()?.dirty() },
      { key: 'translations' as const, label: 'Translations', badge: langs, dirty: false },
      { key: 'history' as const, label: 'History', badge: '', dirty: false }
    ];
  });
  readonly unsavedCount = computed(() => this.unsavedParts().length);
  /** The owner typed an address of their own; the title stops writing it. */
  slugTouched = false;

  readonly basics = this.fb.group({
    title: ['', Validators.required],
    summary: ['', Validators.required],
    slug: ['', [Validators.required, Validators.pattern(/^[a-z0-9-]{3,80}$/)]],
    start: ['', Validators.required],
    end: ['']
  });
  private readonly basicsValue = toSignal(this.basics.valueChanges.pipe(startWith(null), map(() => this.basics.getRawValue())), { requireSync: true });

  private readonly facets = viewChild(FacetsEditor);
  private readonly tags = viewChild(WorkTagsPanel);
  private readonly address = viewChild(WorkAddressPanel);
  private readonly awards = viewChild(WorkAwards);

  readonly heading = computed(() => {
    switch (this.phase()) {
      case 'new': return 'New piece';
      case 'loading': return 'Piece';
      case 'failed': return 'Piece';
      default: return this.item()?.title || 'Piece';
    }
  });

  readonly cover = computed(() => {
    const w = this.item();
    if (!w?.coverImageId) return null;
    const m = w.media.find(x => x.id === w.coverImageId);
    return m ? { url: this.api.mediaUrl(m.url), altText: m.altText ?? '' } : null;
  });

  readonly translated = computed(() => (this.item()?.translations ?? []).map(languageName));

  /** Whether the list on screen differs from the one stored. */
  readonly blocksDirty = computed(() => this.item() !== null && JSON.stringify(this.blocks()) !== JSON.stringify(this.item()?.blocks ?? []));

  /** Whether the basics or the practices differ from what was read. Undoing an edit by hand clears it. */
  readonly basicsDirty = computed(() => {
    const w = this.item();
    if (!w) return false;
    const v = this.basicsValue();
    const practices = [...this.chosen()].sort().join() !== [...w.disciplineIds].sort().join();
    return practices || v.title !== w.title || v.summary !== w.summary || v.start !== w.start.slice(0, 10) || v.end !== (w.end?.slice(0, 10) ?? '');
  });

  stateLabel(w: WorkItem): string {
    if (w.state === 'Published') return 'Published';
    if (w.state === 'Archived') return 'Archived';
    if (w.scheduledPublishAt) {
      const d = new Date(w.scheduledPublishAt);
      return `Scheduled · ${d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })} ${d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })}`;
    }
    return 'Draft';
  }

  stateClass(w: WorkItem): string {
    if (w.state === 'Published') return 'state--published';
    if (w.state === 'Archived') return 'state--archived';
    return w.scheduledPublishAt ? 'state--scheduled' : 'state--draft';
  }

  /** "Published 8 October · 318 views in 30 days." - the views when the piece is among the most read pages. */
  publishedLine(w: WorkItem): string {
    const when = w.publishedAt ? ` ${new Date(w.publishedAt).toLocaleDateString('en-GB', { day: 'numeric', month: 'long' })}` : '';
    const read = this.views(w);
    return `Published${when}${read ? ' · ' + read : ''}.`;
  }

  /** "318 views in 30 days" when the piece is among the most read pages, else nothing. */
  views(w: WorkItem): string | null {
    const hit = this.topPages().find(e => e.key === `/work/${w.slug}`);
    return hit ? `${hit.count.toLocaleString('en-GB')} ${hit.count === 1 ? 'view' : 'views'} in 30 days` : null;
  }

  /** "today, 14:20" or "8 Oct, 14:20": when a hand-over happened. */
  since(iso: string): string {
    const d = new Date(iso);
    const time = d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
    return d.toDateString() === new Date(this.now()).toDateString()
      ? `today, ${time}` : `${d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })}, ${time}`;
  }

  ago(at: number): string {
    const s = Math.max(0, (this.now() - at) / 1000);
    if (s < 45) return 'just now';
    if (s < 3600) return `${Math.max(1, Math.round(s / 60))} min ago`;
    return `${Math.floor(s / 3600)} h ago`;
  }

  show(t: EditorTab): void {
    this.tab.set(t);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { tab: t === 'content' ? null : t }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  /** The bar's Save: the basics and the content, whichever hold changes; every other part keeps its own. */
  async saveAll(): Promise<void> {
    if (this.basicsDirty()) await this.saveBasics();
    if (this.blocksDirty()) await this.saveBlocks();
  }

  async copyAddress(slug: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(`${location.origin}/work/${slug}`);
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 1600);
    } catch { this.note.set({ text: `The address is ${location.origin}/work/${slug}`, bad: false }); }
  }

  /** A copy to start the next piece from; the editor opens on it. */
  async duplicate(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(this.note, async () => {
      const id = await firstValueFrom(this.work.duplicate(w.id));
      void this.nav.loadCounts(true);
      await this.router.navigate(['/admin/work', id], { state: { note: `A copy of ${w.title} is made, as a draft. Its search text, awards and translations stay with the original; change what makes it a different piece.` } });
    });
  }

  /** What would be lost by leaving now, in words. */
  private readonly unsavedParts = computed(() => {
    const parts: string[] = [];
    if (this.phase() === 'new') {
      const v = this.basicsValue();
      if (v.title.trim() || v.summary.trim()) parts.push('the new piece');
      return parts;
    }
    if (this.basicsDirty()) parts.push('the basics');
    if (this.blocksDirty()) parts.push('the content');
    if (this.facets()?.hasUnsaved()) parts.push('what kind of work it is');
    if (this.tags()?.changed()) parts.push('the tags');
    if (this.address()?.dirty()) parts.push('the address and search text');
    if (this.awards()?.dirty()) parts.push('the awards');
    return parts;
  });

  /** Set once the piece is in the bin: what was unsaved went with it, so leaving does not ask. */
  private binned = false;
  private readonly guard = unsavedGuard(() => !this.binned && this.unsavedParts().length > 0, 'your unsaved changes to this piece');
  askLeave() { return this.guard.ask(); }

  /** Asked by the revisions panel before a restore replaces what is on screen. */
  readonly beforeRestore = () => this.guard.confirmDiscard();

  constructor() {
    const clock = setInterval(() => this.now.set(Date.now()), 30_000);
    inject(DestroyRef).onDestroy(() => clearInterval(clock));
    // A piece just created from a repository arrives with what the import did.
    const arrived = this.router.getCurrentNavigation()?.extras.state?.['note'];
    if (typeof arrived === 'string') this.note.set({ text: arrived, bad: false });
    effect(() => {
      const id = this.id();
      untracked(() => {
        if (id) void this.load(id);
        else { this.phase.set('new'); this.item.set(null); this.blocks.set([]); this.chosen.set(new Set()); this.basics.reset(); }
      });
    });
    void this.loadLists();
  }

  /**
   * Reads the piece. What `keep` names is left as it is on screen when it holds unsaved edits:
   * a panel's save re-reads the piece, and that read must not throw away the basics or the
   * content somebody is still typing.
   */
  private async load(id: string, keep: { basics?: boolean; blocks?: boolean } = {}): Promise<void> {
    const first = this.item()?.id !== id;
    if (first) { this.phase.set('loading'); this.loadProblem.set(null); }
    try {
      const { value: w, etag } = await firstValueFrom(this.work.item(id));
      const keepBlocks = !first && keep.blocks && this.blocksDirty();
      const keepBasics = !first && keep.basics && this.basicsDirty();
      this.etag = etag;
      this.crumb.set(w.title);
      this.item.set(w);
      if (!keepBlocks) this.blocks.set(w.blocks.map(b => ({ ...b })));
      if (!keepBasics) {
        this.chosen.set(new Set(w.disciplineIds));
        this.basics.reset({ title: w.title, summary: w.summary, slug: w.slug, start: w.start.slice(0, 10), end: w.end?.slice(0, 10) ?? '' });
      }
      this.phase.set('ready');
    } catch (e) {
      if (first) {
        this.loadProblem.set((e as ApiProblem).code === 'work.not_found' || (e as ApiProblem).status === 404
          ? 'There is no piece at this address. It may have been deleted; look in the bin.'
          : `The piece could not be read: ${text(e)}`);
        this.phase.set('failed');
      } else {
        this.fail(this.note, e);
      }
    }
  }

  retry(): void {
    const id = this.id();
    if (id) void this.load(id);
  }

  /** A panel below saved: read the piece again and keep what is being edited elsewhere. */
  /** A part saved itself (facets, tags, layout, address, schedule): read the piece again and say when. */
  refresh(): void {
    const w = this.item();
    if (w) void this.load(w.id, { basics: true, blocks: true });
    this.savedAt.set(Date.now());
  }

  /** After a lost race: the new version, with the owner's unsaved basics left in the form. */
  async reread(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.load(w.id, { basics: true, blocks: true });
    this.stale.set(false);
    this.basicsNote.set(null);
  }

  /** A restored revision replaces the content, and the editor shows what came back. */
  afterRestore(): void {
    const w = this.item();
    if (w) void this.load(w.id, { basics: false, blocks: false });
  }

  private async loadLists(): Promise<void> {
    try { this.disciplines.set(await firstValueFrom(this.api.disciplines())); } catch { /* the checkboxes stay away */ }
    const id = this.session.portfolio()?.id;
    if (!id) return;
    try {
      const v = await firstValueFrom(this.http.get<{ topPages: { key: string; count: number }[] }>(`${this.base}/portfolios/${id}/visits/summary`, { params: new HttpParams().set('days', 30) }));
      this.topPages.set(v.topPages);
    } catch { /* the rail does not say how often it was read */ }
  }

  /** A new piece's address follows its title until the owner writes one of their own. */
  followTitle(): void {
    if (this.item() || this.slugTouched) return;
    this.basics.controls.slug.setValue(normaliseSlug(this.basics.controls.title.value).slice(0, 80));
  }

  async saveBasics(): Promise<void> {
    if (this.basics.invalid) return;
    const v = this.basics.getRawValue();
    const portfolio = this.session.portfolio();
    this.stale.set(false);
    await this.run(this.basicsNote, async () => {
      const w = this.item();
      if (w) {
        try {
          await firstValueFrom(this.work.updateBasics(w.id, { title: v.title, summary: v.summary, start: v.start, end: v.end || null }, this.etag));
        } catch (e) {
          if ((e as ApiProblem).code === 'concurrency.version_mismatch' || (e as ApiProblem).status === 412) this.stale.set(true);
          throw e;
        }
        const practices = [...this.chosen()];
        if (practices.sort().join() !== [...w.disciplineIds].sort().join()) await firstValueFrom(this.api.setDisciplines(w.id, practices));
        await this.load(w.id, { blocks: true });
        this.savedAt.set(Date.now());
        this.basicsNote.set({ text: 'Saved.', bad: false });
      } else {
        if (!portfolio) throw { title: 'There is no portfolio to add the piece to yet.' };
        const id = await firstValueFrom(this.api.createWork(portfolio.id, {
          title: v.title, summary: v.summary, slug: v.slug, start: v.start, end: v.end || null, disciplineIds: [...this.chosen()]
        }));
        this.basics.reset();
        await this.router.navigate(['/admin/work', id]);
      }
    });
  }

  /**
   * Sends the content the cheapest way the change allows: stored blocks taken out and nothing
   * else touched is one delete each; one new block at the end and nothing else touched is one
   * append; anything else re-sends the whole list, which is how the API takes a new order.
   */
  async saveBlocks(): Promise<void> {
    const w = this.item();
    if (!w) return;
    const list = this.blocks();
    const stored = w.blocks;
    await this.run(this.contentNote, async () => {
      let n: number;
      const kept = stored.filter(b => list.some(x => x.id === b.id));
      if (list.length < stored.length && JSON.stringify(kept) === JSON.stringify(list)) {
        n = stored.length;
        for (const gone of stored.filter(b => !list.some(x => x.id === b.id))) n = await firstValueFrom(this.work.removeBlock(w.id, gone.id as string));
      } else if (list.length === stored.length + 1 && !list[list.length - 1].id && JSON.stringify(list.slice(0, -1)) === JSON.stringify(stored)) {
        n = await firstValueFrom(this.work.appendBlock(w.id, list[list.length - 1]));
      } else {
        n = await firstValueFrom(this.api.replaceBlocks(w.id, list));
      }
      await this.load(w.id, { basics: true });
      this.savedAt.set(Date.now());
      this.contentNote.set({ text: `Saved, ${count(n, 'block')}.`, bad: false });
    });
  }

  async undoBlocks(): Promise<void> {
    if (!(await this.guard.confirmDiscard())) return;
    this.blocks.set((this.item()?.blocks ?? []).map(b => ({ ...b })));
    this.contentNote.set(null);
  }

  async toBin(): Promise<void> {
    const w = this.item();
    if (!w) return;
    const yes = await this.confirm.ask({
      title: `Move “${w.title}” to the bin?`,
      text: w.state === 'Published'
        ? 'It leaves the site now, and its old address answers that it is gone. It can be restored from the bin for 30 days.'
        : 'It can be restored from the bin for 30 days, then it is gone for good.',
      yes: 'Move to bin', danger: true
    });
    if (!yes) return;
    await this.run(this.note, async () => {
      await firstValueFrom(this.work.delete(w.id));
      // Nothing is unsaved once the piece is in the bin; leaving must not ask.
      this.binned = true;
      await this.router.navigate(['/admin/work/bin']);
    });
  }

  async useCover(m: MediaAsset | null): Promise<void> {
    const w = this.item();
    if (!w) return;
    if (!m) { this.coverNote.set({ text: 'A piece keeps its cover. Choose another picture to change it.', bad: false }); return; }
    await this.run(this.coverNote, async () => {
      await firstValueFrom(this.api.setCover(w.id, m.id));
      await this.load(w.id, { basics: true, blocks: true });
      this.savedAt.set(Date.now());
      this.coverNote.set({ text: 'The cover is set.', bad: false });
    });
  }

  /** A draft handed over to the owner, or the hand-over taken back. */
  async handOver(on: boolean): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(this.note, async () => {
      await firstValueFrom(on ? this.api.markReady(w.id) : this.api.clearReady(w.id));
      await this.load(w.id, { basics: true, blocks: true });
      this.ok(on ? 'With the owner, ready to publish. They see it in their Overview.'
        : this.session.helping() ? 'Back in your hands.' : 'Sent back: it is a draft to work on again.');
    });
  }

  async publish(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(this.note, async () => {
      try {
        await firstValueFrom(this.api.publish(w.id));
      } catch (e) {
        // The one rule a person cannot see from the Content tab: the kind of work lives under Facets.
        if ((e as ApiProblem).code === 'work.facet_required') {
          this.show('facets');
          throw { title: 'Choose what kind of work it is first - a piece is published under at least one kind.' };
        }
        throw e;
      }
      await this.load(w.id, { basics: true, blocks: true });
      this.ok('Published. It is on the site now.');
    });
  }

  /** What publishing still waits for - WorkItem.Publish asks for a cover, a block and a kind - in the rail's words. */
  needsLine(w: WorkItem): string {
    const missing = [!w.coverImageId && 'a cover', !w.blocks.length && 'a block of content', !w.facets.length && 'its kind of work'].filter((x): x is string => !!x);
    if (!missing.length) return 'Not on the site yet. It has what publishing needs: a cover, content and its kind.';
    const list = missing.length === 1 ? missing[0] : `${missing.slice(0, -1).join(', ')} and ${missing[missing.length - 1]}`;
    return `Not on the site yet. To publish it still needs ${list}.`;
  }

  async unpublish(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(this.note, async () => { await firstValueFrom(this.api.unpublish(w.id)); await this.load(w.id, { basics: true, blocks: true }); this.ok('Taken down. It is a draft again.'); });
  }

  /**
   * Files a published piece away as finished. Unlike "Take down" it does not become a draft to
   * come back to, and unlike the bin it is not on its way out; Publish brings it back.
   */
  async archive(): Promise<void> {
    const w = this.item();
    if (!w) return;
    await this.run(this.note, async () => { await firstValueFrom(this.api.archive(w.id)); await this.load(w.id, { basics: true, blocks: true }); this.ok('Archived. Publish again brings it back.'); });
  }

  /**
   * A look at the piece as a visitor would see it, before it is published: a private link that
   * can see drafts, opened in a new tab. The tab is opened at the click, so no pop-up blocker
   * stands between the owner and it, and pointed at the link once the link exists.
   */
  async preview(): Promise<void> {
    const w = this.item();
    if (!w) return;
    const tab = window.open('', '_blank');
    await this.run(this.note, async () => {
      try {
        const link = await firstValueFrom(this.work.previewLink(w.id));
        const url = `/s/${link.token}/work/${w.slug}`;
        if (tab) tab.location.href = url; else window.location.href = url;
        this.ok('The preview is open in a new tab. Its private link works for one day and is not listed with the share links.');
      } catch (e) {
        tab?.close();
        throw e;
      }
    });
  }

  toggleDiscipline(id: string): void {
    this.chosen.update(s => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; });
  }

  language(code: string): string { return languageName(code); }

  private async run(where: WritableSignal<Note | null>, work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    for (const n of [this.note, this.basicsNote, this.coverNote, this.contentNote]) n.set(null);
    try { await work(); } catch (e) { this.fail(where, e); } finally { this.busy.set(false); }
  }

  private ok(t: string): void { this.note.set({ text: t, bad: false }); }
  private fail(where: WritableSignal<Note | null>, e: unknown): void {
    where.set({ text: text(e), bad: true });
  }
}

function text(e: unknown): string {
  const p = (e ?? {}) as Partial<ApiProblem>;
  return p.detail || p.title || 'That did not go through.';
}
