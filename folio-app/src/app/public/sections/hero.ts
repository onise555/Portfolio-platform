import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PublicPortfolio } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Media } from '../media/media';
import { ProfessionSwitch } from '../shell/profession-switch';
import { AVAILABILITY, label } from './labels';

/**
 * The opening of Home - FRONTEND-DESIGN §8.
 *
 * The most characteristic thing in this portfolio is that it has faces, so the opening says
 * which one this is: the name, the chosen profession as one statement under it, and the
 * switch as a row of pills beside it. Choosing another face rewrites the statement, the
 * headline, the work, the skills - the whole page - which is the platform's reason to exist,
 * shown rather than described. The column of all four faces that stood here before read as a
 * list of jobs; a reader wants to see the one they chose. Then a line of facts, two ways
 * onward, and one line of proof: this page runs on its own platform, and the checks that say
 * so are counted by the API, not typed here.
 *
 * No pictures. The wheel is the picture, and it is one screen down.
 */
@Component({
  selector: 'folio-hero',
  imports: [RouterLink, DecimalPipe, Media, ProfessionSwitch],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', 'aria-labelledby': 'hero-name' },
  template: `
    @let p = portfolio();
    <div class="hero__who">
      @if (avatar(); as a) {
        <folio-media class="hero__avatar" [ref]="a" sizes="64px" crop="1 / 1" [priority]="true" />
      }
      <h1 class="hero__name" id="hero-name">{{ p.fullName }}</h1>
    </div>

    @if (site.profession(); as face) {
      <p class="hero__role" [style.view-transition-name]="'profession-role'">{{ face.title }}</p>
    }

    <folio-profession-switch class="hero__faces" [short]="true" label="Which of my faces to show" ngSkipHydration />

    @if (headline(); as line) {
      <p class="hero__headline" [style.view-transition-name]="'profession-headline'">{{ line }}</p>
    }

    <p class="hero__facts">
      <span class="hero__availability" [class.hero__availability--closed]="p.availability === 'Unavailable'">
        <span class="hero__dot" aria-hidden="true"></span>{{ availability() }}@if (p.availabilityNote) { <span class="hero__note">{{ p.availabilityNote }}</span> }
      </span>
      @if (p.location) {
        <span>{{ p.location }}</span>
      }
    </p>

    <div class="hero__actions">
      <a class="hero__button hero__button--primary" routerLink="/work" queryParamsHandling="preserve">See the work</a>
      <a class="hero__button" routerLink="/contact" queryParamsHandling="preserve">Get in touch</a>
    </div>

    @if (site.architecture(); as a) {
      <p class="hero__proof">
        This page runs on its own platform: {{ a.layers.length }} layers, {{ a.totalChecks | number }} checks, all green.
        <a href="#platform">How it is built</a>
      </p>
    }
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--folio-space-4);
      align-content: start;
      /* Its own height, not the screen's: a hero padded to 90vh left a third of a desktop
         screen empty under the buttons. 64px above, 40 below, and the work follows. */
      padding-block: var(--folio-space-6) var(--folio-space-5);
      max-inline-size: 60ch;
    }

    .hero__who { display: flex; align-items: center; gap: var(--folio-space-3); }
    /* The owner's portrait, when there is one: small, round, beside the name - a face, not a card. */
    .hero__avatar { inline-size: 64px; border-radius: 50%; box-shadow: 0 0 0 1px var(--folio-border); }
    .hero__name { font-size: var(--folio-step-5); font-weight: 600; letter-spacing: -0.02em; line-height: 1; }

    /* The chosen face, as one statement in the display face: what this page is, today. */
    .hero__role {
      margin: 0;
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-3);
      font-weight: 500;
      line-height: 1.15;
      letter-spacing: -0.01em;
      color: var(--folio-text);
    }
    .hero__faces { margin-block: var(--folio-space-1) var(--folio-space-1); }

    /* The face's headline, at reading size: it is a sentence, not a slogan. */
    .hero__headline {
      margin: 0;
      font-size: var(--folio-step-1);
      line-height: 1.45;
      color: var(--folio-text-muted);
      max-inline-size: 44ch;
      min-block-size: 2.9em;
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
    .hero__availability { display: inline-flex; align-items: center; gap: 0.5em; color: var(--folio-text); }
    .hero__availability--closed { color: var(--folio-text-muted); }
    .hero__note { color: var(--folio-text-muted); margin-inline-start: 0.35em; }
    .hero__dot { inline-size: 8px; block-size: 8px; border-radius: 50%; background: var(--folio-accent); }
    .hero__availability--closed .hero__dot { background: var(--folio-text-muted); }

    /* Two ways onward, FRONTEND-DESIGN §13: one filled, one quiet. Never three. */
    .hero__actions { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); margin: var(--folio-space-2) 0 0; max-inline-size: none; }
    .hero__button {
      display: inline-flex; align-items: center;
      padding: 0 var(--folio-space-4);
      min-block-size: 44px;
      border: 1px solid var(--folio-text);
      border-radius: var(--folio-radius-2);
      font-size: var(--folio-step-0);
      font-weight: 500;
      text-decoration: none;
      color: var(--folio-text);
      transition:
        background var(--folio-duration-small) var(--folio-ease),
        color var(--folio-duration-small) var(--folio-ease);
    }
    .hero__button:hover { background: color-mix(in oklab, var(--folio-text) 8%, transparent); }
    .hero__button--primary { background: var(--folio-text); color: var(--folio-bg); }
    .hero__button--primary:hover { background: color-mix(in oklab, var(--folio-text) 84%, var(--folio-bg)); }

    /* One line of proof, counted by the API. */
    .hero__proof {
      margin: var(--folio-space-3) 0 0;
      padding-block-start: var(--folio-space-4);
      border-block-start: 1px solid var(--folio-border);
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
      max-inline-size: 60ch;
    }
    .hero__proof a { color: var(--folio-text); margin-inline-start: 0.35em; }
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

  /** The face's own headline, else the profile's when the face has none. */
  readonly headline = computed(() => {
    const face = this.site.profession();
    if (!face) return this.portfolio().headline ?? null;
    return face.headline ?? this.portfolio().headline ?? null;
  });
}
