import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { MediaPicker } from '../shared/media-picker';
import { LIMITS, SiteApi, allWork, normaliseSlug, problemText } from './site-api';

interface Seo { metaTitle: string; metaDescription: string; ogImageId: string | null; }

interface Row {
  work: WorkItemSummary;
  /** What the API holds; null until the piece itself has been read. */
  seo: Seo | null;
  loadError: string | null;
}

interface Edit extends Seo { slug: string; }

/**
 * Every piece's own address and search snippet, side by side, so the set can be read and
 * corrected as one thing rather than piece by piece.
 *
 * The work list does not carry a piece's SEO, so each piece is read on its own after the list
 * arrives, a few at a time; a row shows what it has as soon as it has it. Editing opens the row:
 * the slug and the snippet are two calls in the API and are sent only when they changed, slug
 * first, and the row says which one failed. A published piece's old address keeps answering with
 * a permanent redirect to the new one; a draft's does not, and the row says that before it is
 * changed.
 */
@Component({
  selector: 'folio-admin-work-seo',
  imports: [MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Per-piece SEO</h1>
          <p class="screen__lead">Each piece's address, and what search engines and shared links show for it.</p>
        </div>
      </header>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (rows() === null) {
        <p class="empty">Loading…</p>
      } @else if (rows()!.length) {
        <table class="table">
          <thead><tr><th>Piece</th><th>Address</th><th>Meta title</th><th>Meta description</th><th>Image</th><th></th></tr></thead>
          <tbody>
            @for (r of rows(); track r.work.id) {
              <tr>
                <td>{{ r.work.title }}<br /><span class="state" [class.state--published]="r.work.state === 'Published'">{{ r.work.state }}</span></td>
                <td><code>/work/{{ r.work.slug }}</code></td>
                @if (r.seo; as s) {
                  <td>{{ s.metaTitle || '—' }}</td>
                  <td class="wseo__desc">{{ s.metaDescription || '—' }}</td>
                  <td>{{ s.ogImageId ? 'Own' : 'Default' }}</td>
                } @else if (r.loadError) {
                  <td colspan="3"><span class="note note--bad">{{ r.loadError }}</span></td>
                } @else {
                  <td colspan="3"><span class="note">Reading…</span></td>
                }
                <td class="actions">
                  @if (open() !== r.work.id) {
                    <button class="button button--quiet" type="button" (click)="start(r)" [disabled]="!r.seo">Edit</button>
                  }
                  @if (notes()[r.work.id]; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad">{{ n.text }}</span> }
                </td>
              </tr>
              @if (open() === r.work.id) {
                <tr>
                  <td colspan="6">
                    <div class="wseo__form">
                      <label class="field"><span class="field__label">Slug <em>/work/{{ editSlug() || '…' }}</em></span>
                        <input class="input input--mono" [value]="edit().slug" (input)="patch({ slug: asInput($event).value })" /></label>
                      @if (slugError(); as e) { <p class="note note--bad">{{ e }}</p> }
                      @if (editSlug() !== r.work.slug && !slugError()) {
                        <p class="note">
                          @if (r.work.state === 'Published') {
                            The piece is published, so /work/{{ r.work.slug }} keeps answering with a permanent (301) redirect to the new address.
                          } @else {
                            The piece is a draft, so no redirect is kept for /work/{{ r.work.slug }}.
                          }
                        </p>
                      }
                      <label class="field"><span class="field__label">Meta title <em>{{ edit().metaTitle.length }}/{{ L.metaTitle }}</em></span>
                        <input class="input" [value]="edit().metaTitle" (input)="patch({ metaTitle: asInput($event).value })" [attr.maxlength]="L.metaTitle" /></label>
                      <label class="field"><span class="field__label">Meta description <em>{{ edit().metaDescription.length }}/{{ L.metaDescription }}</em></span>
                        <textarea class="input input--area" rows="3" [value]="edit().metaDescription" (input)="patch({ metaDescription: asTextarea($event).value })" [attr.maxlength]="L.metaDescription"></textarea></label>
                      <div class="field">
                        <span class="field__label">Social image <em>none means the site default</em></span>
                        <folio-media-picker [value]="edit().ogImageId" [label]="'Social image for ' + r.work.title" (picked)="patch({ ogImageId: $event?.id ?? null })" />
                      </div>
                      <div class="actions">
                        <button class="button" type="button" (click)="save(r)" [disabled]="busy() || !!slugError()">Save</button>
                        <button class="button button--quiet" type="button" (click)="open.set(null)" [disabled]="busy()">Close</button>
                      </div>
                    </div>
                  </td>
                </tr>
              }
            }
          </tbody>
        </table>
      } @else {
        <p class="empty">No work yet. A piece's SEO is set here once it exists.</p>
      }
    </div>
  `,
  styles: `
    code { font-family: var(--folio-font-mono); font-size: 0.95em; word-break: break-all; }
    .wseo__desc { max-inline-size: 22rem; }
    .wseo__form { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-2); max-inline-size: 44rem; }
  `
})
export class WorkSeoScreen {
  private readonly adminApi = inject(AdminApi);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  readonly L = LIMITS;
  readonly rows = signal<Row[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly open = signal<string | null>(null);
  readonly edit = signal<Edit>({ slug: '', metaTitle: '', metaDescription: '', ogImageId: null });
  readonly busy = signal(false);
  readonly notes = signal<Record<string, { text: string; bad: boolean }>>({});

  readonly editSlug = computed(() => normaliseSlug(this.edit().slug));
  readonly slugError = computed(() => {
    const s = this.editSlug();
    if (s.length < LIMITS.slugMin) return `A slug is at least ${LIMITS.slugMin} latin letters, digits or hyphens.`;
    if (s.length > LIMITS.slugMax) return `A slug is at most ${LIMITS.slugMax} characters.`;
    return null;
  });

  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);
  private generation = 0;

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
    const gen = ++this.generation;
    this.loadError.set(null);
    let work: WorkItemSummary[];
    try {
      work = await allWork(this.adminApi, id);
    } catch (e) {
      this.loadError.set(problemText(e));
      return;
    }
    if (gen !== this.generation) return;
    this.rows.set(work.map(w => ({ work: w, seo: null, loadError: null })));

    // Each piece read on its own, four at a time; a row fills in as soon as its answer lands.
    const queue = [...work];
    const worker = async () => {
      for (let w = queue.shift(); w; w = queue.shift()) {
        try {
          const item = await firstValueFrom(this.adminApi.workItem(w.id));
          if (gen !== this.generation) return;
          this.setRow(w.id, {
            work: { ...w, slug: item.slug },
            seo: { metaTitle: item.seo.metaTitle ?? '', metaDescription: item.seo.metaDescription ?? '', ogImageId: item.seo.ogImageId ?? null },
            loadError: null
          });
        } catch (e) {
          if (gen !== this.generation) return;
          this.setRow(w.id, { work: w, seo: null, loadError: problemText(e) });
        }
      }
    };
    await Promise.all([worker(), worker(), worker(), worker()]);
  }

  start(r: Row): void {
    if (!r.seo) return;
    this.open.set(r.work.id);
    this.edit.set({ slug: r.work.slug, ...r.seo });
    this.note(r.work.id, null);
  }

  patch(p: Partial<Edit>): void { this.edit.update(e => ({ ...e, ...p })); }

  async save(r: Row): Promise<void> {
    if (!r.seo || this.slugError()) return;
    const e = this.edit();
    const slug = this.editSlug();
    const seo: Seo = { metaTitle: e.metaTitle.trim(), metaDescription: e.metaDescription.trim(), ogImageId: e.ogImageId };
    const slugChanged = slug !== r.work.slug;
    const seoChanged = seo.metaTitle !== r.seo.metaTitle || seo.metaDescription !== r.seo.metaDescription || seo.ogImageId !== r.seo.ogImageId;
    if (!slugChanged && !seoChanged) { this.open.set(null); return; }

    this.busy.set(true);
    this.note(r.work.id, null);
    let work = r.work;
    try {
      if (slugChanged) {
        try {
          await firstValueFrom(this.api.workSlug(r.work.id, slug));
          work = { ...work, slug };
          this.setRow(r.work.id, { ...r, work });
        } catch (err) {
          this.note(r.work.id, { text: `Address not changed: ${problemText(err)}`, bad: true });
          return;
        }
      }
      if (seoChanged) {
        try {
          await firstValueFrom(this.api.workSeo(r.work.id, {
            metaTitle: seo.metaTitle || null, metaDescription: seo.metaDescription || null, ogImageId: seo.ogImageId
          }));
          this.setRow(r.work.id, { work, seo, loadError: null });
        } catch (err) {
          this.note(r.work.id, { text: `${slugChanged ? 'Address changed; snippet' : 'Snippet'} not saved: ${problemText(err)}`, bad: true });
          return;
        }
      }
      this.open.set(null);
      this.note(r.work.id, { text: 'Saved.', bad: false });
    } finally {
      this.busy.set(false);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asTextarea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }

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
