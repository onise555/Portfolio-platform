import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, inject, input } from '@angular/core';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { MediaRef } from '../../core/api/models';
import { averageColor, toDataUrl } from '../../core/media/blurhash';
import { TPipe } from '../copy-pipe';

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
  imports: [TPipe],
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
        [attr.controls]="loop() ? null : ''"
        [attr.autoplay]="loop() || autostart() ? '' : null"
        [muted]="loop()"
        [loop]="loop()"
        [attr.preload]="loop() ? 'auto' : 'metadata'"
        playsinline
        [attr.aria-label]="videoLabel()">
        @for (c of m.captions ?? []; track c.language) {
          <track kind="subtitles" [src]="captionUrl(c.url)" [srclang]="c.language" [label]="c.label" />
        }
      </video>
    } @else {
      <picture>
        @for (source of sources(); track source.type) {
          <source [type]="source.type" [srcset]="source.srcset" [attr.sizes]="sizes()" />
        }
        <img
          [src]="src()"
          [attr.sizes]="sizes()"
          [alt]="m.altText ?? ''"
          [attr.width]="m.width"
          [attr.height]="m.height"
          [style.object-position]="focus()"
          [attr.loading]="priority() ? 'eager' : 'lazy'"
          [attr.fetchpriority]="priority() ? 'high' : null"
          decoding="async" />
      </picture>
    }
  `,
  styles: `
    /* Until the picture arrives its box is the sunk ground (or its own average colour). */
    :host {
      display: block;
      overflow: hidden;
      background-color: var(--folio-sunk);
      background-size: cover;
      background-position: center;
    }
    picture { display: contents; }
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
  /** A trailer on a stage: muted, looping, no controls - the picture moving, not a player. */
  readonly loop = input(false);
  /** Drawn after the reader pressed play on the poster: starts at once, with its controls. */
  readonly autostart = input(false);

  readonly isVideo = computed(() => this.ref().kind === 'Video');
  readonly src = computed(() => this.api.mediaUrl(this.ref().url));
  /** A subtitle track's address, on the API's origin like the video itself. */
  captionUrl(url: string): string { return this.api.mediaUrl(url); }
  /**
   * The frame drawn before a video plays: the poster the caller names (a film's own), else a
   * still the server encoded for the video itself - any image variant it carries, the widest - so
   * a clip in a block or a system note is a picture and not a black box. None when it has neither.
   */
  readonly poster = computed(() => {
    const own = this.posterUrl() ?? this.ref().posterUrl;
    if (own) return this.api.mediaUrl(own);
    if (!this.isVideo()) return null;
    const still = [...(this.ref().variants ?? [])]
      .filter(v => ['Jpeg', 'WebP', 'Avif'].includes(v.format))
      .sort((a, b) => b.width - a.width)[0];
    return still ? this.api.mediaUrl(still.url) : null;
  });

  /**
   * One `<source>` per encoding the server rendered, best first, each a `srcset` of its widths.
   * The browser takes the first type it can decode - AVIF, then WebP - and falls to the `<img>`
   * original when it decodes neither. The format is the field that decides this, which is why
   * a variant carries one.
   */
  readonly sources = computed(() => {
    const variants = this.ref().variants ?? [];
    const order = ['Avif', 'WebP', 'Jpeg'];
    const types: Record<string, string> = { Avif: 'image/avif', WebP: 'image/webp', Jpeg: 'image/jpeg' };
    return order
      .map(format => ({
        type: types[format],
        srcset: variants
          .filter(v => v.format === format)
          .sort((a, b) => a.width - b.width)
          .map(v => `${this.api.mediaUrl(v.url)} ${v.width}w`)
          .join(', ')
      }))
      .filter(s => s.srcset.length > 0);
  });

  /** "The Quiet Hour, 3 min 12 s" - the alt text with the running time a player cannot show before play. */
  readonly videoLabel = computed(() => {
    const { altText, durationMs } = this.ref();
    if (!durationMs) return altText ?? null;
    const total = Math.round(durationMs / 1000);
    const minutes = Math.floor(total / 60);
    const seconds = total % 60;
    const time = minutes > 0 ? `${minutes} min ${seconds} s` : `${seconds} s`;
    return altText ? `${altText}, ${time}` : time;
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
