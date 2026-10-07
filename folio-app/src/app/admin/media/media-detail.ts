import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { MEDIA_LIMITS, MediaApi, MediaAsset, MediaVariant, VARIANT_FORMATS, sha256 } from './media-api';
import { AdminEnums } from '../shared/enums';

type Section = 'load' | 'alt' | 'frame' | 'library' | 'rendition' | 'delete';
type Note = { text: string; bad: boolean };

/**
 * One asset, in full: what it is and whether the pipeline finished with it, every rendition it
 * has, where it is used, its alt text and focal point, how it is filed, and - behind a fold - the
 * rendition record itself, for the day the resizer's account has to be corrected by hand.
 *
 * The filing is five fields the API replaces together. They are read back with the asset now, so
 * the form opens on what is stored and saving one field leaves the other four as they were. The
 * original file name and the checksum can be read from the file itself - pick it, and both are
 * filled in, the digest computed in the browser - rather than typed.
 *
 * Deleting asks twice, and says first how many places still use the asset: the API refuses while
 * any remain, and the count it refuses with is the one shown here.
 */
@Component({
  selector: 'folio-admin-media-detail',
  imports: [RouterLink, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ asset()?.title || asset()?.altText || 'Media' }}</h1>
          @if (asset(); as m) {
            <p class="screen__lead">
              <span class="state" [class.state--published]="m.status === 'Ready'">{{ m.status }}</span>
              {{ m.kind }}@if (m.contentType) { · {{ m.contentType }} }
              · {{ usageText(m) }}
            </p>
          }
        </div>
        <a class="button button--quiet" routerLink="/admin/media">The library</a>
      </header>

      @if (asset(); as m) {
        @if (m.status === 'Failed') { <p class="note note--bad" role="alert">Processing failed{{ m.statusReason ? ': ' + m.statusReason : '.' }} Visitors are served the original.</p> }
        @if (m.status === 'Processing') { <p class="note">The renditions are still being made. Visitors are served the original meanwhile.</p> }

        <div class="split">
          <section class="panel">
            @if (m.kind === 'Video') {
              <video class="media" [src]="url(m.storageKey)" controls preload="metadata"></video>
            } @else if (m.kind === 'Image') {
              <div class="frame" (click)="frame(m, $event)" title="Click where the subject is">
                <img class="media" [src]="url(m.storageKey)" [alt]="m.altText ?? ''" />
                @if (m.focalX != null && m.focalY != null) {
                  <span class="focus" [style.left.%]="m.focalX * 100" [style.top.%]="m.focalY * 100" aria-hidden="true"></span>
                }
              </div>
              <p class="note">Click where the subject is; every crop keeps that point.@if (m.focalX != null && m.focalY != null) { Now at {{ m.focalX | number: '1.2-2' }}, {{ m.focalY | number: '1.2-2' }}. }</p>
            } @else {
              <p class="note">A 3D model; it is shown on the page by the scene that uses it.</p>
            }
            @if (notes()['frame']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

            <dl class="facts">
              @if (m.width && m.height) { <dt>Size</dt><dd>{{ m.width }} × {{ m.height }}</dd> }
              @if (m.bytes) { <dt>Weight</dt><dd>{{ m.bytes / 1024 | number: '1.0-0' }} KB</dd> }
              @if (m.durationMs) { <dt>Runs for</dt><dd>{{ m.durationMs / 1000 | number: '1.0-1' }} s</dd> }
              @if (m.placeholder) { <dt>Placeholder</dt><dd class="mono">{{ m.placeholder }}</dd> }
              <dt>Address</dt><dd class="mono"><a [href]="url(m.storageKey)" target="_blank" rel="noopener">{{ url(m.storageKey) }}</a></dd>
            </dl>
          </section>

          <section class="panel">
            <h2 class="panel__title">Alt text <em class="note">what is in it, for whoever cannot see it</em></h2>
            <textarea class="input input--area" rows="3" [value]="alt()" (input)="alt.set(asArea($event).value)"></textarea>
            @if (notes()['alt']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
            <div class="actions">
              <button class="button" type="button" (click)="saveAlt(m)" [disabled]="busy() || alt().trim() === (m.altText ?? '')">Save alt text</button>
              <button class="button button--quiet" type="button" (click)="suggest(m)" [disabled]="busy()">Suggest a sentence</button>
            </div>
          </section>
        </div>

        <section class="panel">
          <h2 class="panel__title">Renditions <em class="note">{{ m.variants.length }} made from the original</em></h2>
          @if (m.variants.length) {
            <table class="table">
              <thead><tr><th>Format</th><th>Width</th><th>Weight</th><th></th></tr></thead>
              <tbody>
                @for (v of sortedVariants(); track v.storageKey) {
                  <tr><td>{{ v.format }}</td><td>{{ v.width }} px</td><td>{{ v.bytes / 1024 | number: '1.0-0' }} KB</td>
                    <td><a [href]="url(v.storageKey)" target="_blank" rel="noopener">Open</a></td></tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">None{{ m.kind === 'Image' ? ' yet' : ': only pictures are resized' }}.</p>
          }
        </section>

        <section class="panel">
          <h2 class="panel__title">Filing <em class="note">for you, not for the page</em></h2>
          <div class="row row--2">
            <label class="field"><span class="field__label">Title <em>up to {{ limits.title }}</em></span>
              <input class="input" [attr.maxlength]="limits.title" [value]="filing().title" (input)="setFiling('title', asInput($event).value)" /></label>
            <label class="field"><span class="field__label">Arrived as <em>the original file name</em></span>
              <input class="input" [attr.maxlength]="limits.fileName" [value]="filing().originalFileName" (input)="setFiling('originalFileName', asInput($event).value)" /></label>
          </div>
          <div class="row row--2">
            <label class="field"><span class="field__label">Licence <em>CC BY 4.0, all rights reserved…</em></span>
              <input class="input" [attr.maxlength]="limits.license" [value]="filing().license" (input)="setFiling('license', asInput($event).value)" /></label>
            <label class="field"><span class="field__label">Attribution <em>what the licence asks you to say</em></span>
              <input class="input" [attr.maxlength]="limits.attribution" [value]="filing().attribution" (input)="setFiling('attribution', asInput($event).value)" /></label>
          </div>
          <label class="field"><span class="field__label">Checksum <em>SHA-256 of the original, 64 hex characters</em></span>
            <input class="input input--mono" maxlength="64" [value]="filing().checksum" (input)="setFiling('checksum', asInput($event).value.trim().toLowerCase())" spellcheck="false" />
            @if (checksumProblem()) { <span class="note note--bad">A checksum is 64 hexadecimal characters.</span> }</label>
          <label class="field"><span class="field__label">Or read both from the original file <em>the digest is computed here; nothing is uploaded</em></span>
            <input class="input" type="file" (change)="readOriginal($event)" /></label>
          @if (notes()['library']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions">
            <button class="button" type="button" (click)="saveFiling(m)" [disabled]="busy() || !filingChanged() || checksumProblem()">Save the filing</button>
          </div>
        </section>

        <details class="panel advanced">
          <summary class="panel__title">The rendition record <em class="note">what the uploader measured and the resizer emitted; correct it only by hand</em></summary>
          <div class="row row--3">
            <label class="field"><span class="field__label">Content type</span>
              <input class="input input--mono" [attr.maxlength]="limits.contentType" [value]="rendition().contentType" (input)="setRendition('contentType', asInput($event).value)" placeholder="image/png" /></label>
            <label class="field"><span class="field__label">Bytes</span>
              <input class="input" type="number" min="1" [value]="rendition().bytes" (input)="setRendition('bytes', asInput($event).value)" /></label>
            <label class="field"><span class="field__label">Duration <em>ms, films only</em></span>
              <input class="input" type="number" min="1" [value]="rendition().durationMs" (input)="setRendition('durationMs', asInput($event).value)" /></label>
          </div>
          <h3 class="sub">Variants <span class="note">at most {{ limits.variants }}</span></h3>
          @for (v of variants(); track $index; let i = $index) {
            <div class="variant">
              <select class="input" (change)="setVariant(i, { format: asSelect($event).value })" [attr.aria-label]="'Format of variant ' + (i + 1)">
                @for (f of formats; track f) { <option [value]="f" [selected]="f === v.format">{{ f }}</option> }
              </select>
              <input class="input" type="number" min="1" [attr.max]="limits.variantWidthMax" [value]="v.width" (input)="setVariant(i, { width: num(asInput($event).value) ?? 0 })" [attr.aria-label]="'Width of variant ' + (i + 1)" placeholder="width" />
              <input class="input input--mono" [value]="v.storageKey" (input)="setVariant(i, { storageKey: asInput($event).value })" [attr.aria-label]="'File of variant ' + (i + 1)" placeholder="covers/name-800.avif" />
              <input class="input" type="number" min="1" [value]="v.bytes" (input)="setVariant(i, { bytes: num(asInput($event).value) ?? 0 })" [attr.aria-label]="'Bytes of variant ' + (i + 1)" placeholder="bytes" />
              <button class="button button--quiet" type="button" (click)="removeVariant(i)">Remove</button>
            </div>
          }
          <div class="actions"><button class="button button--quiet" type="button" (click)="addVariant()" [disabled]="variants().length >= limits.variants">Add a variant</button></div>
          @if (notes()['rendition']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions"><button class="button button--quiet" type="button" (click)="saveRendition(m)" [disabled]="busy()">Save the rendition record</button></div>
        </details>

        <section class="panel">
          <h2 class="panel__title">Delete</h2>
          <p class="note">{{ m.usages ? 'Used in ' + m.usages + (m.usages === 1 ? ' place' : ' places') + '; the API refuses to delete it until none remain.' : 'Nothing uses it. Deleting removes the file and its renditions for good.' }}</p>
          <div class="actions">
            @if (confirmDelete()) {
              <button class="button button--danger" type="button" (click)="remove(m)" [disabled]="busy()">Yes, delete it</button>
              <button class="button button--quiet" type="button" (click)="confirmDelete.set(false)">Keep it</button>
            } @else {
              <button class="button button--danger" type="button" (click)="confirmDelete.set(true)" [disabled]="busy()">Delete</button>
            }
          </div>
          @if (notes()['delete']; as n) { <p class="note note--bad" role="status">{{ n.text }}</p> }
        </section>
      } @else if (notes()['load']; as n) {
        <p class="note note--bad" role="alert">{{ n.text }}</p>
      } @else {
        <p class="empty">Loading…</p>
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
    .mono { font-family: var(--folio-font-mono); overflow-wrap: anywhere; }
    .panel__title em { font-size: var(--folio-step--1); font-weight: 400; font-style: normal; }
    .sub { margin: 0; font-size: var(--folio-step-0); font-weight: 500; }
    .advanced summary { cursor: pointer; }
    .advanced[open] { display: grid; gap: var(--folio-space-3); }
    .variant { display: grid; gap: var(--folio-space-2); grid-template-columns: 1fr; }
    @media (min-width: 900px) { .variant { grid-template-columns: 7rem 7rem minmax(0, 1fr) 8rem auto; align-items: center; } }
  `
})
export class MediaDetail {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(MediaApi);
  private readonly admin = inject(AdminApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly limits = MEDIA_LIMITS;
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get formats() { return this.enums.values('MediaVariantFormat', VARIANT_FORMATS); }

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });
  readonly asset = signal<MediaAsset | null>(null);
  readonly busy = signal(false);
  readonly notes = signal<Partial<Record<Section, Note>>>({});
  readonly confirmDelete = signal(false);

  readonly alt = signal('');
  readonly filing = signal({ title: '', originalFileName: '', checksum: '', license: '', attribution: '' });
  readonly rendition = signal({ contentType: '', bytes: '', durationMs: '' });
  readonly variants = signal<MediaVariant[]>([]);

  readonly sortedVariants = computed(() => [...(this.asset()?.variants ?? [])].sort((a, b) => a.format.localeCompare(b.format) || a.width - b.width));
  readonly checksumProblem = computed(() => { const c = this.filing().checksum; return c.length > 0 && !/^[0-9a-f]{64}$/.test(c); });
  readonly filingChanged = computed(() => {
    const m = this.asset();
    if (!m) return false;
    const f = this.filing();
    return f.title !== (m.title ?? '') || f.originalFileName !== (m.originalFileName ?? '') || f.checksum !== (m.checksum ?? '')
      || f.license !== (m.license ?? '') || f.attribution !== (m.attribution ?? '');
  });

  constructor() {
    effect(() => { const id = this.id(); if (id) void this.load(id); });
  }

  private async load(id: string): Promise<void> {
    try { this.show(await firstValueFrom(this.api.get(id))); } catch (e) { this.say('load', e); }
  }

  private show(m: MediaAsset): void {
    this.asset.set(m);
    this.alt.set(m.altText ?? '');
    this.filing.set({ title: m.title ?? '', originalFileName: m.originalFileName ?? '', checksum: m.checksum ?? '', license: m.license ?? '', attribution: m.attribution ?? '' });
    this.rendition.set({ contentType: m.contentType ?? '', bytes: m.bytes ? String(m.bytes) : '', durationMs: m.durationMs ? String(m.durationMs) : '' });
    this.variants.set(m.variants.map(v => ({ ...v })));
  }

  usageText(m: MediaAsset): string {
    if (m.usages == null) return 'usage unknown';
    return m.usages === 0 ? 'not used anywhere' : `used in ${m.usages} ${m.usages === 1 ? 'place' : 'places'}`;
  }

  async saveAlt(m: MediaAsset): Promise<void> {
    await this.act('alt', () => firstValueFrom(this.admin.updateMedia(m.id, this.alt().trim())), 'Alt text saved.');
  }

  async suggest(m: MediaAsset): Promise<void> {
    await this.run('alt', async () => {
      const s = await firstValueFrom(this.admin.suggestAlt(m.id));
      if (s.text) { this.alt.set(s.text); this.ok('alt', 'A suggestion, for you to correct before saving.'); }
      else this.ok('alt', 'No model is configured to suggest one.');
    });
  }

  async frame(m: MediaAsset, e: MouseEvent): Promise<void> {
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    const x = Math.min(1, Math.max(0, (e.clientX - box.left) / box.width));
    const y = Math.min(1, Math.max(0, (e.clientY - box.top) / box.height));
    await this.act('frame', () => firstValueFrom(this.admin.setFraming(m.id, x, y)), 'The subject is marked.');
  }

  setFiling(key: 'title' | 'originalFileName' | 'checksum' | 'license' | 'attribution', value: string): void {
    this.filing.update(f => ({ ...f, [key]: value }));
  }

  async readOriginal(e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    try {
      const digest = await sha256(file);
      this.filing.update(f => ({ ...f, originalFileName: file.name.slice(0, MEDIA_LIMITS.fileName), checksum: digest }));
      this.ok('library', 'Read from the file. Save to keep it.');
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
    })), 'The filing is saved.');
  }

  setRendition(key: 'contentType' | 'bytes' | 'durationMs', value: string): void { this.rendition.update(r => ({ ...r, [key]: value })); }
  setVariant(i: number, change: Partial<MediaVariant>): void { this.variants.update(l => l.map((v, j) => (j === i ? { ...v, ...change } : v))); }
  addVariant(): void { this.variants.update(l => [...l, { format: 'Avif', width: 0, storageKey: '', bytes: 0 }]); }
  removeVariant(i: number): void { this.variants.update(l => l.filter((_, j) => j !== i)); }

  async saveRendition(m: MediaAsset): Promise<void> {
    const r = this.rendition();
    await this.act('rendition', () => firstValueFrom(this.api.setRendition(m.id, {
      contentType: r.contentType.trim() || null,
      bytes: this.num(r.bytes),
      durationMs: this.num(r.durationMs),
      variants: this.variants().map(v => ({ ...v, storageKey: v.storageKey.trim() }))
    })), 'The rendition record is saved.');
  }

  async remove(m: MediaAsset): Promise<void> {
    await this.run('delete', async () => {
      await firstValueFrom(this.admin.deleteMedia(m.id));
      await this.router.navigate(['/admin/media']);
    });
    this.confirmDelete.set(false);
  }

  num(v: string): number | null { const n = Number(v); return v.trim() && Number.isFinite(n) ? Math.trunc(n) : null; }
  url(key: string): string { return this.admin.mediaUrl(key); }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  /** A 204 write, then the asset read again so the screen shows what was stored. */
  private async act(section: Section, call: () => Promise<void>, done: string): Promise<void> {
    await this.run(section, async () => {
      await call();
      this.show(await firstValueFrom(this.api.get(this.asset()!.id)));
      this.ok(section, done);
    });
  }

  private async run(section: Section, work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.notes.set({});
    try { await work(); } catch (e) { this.say(section, e); } finally { this.busy.set(false); }
  }

  private ok(section: Section, text: string): void { this.notes.update(n => ({ ...n, [section]: { text, bad: false } })); }
  private say(section: Section, e: unknown): void {
    const p = e as Partial<ApiProblem>;
    this.notes.update(n => ({ ...n, [section]: { text: p.detail || p.title || 'That did not go through.', bad: true } }));
  }
}
