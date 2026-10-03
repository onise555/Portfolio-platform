import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { PortfolioApi } from '../api/portfolio-api';
import { MediaRef, Seo } from '../api/models';

/**
 * `<head>` from a `SeoDto`. FIELD-COVERAGE places `metaTitle`, `metaDescription` and
 * `ogImageId` here: a title, a description, an og:image resolved through the response's own
 * media list, and `<html lang>` from the portfolio's default locale. Runs on the server, so
 * the first HTML a crawler sees already carries them.
 */
@Injectable({ providedIn: 'root' })
export class SeoWriter {
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly document = inject(DOCUMENT);
  private readonly api = inject(PortfolioApi);

  write(seo: Seo | null | undefined, fallback: { title: string; description?: string | null }, media?: ReadonlyMap<string, MediaRef>): void {
    const title = seo?.metaTitle || fallback.title;
    const description = seo?.metaDescription || fallback.description || '';

    this.title.setTitle(title);
    this.meta.updateTag({ name: 'description', content: description });
    this.meta.updateTag({ property: 'og:title', content: title });
    this.meta.updateTag({ property: 'og:description', content: description });

    const image = seo?.ogImageId ? media?.get(seo.ogImageId) : null;
    if (image) {
      this.meta.updateTag({ property: 'og:image', content: this.api.mediaUrl(image.url) });
      if (image.width) this.meta.updateTag({ property: 'og:image:width', content: String(image.width) });
      if (image.height) this.meta.updateTag({ property: 'og:image:height', content: String(image.height) });
      if (image.altText) this.meta.updateTag({ property: 'og:image:alt', content: image.altText });
    } else {
      this.meta.removeTag("property='og:image'");
    }
  }

  language(locale: string | null | undefined): void {
    if (locale) this.document.documentElement.setAttribute('lang', locale);
  }

  /** A page that was sent to one person is not for the index. */
  noindex(on: boolean): void {
    if (on) this.meta.updateTag({ name: 'robots', content: 'noindex, nofollow' });
    else this.meta.removeTag("name='robots'");
  }
}
