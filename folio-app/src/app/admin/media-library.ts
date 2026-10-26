import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon, IconName } from 'design';
import { MediaApi, MediaSummary } from './media/media-api';
import { AdminConfirm } from './shared/confirm';
import { AdminNav } from './shared/nav';
import { UsageRef, usageField, usageKind, usageLink, usageTitle } from './shared/usages';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../core/api/models';
import { AdminApi, MediaAsset } from './admin-api';
import { AdminSession } from './admin-session';
import { AdminEnums } from './shared/enums';
import { count } from './shared/plural';
import { unsavedGuard } from './shared/unsaved';

import { SectionTabs } from './shared/section-tabs';
import { AdminPager } from './shared/ui/pager';
/** One file waiting to go up, with the alt text it must carry. */
interface Pending { key: number; file: File; alt: string; preview: string; video: boolean; status: 'waiting' | 'sending' | 'done' | 'failed'; note: string }

const PAGE = 60;

/** "2.1 GB", "412 MB", "38 KB" - one decimal at most, Latin digits. */
function size(bytes: number): string {
  const gb = 1024 ** 3, mb = 1024 ** 2;
  if (bytes >= gb) return `${(bytes / gb).toFixed(1).replace(/\.0$/, '')} GB`;
  if (bytes >= mb) return `${Math.round(bytes / mb)} MB`;
  return `${Math.max(1, Math.round(bytes / 1024))} KB`;
}
let nextKey = 1;

/**
 * The media library: every picture and film the owner has uploaded, and the way to add more.
 *
 * Upload takes several files at once, but each needs its alt text before it goes - the API
 * refuses an image without one, and this is the right place to be refused: at the desk, not
 * on the page. Choose an asset to read its facts, correct the alt text (or ask the model for a
 * sentence to correct), click on the picture to say where the subject is so every crop keeps
 * it, or delete it - which the API refuses with a count while a page still shows it, and which
 * asks twice. The whole record - sizes made, usage, filing, licence - is one click further, on
 * the asset's own page.
 *
 * The library is read a page at a time, with the pages to move between, so the hundred-and-first
 * file is as reachable as the first. The chips carry the whole library's counts - every file, each
 * kind, the ones nothing uses - and the bar ends on the room it takes, "2.1 GB of 10 GB" when the
 * site sets a limit (sheet section 17). Leaving with files chosen but not uploaded, or an alt text
 * typed but not saved, asks first.
 */
@Component({
  selector: 'folio-admin-media',
  imports: [SectionTabs, DecimalPipe, RouterLink, Icon, AdminPager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Media</h1>
          <p class="screen__lead">@if (lead(); as l) { {{ l }} }Covers, block pictures, posters, films: everything a page can show starts here.</p>
        </div>
        <div class="actions">
          <label class="button">
            <folio-icon name="upload" />Upload
            <input type="file" accept="image/*,video/*" multiple hidden (change)="pick($event)" />
          </label>
        </div>
      </header>
      <folio-admin-tabs />

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      <div class="bar" role="search">
        <input class="input" type="search" placeholder="Words in the alt text, title or file name" aria-label="Search the library"
               [value]="words()" (input)="search(asInput($event).value)" maxlength="100" />
        <div class="chips" role="group" aria-label="Which files">
          <button type="button" class="chip" [class.on]="!kind() && !unused()" [attr.aria-pressed]="!kind() && !unused()" (click)="filter('', false)">All@if (summary(); as s) { <small>{{ s.files }}</small> }</button>
          @for (k of shownKinds(); track k) {
            <button type="button" class="chip" [class.on]="kind() === k" [attr.aria-pressed]="kind() === k" (click)="filter(k, false)">{{ kindName(k) }}@if (kindCount(k); as n) { <small>{{ n }}</small> }</button>
          }
          <button type="button" class="chip" [class.on]="unused()" [attr.aria-pressed]="unused()" (click)="filter('', true)">Unused@if (summary(); as s) { <small>{{ s.unused }}</small> }</button>
        </div>
        @if (room(); as r) { <span class="meta" [class.meta--full]="nearlyFull()" role="status">{{ r }}</span> }
      </div>

      @if (pending().length) {
        <section class="panel">
          <h2 class="panel__title">Ready to upload</h2>
          <p class="note">Every picture needs a sentence of alt text - what is in it, for whoever cannot see it. Nothing goes up without one.</p>
          @for (p of pending(); track p.key; let i = $index) {
            <div class="pending">
              @if (p.video) { <video class="pending__thumb" [src]="p.preview" muted preload="metadata"></video> } @else { <img class="pending__thumb" [src]="p.preview" alt="" /> }
              <label class="field">
                <span class="field__label">{{ p.file.name }} <em>{{ p.file.size / 1024 | number: '1.0-0' }} KB</em></span>
                <input class="input" [value]="p.alt" (input)="setAlt(i, asInput($event).value)" [placeholder]="p.video ? 'What the film shows (optional)' : 'What is in the picture'" [disabled]="p.status !== 'waiting' && p.status !== 'failed'" />
              </label>
              <span class="pending__state">
                @switch (p.status) {
                  @case ('waiting') { <span class="state">waiting</span> }
                  @case ('sending') { <span class="state">sending…</span> }
                  @case ('done') { <span class="state state--published">up</span> }
                  @case ('failed') { <span class="note note--bad">{{ p.note }}</span> }
                }
              </span>
              <button class="ibtn ibtn--danger" type="button" (click)="drop(i)" [attr.aria-label]="'Leave out ' + p.file.name"><folio-icon name="close" /></button>
            </div>
          }
          <div class="actions">
            <button class="button" type="button" (click)="uploadAll()" [disabled]="!canUpload() || busy()">Upload {{ countOf(waiting().length) }}</button>
          </div>
        </section>
      }

      <div class="library" [class.library--open]="!!chosen()">
        <div class="lib">
          <div class="grid">
            @for (m of shown(); track m.id) {
              <button type="button" class="tile" [class.tile--on]="chosen()?.id === m.id" [class.tile--failed]="m.status === 'Failed'" (click)="choose(m)"
                      [attr.aria-pressed]="chosen()?.id === m.id" [attr.aria-label]="name(m) + ', ' + used(m)">
                <span class="tile__pic">
                  @if (m.kind === 'Video') {
                    <video [src]="url(m.storageKey)" muted preload="metadata"></video>
                    <span class="tile__kind" aria-hidden="true"><folio-icon name="play" /></span>
                  } @else {
                    <img [src]="url(m.storageKey)" alt="" loading="lazy" />
                  }
                </span>
                <b class="tile__name">{{ name(m) }}</b>
                <span class="tile__used" [class.tile__used--none]="m.usages === 0">{{ used(m) }}</span>
              </button>
            } @empty {
              @if (loadError(); as e) {
                <div class="actions" role="alert"><p class="note note--bad">The library could not be read: {{ e }}</p>
                  <button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
              } @else if (!loaded()) { <p class="empty" role="status">Reading the library…</p> }
              @else if (unused()) { <p class="empty">Every file is in use somewhere.</p> }
              @else if (words() || kind()) { <p class="empty">Nothing matches.</p> }
              @else { <p class="empty">Nothing uploaded yet. Upload files to add the first.</p> }
            }
          </div>
          @if (!unused() && items().length) {
            <folio-admin-pager [page]="page()" [size]="pageSize" [total]="total()" noun="files" (go)="go($event)" />
          }
        </div>

        @if (chosen(); as m) {
          <aside class="panel detail" aria-label="The chosen file">
            <button class="ibtn ibtn--small detail__close" type="button" (click)="close()" aria-label="Close the file's details"><folio-icon name="close" /></button>
            @if (m.kind === 'Video') {
              <video class="detail__media" [src]="url(m.storageKey)" controls preload="metadata"></video>
            } @else {
              <div class="detail__frame" (click)="frame(m, $event)" title="Click where the subject is">
                <img class="detail__media" [src]="url(m.storageKey)" [alt]="m.altText ?? ''" />
                @if (m.focalX != null && m.focalY != null) {
                  <span class="detail__focus" [style.left.%]="m.focalX * 100" [style.top.%]="m.focalY * 100" aria-hidden="true"></span>
                }
              </div>
            }
            <div class="detail__who">
              <h2 class="detail__name">{{ name(m) }}</h2>
              <p class="detail__facts">{{ facts(m) }}</p>
              @if (m.status !== 'Ready') { <p class="note" [class.note--bad]="m.status === 'Failed'">{{ statusText(m.status) }}</p> }
            </div>
            @if (m.kind !== 'Video') { <p class="detail__hint">Click on the picture where the subject is; every crop keeps that point.</p> }
            <div class="field">
              <label class="field__label" for="detail-alt">Alt text</label>
              <input id="detail-alt" class="input" [value]="alt()" (input)="alt.set(asInput($event).value)" maxlength="300" />
              <div class="actions">
                <button class="button button--small" type="button" (click)="saveAlt(m)" [disabled]="busy() || alt() === (m.altText ?? '')">Save</button>
                <button class="button button--quiet button--small" type="button" (click)="suggest(m)" [disabled]="busy()">Suggest a sentence</button>
              </div>
            </div>

            <div class="detail__used">
              <p class="meta">Used in</p>
              @if (usages(); as list) {
                @for (u of list; track u.kind + u.id + (u.field ?? '')) {
                  <div class="use">
                    <span class="use__t" aria-hidden="true"><folio-icon [name]="useIcon(u)" /></span>
                    <div class="use__w"><b>{{ useTitle(u) }}</b><span>{{ useKind(u) }}@if (useField(u)) { · {{ useField(u) }} }</span></div>
                    @if (useLink(u); as l) { <a class="lnk" [routerLink]="l">Open <folio-icon name="arrow" /></a> }
                  </div>
                } @empty {
                  <p class="detail__hint">Nothing uses it. It can be deleted.</p>
                }
              } @else if (usagesFailed()) {
                <p class="note note--bad">Where it is used could not be read.</p>
              } @else {
                <span class="skeleton detail__skel"></span>
              }
            </div>

            <div class="actions detail__acts">
              @if (!session.helping()) {
                <label class="button button--quiet button--small" [class.is-busy]="busy()">
                  Replace the file
                  <input type="file" [accept]="m.kind === 'Video' ? 'video/*' : 'image/*'" hidden (change)="replace(m, $event)" />
                </label>
              }
              <a class="button button--quiet button--small" [href]="url(m.storageKey)" [attr.download]="name(m)">Download</a>
              @if (!session.helping()) {
                <button class="button button--danger button--small" type="button" (click)="remove(m)" [disabled]="busy() || (usages()?.length ?? m.usages ?? 1) > 0">Delete</button>
              }
            </div>
            <p class="detail__hint">@if (!session.helping()) {Deleting is offered once nothing uses it. }<a class="lnk lnk--small" [routerLink]="['/admin/media', m.id]">Its whole record <folio-icon name="arrow" /></a></p>
          </aside>
        }
      </div>
    </div>
  `,
  styles: `
    .chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .chip {
      position: relative;
      display: inline-flex; align-items: center; gap: 8px; block-size: 36px; padding: 0 14px; border: 1px solid var(--folio-edge); border-radius: 999px;
      background: var(--folio-surface); color: var(--folio-text-muted); font: inherit; font-size: 14px; font-weight: 500; cursor: pointer; white-space: nowrap;
      transition: background var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .chip:hover { border-color: var(--folio-control); color: var(--folio-text-title); }
    .chip.on { background: var(--folio-text-title); border-color: var(--folio-text-title); color: var(--folio-bg); }
    .chip:active { transform: scale(0.97); }
    .chip small { font-family: var(--folio-font-mono); font-size: 11px; color: inherit; opacity: 0.7; }
    .meta--full { color: var(--admin-danger); }
    .chip:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    /* Drawn at the sheet's 36, pressed at 44. */
    .chip::after { content: ""; position: absolute; inset: var(--folio-hit-block) var(--folio-hit-inline); }
    @container admin-screen (max-width: 600px) { .bar .chips { grid-column: 1 / -1; } .chip { block-size: 34px; padding: 0 12px; font-size: 13.5px; } }

    /* The grid and the chosen file beside it: 7/12 and 5/12 when the screen has the room. */
    .library { display: grid; gap: 16px; align-items: start; }
    @container admin-screen (min-width: 900px) { .library--open { grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); } }
    .lib { display: grid; gap: 14px; min-inline-size: 0; }
    .grid { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 16px 12px; }
    .library:not(.library--open) .grid { grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); }
    @container admin-screen (max-width: 899.98px) { .grid { grid-template-columns: repeat(4, minmax(0, 1fr)); } }
    @container admin-screen (max-width: 600px) { .grid, .library:not(.library--open) .grid { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    .tile { display: grid; gap: 4px; align-content: start; min-inline-size: 0; padding: 0; border: 0; background: none; text-align: start; cursor: pointer; font: inherit; color: inherit; }
    .tile__pic { position: relative; display: block; aspect-ratio: 1; overflow: hidden; border-radius: 10px; border: 1px solid var(--folio-border); background: var(--folio-raised); margin-block-end: 4px; transition: box-shadow var(--folio-duration-small) var(--folio-ease); }
    .tile__pic img, .tile__pic video { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .tile__kind { position: absolute; inset-block-end: 6px; inset-inline-start: 6px; display: inline-grid; place-items: center; inline-size: 24px; block-size: 24px; border-radius: 50%; background: rgb(0 0 0 / 0.55); color: #FFFFFF; font-size: 12px; }
    .tile:hover .tile__pic { box-shadow: 0 0 0 1px var(--folio-control); }
    .tile--on .tile__pic { box-shadow: 0 0 0 2px var(--folio-bg), 0 0 0 4px var(--folio-accent); }
    .tile--failed .tile__pic { box-shadow: 0 0 0 2px var(--admin-danger); }
    .tile:focus-visible { outline: none; }
    .tile:focus-visible .tile__pic { box-shadow: 0 0 0 2px var(--folio-bg), 0 0 0 4px var(--folio-accent); }
    .tile__name { font-size: 13px; font-weight: 600; line-height: 1.3; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .tile__used { font-family: var(--folio-font-mono); font-size: 11px; font-weight: 500; letter-spacing: 0.05em; text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .tile__used--none { color: var(--folio-error); }

    .detail { position: relative; gap: 14px; scroll-margin-block-start: 72px; }
    .detail__close { position: absolute; z-index: 1; inset-block-start: 10px; inset-inline-end: 10px; background: var(--folio-surface); box-shadow: var(--admin-shadow-button); }
    @container admin-screen (min-width: 900px) { .detail { position: sticky; inset-block-start: 76px; } }
    .detail__frame { position: relative; cursor: crosshair; border-radius: 10px; overflow: hidden; }
    .detail__media { inline-size: 100%; display: block; border-radius: 10px; }
    .detail__focus { position: absolute; inline-size: 14px; block-size: 14px; border-radius: 50%; border: 2px solid var(--folio-bg); background: var(--folio-accent); translate: -50% -50%; pointer-events: none; }
    .detail__who { display: grid; gap: 2px; }
    .detail__name { margin: 0; font-size: 16px; font-weight: 600; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .detail__facts { margin: 0; font-size: 13.5px; color: var(--folio-text-muted); }
    .detail__hint { margin: 0; font-size: 12.5px; line-height: 1.45; color: var(--folio-text-faint); }
    .meta { margin: 0; }
    .detail__used { display: grid; gap: 0; }
    .detail__used .meta { margin-block-end: 6px; }
    .detail__skel { block-size: 40px; }
    .use { display: grid; grid-template-columns: 32px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding-block: 8px; border-block-start: 1px solid var(--folio-border); }
    .use:first-of-type { border-block-start: 0; }
    .use__t { display: inline-grid; place-items: center; inline-size: 32px; block-size: 32px; border: 1px solid var(--folio-edge); border-radius: 8px; font-size: 15px; color: var(--folio-text-title); }
    .use__w { display: grid; min-inline-size: 0; }
    .use__w b { font-size: 13.5px; font-weight: 600; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .use__w span { font-size: 12.5px; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .lnk { display: inline-flex; align-items: center; gap: 4px; min-block-size: 24px; font-size: 13.5px; font-weight: 600; color: var(--folio-accent); text-decoration: none; white-space: nowrap; }
    .lnk folio-icon { font-size: 14px; }
    .lnk:hover { color: var(--folio-text-title); }
    .lnk--small { font-size: 12.5px; }
    .detail__acts { gap: 8px; }
    label.button { cursor: pointer; }
    label.button input { display: none; }
    .pending { display: grid; grid-template-columns: 4rem minmax(0, 1fr) auto; gap: 12px; align-items: center; }
    @container admin-screen (min-width: 720px) { .pending { grid-template-columns: 4rem minmax(0, 1fr) auto auto; } }
    .pending__thumb { inline-size: 4rem; block-size: 4rem; object-fit: cover; border-radius: 8px; background: var(--folio-bg); }
    .pending__state { min-inline-size: 5rem; }
  `
})
export class MediaLibrary {
  private readonly api = inject(AdminApi);
  readonly session = inject(AdminSession);
  private readonly enums = inject(AdminEnums);

  readonly words = signal('');
  readonly kind = signal('');
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = PAGE;
  readonly loadError = signal<string | null>(null);
  /** Only a search says how many it found; the whole library's counts are on the chips. */
  readonly lead = computed(() => this.loaded() && this.words().trim() && !this.unused() ? `${count(this.total(), 'file')} match. ` : '');
  readonly summary = signal<MediaSummary | null>(null);
  /** The kinds with a chip: images and video always, 3D models once there is one. */
  readonly shownKinds = computed(() => this.kinds.filter(k => k !== 'Model' || (this.summary()?.models ?? 0) > 0 || this.kind() === 'Model'));
  /** "2.1 GB of 10 GB", or "2.1 GB" where the site sets no limit. */
  readonly room = computed(() => {
    const s = this.summary();
    if (!s) return '';
    return s.limitBytes ? `${size(s.bytes)} of ${size(s.limitBytes)}` : `${size(s.bytes)} used`;
  });
  readonly nearlyFull = computed(() => {
    const s = this.summary();
    return !!s?.limitBytes && s.bytes >= s.limitBytes * 0.9;
  });
  private searching: ReturnType<typeof setTimeout> | null = null;
  get kinds() { return this.enums.values('MediaKind', ['Image', 'Video', 'Model']); }

  /** Words are typed a letter at a time; the library is asked once the typing pauses. */
  search(value: string): void {
    this.words.set(value);
    this.page.set(1);
    if (this.searching) clearTimeout(this.searching);
    this.searching = setTimeout(() => void this.load(), 250);
  }

  readonly items = signal<MediaAsset[]>([]);
  readonly loaded = signal(false);
  readonly chosen = signal<MediaAsset | null>(null);
  readonly alt = signal('');
  readonly pending = signal<Pending[]>([]);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly confirmDelete = signal(false);
  /** Every file not used anywhere, read across all the pages; the filter shows these instead of a page. */
  readonly unused = signal(false);
  private readonly unusedList = signal<MediaAsset[]>([]);
  readonly shown = computed(() => this.unused() ? this.unusedList() : this.items());
  /** Where the chosen file is used, read when it is chosen. */
  readonly usages = signal<UsageRef[] | null>(null);
  readonly usagesFailed = signal(false);
  private readonly media = inject(MediaApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly confirm = inject(AdminConfirm);
  private readonly nav = inject(AdminNav);

  readonly waiting = computed(() => this.pending().filter(p => p.status === 'waiting' || p.status === 'failed'));
  readonly canUpload = computed(() => this.waiting().length > 0 && this.waiting().every(p => p.video || p.alt.trim().length > 0));

  private readonly guard = unsavedGuard(
    () => this.waiting().length > 0 || (!!this.chosen() && this.alt().trim() !== (this.chosen()?.altText ?? '')),
    'the files not uploaded yet and the alt text not saved');
  askLeave() { return this.guard.ask(); }

  constructor() {
    void this.load();
    void this.loadSummary();
  }

  /** The chips' counts and the room, read again after anything comes in or goes. */
  async loadSummary(): Promise<void> {
    try { this.summary.set(await firstValueFrom(this.media.summary())); } catch { /* the chips go without their counts */ }
  }

  kindCount(k: string): number | null {
    const s = this.summary();
    if (!s) return null;
    return k === 'Image' ? s.images : k === 'Video' ? s.videos : k === 'Model' ? s.models : null;
  }

  async load(): Promise<void> {
    this.loadError.set(null);
    try {
      if (this.unused()) { await this.loadUnused(); return; }
      const page = await firstValueFrom(this.api.media(this.page(), PAGE, { kind: this.kind() || null, q: this.words() }));
      this.items.set(page.items);
      this.total.set(page.totalCount);
      this.openFirst(page.items);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.items.set([]);
      this.loadError.set(p.detail || p.title || 'the server did not answer');
    } finally {
      this.loaded.set(true);
    }
  }

  /** The chips: one kind, every kind, or the files nothing uses. */
  filter(kind: string, unused: boolean): void {
    this.kind.set(kind);
    this.unused.set(unused);
    this.page.set(1);
    void this.load();
  }

  /** The unused files across the whole library, a hundred at a time - nothing would show them a page at a time. */
  private async loadUnused(): Promise<void> {
    const found: MediaAsset[] = [];
    let n = 1;
    for (;;) {
      const page = await firstValueFrom(this.api.media(n, 100, { kind: null, q: this.words() }));
      found.push(...page.items.filter(m => m.usages === 0));
      if (n * 100 >= page.totalCount || n >= 20) break;
      n++;
    }
    this.unusedList.set(found);
    this.openFirst(found);
  }

  /** On a wide screen the first file is open, as the sheet shows it; a phone keeps the grid whole. */
  private openFirst(list: MediaAsset[]): void {
    if (this.chosen() && list.some(m => m.id === this.chosen()!.id)) return;
    if (typeof window !== 'undefined' && window.matchMedia('(min-width: 1100px)').matches && list[0]) this.choose(list[0]);
  }

  go(n: number): void {
    this.page.set(n);
    void this.load();
  }

  // --- uploading ------------------------------------------------------------------------------

  pick(e: Event): void {
    const input = e.target as HTMLInputElement;
    const files = [...(input.files ?? [])];
    this.pending.update(p => [
      ...p,
      ...files.map(file => ({ key: nextKey++, file, alt: '', preview: URL.createObjectURL(file), video: file.type.startsWith('video/'), status: 'waiting' as const, note: '' }))
    ]);
    input.value = '';
  }

  setAlt(i: number, alt: string): void {
    this.pending.update(p => p.map((x, j) => (j === i ? { ...x, alt } : x)));
  }

  drop(i: number): void {
    this.pending.update(p => p.filter((_, j) => j !== i));
  }

  async uploadAll(): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    let up = 0;
    for (let i = 0; i < this.pending().length; i++) {
      const p = this.pending()[i];
      if (p.status !== 'waiting' && p.status !== 'failed') continue;
      this.mark(i, 'sending', '');
      try {
        const asset = await firstValueFrom(this.api.upload(p.file, p.alt.trim()));
        this.items.update(l => [asset, ...l]);
        this.mark(i, 'done', '');
        up++;
      } catch (e) {
        const problem = e as Partial<ApiProblem>;
        this.mark(i, 'failed', problem.detail || problem.title || 'refused');
      }
    }
    this.pending.update(p => p.filter(x => x.status !== 'done'));
    this.busy.set(false);
    if (up) { this.ok(`${count(up, 'file')} uploaded.`); void this.nav.loadCounts(true); void this.loadSummary(); }
  }

  private mark(i: number, status: Pending['status'], note: string): void {
    this.pending.update(p => p.map((x, j) => (j === i ? { ...x, status, note } : x)));
  }

  // --- one asset ------------------------------------------------------------------------------

  /** Closes the details; a narrow screen goes back to the tile it came from. */
  close(): void {
    const id = this.chosen()?.id;
    this.chosen.set(null);
    if (!id || window.matchMedia('(min-width: 1100px)').matches) return;
    afterNextRender(() => {
      const tiles = Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('.tile'));
      tiles[this.shown().findIndex(m => m.id === id)]?.scrollIntoView({ block: 'center' });
    }, { injector: this.injector });
  }

  choose(m: MediaAsset): void {
    const narrow = typeof window !== 'undefined' && !window.matchMedia('(min-width: 1100px)').matches;
    if (narrow && this.chosen()?.id !== m.id) {
      // Under the grid on a narrow screen: brought into view, or the tap would seem to do nothing.
      afterNextRender(() => this.host.nativeElement.querySelector('.detail')?.scrollIntoView({ block: 'start', behavior: 'smooth' }), { injector: this.injector });
    }
    this.chosen.set(m);
    this.confirmDelete.set(false);
    this.alt.set(m.altText ?? '');
    this.note.set(null);
    this.usages.set(null);
    this.usagesFailed.set(false);
    firstValueFrom(this.media.usages(m.id)).then(
      u => { if (this.chosen()?.id === m.id) this.usages.set(u); },
      () => { if (this.chosen()?.id === m.id) this.usagesFailed.set(true); });
  }

  /** A new file behind the same asset: every place that shows it shows the new one. */
  async replace(m: MediaAsset, e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    await this.run(async () => {
      const fresh = await firstValueFrom(this.media.replaceFile(m.id, file));
      this.patch(m.id, fresh);
      this.ok(`The file is replaced. Every place that shows it shows ${file.name} now.`);
      void this.loadSummary();
    });
  }

  /**
   * What a tile is called (the sheet's "signal-loss-poster.jpg"): the name it was uploaded with,
   * else its title, else the stored name - a name that is a content hash ("1545c33ac590…2fc.png")
   * says nothing and runs three lines, so it is passed over, down to what the file is and its
   * size, "PNG · 1200×630".
   */
  name(m: MediaAsset): string {
    const hash = (s: string) => /^[0-9a-f]{24,}(\.[a-z0-9]+)?$/i.test(s);
    const file = m.originalFileName && !hash(m.originalFileName) ? m.originalFileName : null;
    if (file || m.title) return (file || m.title)!;
    const stored = m.storageKey.split('/').pop() ?? '';
    if (stored && !hash(stored)) return stored;
    const ext = stored.includes('.') ? stored.split('.').pop()!.toUpperCase() : m.kind;
    return m.width && m.height ? `${ext} · ${m.width}×${m.height}` : ext || 'A file';
  }

  used(m: MediaAsset): string {
    if (m.usages == null) return '';
    return m.usages === 0 ? 'Unused' : `Used in ${m.usages}`;
  }

  /** "Image · JPEG · 2048×857 · 412 KB · uploaded 28 Sep" */
  facts(m: MediaAsset): string {
    const bits: string[] = [m.kind === 'Video' ? 'Film' : m.kind === 'Model' ? '3D model' : 'Image'];
    const type = m.contentType?.split('/')[1]?.toUpperCase();
    if (type) bits.push(type === 'JPEG' || type === 'JPG' ? 'JPEG' : type);
    if (m.width && m.height) bits.push(`${m.width}×${m.height}`);
    if (m.durationMs) bits.push(`${Math.floor(m.durationMs / 60000)}:${String(Math.round(m.durationMs / 1000) % 60).padStart(2, '0')}`);
    if (m.bytes) bits.push(m.bytes > 1024 * 1024 ? `${(m.bytes / 1024 / 1024).toFixed(1)} MB` : `${Math.round(m.bytes / 1024)} KB`);
    if (m.uploadedAt) bits.push(`uploaded ${new Date(m.uploadedAt).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })}`);
    return bits.join(' · ');
  }

  useIcon(u: UsageRef): IconName {
    return u.kind === 'WorkItem' ? 'folder' : u.kind === 'Portfolio' ? 'user' : u.kind === 'Page' ? 'page' : u.kind === 'Thread' ? 'route' : 'image';
  }
  useTitle(u: UsageRef): string { return usageTitle(u); }
  useKind(u: UsageRef): string { return usageKind(u); }
  useField(u: UsageRef): string { return usageField(u); }
  useLink(u: UsageRef): string[] | null { return usageLink(u); }

  async saveAlt(m: MediaAsset): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.api.updateMedia(m, this.alt().trim()));
      this.patch(m.id, { altText: this.alt().trim() });
      this.ok('The alt text is saved.');
    });
  }

  async suggest(m: MediaAsset): Promise<void> {
    await this.run(async () => {
      const s = await firstValueFrom(this.api.suggestAlt(m.id));
      if (s.text) { this.alt.set(s.text); this.ok('A suggestion, for you to correct.'); }
      else this.ok('No model is configured to suggest one.');
    });
  }

  /** The click's position on the picture, as a fraction each way, is the focal point. */
  async frame(m: MediaAsset, e: MouseEvent): Promise<void> {
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    const x = Math.min(1, Math.max(0, (e.clientX - box.left) / box.width));
    const y = Math.min(1, Math.max(0, (e.clientY - box.top) / box.height));
    await this.run(async () => {
      await firstValueFrom(this.api.setFraming(m, x, y));
      this.patch(m.id, { focalX: x, focalY: y });
      this.ok('The subject is marked.');
    });
  }

  async remove(m: MediaAsset): Promise<void> {
    const yes = await this.confirm.ask({
      title: `Delete ${this.name(m)}?`,
      text: 'It is deleted for good, with every size made from it. Nothing uses it now.',
      yes: 'Delete it', danger: true
    });
    if (!yes) return;
    await this.run(async () => {
      await firstValueFrom(this.api.deleteMedia(m.id));
      this.items.update(l => l.filter(x => x.id !== m.id));
      this.unusedList.update(l => l.filter(x => x.id !== m.id));
      this.chosen.set(null);
      this.ok('Deleted.');
      void this.nav.loadCounts(true);
      void this.loadSummary();
    });
  }

  private patch(id: string, change: Partial<MediaAsset>): void {
    this.items.update(l => l.map(x => (x.id === id ? { ...x, ...change } : x)));
    this.chosen.update(c => (c && c.id === id ? { ...c, ...change } : c));
  }

  url(key: string): string { return this.api.mediaUrl(key); }
  countOf(n: number): string { return count(n, 'file'); }
  kindName(k: string): string { return k === 'Video' ? 'Video' : k === 'Model' ? '3D models' : k === 'Image' ? 'Images' : k; }
  statusText(s: string): string {
    return s === 'Processing' ? 'Still being prepared' : s === 'Failed' ? 'Preparing it failed; visitors get the original' : s;
  }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }
  private ok(text: string): void { this.note.set({ text, bad: false }); }
  private fail(e: unknown): void {
    const p = e as Partial<ApiProblem>;
    this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
  }
}
