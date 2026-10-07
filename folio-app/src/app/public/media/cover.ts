import { CoverImage, MediaVariantRef } from '../../core/api/models';
import { averageColor, toDataUrl } from '../../core/media/blurhash';

/** One encoding of a picture as a `<source>` wants it: the type, and its widths as a srcset. */
export interface PictureSource { type: string; srcset: string }

/** A cover as the design library's card and ring draw it: no API shapes past this point. */
export interface CardCover {
  url: string;
  alt: string;
  width: number | null;
  height: number | null;
  sources: PictureSource[];
  /** The placeholder's average colour, painted on the server too. */
  color: string | null;
  /** The decoded blur as a data URL; the browser's only, where there is a canvas. */
  blur: string | null;
}

const ORDER = ['Avif', 'WebP', 'Jpeg'];
const TYPES: Record<string, string> = { Avif: 'image/avif', WebP: 'image/webp', Jpeg: 'image/jpeg' };

/**
 * The encoded sizes as `<source>` elements, best first: the browser takes the first type it can
 * decode and falls to the original when it decodes none. Shared by `folio-media` and the cards.
 */
export function pictureSources(variants: readonly MediaVariantRef[] | null | undefined): PictureSource[] {
  const all = variants ?? [];
  return ORDER
    .map(format => ({
      type: TYPES[format],
      srcset: all
        .filter(v => v.format === format)
        .sort((a, b) => a.width - b.width)
        .map(v => `${v.url} ${v.width}w`)
        .join(', ')
    }))
    .filter(s => s.srcset.length > 0);
}

/**
 * A work item's cover for a card. The summary's cover will carry its encoded sizes
 * (`variants`, as a `MediaRefDto` does) once the API sends them; until then the card has the
 * original and its size, and the srcset appears by itself the day the field does.
 */
export function cardCover(cover: CoverImage | null | undefined, inBrowser: boolean): CardCover | null {
  if (!cover) return null;
  const variants = (cover as CoverImage & { variants?: MediaVariantRef[] | null }).variants;
  const hash = cover.placeholder ?? null;
  return {
    url: cover.url,
    alt: cover.altText ?? '',
    width: cover.width ?? null,
    height: cover.height ?? null,
    sources: pictureSources(variants),
    color: hash ? averageColor(hash) : null,
    blur: hash && inBrowser ? toDataUrl(hash) : null
  };
}
