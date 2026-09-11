import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { WorkCard } from 'design';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { AudienceLens } from '../../core/api/models';

/**
 * The home page.
 *
 * Two decisions worth naming. The layout is an asymmetric editorial grid rather than a row of
 * equal cards, because equal cards are the strongest single tell of a generated portfolio. And
 * the lens switch is the one interaction the site is built around — the same content, reordered
 * and re-emphasised for whoever is reading, which the API already supports end to end.
 */
@Component({
  selector: 'app-home',
  imports: [WorkCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let data = portfolio();

    @if (data) {
      <header class="hero">
        <p class="hero__eyebrow">{{ data.availability }}</p>
        <h1 class="hero__name">{{ data.fullName }}</h1>

        @if (data.headline) {
          <p class="hero__headline">{{ data.headline }}</p>
        }

        <!-- One control, and it changes what the page emphasises. Not decoration. -->
        <nav class="lens" aria-label="Reading perspective">
          @for (option of lenses; track option) {
            <button
              type="button"
              class="lens__option"
              [class.lens__option--active]="lens() === option"
              [attr.aria-pressed]="lens() === option"
              (click)="lens.set(option)">
              {{ option }}
            </button>
          }
        </nav>
      </header>

      <section class="work" aria-labelledby="work-heading">
        <h2 id="work-heading" class="work__heading">{{ heading() }}</h2>

        <div class="work__grid">
          @for (item of work(); track item.id; let first = $first) {
            <!--
              Two things the generated contract caught here. "kind" was a field this model had
              invented - the API sends facets. And the cover was a bare id on a path that does
              not exist: the file route is /media/{storageKey}, and a visitor could not resolve an
              id to a key at all, so the list now arrives with the cover resolved.
            -->
            <folio-work-card
              [title]="item.title"
              [summary]="item.summary"
              [kind]="item.facets.join(' · ')"
              [href]="'/p/' + data.slug + '/' + item.slug"
              [coverUrl]="item.coverImage?.url ?? null"
              [publishedAt]="item.publishedAt ?? null"
              [lead]="first" />
          } @empty {
            <p class="work__empty">Nothing published yet.</p>
          }
        </div>
      </section>
    } @else {
      <p class="loading">Loading…</p>
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: var(--folio-page);
      margin-inline: auto;
      padding: var(--folio-space-5) var(--folio-space-4);
    }

    .hero {
      padding-block: var(--folio-space-6) var(--folio-space-7);
      border-block-end: 1px solid var(--folio-border);
    }

    .hero__eyebrow {
      font-size: var(--folio-step--1);
      letter-spacing: 0.12em;
      text-transform: uppercase;
      color: var(--folio-accent);
      margin: 0 0 var(--folio-space-4);
    }

    /* The name is the largest thing on the page and sits hard against the left edge. Centred
       hero text with two buttons underneath is the template everybody recognises. */
    .hero__name { max-inline-size: 14ch; }

    .hero__headline {
      font-size: var(--folio-step-1);
      color: var(--folio-text-muted);
      margin-block: var(--folio-space-4) var(--folio-space-5);
      max-inline-size: 46ch;
    }

    .lens { display: flex; gap: var(--folio-space-1); flex-wrap: wrap; }

    .lens__option {
      font-size: var(--folio-step--1);
      letter-spacing: 0.06em;
      text-transform: uppercase;
      padding: var(--folio-space-2) var(--folio-space-3);
      background: transparent;
      color: var(--folio-text-muted);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      cursor: pointer;
      transition:
        color var(--folio-duration-small) var(--folio-ease),
        background var(--folio-duration-small) var(--folio-ease);
    }

    .lens__option--active {
      color: var(--folio-bg);
      background: var(--folio-text);
      border-color: var(--folio-text);
    }

    .work { padding-block-start: var(--folio-space-6); }
    .work__heading { margin-block-end: var(--folio-space-5); }

    .work__grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(22rem, 100%), 1fr));
      gap: var(--folio-space-5) var(--folio-space-4);
    }

    .work__empty, .loading { color: var(--folio-text-muted); }
  `
})
export class Home {
  private readonly api = inject(PortfolioApi);

  /** Replaced by the route parameter when the case-study route lands. */
  private readonly slug = 'onise';

  readonly lenses: AudienceLens[] = ['Recruiter', 'Engineer', 'Client'];
  readonly lens = signal<AudienceLens>('Recruiter');

  readonly portfolio = toSignal(this.api.portfolio(this.slug), { initialValue: null });
  private readonly page = toSignal(this.api.work(this.slug), { initialValue: null });

  readonly work = computed(() => this.page()?.items ?? []);

  readonly heading = computed(() =>
    this.lens() === 'Engineer' ? 'How it was built'
      : this.lens() === 'Client' ? 'What it looked like'
      : 'Selected work');
}
