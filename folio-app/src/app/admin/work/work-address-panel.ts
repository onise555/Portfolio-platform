import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MediaPicker } from '../shared/media-picker';
import { LIMITS, SiteApi, normaliseSlug, problemText } from '../site/site-api';
import { WorkItemDto } from './work-api';

interface Draft { slug: string; metaTitle: string; metaDescription: string; ogImageId: string | null }

/**
 * Search & address: the piece's own address and what search engines and shared links show for
 * it - the same two calls the Per-piece SEO screen makes (`PUT work/{id}/slug`, `PUT
 * work/{id}/seo`), here beside the piece they belong to.
 *
 * The address is sent only when it changed, and first, so a refused address leaves the snippet
 * unsent and the note says which failed. A published piece's old address keeps answering with a
 * permanent redirect to the new one; a draft's does not, and the panel says so before it is
 * saved. Edits survive the piece being read again after another panel saves.
 */
@Component({
  selector: 'folio-work-address',
  imports: [MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Search & address</h2>
      <label class="field"><span class="field__label">Address <em>/work/{{ slug() || '…' }}</em></span>
        <input class="input input--mono" [value]="draft().slug" (input)="patch({ slug: val($event) })" spellcheck="false" [attr.maxlength]="L.slugMax" /></label>
      @if (slugError(); as e) { <p class="note note--bad">{{ e }}</p> }
      @else if (slug() !== item().slug) {
        <p class="note">
          @if (item().state === 'Published') {
            The piece is published, so /work/{{ item().slug }} will keep working and send visitors to the new address.
          } @else {
            The piece is not published yet, so the old address is simply dropped.
          }
        </p>
      }
      <label class="field"><span class="field__label">Search title <em>{{ draft().metaTitle.length }} of {{ L.metaTitle }}; empty uses the piece's title</em></span>
        <input class="input" [value]="draft().metaTitle" (input)="patch({ metaTitle: val($event) })" [attr.maxlength]="L.metaTitle" /></label>
      <label class="field"><span class="field__label">Search description <em>{{ draft().metaDescription.length }} of {{ L.metaDescription }}; empty uses the summary</em></span>
        <textarea class="input input--area" rows="2" [value]="draft().metaDescription" (input)="patch({ metaDescription: val($event) })" [attr.maxlength]="L.metaDescription"></textarea></label>
      <div class="field"><span class="field__label">Social image <em>the picture a shared link shows; none uses the cover</em></span>
        <folio-media-picker [value]="draft().ogImageId" label="Social image for this piece" (picked)="patch({ ogImageId: $event?.id ?? null })" /></div>
      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      <div class="actions">
        <button class="button" type="button" (click)="save()" [disabled]="busy() || !dirty() || !!slugError()">Save search & address</button>
        @if (dirty()) {
          <span class="note">Unsaved changes.</span>
          <button class="button button--quiet" type="button" (click)="reset()" [disabled]="busy()">Undo</button>
        }
      </div>
    </section>
  `
})
export class WorkAddressPanel {
  private readonly api = inject(SiteApi);

  readonly item = input.required<WorkItemDto>();
  readonly saved = output<void>();

  readonly L = LIMITS;
  readonly draft = signal<Draft>({ slug: '', metaTitle: '', metaDescription: '', ogImageId: null });
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  private readonly base = signal<Draft | null>(null);

  readonly slug = computed(() => normaliseSlug(this.draft().slug));
  readonly slugError = computed(() => {
    const s = this.slug();
    if (s.length < LIMITS.slugMin) return `An address is at least ${LIMITS.slugMin} letters, digits or hyphens.`;
    if (s.length > LIMITS.slugMax) return `An address is at most ${LIMITS.slugMax} characters.`;
    return null;
  });
  readonly dirty = computed(() => {
    const b = this.base();
    const d = this.draft();
    return !!b && (this.slug() !== b.slug || d.metaTitle.trim() !== b.metaTitle || d.metaDescription.trim() !== b.metaDescription || d.ogImageId !== b.ogImageId);
  });

  constructor() {
    // A fresh read replaces the form only when nothing here is being edited.
    effect(() => {
      const w = this.item();
      untracked(() => {
        const next: Draft = { slug: w.slug, metaTitle: w.seo.metaTitle ?? '', metaDescription: w.seo.metaDescription ?? '', ogImageId: w.seo.ogImageId ?? null };
        if (!this.dirty()) this.draft.set(next);
        this.base.set(next);
      });
    });
  }

  patch(p: Partial<Draft>): void { this.draft.update(d => ({ ...d, ...p })); this.note.set(null); }
  reset(): void { const b = this.base(); if (b) this.draft.set(b); this.note.set(null); }

  async save(): Promise<void> {
    const b = this.base();
    if (!b || this.slugError()) return;
    const d = this.draft();
    const id = this.item().id;
    const slug = this.slug();
    const seoChanged = d.metaTitle.trim() !== b.metaTitle || d.metaDescription.trim() !== b.metaDescription || d.ogImageId !== b.ogImageId;
    this.busy.set(true);
    this.note.set(null);
    try {
      if (slug !== b.slug) {
        try {
          await firstValueFrom(this.api.workSlug(id, slug));
          this.base.set({ ...b, slug });
        } catch (e) {
          this.note.set({ text: `The address is not changed: ${problemText(e)}`, bad: true });
          return;
        }
      }
      if (seoChanged) {
        try {
          await firstValueFrom(this.api.workSeo(id, { metaTitle: d.metaTitle.trim() || null, metaDescription: d.metaDescription.trim() || null, ogImageId: d.ogImageId }));
        } catch (e) {
          this.note.set({ text: `${slug !== b.slug ? 'The address is changed, but the search text' : 'The search text'} is not saved: ${problemText(e)}`, bad: true });
          this.saved.emit();
          return;
        }
      }
      this.draft.set({ slug, metaTitle: d.metaTitle.trim(), metaDescription: d.metaDescription.trim(), ogImageId: d.ogImageId });
      this.base.set(this.draft());
      this.note.set({ text: 'Saved.', bad: false });
      this.saved.emit();
    } finally {
      this.busy.set(false);
    }
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }
}
