import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PublicPortfolio, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Media } from '../media/media';
import { AVAILABILITY, FACET, FACET_ICON, label } from './labels';

/**
 * The opening of Home - FRONTEND-DESIGN §8, composed from what the best personal sites do.
 *
 * The introduction is one sentence in the display face with the name set inside it, the way
 * Maggie Appleton's and Rauno Freiberg's are: a sentence is read, a name-and-title is scanned.
 * The title is the profession's - "Fullstack developer" - and the line under it is the
 * profession's headline, so a visitor who arrived on `?as=game` reads a game developer's
 * introduction. Then one small line of facts and two ways onward: the work, and a word.
 *
 * To the right, the face's work as covers, fanned, the leading discipline's piece in front.
 * There is no portrait yet, and for the default face three pictures say what the person does
 * before a word is read.
 */
@Component({
  selector: 'folio-hero',
  imports: [Media, Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = portfolio();
    <div class="hero__text">
      @if (avatar(); as a) {
        <folio-media class="hero__avatar" [ref]="a" sizes="72px" crop="1 / 1" [priority]="true" />
      }

      <h1 class="hero__sentence">
        <strong class="hero__name">{{ p.fullName }}.</strong>
        {{ ' ' }}<span class="hero__title" [style.view-transition-name]="'profession-title'">{{ title() }}</span>
      </h1>

      @if (headline(); as line) {
        <p class="hero__headline" [style.view-transition-name]="'profession-headline'">{{ line }}</p>
      }

      <p class="hero__facts">
        <span class="hero__availability" [class.hero__availability--closed]="p.availability === 'Unavailable'">
          <span class="hero__dot" aria-hidden="true"></span>{{ availability() }}
        </span>
        @if (p.availabilityNote) {
          <span class="hero__fact">{{ p.availabilityNote }}</span>
        }
        @if (p.location) {
          <span class="hero__fact"><folio-icon name="pin" />{{ p.location }}</span>
        }
      </p>

      <p class="hero__actions">
        <a class="hero__button hero__button--primary" routerLink="/work" queryParamsHandling="preserve">See the work <folio-icon name="arrow" /></a>
        <a class="hero__button" routerLink="/contact" queryParamsHandling="preserve"><folio-icon name="mail" />Get in touch</a>
      </p>
    </div>

    @if (fan().length > 0) {
      <div class="hero__fan" aria-label="Three kinds of work">
        @for (item of fan(); track item.id; let i = $index) {
          <a class="hero__card" [routerLink]="['/work', item.slug]" queryParamsHandling="preserve" [style.view-transition-name]="'fan-' + item.id" [attr.lang]="item.primaryLanguage">
            @if (item.coverImage; as cover) {
              <folio-media class="hero__cover" [ref]="asRef(cover)" sizes="(min-width: 1024px) 34vw, 90vw" crop="4 / 3" [priority]="i === fan().length - 1" />
            }
            <span class="hero__caption">
              <folio-icon [name]="facetIcon(item)" />
              <span class="hero__caption-kind">{{ facetLabel(item) }}</span>
              <span class="hero__caption-title">{{ item.title }}</span>
            </span>
          </a>
        }
      </div>
    }
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: var(--folio-space-6) var(--folio-space-6);
      padding-block: var(--folio-space-6) var(--folio-space-7);
      align-items: center;
    }

    @media (min-width: 1024px) {
      :host { grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); padding-block: var(--folio-space-7); }
    }

    .hero__text { display: grid; gap: var(--folio-space-4); align-content: start; }

    .hero__avatar { inline-size: 72px; border-radius: 50%; }

    /* One sentence. The name carries the weight; the headline continues it in the same face at
       the same size, so the eye reads through rather than stopping at a title. */
    .hero__sentence {
      font-size: var(--folio-step-4);
      line-height: 1.08;
      letter-spacing: -0.02em;
      max-inline-size: 22ch;
      text-wrap: balance;
    }
    .hero__name { font-weight: 400; }
    .hero__title { color: var(--folio-text-muted); }

    .hero__headline {
      margin: 0;
      font-size: var(--folio-step-1);
      line-height: 1.4;
      color: var(--folio-text);
      max-inline-size: 44ch;
      text-wrap: pretty;
    }

    .hero__facts {
      display: flex;
      flex-wrap: wrap;
      gap: var(--folio-space-2) var(--folio-space-4);
      align-items: center;
      margin: 0;
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
      max-inline-size: none;
    }
    .hero__availability {
      display: inline-flex; align-items: center; gap: 0.5em;
      color: var(--folio-accent);
      letter-spacing: 0.1em;
      text-transform: uppercase;
    }
    .hero__availability--closed { color: var(--folio-text-muted); }
    .hero__dot { inline-size: 8px; block-size: 8px; border-radius: 50%; background: currentColor; }
    .hero__fact { display: inline-flex; align-items: center; gap: 0.35em; }

    /* Two ways onward, FRONTEND-DESIGN §13: one filled, one quiet. Never three. */
    .hero__actions { display: flex; flex-wrap: wrap; gap: var(--folio-space-3); margin: var(--folio-space-2) 0 0; max-inline-size: none; }
    .hero__button {
      display: inline-flex; align-items: center; gap: 0.5em;
      padding: var(--folio-space-2) var(--folio-space-4);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      font-size: var(--folio-step-0);
      text-decoration: none;
      color: var(--folio-text);
      transition:
        background var(--folio-duration-small) var(--folio-ease),
        border-color var(--folio-duration-small) var(--folio-ease),
        color var(--folio-duration-small) var(--folio-ease);
    }
    .hero__button:hover { border-color: var(--folio-text); }
    .hero__button--primary { background: var(--folio-text); color: var(--folio-bg); border-color: var(--folio-text); }
    .hero__button--primary:hover { background: var(--folio-accent); border-color: var(--folio-accent); }
    .hero__button folio-icon { transition: translate var(--folio-duration-small) var(--folio-ease); }
    .hero__button--primary:hover folio-icon { translate: 0.2em 0; }

    /* The fan. Three cards in one box, each turned a little; the last in the DOM is the lead
       and sits in front. On hover a card straightens and lifts. Under reduced motion the
       durations are 1ms (tokens.css) and the cards simply swap. */
    .hero__fan {
      position: relative;
      aspect-ratio: 4 / 3;
      margin-inline: 6%;
    }
    .hero__card {
      position: absolute;
      inset: 0;
      display: block;
      border-radius: var(--folio-radius-2);
      overflow: hidden;
      background: var(--folio-surface);
      box-shadow:
        0 0 0 1px color-mix(in oklab, var(--folio-text) 8%, transparent),
        0 18px 40px -20px color-mix(in oklab, var(--folio-text) 45%, transparent);
      transform: rotate(var(--turn)) translate(var(--dx), var(--dy));
      transition:
        transform var(--folio-duration-large) var(--folio-ease),
        box-shadow var(--folio-duration-large) var(--folio-ease);
      text-decoration: none;
      color: var(--folio-bg);
    }
    /* Counted from the end, so the lead is straight whether it has two behind it or none. */
    .hero__card:nth-last-child(3) { --turn: -5deg; --dx: -9%; --dy: 5%; z-index: 1; }
    .hero__card:nth-last-child(2) { --turn: 4deg; --dx: 9%; --dy: -3%; z-index: 2; }
    .hero__card:nth-last-child(1) { --turn: 0deg; --dx: 0; --dy: 0; z-index: 3; }
    .hero__card:hover, .hero__card:focus-visible {
      --turn: 0deg; --dx: 0; --dy: -2%;
      z-index: 4;
      box-shadow:
        0 0 0 1px color-mix(in oklab, var(--folio-text) 12%, transparent),
        0 28px 56px -24px color-mix(in oklab, var(--folio-text) 55%, transparent);
    }
    .hero__cover { inline-size: 100%; block-size: 100%; }

    /* The caption sits on the picture's lower edge on a gradient, so the title reads on any
       photograph without a box. */
    /* Only the front card is captioned; the two behind are pictures until hovered, so the fan
       reads as one composition and not three labels. */
    .hero__card:not(:last-child):not(:hover):not(:focus-visible) .hero__caption { opacity: 0; }
    .hero__caption {
      transition: opacity var(--folio-duration-medium) var(--folio-ease);
      position: absolute;
      inset-inline: 0;
      inset-block-end: 0;
      display: grid;
      grid-template-columns: auto auto minmax(0, 1fr);
      align-items: baseline;
      gap: 0 0.5em;
      padding: var(--folio-space-5) var(--folio-space-3) var(--folio-space-3);
      background: linear-gradient(to top, rgb(0 0 0 / 0.65), rgb(0 0 0 / 0));
      color: #F2EFE9;
      font-size: var(--folio-step--1);
    }
    .hero__caption folio-icon { align-self: center; }
    .hero__caption-kind { letter-spacing: 0.1em; text-transform: uppercase; opacity: 0.8; }
    .hero__caption-title { font-family: var(--folio-font-display); font-size: var(--folio-step-1); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  `
})
export class Hero {
  readonly site = inject(SiteStore);

  readonly portfolio = input.required<PublicPortfolio>();

  readonly avatar = computed(() => {
    const id = this.portfolio().avatarId;
    return id ? this.site.media().get(id) ?? null : null;
  });

  readonly availability = computed(() => label(AVAILABILITY, this.portfolio().availability));

  /** Three pieces with covers, the lead last so it draws in front. */
  readonly fan = computed(() =>
    this.site.workByLens().filter(w => w.coverImage).slice(0, 3).reverse()
  );

  /** What stands beside the name: the face's title, or the profile's headline when there is no face. */
  readonly title = computed(() => this.site.profession()?.title ?? this.portfolio().headline ?? '');

  /** The line under it: the face's own headline, else the profile's when the face has none. */
  readonly headline = computed(() => {
    const face = this.site.profession();
    if (!face) return null;
    return face.headline ?? this.portfolio().headline ?? null;
  });

  facetIcon(item: WorkItemSummary) {
    return FACET_ICON[item.facets[0]] ?? 'link';
  }

  facetLabel(item: WorkItemSummary): string {
    return item.facets.map(f => label(FACET, f)).join(' · ');
  }

  /** A card's cover is a CoverImageDto; the media component draws a MediaRefDto. Same picture. */
  asRef(cover: NonNullable<WorkItemSummary['coverImage']>) {
    return {
      id: cover.id, kind: 'Image', url: cover.url, altText: cover.altText ?? null,
      width: cover.width ?? null, height: cover.height ?? null, placeholder: cover.placeholder ?? null,
      focalX: null, focalY: null, durationMs: null, variants: []
    };
  }
}

