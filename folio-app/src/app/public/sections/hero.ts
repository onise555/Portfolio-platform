import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PublicPortfolio, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Media } from '../media/media';
import { LensSwitch } from '../shell/lens-switch';
import { AVAILABILITY, FACET, FACET_ICON, label } from './labels';

/**
 * The opening of Home - FRONTEND-DESIGN §8, composed from what the best personal sites do.
 *
 * The introduction is one sentence in the display face with the name set inside it, the way
 * Maggie Appleton's and Rauno Freiberg's are: a sentence is read, a name-and-title is scanned.
 * Under it, one small line of facts - availability, when, where - and then the lens, placed
 * beside the text it changes (Lee Robinson's "Default / Long" toggle sits exactly there), with
 * the line that changes under it so the change is seen.
 *
 * To the right, the three practices as three covers, fanned. There is no portrait yet, and a
 * portrait would say less: the thesis is one person doing three kinds of work, and three
 * pictures say it before a word is read. The lead for the current lens sits in front; switch
 * the lens and a different piece comes forward, which is the whole site in one gesture.
 */
@Component({
  selector: 'folio-hero',
  imports: [Media, Icon, LensSwitch, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = portfolio();
    <div class="hero__text">
      @if (avatar(); as a) {
        <folio-media class="hero__avatar" [ref]="a" sizes="72px" crop="1 / 1" [priority]="true" />
      }

      <h1 class="hero__sentence">
        <strong class="hero__name">{{ p.fullName }}.</strong>
        @if (p.headline) {
          {{ ' ' }}<span class="hero__headline">{{ p.headline }}</span>
        }
      </h1>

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

      <div class="hero__lens">
        <span class="hero__lens-label">Read this as</span>
        <folio-lens-switch />
      </div>
      <p class="hero__standfirst" [attr.data-lens]="site.lens()">{{ standfirst() }}</p>
    </div>

    @if (fan().length > 0) {
      <div class="hero__fan" aria-label="Three kinds of work">
        @for (item of fan(); track item.id; let i = $index) {
          <a class="hero__card" [routerLink]="['/work', item.slug]" [style.view-transition-name]="'fan-' + item.id" [attr.lang]="item.primaryLanguage">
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
    .hero__headline { color: var(--folio-text-muted); }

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

    .hero__lens { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-3); margin-block-start: var(--folio-space-2); }
    .hero__lens-label { font-size: var(--folio-step--1); letter-spacing: 0.1em; text-transform: uppercase; color: var(--folio-text-muted); }

    .hero__standfirst {
      margin: 0;
      font-size: var(--folio-step-0);
      color: var(--folio-text);
      max-inline-size: 48ch;
      view-transition-name: standfirst;
    }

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
    .hero__card:nth-child(1) { --turn: -5deg; --dx: -9%; --dy: 5%; z-index: 1; }
    .hero__card:nth-child(2) { --turn: 4deg; --dx: 9%; --dy: -3%; z-index: 2; }
    .hero__card:nth-child(3) { --turn: 0deg; --dx: 0; --dy: 0; z-index: 3; }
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

  /**
   * §7: the line that changes with the lens. A recruiter reads the availability and the one-line
   * summary; an engineer the stack; a client what was delivered. The stack comes from the
   * skills, which is why the words are computed here rather than stored.
   */
  readonly standfirst = computed(() => {
    const p = this.portfolio();
    const primary = p.skills.filter(s => s.tier === 'Primary').map(s => s.technologyName).filter((n): n is string => !!n);
    const lead = this.site.workByLens()[0];

    switch (this.site.lens()) {
      case 'Engineer':
        return primary.length > 0
          ? `Works in ${joinNatural(primary.slice(0, 5))}. The stack and the decisions first${lead ? ` - start with ${lead.title}` : ''}.`
          : 'The stack, the decisions, and the systems behind each piece.';
      case 'Client':
        return `What was delivered, and what it did for the people who commissioned it${lead ? ` - start with ${lead.title}` : ''}.`;
      default:
        return `${label(AVAILABILITY, p.availability)}. The most recent work first${lead ? ` - start with ${lead.title}` : ''}.`;
    }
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

function joinNatural(parts: string[]): string {
  if (parts.length <= 1) return parts.join('');
  return `${parts.slice(0, -1).join(', ')} and ${parts[parts.length - 1]}`;
}
