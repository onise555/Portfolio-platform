import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { PortfolioApi } from '../api/portfolio-api';
import { MediaRef, PublicSite, Seo } from '../api/models';

/**
 * `<head>` from a `SeoDto` and the owner's site settings. Runs on the server, so the first HTML a
 * crawler sees already carries all of it.
 *
 * FIELD-COVERAGE places here: a page's `metaTitle`, `metaDescription` and `ogImageId` (an
 * og:image resolved through the response's own media list, else the page's own picture); `<html lang>` from the language a
 * page was served in; an hreflang alternate per language the page really exists in; and from
 * `PublicSiteDto` the fallback title and description, og:site_name, the favicon, the default
 * og:image, the robots policy with the indexing switch, and the canonical host. The share card
 * says what it is (og:type, a piece being an article), where it lives (og:url, the canonical
 * address), in which language (og:locale) and how large X should draw it (twitter:card).
 */
/** Open Graph's locale is language_TERRITORY: "en_US", "ka_GE". */
function ogLocale(code: string): string {
  const known: Record<string, string> = { en: 'en_US', ka: 'ka_GE', ru: 'ru_RU', de: 'de_DE', fr: 'fr_FR' };
  return known[code] ?? code;
}

@Injectable({ providedIn: 'root' })
export class SeoWriter {
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly document = inject(DOCUMENT);
  private readonly api = inject(PortfolioApi);

  private settings: PublicSite | null = null;
  /** A page sent to one person - a share link - closes itself whatever the site says. */
  private pageClosed = false;

  /** The owner's settings, once, for every page after. */
  site(settings: PublicSite | null): void {
    this.settings = settings;
    if (!settings) return;

    this.meta.updateTag({ property: 'og:site_name', content: settings.siteName });
    if (settings.favicon) this.link('icon', this.api.mediaUrl(settings.favicon.url));
    this.robots();
  }

  /**
   * The page's own head. `home` marks the one page whose title is the site's own: the owner's
   * default title stands there before the name does.
   */
  write(
    seo: Seo | null | undefined,
    fallback: { title: string; description?: string | null; home?: boolean; image?: MediaRef | null; type?: 'website' | 'article' | 'profile' },
    media?: ReadonlyMap<string, MediaRef>
  ): void {
    const s = this.settings;
    const title = seo?.metaTitle || (fallback.home ? s?.defaultMetaTitle : null) || fallback.title;
    const description = seo?.metaDescription || fallback.description || s?.defaultMetaDescription || '';

    this.title.setTitle(title);
    this.meta.updateTag({ name: 'description', content: description });
    this.meta.updateTag({ property: 'og:title', content: title });
    this.meta.updateTag({ property: 'og:description', content: description });
    this.meta.updateTag({ property: 'og:type', content: fallback.type ?? 'website' });

    // The page's own og:image, else the page's own picture - a piece's cover, the owner's
    // portrait - and only then the site's default: a link to a film should preview the film.
    const own = seo?.ogImageId ? media?.get(seo.ogImageId) ?? null : null;
    const image = own ?? (fallback.image?.kind === 'Video' ? null : fallback.image) ?? s?.defaultOgImage ?? null;
    if (image) {
      this.meta.updateTag({ property: 'og:image', content: this.absolute(this.api.mediaUrl(image.url)) });
      // A size or alt the last page's picture had must not be left describing this one.
      if (image.width) this.meta.updateTag({ property: 'og:image:width', content: String(image.width) });
      else this.meta.removeTag("property='og:image:width'");
      if (image.height) this.meta.updateTag({ property: 'og:image:height', content: String(image.height) });
      else this.meta.removeTag("property='og:image:height'");
      if (image.altText) this.meta.updateTag({ property: 'og:image:alt', content: image.altText });
      else this.meta.removeTag("property='og:image:alt'");
    } else {
      for (const p of ['og:image', 'og:image:width', 'og:image:height', 'og:image:alt']) this.meta.removeTag(`property='${p}'`);
    }
    // X reads the og: tags for the words and the picture, and this one for the card's size.
    this.meta.updateTag({ name: 'twitter:card', content: image ? 'summary_large_image' : 'summary' });
  }

  language(locale: string | null | undefined): void {
    if (locale) this.document.documentElement.setAttribute('lang', locale);
  }

  /** A page that was sent to one person is not for the index. */
  noindex(on: boolean): void {
    this.pageClosed = on;
    this.robots();
  }

  /**
   * The canonical address of this page and its alternates: one per language it exists in, the
   * owner's own at the plain address and every other at `?lang=`, and `x-default` at the plain one.
   * `path` is the route without its query; `languages` lists the page's own (owner's first), so a
   * piece with no Georgian version names no Georgian alternate.
   */
  addresses(path: string, languages: readonly string[], served: string | null): void {
    for (const el of Array.from(this.document.head.querySelectorAll('link[rel="alternate"][hreflang]'))) el.remove();

    const own = languages[0] ?? null;
    const at = (code: string | null) => this.absolute(code && code !== own ? `${path}?lang=${encodeURIComponent(code)}` : path);

    this.link('canonical', at(served));
    // The share card names the same address, and the language the page was served in.
    this.meta.updateTag({ property: 'og:url', content: at(served) });
    const shown = served ?? own ?? 'en';
    this.meta.updateTag({ property: 'og:locale', content: ogLocale(shown) });
    for (const el of Array.from(this.document.head.querySelectorAll('meta[property="og:locale:alternate"]'))) el.remove();
    for (const code of languages) if (code !== shown) this.meta.addTag({ property: 'og:locale:alternate', content: ogLocale(code) });
    if (languages.length < 2) return;
    for (const code of languages) this.alternate(code, at(code));
    this.alternate('x-default', at(own));
  }

  private robots(): void {
    const s = this.settings;
    const closed = this.pageClosed || (s !== null && (!s.indexingEnabled || s.robots === 'Deny'));
    if (closed) this.meta.updateTag({ name: 'robots', content: 'noindex, nofollow' });
    else this.meta.removeTag("name='robots'");
  }

  /** The owner's canonical host when one is set, else the address the page was asked for. */
  private absolute(path: string): string {
    if (/^https?:\/\//.test(path)) return path;
    const host = this.settings?.canonicalHost;
    const origin = host ? `https://${host}` : this.document.location?.origin ?? '';
    return `${origin}${path.startsWith('/') ? '' : '/'}${path}`;
  }

  private link(rel: string, href: string): void {
    let el = this.document.head.querySelector(`link[rel="${rel}"]`) as HTMLLinkElement | null;
    if (!el) {
      el = this.document.createElement('link');
      el.setAttribute('rel', rel);
      this.document.head.appendChild(el);
    }
    el.setAttribute('href', href);
    // The shell's own favicon says image/x-icon; the owner's is whatever they uploaded.
    el.removeAttribute('type');
  }

  private alternate(hreflang: string, href: string): void {
    const el = this.document.createElement('link');
    el.setAttribute('rel', 'alternate');
    el.setAttribute('hreflang', hreflang);
    el.setAttribute('href', href);
    this.document.head.appendChild(el);
  }
}
