import { DecimalPipe, isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, InjectionToken, PLATFORM_ID, computed, effect, inject, input, signal,
  viewChild
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { Subscription } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { MediaRef, PublicPortfolio } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { cardCover } from '../media/cover';
import { Media } from '../media/media';
import { AVAILABILITY, FACET, label } from './labels';
import { TPipe } from '../copy-pipe';

/**
 * Provided by a page whose hero shows the lead piece (Home): the work band below then knows the
 * picture has been seen and does not repeat it inline on its first row.
 */
export const HERO_SHOWS_LEAD = new InjectionToken<boolean>('HERO_SHOWS_LEAD');

/** Words that make a face, a practice or a lens an engineer's. */
const ENGINEERING = /\b(engineer\w*|back-?end|full-?stack|front-?end|software|devops|platform|systems?)\b/i;

/**
 * Whether this reader is an engineer, by what they told the site: the Engineer lens, or a face
 * (`?as=`) whose title or leading practice is engineering. Home shows how the site is built - the
 * hero's line of proof, the platform section - only to them; everyone else has the footer's link.
 */
export function forEngineers(site: SiteStore): boolean {
  if (site.lens() === 'Engineer') return true;
  const face = site.profession();
  if (!face) return false;
  // The owner names the face's audience; the words are only a guess for a face that has none.
  if (face.lens) return face.lens === 'Engineer';
  if (ENGINEERING.test(face.slug) || ENGINEERING.test(face.title)) return true;
  const lead = face.disciplineIds[0];
  const practice = lead ? site.discipline(lead) : null;
  return !!practice && ENGINEERING.test(practice);
}

/** The bio's opening, a sentence or two, as one short paragraph. */
function teaser(text: string | null | undefined, max = 220): string | null {
  const bio = text?.trim();
  if (!bio) return null;
  const sentences = bio.split(/(?<=[.!?…])\s+/);
  let out = sentences[0];
  for (const s of sentences.slice(1)) {
    if ((out + ' ' + s).length > max) break;
    out += ' ' + s;
  }
  if (out.length <= max + 40) return out;
  const cut = out.slice(0, max);
  return cut.slice(0, cut.lastIndexOf(' ')) + '…';
}

/**
 * The opening of Home - FRONTEND-DESIGN §8, as the owner decided it on 2026-10-08.
 *
 * The thesis is the display line: the face's headline, at display size, tight. Above it, small,
 * who says it - the name and the position they hold now (the current one this face shows). Under
 * it one short paragraph from the bio, the availability as one line with its live dot and the
 * city, and two ways onward. The face's own title is not repeated: the header's face menu says
 * it. On a wide screen the lead piece - the first the owner pinned - stands at the right, its
 * cover or, when the piece has a film and the reader's settings allow, the film itself, muted and
 * looping; on a phone it follows the words.
 *
 * The hero sits on Home's dark band; its colours are the tokens the band re-declares, nothing of
 * its own. Its height is its content's. With `portfolio` null it draws its own outline - the same
 * boxes at the same sizes - so nothing moves when the words arrive.
 */
@Component({
  selector: 'folio-hero',
  imports: [RouterLink, DecimalPipe, Icon, Media, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', 'aria-labelledby': 'hero-title', '[class.hero--solo]': 'solo()' },
  template: `
    @if (portfolio(); as p) {
      <div class="hero__text">
        <h1 class="hero__title" id="hero-title">
          @if (thesis() !== p.fullName) {
            <span class="hero__who"><span class="hero__name">{{ p.fullName }}</span>@if (role(); as r) {<span class="hero__role"> — {{ r }}</span>}</span>
          }
          <span class="hero__thesis" [style.view-transition-name]="'profession-headline'">{{ thesis() }}</span>
        </h1>

        @if (lede(); as text) {
          <p class="hero__lede">{{ text }}</p>
        }

        <p class="hero__meta">
          <span class="hero__availability" [class.hero__availability--closed]="p.availability === 'Unavailable'">
            <span class="hero__dot" aria-hidden="true"></span>{{ p.availabilityNote || availability() }}
          </span>
          @if (p.location) {
            <span class="hero__place">{{ p.location }}</span>
          }
        </p>

        <div class="hero__actions">
          <a class="folio-button folio-button--primary" routerLink="/work" [queryParams]="site.carried()">{{ 'See the work' | t }}</a>
          <a class="folio-button folio-button--secondary" routerLink="/contact" [queryParams]="site.carried()">{{ 'Get in touch' | t }}</a>
        </div>

        @if (engineer() && site.architecture(); as a) {
          <p class="hero__proof">
            <span>{{ 'This page runs on its own platform: {layers} layers, {checks} checks.' | t: { layers: a.layers.length, checks: (a.totalChecks | number) } }}</span>
            <a class="folio-link" routerLink="/architecture" [queryParams]="site.carried()">{{ 'How this site is built' | t }} <folio-icon name="arrow" /></a>
          </p>
        }
      </div>

      @if (portrait(); as a) {
        <!-- The owner's picture, when there is one: the portrait card beside the words (FRONTEND-DESIGN §8). -->
        <figure class="hero__visual hero__visual--portrait">
          <div class="hero__frame hero__frame--portrait"><folio-media [ref]="a" sizes="(min-width: 960px) 40vw, 100vw" [priority]="true" /></div>
        </figure>
      } @else if (visualState() === 'loading') {
        <div class="hero__visual" aria-hidden="true"><div class="hero__frame folio-skeleton"></div><span class="hero__caption-sk folio-skeleton"></span></div>
      } @else if (lead(); as l) {
        <figure class="hero__visual">
          <a class="hero__frame" [routerLink]="['/work', l.item.slug]" [queryParams]="site.carried()" tabindex="-1" aria-hidden="true"
             [style.background-color]="l.cover.color" [style.background-image]="l.cover.blur ? 'url(&quot;' + l.cover.blur + '&quot;)' : null">
            @if (film(); as f) {
              <video #film class="hero__film" [src]="f.url" [attr.poster]="l.cover.url" muted loop playsinline autoplay preload="metadata"
                     [attr.width]="l.cover.width" [attr.height]="l.cover.height" (loadedmetadata)="start()"></video>
            } @else {
              <picture>
                @for (s of l.cover.sources; track s.type) {
                  <source [type]="s.type" [srcset]="s.srcset" sizes="(min-width: 960px) 40vw, 100vw" />
                }
                <img [src]="l.cover.url" [alt]="l.cover.alt" [attr.width]="l.cover.width" [attr.height]="l.cover.height"
                     sizes="(min-width: 960px) 40vw, 100vw" loading="eager" fetchpriority="high" decoding="async" />
              </picture>
            }
          </a>
          <figcaption class="hero__caption">
            <a [routerLink]="['/work', l.item.slug]" [queryParams]="site.carried()">{{ l.item.title }}</a>
            @for (m of l.meta; track $index) { <span>{{ m }}</span> }
            @if (film()) {
              <button type="button" class="hero__play folio-button folio-button--ghost folio-button--small folio-button--icon"
                      [attr.aria-label]="playing() ? ('Pause the film' | t) : ('Play the film' | t)" (click)="toggle()">
                <folio-icon [name]="playing() ? 'pause' : 'play'" />
              </button>
            }
          </figcaption>
        </figure>
      }
    } @else {
      <!-- The hero's own outline while the portfolio is on its way: the same boxes, the same sizes. -->
      <div class="hero__text" aria-hidden="true">
        <div class="hero__title">
          <span class="folio-skeleton sk-who"></span>
          <span class="folio-skeleton sk-thesis"></span>
          <span class="folio-skeleton sk-thesis sk-thesis--short"></span>
        </div>
        <span class="folio-skeleton sk-lede"></span>
        <span class="folio-skeleton sk-meta"></span>
        <div class="hero__actions"><span class="folio-skeleton sk-button"></span><span class="folio-skeleton sk-button"></span></div>
      </div>
      <div class="hero__visual" aria-hidden="true"><div class="hero__frame folio-skeleton"></div><span class="hero__caption-sk folio-skeleton"></span></div>
    }
  `,
  styles: `
    /* Its own height, not the screen's: content, then the band's padding. */
    :host {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: 40px;
      align-items: center;
      padding-block: 40px 64px;
    }
    @media (min-width: 960px) {
      :host { grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); column-gap: 48px; padding-block: 72px 96px; }
    }

    .hero__text { display: grid; gap: 24px; justify-items: start; min-inline-size: 0; }

    .hero__title { display: grid; gap: 16px; margin: 0; font: inherit; letter-spacing: normal; inline-size: 100%; }
    .hero__who {
      display: block;
      font-family: var(--folio-font-text);
      font-size: var(--folio-step-0);
      font-weight: 500;
      line-height: 1.4;
      color: var(--folio-text-muted);
    }
    .hero__name { color: var(--folio-text-title); font-weight: 600; }

    /* The display line: once per page, 36px on a phone to 52 on a desktop, tight. */
    .hero__thesis {
      display: block;
      font-family: var(--folio-font-display);
      font-size: clamp(2.25rem, 1.45rem + 2.4vw, 3.25rem);
      font-weight: 600;
      line-height: 1.05;
      letter-spacing: -0.03em;
      color: var(--folio-text-title);
      text-wrap: balance;
      max-inline-size: 20ch;
    }

    .hero__lede {
      margin: 0;
      max-inline-size: 52ch;
      font-size: var(--folio-step-1);
      line-height: 1.5;
      color: var(--folio-text-muted);
    }

    /* Availability and the city, one line of meta. */
    .hero__meta {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 4px 12px;
      margin: 0;
      max-inline-size: none;
      font-size: var(--folio-step--1);
      line-height: 1.4;
      color: var(--folio-text-muted);
    }
    .hero__availability { display: inline-flex; align-items: center; gap: 10px; color: var(--folio-text); }
    .hero__availability--closed { color: var(--folio-text-muted); }
    .hero__dot { inline-size: 8px; block-size: 8px; flex-shrink: 0; border-radius: 50%; background: var(--folio-horizon-glow); }
    .hero__availability--closed .hero__dot { background: var(--folio-text-faint); }
    .hero__place::before { content: '·'; margin-inline-end: 12px; color: var(--folio-text-faint); }

    .hero__actions { display: flex; flex-wrap: wrap; gap: 12px; margin-block-start: 8px; }

    .hero__proof {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 4px 12px;
      margin: 8px 0 0;
      padding-block-start: 24px;
      border-block-start: 1px solid var(--folio-border);
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
      max-inline-size: 60ch;
    }

    /* ---- the lead piece ------------------------------------------------------------------- */
    .hero__visual { display: grid; gap: 12px; margin: 0; min-inline-size: 0; }
    .hero__frame {
      display: block;
      position: relative;
      aspect-ratio: 16 / 9;
      overflow: hidden;
      border-radius: var(--folio-radius-media);
      background-color: var(--folio-sunk);
      background-size: cover;
      background-position: center;
    }
    @media (min-width: 960px) { .hero__frame { aspect-ratio: 4 / 5; } }
    .hero__frame--portrait { aspect-ratio: 4 / 5; }
    .hero__frame--portrait folio-media { display: block; inline-size: 100%; block-size: 100%; }
    .hero__frame picture { display: contents; }
    .hero__frame img, .hero__film {
      inline-size: 100%;
      block-size: 100%;
      object-fit: cover;
      transition: scale var(--folio-duration-large) var(--folio-ease);
    }
    .hero__visual:hover .hero__frame img, .hero__visual:hover .hero__film { scale: var(--folio-hover-scale); }

    /* The caption in the meta face: the title, then what and when. */
    .hero__caption {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0 10px;
      min-block-size: 36px;
      font-family: var(--folio-font-mono);
      font-size: 0.8125rem;
      line-height: 1.4;
      color: var(--folio-text-faint);
      font-variant-numeric: tabular-nums;
    }
    .hero__caption a { color: var(--folio-text-title); font-weight: 500; text-decoration: none; }
    .hero__caption a:hover { color: var(--folio-accent); }
    .hero__caption span::before { content: '·'; margin-inline-end: 10px; }
    .hero__play { margin-inline-start: auto; }
    .hero__caption-sk { block-size: 36px; inline-size: 60%; }
    .hero__frame.folio-skeleton { background-color: var(--folio-raised); background-size: 40% 100%, auto; }

    /* ---- the outline ------------------------------------------------------------------------ */
    .sk-who { block-size: 1.4em; inline-size: min(22rem, 70%); }
    .sk-thesis { block-size: calc(clamp(2.25rem, 1.45rem + 2.4vw, 3.25rem) * 1.05); inline-size: min(36rem, 100%); }
    .sk-thesis--short { inline-size: min(22rem, 70%); margin-block-start: -12px; }
    .sk-lede { block-size: calc(var(--folio-step-1) * 3); inline-size: min(32rem, 100%); }
    .sk-meta { block-size: 1.4em; inline-size: min(20rem, 80%); }
    .sk-button { block-size: var(--folio-control-height); inline-size: 8.5rem; border-radius: var(--folio-radius-control); }
  `
})
export class Hero {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  /** Null draws the hero's outline while the portfolio is on its way. */
  readonly portfolio = input.required<PublicPortfolio | null>();

  readonly engineer = computed(() => forEngineers(this.site));

  readonly availability = computed(() => label(AVAILABILITY, this.portfolio()?.availability));

  /** The face's own headline, else the profile's; the name when there is neither. */
  readonly thesis = computed(() => {
    const p = this.portfolio();
    return this.site.profession()?.headline || p?.headline || p?.fullName || '';
  });

  /** The position held now that this face shows: "Backend Engineer, Lumen Studio". */
  readonly role = computed(() => {
    const p = this.portfolio();
    const now = p?.experience.find(e => !e.end && this.site.shows(e.disciplineIds));
    if (!now) return null;
    return now.company ? `${now.role}, ${now.company}` : now.role;
  });

  /** The bio's opening; the profile's headline when there is no bio and it is not the thesis. */
  readonly lede = computed(() => {
    const p = this.portfolio();
    if (!p) return null;
    return teaser(this.site.faceBio() ?? p.bio) ?? (p.headline && p.headline !== this.thesis() ? p.headline : null);
  });

  /** The owner's picture, resolved through the response's own media list; the lead piece stands in without one. */
  readonly portrait = computed(() => {
    const p = this.portfolio();
    return p?.avatarId ? p.media.find(m => m.id === p.avatarId) ?? null : null;
  });
  /** The lead piece: the face's first, pinned first - the same order as the work below. */
  readonly lead = computed(() => {
    const item = this.site.workByLens()[0];
    const cover = item ? cardCover(item.coverImage, this.inBrowser) : null;
    if (!item || !cover) return null;
    const year = item.publishedAt ? item.publishedAt.slice(0, 4) : '';
    const kind = item.facets.map(f => label(FACET, f)).join(', ');
    return { item, cover, meta: [kind, year].filter(Boolean) };
  });

  /** Loading while the work is on its way; then the piece, or nothing and the words take the width. */
  readonly visualState = computed(() => (this.site.workState() === 'loading' ? 'loading' : this.lead() ? 'ready' : 'none'));
  readonly solo = computed(() => !!this.portfolio() && !this.portrait() && this.visualState() === 'none');

  // ---- the film, when the lead piece has one -------------------------------------------------

  readonly film = signal<MediaRef | null>(null);
  readonly playing = signal(true);
  private readonly video = viewChild<ElementRef<HTMLVideoElement>>('film');

  constructor() {
    let read: Subscription | null = null;
    inject(DestroyRef).onDestroy(() => read?.unsubscribe());

    // In the browser only, once the cover is on screen: whether the lead piece has a film to
    // loop in its place. Not when the reader asked for less motion or less data - the cover is
    // the poster, and it is already there.
    effect(() => {
      const slug = this.lead()?.item.slug ?? null;
      const lang = this.site.language();
      read?.unsubscribe();
      this.film.set(null);
      if (!this.inBrowser || !slug || !this.motionAllowed()) return;
      read = this.api.workItem(this.site.slug, slug, lang).subscribe({
        next: w => this.film.set(w.media.find(m => m.kind === 'Video') ?? null),
        error: () => this.film.set(null)
      });
    });
  }

  private motionAllowed(): boolean {
    const nav = globalThis.navigator as (Navigator & { connection?: { saveData?: boolean } }) | undefined;
    if (nav?.connection?.saveData) return false;
    return !globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  }

  start(): void {
    const v = this.video()?.nativeElement;
    if (!v) return;
    v.muted = true;
    void v.play().then(() => this.playing.set(true), () => this.playing.set(false));
  }

  toggle(): void {
    const v = this.video()?.nativeElement;
    if (!v) return;
    if (v.paused) { void v.play(); this.playing.set(true); }
    else { v.pause(); this.playing.set(false); }
  }
}
