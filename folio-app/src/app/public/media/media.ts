import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, inject, input } from '@angular/core';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { MediaRef } from '../../core/api/models';
import { averageColor, toDataUrl } from '../../core/media/blurhash';

/**
 * One resolved asset, drawn well.
 *
 * Everything FRONTEND-DESIGN §11 asks of a picture is on the `MediaRefDto` and nowhere else:
 * the aspect from width and height so the layout never shifts, the placeholder painted behind
 * the bytes while they arrive, the focal point as `object-position` so a crop keeps the face,
 * the alt text as written by the owner, and the encoded sizes as a `srcset`. A video gets
 * `<video>` with its poster and duration; nothing autoplays.
 *
 * `sizes` is the caller's to state, because only the layout knows how wide the slot is.
 */
@Component({
  selector: 'folio-media',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[style.aspect-ratio]': 'ratio()',
    '[style.background-color]': 'averageColor()',
    '[style.background-image]': 'placeholder()',
    '[class.media--video]': 'isVideo()'
  },
  template: `
    @let m = ref();
    @if (isVideo()) {
      <video
        [src]="src()"
        [attr.poster]="poster()"
        [attr.width]="m.width"
        [attr.height]="m.height"
        controls
        preload="metadata"
        playsinline
        [attr.aria-label]="m.altText"></video>
    } @else {
      <img
        [src]="src()"
        [attr.srcset]="srcset()"
        [attr.sizes]="sizes()"
        [alt]="m.altText ?? ''"
        [attr.width]="m.width"
        [attr.height]="m.height"
        [style.object-position]="focus()"
        [attr.loading]="priority() ? 'eager' : 'lazy'"
        [attr.fetchpriority]="priority() ? 'high' : null"
        decoding="async" />
    }
  `,
  styles: `
    :host {
      display: block;
      overflow: hidden;
      background-color: var(--folio-surface);
      background-size: cover;
      background-position: center;
    }
    img, video {
      inline-size: 100%;
      block-size: 100%;
      object-fit: cover;
    }
  `
})
export class Media {
  private readonly api = inject(PortfolioApi);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly ref = input.required<MediaRef>();
  /** The `sizes` attribute: how wide this slot is at each breakpoint. */
  readonly sizes = input('100vw');
  /** Above the fold: eager, high priority. One per page, and it is the hero's. */
  readonly priority = input(false);
  /** For a video: the poster to draw before play. Any resolved image ref's url. */
  readonly posterUrl = input<string | null>(null);
  /** A ratio the slot imposes - "1 / 1" for an avatar - instead of the asset's own. */
  readonly crop = input<string | null>(null);

  readonly isVideo = computed(() => this.ref().kind === 'Video');
  readonly src = computed(() => this.api.mediaUrl(this.ref().url));
  readonly poster = computed(() => (this.posterUrl() ? this.api.mediaUrl(this.posterUrl()!) : null));

  readonly srcset = computed(() => {
    const variants = this.ref().variants ?? [];
    if (variants.length === 0) return null;
    return variants.map(v => `${this.api.mediaUrl(v.url)} ${v.width}w`).join(', ');
  });

  readonly ratio = computed(() => {
    if (this.crop()) return this.crop();
    const { width, height } = this.ref();
    return width && height ? `${width} / ${height}` : null;
  });

  /**
   * The placeholder is a blurhash. Its average colour is painted on the server, so the first
   * HTML already holds the picture's own colour; the full blur is decoded in the browser, where
   * there is a canvas to decode it on. Nothing here waits on the image.
   */
  readonly averageColor = computed(() => {
    const p = this.ref().placeholder;
    return p ? averageColor(p) : null;
  });

  readonly placeholder = computed(() => {
    const p = this.ref().placeholder;
    if (!p || !this.inBrowser) return null;
    const url = toDataUrl(p);
    return url ? `url("${url}")` : null;
  });

  readonly focus = computed(() => {
    const { focalX, focalY } = this.ref();
    return focalX != null && focalY != null ? `${focalX * 100}% ${focalY * 100}%` : null;
  });
}
