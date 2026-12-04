import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CertificateEntry, MediaRef, PortfolioSection } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Brand, Icon, brandKeyOf } from 'design';
import { Media } from '../media/media';
import { SECTION_TITLES } from './labels';
import { TPipe } from '../copy-pipe';

/**
 * `SectionKind.Certificates`, as rows on one list: the issuer's mark at the left (the brand in
 * its own colours, its letter when the set has none), the title - a link to the credential when
 * there is one - with the issuer and the disciplines as its facts, the date on the right. A
 * certificate with a picture of itself says "View", and the picture opens in the browser's own
 * modal dialog: focus kept inside, Escape closes, focus back on "View" after.
 */
@Component({
  selector: 'folio-certificates-section',
  imports: [RouterLink, Media, DatePipe, Icon, Brand, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'ordered().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <header class="section__head">
      <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? (title | t) }}</h2>
    </header>

    <div class="section__body">
      <ul class="rows spec-items">
        @for (c of shown(); track $index) {
          <li class="row">
            <folio-brand class="row__logo" [icon]="brandKeyOf(c.issuer)" [name]="c.issuer" />
            <h3 class="row__title">
              @if (c.credentialUrl) {
                <a [href]="c.credentialUrl" rel="noopener" target="_blank">{{ c.title }}<folio-icon class="row__external" name="external" /></a>
              } @else {
                {{ c.title }}
              }
            </h3>
            <p class="row__meta">
              <span>{{ c.issuer }}</span>
              @if (c.credentialId) { <span>{{ c.credentialId }}</span> }
              @for (d of disciplines(c); track d) { <span>{{ d }}</span> }
              @if (image(c); as img) {
                <span><button type="button" class="row__action" (click)="view(c, img)" [attr.aria-label]="'View the certificate: ' + c.title"><folio-icon name="image" />{{ 'View' | t }}</button></span>
              }
            </p>
            <p class="row__date"><time [attr.datetime]="c.issuedOn">{{ c.issuedOn | date: 'MMM yyyy' }}</time></p>
          </li>
        }
      </ul>
      @if (teaser() && ordered().length > shown().length) {
        <a class="section__more" routerLink="/about" fragment="section-{{ section().key }}" queryParamsHandling="preserve">
          {{ 'All' | t }} {{ ordered().length }} {{ 'certificates' | t }} <folio-icon name="arrow" />
        </a>
      }
    </div>

    <dialog #viewer class="viewer" aria-labelledby="cert-viewer-title" (close)="closed()" (click)="backdrop($event)">
      @if (open(); as o) {
        <div class="viewer__frame">
          <header class="viewer__head">
            <h2 class="viewer__title" id="cert-viewer-title">{{ o.title }}</h2>
            <button type="button" class="folio-button folio-button--small" (click)="close()"><folio-icon name="close" />{{ 'Close' | t }}</button>
          </header>
          <folio-media class="viewer__picture" [ref]="o.ref" sizes="(min-width: 960px) 900px, 100vw" />
          <p class="viewer__caption">{{ o.issuer }} · <time [attr.datetime]="o.issuedOn">{{ o.issuedOn | date: 'd MMMM yyyy' }}</time></p>
        </div>
      }
    </dialog>
  `,
  styles: `
    .viewer {
      inline-size: min(100vw - 2 * var(--folio-space-3), 960px);
      max-block-size: calc(100dvh - 2 * var(--folio-space-3));
      padding: var(--folio-space-3);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      background: var(--folio-surface);
      color: var(--folio-text);
      box-shadow: var(--folio-shadow-float);
    }
    .viewer::backdrop { background: color-mix(in oklab, var(--folio-text-title) 72%, transparent); }
    .viewer__frame { display: grid; gap: var(--folio-space-3); }
    .viewer__head { display: flex; align-items: center; justify-content: space-between; gap: var(--folio-space-3); }
    .viewer__title { margin: 0; font-size: var(--folio-step-0); font-weight: 600; color: var(--folio-text-title); }
    .viewer__picture { max-block-size: 74dvh; border-radius: var(--folio-radius-media); background: var(--folio-sunk); }
    .viewer__picture ::ng-deep img { object-fit: contain; }
    .viewer__caption { margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class CertificatesSection {
  readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly entries = input.required<readonly CertificateEntry[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Certificates;
  readonly teaser = computed(() => this.density() === 'teaser');

  readonly ordered = computed(() =>
    this.entries().filter(c => this.site.shows(c.disciplineIds)).sort((a, b) => (b.issuedOn ?? '').localeCompare(a.issuedOn ?? ''))
  );

  readonly shown = computed(() => (this.teaser() ? this.ordered().slice(0, 2) : this.ordered()));

  image(c: CertificateEntry) {
    return c.imageId ? this.site.media().get(c.imageId) ?? null : null;
  }

  /** The issuer's name as a brand key: its mark when the set has one, its letter when not. */
  brandKeyOf = brandKeyOf;

  disciplines(c: CertificateEntry): string[] {
    return this.site.disciplineNames(c.disciplineIds);
  }

  // ---- the lightbox ----------------------------------------------------------------------

  private readonly viewer = viewChild<ElementRef<HTMLDialogElement>>('viewer');
  readonly open = signal<(CertificateEntry & { ref: MediaRef }) | null>(null);
  private opener: HTMLElement | null = null;

  view(c: CertificateEntry, ref: MediaRef): void {
    const dialog = this.viewer()?.nativeElement;
    if (!dialog) return;
    this.opener = dialog.ownerDocument.activeElement as HTMLElement | null;
    this.open.set({ ...c, ref });
    dialog.showModal();
  }

  close(): void {
    this.viewer()?.nativeElement.close();
  }

  closed(): void {
    this.open.set(null);
    this.opener?.focus();
    this.opener = null;
  }

  /** A click on the dark around the picture closes it, as a click outside any dialog does. */
  backdrop(e: MouseEvent): void {
    if (e.target === this.viewer()?.nativeElement) this.close();
  }
}
