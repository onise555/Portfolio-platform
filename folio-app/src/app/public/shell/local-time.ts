import { ChangeDetectionStrategy, Component, DestroyRef, afterNextRender, computed, inject, input, signal } from '@angular/core';
import { PublicSite } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';

/**
 * Where the owner is and what time it is there: "Tbilisi 14:32 GMT+4", minutes only, live.
 *
 * The city is the first part of the profile's location. The clock needs the site's time zone,
 * which the owner sets in Site settings; the public site read carries it as `timeZone` once the
 * API sends it, and until then the line is the city alone rather than a guess. The time is the
 * browser's to draw - the server's minute would be stale by the time the page is read, and a
 * different minute in the hydrated markup is a mismatch - so the server renders the city, and the
 * clock appears after the first paint and turns over on the minute.
 */
@Component({
  selector: 'folio-local-time',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (city() || clock()) {
      <span class="lt">@if (city(); as c) {<span>{{ c }}</span>}@if (clock(); as t) {<time [attr.datetime]="t.iso">{{ t.time }}@if (withNow()) { {{ nowWord() }}}</time>@if (offset() && t.offset) {<span>{{ t.offset }}</span>}}</span>
    }
  `,
  styles: `
    /* The words take the type of where they stand - the mono caption, the footer's meta line, a fact. */
    :host { display: inline-flex; min-inline-size: 0; }
    .lt { display: inline; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .lt > * + *::before { content: '·'; margin-inline: 0.5em; }
  `
})
export class LocalTime {
  private readonly site = inject(SiteStore);
  private readonly now = signal<Date | null>(null);

  /** "· UTC+4" after the time - the footer and the menu; the portrait's caption goes without. */
  readonly offset = input(true);
  /** "now" after the time - Contact's fact reads "Tbilisi · 14:32 now". */
  readonly withNow = input(false, { alias: 'now' });
  readonly nowWord = computed(() => (this.site.language() === 'ka' ? 'ახლა' : 'now'));

  readonly city = computed(() => (this.site.portfolio()?.location ?? '').split(',')[0].trim() || null);

  /** The site's IANA time zone, when the API sends one and the browser knows it. */
  private readonly zone = computed(() => {
    const tz = (this.site.settings() as (PublicSite & { timeZone?: string | null }) | null)?.timeZone?.trim();
    if (!tz) return null;
    try { new Intl.DateTimeFormat('en', { timeZone: tz }); return tz; } catch { return null; }
  });

  readonly clock = computed(() => {
    const now = this.now();
    const tz = this.zone();
    if (!now || !tz) return null;
    const time = new Intl.DateTimeFormat('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false, timeZone: tz }).format(now);
    const offset = (new Intl.DateTimeFormat('en-US', { timeZone: tz, timeZoneName: 'shortOffset' })
      .formatToParts(now).find(p => p.type === 'timeZoneName')?.value ?? '').replace(/^GMT/, 'UTC').replace(/^UTC$/, 'UTC+0');
    return { time, offset, iso: now.toISOString() };
  });

  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      let timer: ReturnType<typeof setTimeout> | undefined;
      const tick = () => {
        const now = new Date();
        this.now.set(now);
        timer = setTimeout(tick, 60_000 - (now.getSeconds() * 1000 + now.getMilliseconds()) + 50);
      };
      tick();
      destroy.onDestroy(() => clearTimeout(timer));
    });
  }
}
