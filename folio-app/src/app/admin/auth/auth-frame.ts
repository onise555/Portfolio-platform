import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { SiteStore } from '../../core/site/site';

/**
 * The frame the signed-out screens stand in - sign in, forgotten password, new password.
 *
 * Two parts on a wide screen: on the left a quiet panel with the portfolio's name over one thin
 * rule, so the owner knows whose door this is; on the right the form. A phone shows only the form,
 * with the name above it. The name is the one the public header uses (the portfolio's, else the
 * site settings', else the one this browser remembers) and "Folio" when none is known yet.
 * Nothing here acts: the form is projected in and keeps every behaviour of its own.
 */
@Component({
  selector: 'folio-auth-frame',
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="frame">
      <aside class="frame__brand">
        <div class="frame__mark">
          <p class="frame__name">{{ name() }}</p>
          <span class="frame__rule" aria-hidden="true"></span>
        </div>
        <a class="frame__back" routerLink="/"><folio-icon name="home" />Back to the site</a>
      </aside>
      <div class="frame__main">
        <div class="frame__col">
          <p class="frame__name frame__name--top">{{ name() }}</p>
          <ng-content />
        </div>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; }
    .frame { min-block-size: 100svh; display: grid; grid-template-columns: minmax(0, 1fr); background: var(--folio-bg); }
    @media (min-width: 960px) { .frame { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); } }

    .frame__brand { display: none; }
    @media (min-width: 960px) {
      .frame__brand {
        display: flex; flex-direction: column; justify-content: space-between; gap: var(--folio-space-5);
        padding: var(--folio-space-6) var(--folio-space-5);
        background: var(--folio-raised);
        border-inline-end: 1px solid var(--folio-border);
      }
    }
    .frame__mark { display: grid; gap: var(--folio-space-3); align-content: start; }
    .frame__name { margin: 0; font-family: var(--folio-font-display); font-weight: 600; color: var(--folio-text-title); letter-spacing: -0.015em; text-wrap: balance; }
    .frame__brand .frame__name { font-size: var(--folio-step-4); line-height: 1.05; max-inline-size: 14ch; }
    .frame__rule { display: block; inline-size: 48px; block-size: 1px; background: var(--folio-text-title); }
    .frame__back {
      align-self: flex-start; display: inline-flex; align-items: center; gap: 8px; min-block-size: 44px;
      color: var(--folio-text-muted); font-size: 0.9375rem; font-weight: 500; text-decoration: none;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .frame__back folio-icon { font-size: 18px; }
    .frame__back:hover { color: var(--folio-accent); }
    .frame__back:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1, 4px); }

    .frame__main { display: grid; place-items: center; padding: var(--folio-space-5) var(--folio-space-3); }
    @media (min-width: 600px) { .frame__main { padding: var(--folio-space-6) var(--folio-space-4); } }
    .frame__col { inline-size: min(100%, 26rem); display: grid; gap: var(--folio-space-4); }
    .frame__name--top { font-size: var(--folio-step-1); line-height: 1.2; }
    @media (min-width: 960px) { .frame__name--top { display: none; } }
  `
})
export class AuthFrame {
  private readonly site = inject(SiteStore);
  readonly name = computed(() => this.site.ownerName() || 'Folio');
}

/**
 * The form inside the frame, shared by the three screens: a white panel on the bone page, the
 * title, its lead, the fields, a full-width primary action and the quiet ways out under it.
 */
export const GATE_STYLES = `
  .gate__form { inline-size: 100%; gap: var(--folio-space-3); }
  @media (min-width: 600px) { .gate__form { padding: var(--folio-space-5) var(--folio-space-4) var(--folio-space-4); } }
  .gate__head { display: grid; gap: var(--folio-space-2); margin-block-end: var(--folio-space-1); }
  .gate__title { font-size: var(--folio-step-3); line-height: 1.1; color: var(--folio-text-title); }
  .gate__head .screen__lead, .gate__head .note { font-size: 0.9375rem; }
  .gate__submit { inline-size: 100%; margin-block-start: var(--folio-space-1); }
  .gate__problem, .gate__done { padding: 10px 14px; border-radius: var(--folio-radius-control, 8px); }
  .gate__problem { background: var(--admin-danger-soft); }
  .gate__done { background: var(--admin-ok-soft); }
  .gate__ways { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--folio-space-2); }
  .gate__link {
    display: inline-flex; align-items: center; min-block-size: 44px;
    font-size: 0.875rem; font-weight: 500; color: var(--folio-text-muted); text-decoration: none;
    transition: color var(--folio-duration-small) var(--folio-ease);
  }
  .gate__link--button { padding: 0; border: 0; background: none; font-family: inherit; cursor: pointer; }
  .gate__link:hover { color: var(--folio-accent); }
  .gate__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1, 4px); }
`;
