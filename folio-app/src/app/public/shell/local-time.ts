import { ChangeDetectionStrategy, Component, DestroyRef, afterNextRender, computed, inject, signal } from '@angular/core';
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
      <span class="lt">
        @if (city(); as c) { <span>{{ c }}</span> }
        @if (clock(); as t) { <time [attr.datetime]="t.iso">{{ t.time }}</time><span>{{ t.offset }}</span> }
      </span>
    }
  `,
  styles: `
    :host { display: inline-flex; min-inline-size: 0; }
    .lt {
      display: inline-flex;
      gap: 0.5em;
      font-family: var(--folio-font-mono);
      font-size: 0.75rem;
      line-height: 1.2;
      letter-spacing: 0;
      color: var(--folio-text-faint);
      font-variant-numeric: tabular-nums;
      white-space: nowrap;
    }
  `
})
export class LocalTime {
  private readonly site = inject(SiteStore);
  private readonly now = signal<Date | null>(null);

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
    const offset = new Intl.DateTimeFormat('en-US', { timeZone: tz, timeZoneName: 'shortOffset' })
      .formatToParts(now).find(p => p.type === 'timeZoneName')?.value ?? '';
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
