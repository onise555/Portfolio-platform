import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { MediaRef } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Media } from '../../public/media/media';

/**
 * The frame the signed-out screens stand in - sign in, forgotten password, new password.
 *
 * Two parts on a wide screen. On the left a scene: the owner's portrait (else the lead piece's
 * cover, else the ink) with the portfolio's name over it, its right edge cut on a slant - the
 * stroke of a slash - so the door is unmistakably this site's. On the right the form, standing
 * in a 26rem column. A phone shows only the form, with the name above it.
 *
 * The form is a card with two faces. The front is projected in as usual; a second piece of
 * content marked `back` is the other face, and `flipped` turns the card over (rotateY 180°, the
 * far face hidden until it comes round) - sign in on the front, the forgotten-password form on
 * the back, so the owner never leaves the page. The face that is turned away is `inert`, so
 * neither the tab key nor a screen reader lands on it. Under reduced motion the card simply
 * shows the other face.
 */
@Component({
  selector: 'folio-auth-frame',
  imports: [RouterLink, Icon, Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="frame">
      <aside class="frame__scene" aria-hidden="true">
        @if (picture(); as m) {
          <folio-media class="frame__picture" [ref]="m" sizes="(min-width: 960px) 42vw, 100vw" [priority]="true" />
        }
        <div class="frame__shade"></div>
        <div class="frame__words">
          <p class="frame__name">{{ name() }}</p>
          <span class="frame__rule"></span>
        </div>
      </aside>

      <div class="frame__main">
        <a class="frame__back" routerLink="/"><folio-icon name="chevron-left" />Back to the site</a>
        <div class="frame__col">
          <p class="frame__name frame__name--top">{{ name() }}</p>
          <div class="flip" [class.flip--back]="flipped()">
            <div class="flip__face flip__face--front" [attr.inert]="flipped() ? '' : null"><ng-content /></div>
            <div class="flip__face flip__face--back" [attr.inert]="flipped() ? null : ''"><ng-content select="[back]" /></div>
          </div>
        </div>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; }
    .frame { min-block-size: 100svh; display: grid; grid-template-columns: minmax(0, 1fr); background: var(--folio-bg); }
    @media (min-width: 960px) { .frame { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); } }

    /* ---- the scene: the picture, the name, the slant ---------------------------------------- */
    .frame__scene { display: none; }
    @media (min-width: 960px) {
      .frame__scene {
        position: relative;
        display: block;
        overflow: hidden;
        background: var(--folio-text-title);
        clip-path: polygon(0 0, 100% 0, calc(100% - 88px) 100%, 0 100%);
      }
    }
    .frame__picture { position: absolute; inset: 0; }
    .frame__picture ::ng-deep img { inline-size: 100%; block-size: 100%; object-fit: cover; }
    .frame__shade { position: absolute; inset: 0; background: linear-gradient(180deg, rgb(0 0 0 / 0.05) 50%, rgb(0 0 0 / 0.62) 100%); }
    .frame__words { position: absolute; inset-inline-start: 40px; inset-block-end: 40px; inline-size: calc(100% - 160px); display: grid; gap: 14px; }
    .frame__name { margin: 0; font-weight: 600; color: var(--folio-text-title); letter-spacing: -0.02em; text-wrap: balance; }
    .frame__scene .frame__name { font-size: clamp(1.75rem, 1.2rem + 1.4vw, 2.5rem); line-height: 1.05; max-inline-size: 14ch; color: #FFFFFF; }
    .frame__rule { display: block; inline-size: 48px; block-size: 2px; background: #FFFFFF; }

    /* ---- the form's column --------------------------------------------------------------- */
    .frame__main { display: grid; grid-template-rows: auto minmax(0, 1fr); gap: 24px; padding: 16px 20px 40px; }
    @media (min-width: 600px) { .frame__main { padding: 24px 40px 56px; } }
    .frame__back {
      justify-self: start; display: inline-flex; align-items: center; gap: 4px; min-block-size: 44px;
      color: var(--folio-text-muted); font-size: 0.875rem; font-weight: 500; text-decoration: none;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .frame__back folio-icon { inline-size: 16px; block-size: 16px; vertical-align: 0; }
    .frame__back:hover { color: var(--folio-text-title); }
    .frame__back:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: var(--folio-radius-1, 4px); }

    .frame__col { place-self: center stretch; inline-size: min(100%, 26rem); justify-self: center; display: grid; gap: 20px; perspective: 1600px; }
    .frame__name--top { font-size: 1.125rem; line-height: 1.2; }
    @media (min-width: 960px) { .frame__name--top { display: none; } }

    /* ---- the card's two faces ------------------------------------------------------------- */
    .flip { display: grid; transform-style: preserve-3d; transition: transform 700ms var(--folio-ease); }
    .flip--back { transform: rotateY(180deg); }
    .flip__face { grid-area: 1 / 1; backface-visibility: hidden; -webkit-backface-visibility: hidden; min-inline-size: 0; }
    .flip__face--back { transform: rotateY(180deg); }
    @media (prefers-reduced-motion: reduce) { .flip { transition: none; } }
  `
})
export class AuthFrame {
  private readonly site = inject(SiteStore);
  readonly name = computed(() => this.site.ownerName() || 'Folio');

  /** Turn the card over to the `back` content. */
  readonly flipped = input(false);

  /** The scene's picture: the owner's portrait, else the lead piece's cover. */
  readonly picture = computed<MediaRef | null>(() => {
    const p = this.site.portfolio();
    if (!p) return null;
    const portrait = p.avatarId ? this.site.media().get(p.avatarId) ?? p.media.find(m => m.id === p.avatarId) ?? null : null;
    if (portrait) return portrait;
    const cover = this.site.work()[0]?.coverImage;
    return cover ? (cover as unknown as MediaRef) : null;
  });
}

/**
 * The form inside the frame, shared by the signed-out screens: a white card on the paper, the
 * title, its lead, the fields, a full-width primary action and the quiet ways out under it.
 */
export const GATE_STYLES = `
  .gate__form { inline-size: 100%; gap: 16px; padding: 24px 20px; border-radius: var(--folio-radius-card, 14px); }
  @media (min-width: 600px) { .gate__form { padding: 28px; } }
  .gate__head { display: grid; gap: 6px; margin-block-end: 4px; }
  .gate__title { font-size: 1.75rem; line-height: 1.1; letter-spacing: -0.03em; color: var(--folio-text-title); }
  .gate__head .screen__lead, .gate__head .note { font-size: 0.9375rem; }
  .gate__submit { inline-size: 100%; margin-block-start: 4px; }
  .gate__problem, .gate__done { padding: 10px 14px; border-radius: var(--folio-radius-control, 10px); }
  .gate__problem { background: var(--admin-danger-soft); }
  .gate__done { background: var(--admin-ok-soft); }
  .gate__ways { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px; }
  .gate__link {
    display: inline-flex; align-items: center; min-block-size: 44px;
    font-size: 0.875rem; font-weight: 500; color: var(--folio-text-muted); text-decoration: none;
    transition: color var(--folio-duration-small) var(--folio-ease);
  }
  .gate__link--button { padding: 0; border: 0; background: none; font-family: inherit; cursor: pointer; }
  .gate__link:hover { color: var(--folio-text-title); }
  .gate__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: var(--folio-radius-1, 4px); }
`;
