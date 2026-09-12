import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { PublicPortfolio } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Icon } from 'design';
import { Media } from '../media/media';
import { AVAILABILITY, label } from './labels';

/**
 * The opening of Home - FRONTEND-DESIGN §8.
 *
 * Not a section: it has no `SectionKind`, cannot be hidden or moved, and reads the profile
 * rather than a section. The name is the largest thing on the page and sits against the left
 * edge; the standfirst under it changes with the lens, which is the thesis made visible in
 * the first second. The avatar is small and in the rail, never a hero image.
 */
@Component({
  selector: 'folio-hero',
  imports: [Media, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = portfolio();
    <div class="hero__rail">
      @if (avatar(); as a) {
        <folio-media class="hero__avatar" [ref]="a" sizes="96px" crop="1 / 1" [priority]="true" />
      }
      <p class="hero__availability" [class.hero__availability--closed]="p.availability === 'Unavailable'">
        <span class="hero__dot" aria-hidden="true"></span>
        {{ availability() }}
      </p>
      @if (p.availabilityNote) {
        <p class="hero__note">{{ p.availabilityNote }}</p>
      }
      @if (p.location) {
        <p class="hero__location"><folio-icon name="pin" />{{ p.location }}</p>
      }
    </div>

    <div class="hero__body">
      <h1 class="hero__name">{{ p.fullName }}</h1>
      @if (p.headline) {
        <p class="hero__headline">{{ p.headline }}</p>
      }
      <p class="hero__standfirst">{{ standfirst() }}</p>
    </div>
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: var(--folio-space-4) var(--folio-space-5);
      padding-block: var(--folio-space-6) var(--folio-space-7);
    }

    /* The name against the left edge and wide; the rail - avatar, availability, place - to
       the right, narrow. Below 1024 the rail comes first so the availability is the first
       thing read, which is what a recruiter on a phone wants. */
    @media (min-width: 1024px) {
      :host { grid-template-columns: minmax(0, 9fr) minmax(0, 3fr); }
      .hero__rail { order: 2; padding-block-start: var(--folio-space-3); justify-items: end; text-align: end; }
      .hero__body { order: 1; }
    }

    .hero__rail { display: grid; gap: var(--folio-space-2); align-content: start; }

    .hero__avatar {
      inline-size: 96px;
      border-radius: 50%;
      margin-block-end: var(--folio-space-2);
    }

    .hero__availability {
      display: flex;
      align-items: center;
      gap: var(--folio-space-2);
      margin: 0;
      font-size: var(--folio-step--1);
      letter-spacing: 0.12em;
      text-transform: uppercase;
      color: var(--folio-accent);
    }

    .hero__dot {
      inline-size: 8px;
      block-size: 8px;
      border-radius: 50%;
      background: currentColor;
    }

    .hero__availability--closed { color: var(--folio-text-muted); }

    .hero__note, .hero__location {
      margin: 0;
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
    }
    .hero__location { display: inline-flex; align-items: center; gap: 0.35em; }

    .hero__name { max-inline-size: 14ch; }

    .hero__headline {
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-2);
      line-height: 1.2;
      color: var(--folio-text);
      margin-block: var(--folio-space-4) 0;
      max-inline-size: 30ch;
      text-wrap: balance;
    }

    .hero__standfirst {
      font-size: var(--folio-step-0);
      color: var(--folio-text-muted);
      margin-block: var(--folio-space-3) 0;
      max-inline-size: 52ch;
      view-transition-name: standfirst;
    }
  `
})
export class Hero {
  private readonly site = inject(SiteStore);

  readonly portfolio = input.required<PublicPortfolio>();

  readonly avatar = computed(() => {
    const id = this.portfolio().avatarId;
    return id ? this.site.media().get(id) ?? null : null;
  });

  readonly availability = computed(() => label(AVAILABILITY, this.portfolio().availability));

  /**
   * §7: the standfirst is the one line that changes with the lens. A recruiter reads the
   * availability and the one-line summary; an engineer reads the stack; a client reads what
   * was delivered. The stack and the outcomes come from the skills and the work, which is why
   * the words are computed here rather than stored.
   */
  readonly standfirst = computed(() => {
    const p = this.portfolio();
    const lens = this.site.lens();
    const primary = p.skills.filter(s => s.tier === 'Primary').map(s => s.technologyName).filter((n): n is string => !!n);

    switch (lens) {
      case 'Engineer':
        return primary.length > 0
          ? `Works in ${joinNatural(primary.slice(0, 5))}.`
          : 'The stack, the decisions, and the systems behind each piece.';
      case 'Client':
        return 'Shipped work, with what it did for the people who commissioned it.';
      default:
        return `${label(AVAILABILITY, p.availability)}${p.location ? `, from ${p.location}` : ''}.`;
    }
  });
}

function joinNatural(parts: string[]): string {
  if (parts.length <= 1) return parts.join('');
  return `${parts.slice(0, -1).join(', ')} and ${parts[parts.length - 1]}`;
}
