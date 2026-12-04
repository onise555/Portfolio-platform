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

  /** The formatter for the site's IANA time zone, when the API sends one and the browser knows it. */
  private readonly zone = computed(() => {
    const tz = (this.site.settings() as (PublicSite & { timeZone?: string | null }) | null)?.timeZone?.trim();
    return tz ? formatterFor(tz) : null;
  });

  readonly clock = computed(() => {
    // The minute first: the template asks for the clock during hydration, and reading the zone
    // then built its formatter inside the very task that hydrates the page.
    const now = this.now();
    if (!now) return null;
    const format = this.zone();
    if (!format) return null;
    const parts = format.formatToParts(now);
    const of = (type: Intl.DateTimeFormatPartTypes) => parts.find(p => p.type === type)?.value ?? '';
    const offset = of('timeZoneName').replace(/^GMT/, 'UTC').replace(/^UTC$/, 'UTC+0');
    return { time: `${of('hour')}:${of('minute')}`, offset, iso: now.toISOString() };
  });

  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      let timer: ReturnType<typeof setTimeout> | undefined;
      let idle: number | undefined;
      const tick = () => {
        // The formatter here, in the idle callback's own task, not in the change detection the
        // new minute sets off, where it joined whatever else that pass drew.
        this.zone();
        const now = new Date();
        this.now.set(now);
        timer = setTimeout(tick, 60_000 - (now.getSeconds() * 1000 + now.getMilliseconds()) + 50);
      };
      // The first minute when the page is idle rather than inside hydration: the zone's rules load
      // with the first formatter, and on a throttled phone that alone held the main thread ~40 ms.
      if (typeof requestIdleCallback === 'function') idle = requestIdleCallback(tick, { timeout: 2000 });
      else timer = setTimeout(tick, 0);
      destroy.onDestroy(() => {
        clearTimeout(timer);
        if (idle !== undefined) cancelIdleCallback(idle);
      });
    });
  }
}

/**
 * One formatter per zone for the whole page, kept: building one loads the zone's rules, and every
 * clock on a page - the footer, the menu, a portrait's caption, Contact's fact - built three a
 * minute, each of them. One gives the hour, the minute and the offset ("GMT+4", "GMT+5:30"),
 * exactly as the two it replaces did. Null for a zone the browser does not know.
 */
const formatters = new Map<string, Intl.DateTimeFormat | null>();

function formatterFor(tz: string): Intl.DateTimeFormat | null {
  if (!formatters.has(tz)) {
    let made: Intl.DateTimeFormat | null = null;
    try {
      made = new Intl.DateTimeFormat('en-GB', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23', timeZone: tz, timeZoneName: 'shortOffset' });
    } catch {
      made = null;
    }
    formatters.set(tz, made);
  }
  return formatters.get(tz) ?? null;
}
