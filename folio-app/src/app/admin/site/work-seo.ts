import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { MediaPicker } from '../shared/media-picker';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { LIMITS, SiteApi, allWork, normaliseSlug, problemText } from './site-api';

import { SectionTabs } from '../shared/section-tabs';
interface Seo { metaTitle: string; metaDescription: string; ogImageId: string | null; }

interface Row { work: WorkItemSummary; seo: Seo; }

interface Edit extends Seo { slug: string; }

/**
 * Every piece's address and search snippet, side by side, so the set can be read and corrected
 * as one thing rather than piece by piece.
 *
 * The list and the snippets arrive in two reads whatever the number of pieces: the work list for
 * titles, covers and states, and one read of the snippets for all of them. Each piece shows as a
 * search result would, with what it falls back to when it says nothing - its own title, its
 * summary - so a blank is visibly a choice rather than a gap.
 *
 * Editing opens the piece in place: the slug and the snippet are two calls in the API and are sent
 * only when they changed, slug first, and the note says which one failed. A published piece's old
 * address keeps answering with a permanent redirect to the new one; a draft's does not, and the
 * form says so before it is changed. An open edit with changes asks before it is thrown away.
 */
@Component({
  selector: 'folio-admin-work-seo',
  imports: [SectionTabs, MediaPicker, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Search, piece by piece</h1>
          <p class="screen__lead">Each piece's address, and how it looks in a search result. Blank fields fall back to the piece's own title and summary.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (rows() === null) {
        <p class="empty">Loading…</p>
      } @else if (rows()!.length) {
        <p class="note">{{ count(rows()!.length, 'piece') }} · {{ count(ownCount(), 'with its own snippet', 'with their own snippet') }}</p>
        <ul class="list">
          @for (r of rows(); track r.work.id) {
            <li class="item">
              <span class="item__thumb">@if (thumb(r.work); as src) { <img [src]="src" alt="" loading="lazy" /> }</span>
              <div class="item__main">
                <div class="item__head">
                  <a [routerLink]="['/admin/work', r.work.id]">{{ r.work.title }}</a>
                  <span class="state" [class.state--published]="r.work.state === 'Published'">{{ r.work.state }}</span>
                </div>
                <div class="snippet">
                  <span class="snippet__url">
                    @if (r.work.state === 'Published') { <a [href]="'/work/' + r.work.slug" target="_blank" rel="noopener">/work/{{ r.work.slug }}</a> }
                    @else { /work/{{ r.work.slug }} }
                  </span>
                  <span class="snippet__title" [class.snippet--fallback]="!r.seo.metaTitle">{{ r.seo.metaTitle || r.work.title }}</span>
                  <span class="snippet__desc" [class.snippet--fallback]="!r.seo.metaDescription">{{ r.seo.metaDescription || r.work.summary || 'No description.' }}</span>
                </div>
                <small class="note">Image for shared links: {{ r.seo.ogImageId ? 'its own' : 'the site default' }}</small>

                @if (open() === r.work.id) {
                  <div class="form">
                    <label class="field"><span class="field__label">Address <em>/work/{{ editSlug() || '…' }}</em></span>
                      <input class="input input--mono" [value]="edit().slug" (input)="patch({ slug: val($event) })" autocomplete="off" spellcheck="false" /></label>
                    @if (slugError(); as e) { <p class="note note--bad">{{ e }}</p> }
                    @if (editSlug() !== r.work.slug && !slugError()) {
                      <p class="note">
                        @if (r.work.state === 'Published') {
                          The piece is published, so /work/{{ r.work.slug }} keeps working and sends visitors to the new address.
                        } @else {
                          The piece is a draft, so the old address /work/{{ r.work.slug }} is not kept.
                        }
                      </p>
                    }
                    <label class="field"><span class="field__label">Title in search results <em>empty uses "{{ r.work.title }}" · {{ edit().metaTitle.length }}/{{ L.metaTitle }}</em></span>
                      <input class="input" [value]="edit().metaTitle" (input)="patch({ metaTitle: val($event) })" [attr.maxlength]="L.metaTitle" /></label>
                    <label class="field"><span class="field__label">Description <em>empty uses the summary · {{ edit().metaDescription.length }}/{{ L.metaDescription }}</em></span>
                      <textarea class="input input--area" rows="3" [value]="edit().metaDescription" (input)="patch({ metaDescription: val($event) })" [attr.maxlength]="L.metaDescription"></textarea></label>
                    <div class="field">
                      <span class="field__label">Image for shared links <em>none uses the site default</em></span>
                      <folio-media-picker [value]="edit().ogImageId" [label]="'Image for shared links to ' + r.work.title" (picked)="patch({ ogImageId: $event?.id ?? null })" />
                    </div>
                    <div class="actions">
                      <button class="button" type="button" (click)="save(r)" [disabled]="busy() || !!slugError() || !editDirty()">Save</button>
                      <button class="button button--quiet" type="button" (click)="close()" [disabled]="busy()">{{ editDirty() ? 'Discard' : 'Close' }}</button>
                    </div>
                  </div>
                } @else {
                  <div class="actions">
                    <button class="button button--quiet" type="button" (click)="start(r)" [disabled]="busy()">Edit</button>
                  </div>
                }
                @if (notes()[r.work.id]; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
              </div>
            </li>
          }
        </ul>
      } @else {
        <p class="empty">No work yet. Add a piece under <a routerLink="/admin/work">Work</a>; its address and snippet can be set here after.</p>
      }
    </div>
  `,
  styles: `
    .list { list-style: none; margin: 0; padding: 0; display: grid; }
    .item { display: grid; grid-template-columns: 64px minmax(0, 1fr); gap: var(--folio-space-3); padding-block: var(--folio-space-3); border-block-end: 1px solid var(--folio-border); align-items: start; }
    .item__thumb { inline-size: 64px; aspect-ratio: 4 / 3; border-radius: var(--folio-radius-1); background: var(--folio-surface); overflow: hidden; }
    .item__thumb img { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .item__main { display: grid; gap: var(--folio-space-2); min-inline-size: 0; }
    .item__head { display: flex; gap: var(--folio-space-2); align-items: center; flex-wrap: wrap; }
    .item__head a { font-weight: 500; }
    .snippet { display: grid; gap: 2px; max-inline-size: 38rem; font-family: Arial, sans-serif; }
    .snippet__url { font-size: 0.8rem; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .snippet__url a { position: relative; color: inherit; }
    .snippet__url a::after { content: ""; position: absolute; inset-block: min(0px, calc((100% - 24px) / 2)); inset-inline: 0; }
    .snippet__title { font-size: 1.05rem; color: #1a0dab; line-height: 1.3; }
    .snippet__desc { font-size: 0.85rem; color: var(--folio-text-muted); line-height: 1.45; }
    .snippet--fallback { font-style: italic; }
    :host-context([data-theme='dark']) .snippet__title { color: #8ab4f8; }
    .form { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); max-inline-size: 44rem; }
  `
})
export class WorkSeoScreen {
  private readonly adminApi = inject(AdminApi);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  readonly L = LIMITS;
  readonly count = count;
  readonly rows = signal<Row[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly open = signal<string | null>(null);
  readonly edit = signal<Edit>({ slug: '', metaTitle: '', metaDescription: '', ogImageId: null });
  /** What the open edit started from, to tell whether it has changed. */
  private readonly editStart = signal<Edit | null>(null);
  readonly busy = signal(false);
  readonly notes = signal<Record<string, { text: string; bad: boolean }>>({});

  readonly ownCount = computed(() => (this.rows() ?? []).filter(r => r.seo.metaTitle || r.seo.metaDescription).length);
  readonly editSlug = computed(() => normaliseSlug(this.edit().slug));
  readonly slugError = computed(() => {
    const s = this.editSlug();
    if (s.length < LIMITS.slugMin) return `An address is at least ${LIMITS.slugMin} latin letters, digits or hyphens.`;
    if (s.length > LIMITS.slugMax) return `An address is at most ${LIMITS.slugMax} characters.`;
    return null;
  });
  readonly editDirty = computed(() => {
    const a = this.edit(), b = this.editStart();
    return !!b && (normaliseSlug(a.slug) !== b.slug || a.metaTitle.trim() !== b.metaTitle || a.metaDescription.trim() !== b.metaDescription || a.ogImageId !== b.ogImageId);
  });

  private readonly guard = unsavedGuard(() => this.editDirty(), 'the changes to this piece\'s address and snippet');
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
      const [work, snippets] = await Promise.all([allWork(this.adminApi, id), firstValueFrom(this.api.workSnippets(id))]);
      const byId = new Map(snippets.map(s => [s.id, s]));
      this.rows.set(work.map(w => {
        const s = byId.get(w.id);
        return {
          work: s ? { ...w, slug: s.slug } : w,
          seo: { metaTitle: s?.seo.metaTitle ?? '', metaDescription: s?.seo.metaDescription ?? '', ogImageId: s?.seo.ogImageId ?? null }
        };
      }));
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  thumb(w: WorkItemSummary): string | null {
    return w.coverImage ? this.adminApi.mediaUrl(w.coverImage.storageKey) : null;
  }

  async start(r: Row): Promise<void> {
    if (this.open() && !(await this.guard.confirmDiscard())) return;
    const start = { slug: r.work.slug, ...r.seo };
    this.open.set(r.work.id);
    this.edit.set(start);
    this.editStart.set(start);
    this.note(r.work.id, null);
  }

  close(): void {
    this.open.set(null);
    this.editStart.set(null);
  }

  patch(p: Partial<Edit>): void { this.edit.update(e => ({ ...e, ...p })); }

  async save(r: Row): Promise<void> {
    if (this.slugError()) return;
    const e = this.edit();
    const slug = this.editSlug();
    const seo: Seo = { metaTitle: e.metaTitle.trim(), metaDescription: e.metaDescription.trim(), ogImageId: e.ogImageId };
    const slugChanged = slug !== r.work.slug;
    const seoChanged = seo.metaTitle !== r.seo.metaTitle || seo.metaDescription !== r.seo.metaDescription || seo.ogImageId !== r.seo.ogImageId;
    if (!slugChanged && !seoChanged) { this.close(); return; }

    this.busy.set(true);
    this.note(r.work.id, null);
    let work = r.work;
    try {
      if (slugChanged) {
        try {
          await firstValueFrom(this.api.workSlug(r.work.id, slug));
          work = { ...work, slug };
          this.setRow(r.work.id, { ...r, work });
          this.editStart.update(s => (s ? { ...s, slug } : s));
        } catch (err) {
          this.note(r.work.id, { text: `The address is not changed: ${problemText(err)}`, bad: true });
          return;
        }
      }
      if (seoChanged) {
        try {
          await firstValueFrom(this.api.workSeo(r.work.id, {
            metaTitle: seo.metaTitle || null, metaDescription: seo.metaDescription || null, ogImageId: seo.ogImageId
          }));
          this.setRow(r.work.id, { work, seo });
        } catch (err) {
          this.note(r.work.id, { text: `${slugChanged ? 'The address is changed, but the snippet' : 'The snippet'} is not saved: ${problemText(err)}`, bad: true });
          return;
        }
      }
      this.close();
      this.note(r.work.id, { text: 'Saved.', bad: false });
    } finally {
      this.busy.set(false);
    }
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }

  private setRow(id: string, row: Row): void {
    this.rows.update(list => list?.map(r => (r.work.id === id ? row : r)) ?? list);
  }

  private note(id: string, n: { text: string; bad: boolean } | null): void {
    this.notes.update(m => {
      const next = { ...m };
      if (n) next[id] = n; else delete next[id];
      return next;
    });
  }
}
