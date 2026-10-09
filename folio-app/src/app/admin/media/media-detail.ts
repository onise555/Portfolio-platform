import { AdminConfirm } from '../shared/confirm';
import { Icon } from 'design';
import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { AdminCrumb } from '../shared/crumb';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { MediaPicker } from '../shared/media-picker';
import { MEDIA_LIMITS, MediaApi, MediaAsset, sha256 } from './media-api';
import { UsageRef, usageField, usageKind, usageLink, usageTitle } from '../shared/usages';

type Section = 'alt' | 'frame' | 'library' | 'delete' | 'poster' | 'captions' | 'replace' | 'usages';
type Note = { text: string; bad: boolean };
type Filing = { title: string; originalFileName: string; checksum: string; license: string; attribution: string };

/**
 * One file in the library, in full: what it is and whether it is ready, the sizes made from it,
 * how many places use it, its alt text and focal point, and the owner's own record of it - a
 * title, the licence and the line the licence asks for, the name it arrived with.
 *
 * Each part saves on its own, and a save re-reads the asset without throwing away what is being
 * typed in another part. The original's name and its fingerprint (the SHA-256 the API keeps to
 * spot a duplicate) are read from the original file when the owner picks it - computed here,
 * nothing uploaded - never typed. Leaving with unsaved alt text or record asks first.
 *
 * Where it is used is listed by name, each a link to the screen that changes it, so a file that
 * cannot be deleted says why. Replacing the file keeps the asset - its id, alt text, record and
 * every place that uses it - and puts new bytes behind it; the sizes are made again.
 *
 * The rendition record - storage keys and content types, a repair tool - is not on this page; it
 * lives in `media-rendition-record.ts` for a System screen. Deleting asks twice, and says first
 * how many places still use the file: the API refuses while any remain.
 */
@Component({
  selector: 'folio-admin-media-detail',
  imports: [RouterLink, DecimalPipe, MediaPicker, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ asset()?.title || asset()?.altText || 'A file in the library' }}</h1>
          @if (asset(); as m) {
            <p class="screen__lead">
              <span class="state" [class.state--published]="m.status === 'Ready'">{{ statusText(m.status) }}</span>
              {{ kindName(m.kind) }} · {{ usageText(m) }}
            </p>
          }
        </div>
        <a class="button button--quiet" routerLink="/admin/media">The library</a>
      </header>

      @if (asset(); as m) {
        @if (m.status === 'Failed') { <p class="note note--bad" role="alert">Preparing the smaller sizes failed{{ m.statusReason ? ': ' + m.statusReason : '.' }} Visitors are served the original.</p> }
        @if (m.status === 'Processing') { <p class="note">The smaller sizes are still being made. Visitors are served the original meanwhile.</p> }

        <div class="split">
          <section class="panel">
            @if (m.kind === 'Video') {
              <video #clip class="media" [src]="url(m.storageKey)" controls preload="metadata" crossorigin="anonymous"></video>
              <div class="actions">
                <button class="button button--quiet" type="button" (click)="capture(m, clip)" [disabled]="busy()">Make this frame the poster</button>
              </div>
              <folio-media-picker [value]="m.posterId" label="The still shown before it plays" (picked)="setPoster(m, $event?.id ?? null)" />
              @if (notes()['poster']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
              <h3 class="panel__title">Subtitles <em class="note">WebVTT, one track per language</em></h3>
              @if (m.captions?.length) {
                <ul class="tracks">
                  @for (c of m.captions; track c.language) {
                    <li><span>{{ c.label }} <small class="note">{{ c.language }}</small></span>
                      <a [href]="fileUrl(c.url)" target="_blank" rel="noopener">Open</a>
                      <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeCaptions(m, c.language)" [disabled]="busy()" aria-label="Remove"><folio-icon name="trash" /></button></li>
                  }
                </ul>
              }
              <div class="row row--3">
                <label class="field"><span class="field__label">Language <em>ka, en, de…</em></span>
                  <input class="input" [value]="captionLanguage()" (input)="captionLanguage.set(asInput($event).value)" maxlength="20" /></label>
                <label class="field"><span class="field__label">Label <em>optional</em></span>
                  <input class="input" [value]="captionLabel()" (input)="captionLabel.set(asInput($event).value)" maxlength="60" /></label>
                <label class="field"><span class="field__label">WebVTT file</span>
                  <input class="input" type="file" accept=".vtt,text/vtt" (change)="addCaptions(m, $event)" [disabled]="busy()" /></label>
              </div>
              @if (notes()['captions']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
            } @else if (m.kind === 'Image') {
              <div class="frame" (click)="frame(m, $event)" title="Click where the subject is">
                <img class="media" [src]="url(m.storageKey)" [alt]="m.altText ?? ''" />
                @if (m.focalX != null && m.focalY != null) {
                  <span class="focus" [style.left.%]="m.focalX * 100" [style.top.%]="m.focalY * 100" aria-hidden="true"></span>
                }
              </div>
              <p class="note">Click where the subject is; every crop keeps that point.</p>
            } @else {
              <p class="note">A 3D model; it is shown on the page by the scene that uses it.</p>
            }
            @if (notes()['frame']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

            <dl class="facts">
              @if (m.width && m.height) { <dt>Size</dt><dd>{{ m.width }} × {{ m.height }} px</dd> }
              @if (m.bytes) { <dt>Weight</dt><dd>{{ m.bytes / 1024 | number: '1.0-0' }} KB</dd> }
              @if (m.durationMs) { <dt>Runs for</dt><dd>{{ m.durationMs / 1000 | number: '1.0-1' }} s</dd> }
              <dt>Original</dt><dd><a [href]="url(m.storageKey)" target="_blank" rel="noopener">Open it in a new tab</a></dd>
            </dl>
          </section>

          <section class="panel">
            <h2 class="panel__title">Alt text <em class="note">what is in it, for whoever cannot see it</em></h2>
            <textarea class="input input--area" rows="3" [value]="alt()" (input)="alt.set(asArea($event).value)"></textarea>
            @if (notes()['alt']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
            <div class="actions">
              <button class="button" type="button" (click)="saveAlt(m)" [disabled]="busy() || !altChanged()">Save alt text</button>
              <button class="button button--quiet" type="button" (click)="suggest(m)" [disabled]="busy()">Suggest a sentence</button>
            </div>
          </section>
        </div>

        <section class="panel">
          <h2 class="panel__title">Sizes made from it <em class="note">{{ sizesText(m) }}</em></h2>
          @if (m.variants.length) {
            <table class="table">
              <thead><tr><th>Format</th><th>Width</th><th>Weight</th><th></th></tr></thead>
              <tbody>
                @for (v of sortedVariants(); track v.storageKey) {
                  <tr><td>{{ formatName(v.format) }}</td><td>{{ v.width }} px</td><td>{{ v.bytes / 1024 | number: '1.0-0' }} KB</td>
                    <td><a [href]="url(v.storageKey)" target="_blank" rel="noopener">Open</a></td></tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">{{ m.kind === 'Image' ? 'None yet. They are made after the upload, for faster pages.' : 'None: only pictures are resized.' }}</p>
          }
        </section>

        <div class="row row--2">
          <section class="panel">
            <h2 class="panel__title">Where it is used <em class="note">{{ usages() ? usageCount() : '' }}</em></h2>
            @if (usages(); as list) {
              @if (list.length) {
                <ul class="uses">
                  @for (u of list; track u.kind + u.id + (u.field ?? '')) {
                    <li>
                      <span class="uses__kind">{{ kindWord(u) }}</span>
                      <span class="uses__what">@if (link(u); as to) { <a [routerLink]="to">{{ titleOf(u) }}</a> } @else { {{ titleOf(u) }} }@if (fieldWord(u); as w) { <small class="note">{{ w }}</small> }</span>
                    </li>
                  }
                </ul>
              } @else {
                <p class="empty">Nothing uses it. It can be deleted.</p>
              }
            } @else if (notes()['usages']; as n) {
              <div class="actions"><p class="note note--bad" role="status">{{ n.text }}</p><button class="button button--quiet" type="button" (click)="loadUsages(m.id)">Try again</button></div>
            } @else {
              <p class="empty" role="status">Looking for where it is used…</p>
            }
          </section>

          <!-- Replacing and deleting reach published pages: the owner's (docs/ROLES.md). -->
          @if (!session.helping()) {
          <section class="panel">
            <h2 class="panel__title">Replace the file <em class="note">same kind, same place everywhere</em></h2>
            <p class="note">Every place that uses it shows the new file, with the same alt text and record. The sizes are made again; the old file's address stops working, so no browser keeps showing it.</p>
            <label class="field"><span class="field__label">New {{ m.kind === 'Video' ? 'video' : m.kind === 'Model' ? '3D model' : 'picture' }} <em>up to 25 MB</em></span>
              <input class="input" type="file" [attr.accept]="acceptFor(m.kind)" (change)="replace(m, $event)" [disabled]="busy()" /></label>
            @if (notes()['replace']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          </section>
          }
        </div>

        <section class="panel">
          <h2 class="panel__title">Your record <em class="note">for you; the site does not show it</em></h2>
          <div class="row row--2">
            <label class="field"><span class="field__label">Title <em>up to {{ limits.title }}</em></span>
              <input class="input" [attr.maxlength]="limits.title" [value]="filing().title" (input)="setFiling('title', asInput($event).value)" /></label>
            <div class="field"><span class="field__label">Original file</span>
              <p class="note">{{ filing().originalFileName || 'Not recorded' }}{{ filing().checksum ? ' · fingerprint recorded' : '' }}</p></div>
          </div>
          <div class="row row--2">
            <label class="field"><span class="field__label">Licence <em>CC BY 4.0, all rights reserved…</em></span>
              <input class="input" [attr.maxlength]="limits.license" [value]="filing().license" (input)="setFiling('license', asInput($event).value)" /></label>
            <label class="field"><span class="field__label">Attribution <em>what the licence asks you to say</em></span>
              <input class="input" [attr.maxlength]="limits.attribution" [value]="filing().attribution" (input)="setFiling('attribution', asInput($event).value)" /></label>
          </div>
          <label class="field"><span class="field__label">Record the original file <em>pick it on this computer; its name and fingerprint are read here, nothing is uploaded</em></span>
            <input class="input" type="file" (change)="readOriginal($event)" /></label>
          @if (notes()['library']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions">
            <button class="button" type="button" (click)="saveFiling(m)" [disabled]="busy() || !filingChanged()">Save the record</button>
            @if (filingChanged()) { <span class="note">Unsaved changes.</span> }
          </div>
        </section>

        @if (!session.helping()) {
        <section class="panel">
          <h2 class="panel__title">Delete</h2>
          <p class="note">{{ m.usages ? 'Used in ' + places(m.usages) + '. It cannot be deleted until nothing uses it.' : 'Nothing uses it. Deleting removes the file and every size made from it, for good.' }}</p>
          <div class="actions">
            <button class="button button--danger" type="button" (click)="askRemove(m)" [disabled]="busy() || !!m.usages">Delete</button>
          </div>
          @if (notes()['delete']; as n) { <p class="note note--bad" role="status">{{ n.text }}</p> }
        </section>
        }
      } @else if (loadError(); as e) {
        <div class="actions" role="alert">
          <p class="note note--bad">{{ e }}</p>
          <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
        </div>
      } @else {
        <p class="empty" role="status">Reading the file…</p>
      }
    </div>
  `,
  styles: `
    .split { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 960px) { .split { grid-template-columns: minmax(0, 3fr) minmax(0, 2fr); align-items: start; } }
    .frame { position: relative; cursor: crosshair; border-radius: var(--folio-radius-2); overflow: hidden; }
    .media { inline-size: 100%; display: block; border-radius: var(--folio-radius-2); background: var(--folio-bg); }
    .focus { position: absolute; inline-size: 14px; block-size: 14px; border-radius: 50%; border: 2px solid var(--folio-bg); background: var(--folio-accent); translate: -50% -50%; pointer-events: none; }
    .facts { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; }
    .panel__title em { font-size: var(--folio-step--1); font-weight: 400; font-style: normal; }
    .uses { list-style: none; margin: 0; padding: 0; display: grid; }
    .uses li { display: grid; grid-template-columns: minmax(0, 7rem) minmax(0, 1fr); gap: var(--folio-space-3); align-items: baseline; padding-block: 10px; border-block-end: 1px solid var(--folio-border); font-size: var(--folio-step--1); }
    .uses li:last-child { border-block-end: 0; }
    .uses__kind { color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .uses__what { display: flex; flex-wrap: wrap; align-items: baseline; gap: 4px 10px; min-inline-size: 0; overflow-wrap: anywhere; }
    .uses__what a { display: inline-flex; align-items: center; min-block-size: 24px; }
  `
})
export class MediaDetail {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly api = inject(MediaApi);
  private readonly admin = inject(AdminApi);
  readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly limits = MEDIA_LIMITS;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });
  readonly asset = signal<MediaAsset | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly notes = signal<Partial<Record<Section, Note>>>({});
  /** Where the file is used; null until read. */
  readonly usages = signal<UsageRef[] | null>(null);
  readonly usageCount = computed(() => count(this.usages()?.length ?? 0, 'place'));

  readonly alt = signal('');
  readonly filing = signal<Filing>({ title: '', originalFileName: '', checksum: '', license: '', attribution: '' });

  readonly sortedVariants = computed(() => [...(this.asset()?.variants ?? [])].sort((a, b) => a.format.localeCompare(b.format) || a.width - b.width));
  readonly altChanged = computed(() => !!this.asset() && this.alt().trim() !== (this.asset()?.altText ?? ''));
  readonly filingChanged = computed(() => {
    const m = this.asset();
    if (!m) return false;
    const f = this.filing();
    return f.title.trim() !== (m.title ?? '') || f.originalFileName !== (m.originalFileName ?? '') || f.checksum !== (m.checksum ?? '')
      || f.license.trim() !== (m.license ?? '') || f.attribution.trim() !== (m.attribution ?? '');
  });

  private readonly guard = unsavedGuard(() => this.altChanged() || this.filingChanged(), 'the unsaved alt text and record of this file');
  askLeave() { return this.guard.ask(); }

  /** The top bar names this item, not the route's generic title. */
  private readonly crumbs = inject(AdminCrumb);

  constructor() {
    effect(() => this.crumbs.set(this.asset()?.title || this.asset()?.altText || null));
    effect(() => { const id = this.id(); if (id) untracked(() => void this.load(id)); });
  }

  retry(): void { const id = this.id(); if (id) void this.load(id); }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    this.usages.set(null);
    void this.loadUsages(id);
    try { this.show(await firstValueFrom(this.api.get(id))); } catch (e) {
      this.loadError.set((e as ApiProblem).status === 404 ? 'There is no such file in the library. It may have been deleted.' : `The file could not be read: ${text(e)}`);
    }
  }

  /**
   * The asset as read. A part with unsaved edits keeps them - except `saved`, the part whose save
   * caused this read, which takes what the server stored.
   */
  private show(m: MediaAsset, saved?: Section): void {
    const keepAlt = saved !== undefined && saved !== 'alt' && this.altChanged();
    const keepFiling = saved !== undefined && saved !== 'library' && this.filingChanged();
    this.asset.set(m);
    if (!keepAlt) this.alt.set(m.altText ?? '');
    if (!keepFiling) this.filing.set({ title: m.title ?? '', originalFileName: m.originalFileName ?? '', checksum: m.checksum ?? '', license: m.license ?? '', attribution: m.attribution ?? '' });
  }

  async loadUsages(id: string): Promise<void> {
    this.notes.update(n => ({ ...n, usages: undefined }));
    try { this.usages.set(await firstValueFrom(this.api.usages(id))); }
    catch (e) { this.notes.update(n => ({ ...n, usages: { text: `Where it is used could not be read: ${text(e)}`, bad: true } })); }
  }

  link(u: UsageRef): string[] | null { return usageLink(u); }
  kindWord(u: UsageRef): string { return usageKind(u); }
  fieldWord(u: UsageRef): string { return usageField(u); }
  titleOf(u: UsageRef): string { return usageTitle(u); }

  acceptFor(kind: string): string {
    return kind === 'Video' ? 'video/mp4,video/webm,video/quicktime' : kind === 'Model' ? '.glb,.gltf,model/gltf-binary,model/gltf+json' : 'image/*';
  }

  /** New bytes behind the same asset; the screen then shows what the server stored. */
  async replace(m: MediaAsset, e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (file.size > 25 * 1024 * 1024) {
      this.notes.update(n => ({ ...n, replace: { text: 'That file is over 25 MB. Upload it as a new file instead, then point the places that use this one at it.', bad: true } }));
      return;
    }
    await this.run('replace', async () => {
      this.show(await firstValueFrom(this.api.replaceFile(m.id, file)), 'replace');
      void this.loadUsages(m.id);
      this.ok('replace', `Replaced with ${file.name}. Every place that uses it now shows the new file.`);
    });
  }

  usageText(m: MediaAsset): string {
    if (m.usages == null) return 'use not known';
    return m.usages === 0 ? 'not used anywhere' : `used in ${count(m.usages, 'place')}`;
  }

  places(n: number): string { return count(n, 'place'); }
  sizesText(m: MediaAsset): string { return m.variants.length ? count(m.variants.length, 'size') : ''; }
  formatName(f: string): string { return f === 'Jpeg' ? 'JPEG' : f === 'Avif' ? 'AVIF' : f; }
  kindName(k: string): string { return k === 'Video' ? 'A film' : k === 'Model' ? 'A 3D model' : 'A picture'; }
  statusText(s: string): string { return s === 'Processing' ? 'Being prepared' : s === 'Failed' ? 'Preparing failed' : s; }

  async saveAlt(m: MediaAsset): Promise<void> {
    await this.act('alt', () => firstValueFrom(this.admin.updateMedia(m, this.alt().trim())), 'The alt text is saved.');
  }

  async suggest(m: MediaAsset): Promise<void> {
    await this.run('alt', async () => {
      const s = await firstValueFrom(this.admin.suggestAlt(m.id));
      if (s.text) { this.alt.set(s.text); this.ok('alt', 'A suggestion, for you to correct before saving.'); }
      else this.ok('alt', 'No assistant is set up to suggest one.');
    });
  }

  async frame(m: MediaAsset, e: MouseEvent): Promise<void> {
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    const x = Math.min(1, Math.max(0, (e.clientX - box.left) / box.width));
    const y = Math.min(1, Math.max(0, (e.clientY - box.top) / box.height));
    await this.act('frame', () => firstValueFrom(this.admin.setFraming(m, x, y)), 'The subject is marked.');
  }

  setFiling(key: keyof Filing, value: string): void {
    this.filing.update(f => ({ ...f, [key]: value }));
  }

  async readOriginal(e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    try {
      const digest = await sha256(file);
      this.filing.update(f => ({ ...f, originalFileName: file.name.slice(0, MEDIA_LIMITS.fileName), checksum: digest }));
      this.ok('library', 'Read from the file. Save the record to keep it.');
    } catch {
      this.notes.update(n => ({ ...n, library: { text: 'This browser could not read that file.', bad: true } }));
    } finally { input.value = ''; }
  }

  async saveFiling(m: MediaAsset): Promise<void> {
    const f = this.filing();
    const blank = (s: string) => s.trim() || null;
    await this.act('library', () => firstValueFrom(this.api.setLibraryDetails(m.id, {
      title: blank(f.title), originalFileName: blank(f.originalFileName), checksum: blank(f.checksum),
      license: blank(f.license), attribution: blank(f.attribution)
    })), 'The record is saved.');
  }

  async askRemove(m: MediaAsset): Promise<void> {
    const yes = await this.dialog.ask({
      title: 'Delete this file?',
      text: 'The file and every size made from it go for good.',
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove(m);
  }

  async remove(m: MediaAsset): Promise<void> {
    await this.run('delete', async () => {
      await firstValueFrom(this.admin.deleteMedia(m.id));
      this.asset.set(null);
      await this.router.navigate(['/admin/media']);
    });
  }

  url(key: string): string { return this.admin.mediaUrl(key); }
  /** A file address the API gave as /media/{key}, on the API's origin. */
  fileUrl(path: string): string { return this.admin.mediaUrl(path.replace(/^\/media\//, '')); }

  readonly captionLanguage = signal('');
  readonly captionLabel = signal('');

  async setPoster(m: MediaAsset, posterId: string | null): Promise<void> {
    await this.act('poster', () => firstValueFrom(this.api.setPoster(m.id, posterId)), posterId ? 'Poster set.' : 'Poster cleared.');
  }

  /** Draws the frame the video is paused on and uploads it as the poster - no decoding on the server. */
  async capture(m: MediaAsset, video: HTMLVideoElement): Promise<void> {
    await this.run('poster', async () => {
      if (!video.videoWidth) throw { detail: 'Play the video to the frame you want, pause it, then try again.' };
      const canvas = document.createElement('canvas');
      canvas.width = video.videoWidth;
      canvas.height = video.videoHeight;
      canvas.getContext('2d')!.drawImage(video, 0, 0);
      const blob = await new Promise<Blob | null>(resolve => { try { canvas.toBlob(resolve, 'image/jpeg', 0.9); } catch { resolve(null); } });
      if (!blob) throw { detail: 'The frame could not be read from this video; pick a still from the library instead.' };
      const file = new File([blob], `${m.title || 'poster'}.jpg`, { type: 'image/jpeg' });
      const still = await firstValueFrom(this.admin.upload(file, `A frame from ${m.title || m.originalFileName || 'the video'}`));
      await firstValueFrom(this.api.setPoster(m.id, still.id));
      this.show(await firstValueFrom(this.api.get(m.id)), 'poster');
      this.ok('poster', 'This frame is now the poster.');
    });
  }

  async addCaptions(m: MediaAsset, e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    await this.run('captions', async () => {
      const language = this.captionLanguage().trim();
      if (!language) throw { detail: 'Say which language the track is in - ka, en, de.' };
      await firstValueFrom(this.api.addCaptions(m.id, file, language, this.captionLabel().trim() || null));
      this.show(await firstValueFrom(this.api.get(m.id)), 'captions');
      this.captionLabel.set('');
      this.ok('captions', `Subtitles in ${language} attached.`);
    });
    input.value = '';
  }

  async removeCaptions(m: MediaAsset, language: string): Promise<void> {
    await this.act('captions', () => firstValueFrom(this.api.removeCaptions(m.id, language)), `Subtitles in ${language} removed.`);
  }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }

  /** A 204 write, then the asset read again so the screen shows what was stored. */
  private async act(section: Section, call: () => Promise<void>, done: string): Promise<void> {
    await this.run(section, async () => {
      await call();
      this.show(await firstValueFrom(this.api.get(this.asset()!.id)), section);
      this.ok(section, done);
    });
  }

  private async run(section: Section, work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.notes.set({});
    try { await work(); } catch (e) { this.notes.update(n => ({ ...n, [section]: { text: text(e), bad: true } })); } finally { this.busy.set(false); }
  }

  private ok(section: Section, t: string): void { this.notes.update(n => ({ ...n, [section]: { text: t, bad: false } })); }
}

function text(e: unknown): string {
  const p = (e ?? {}) as Partial<ApiProblem>;
  return p.detail || p.title || 'That did not go through.';
}
