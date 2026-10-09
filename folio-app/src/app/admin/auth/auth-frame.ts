import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MediaRef } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Media } from '../../public/media/media';

/**
 * The frame the signed-out screens stand in - sign in, the code, a recovery code, the forgotten
 * and the new password, first-run setup - as the design sheet draws it (v13, section 10).
 *
 * From 900 wide, two parts in 5 : 7. On the left a scene: the lead piece's cover (else the
 * owner's portrait, else the ground), the owner's name and the piece's title and year over its
 * foot, its right edge cut on a 72px slant - the stroke of a slash - so the door is unmistakably
 * this site's. On the right the form, a 400px column centred in the panel. Narrower, only the form,
 * from the top on a phone.
 *
 * The column opens with the mark, which is also the way back to the site. The form is a card
 * with two faces: the front is projected in as usual; content marked `back` is the other face,
 * and `flipped` turns the card over (rotateY 180°, the far face hidden until it comes round) -
 * sign in on the front, the forgotten-password form on the back, so the owner never leaves the
 * page. The face turned away is `inert`, so neither Tab nor a screen reader lands on it. Under
 * reduced motion the card simply shows the other face.
 */
@Component({
  selector: 'folio-auth-frame',
  imports: [RouterLink, Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="auth">
      <aside class="auth__pic" aria-hidden="true">
        @if (scene(); as s) {
          <folio-media class="auth__img" [ref]="s.picture" sizes="(min-width: 900px) 42vw, 1px" [priority]="true" />
        }
        <p class="auth__name">{{ name() }}</p>
        @if (scene()?.caption; as c) { <p class="auth__cap">{{ c }}</p> }
      </aside>

      <div class="auth__panel">
        <div class="auth__col">
          <a class="mark" routerLink="/" aria-label="Back to the site">F</a>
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
    .auth { min-block-size: 100svh; display: grid; grid-template-columns: minmax(0, 1fr); background: var(--folio-bg); }
    @media (min-width: 900px) { .auth { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); } }

    /* ---- the scene: the cover, the name, the slant ------------------------------------------- */
    .auth__pic { display: none; }
    @media (min-width: 900px) {
      .auth__pic {
        position: relative; display: block; overflow: hidden; background: var(--folio-raised);
        clip-path: polygon(0 0, 100% 0, calc(100% - 72px) 100%, 0 100%);
      }
      .auth__pic::after { content: ""; position: absolute; inset: 0; background: linear-gradient(180deg, rgb(0 0 0 / 0) 50%, rgb(0 0 0 / 0.55) 100%); }
    }
    .auth__img { position: absolute; inset: 0; }
    .auth__img ::ng-deep img, .auth__img ::ng-deep video { inline-size: 100%; block-size: 100%; object-fit: cover; }
    .auth__name, .auth__cap { position: absolute; z-index: 1; inset-inline-start: 32px; margin: 0; color: #FFFFFF; }
    .auth__name { inset-block-end: 52px; inset-inline-end: 104px; font-size: 18px; font-weight: 600; line-height: 1.25; letter-spacing: -0.02em; text-wrap: balance; }
    .auth__cap {
      inset-block-end: 28px; inset-inline-end: 104px;
      font-family: var(--folio-font-mono); font-size: 14px; letter-spacing: 0.05em; text-transform: var(--folio-caps); opacity: 0.9;
    }
    /* No picture: the ground holds the name in the ink instead. */
    .auth__pic:not(:has(.auth__img)) :is(.auth__name, .auth__cap) { color: var(--folio-text-title); }
    .auth__pic:not(:has(.auth__img))::after { content: none; }

    /* ---- the form's panel and column ---------------------------------------------------------- */
    .auth__panel { display: grid; place-items: center; padding: 48px 32px; }
    @media (max-width: 599.98px) { .auth__panel { place-items: start stretch; padding: 32px 20px; } }
    .auth__col { inline-size: min(400px, 100%); display: grid; gap: 22px; justify-self: center; perspective: 1600px; }
    .mark {
      display: inline-grid; place-items: center; justify-self: start; inline-size: 36px; block-size: 36px; border-radius: 10px;
      background: var(--folio-text-title); color: var(--folio-bg); font-size: 16px; font-weight: 600; letter-spacing: -0.04em;
      text-decoration: none; transition: transform 120ms var(--folio-ease);
    }
    .mark:hover { transform: translateY(-1px); }
    .mark:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 3px; }

    /* ---- the card's two faces ----------------------------------------------------------------- */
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

  /**
   * The scene: the lead piece's cover with its title and year, else the owner's portrait with
   * no caption, else nothing (the ground shows, the name in the ink).
   */
  readonly scene = computed<{ picture: MediaRef; caption: string | null } | null>(() => {
    const lead = this.site.work().find(w => w.coverImage);
    if (lead?.coverImage) {
      const year = (lead.start ?? '').slice(0, 4);
      return { picture: lead.coverImage as unknown as MediaRef, caption: year ? `${lead.title} · ${year}` : lead.title };
    }
    const p = this.site.portfolio();
    const portrait = p?.avatarId ? this.site.media().get(p.avatarId) ?? p.media.find(m => m.id === p.avatarId) ?? null : null;
    return portrait ? { picture: portrait, caption: null } : null;
  });
}

/**
 * The form inside the frame, shared by the signed-out screens (the sheet's .auth__card): no box
 * of its own, 22 between its parts - the title and its line, the fields, the full-width action,
 * the ways out. An error is one sentence under the field it is about, and the field shakes once.
 */
export const GATE_STYLES = `
  .gate__form { display: grid; gap: 22px; inline-size: 100%; margin: 0; }
  .gate__head { display: grid; gap: 6px; }
  .gate__title { margin: 0; font-size: 30px; font-weight: 600; line-height: 1.1; letter-spacing: -0.03em; color: var(--folio-text-title); text-wrap: balance; }
  @media (max-width: 599.98px) { .gate__title { font-size: 28px; } }
  .gate__lead { margin: 0; font-size: 14.5px; line-height: 1.5; color: var(--folio-text-muted); }
  .gate__lead--note { color: var(--folio-text-title); }
  .gate__form .field { gap: 7px; }
  .gate__form .field__label { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; }
  .gate__form .field__label em { margin: 0; font-size: 13px; text-align: end; }
  .gate__submit { inline-size: 100%; }
  .gate__err { margin: 0; font-size: 13px; line-height: 1.45; color: var(--admin-danger); }
  .gate__err a, .gate__err button { padding: 0; border: 0; background: none; font: inherit; font-weight: 600; color: inherit; text-decoration: underline; text-underline-offset: 2px; cursor: pointer; }
  .gate__hint { margin: 0; font-size: 13px; line-height: 1.45; color: var(--folio-text-faint); }
  .gate__done { display: flex; gap: 10px; align-items: flex-start; margin: 0; padding: 12px 14px; border-radius: 10px; background: var(--admin-ok-soft); color: var(--folio-text-title); font-size: 14px; line-height: 1.5; }
  .gate__links { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 4px 16px; font-size: 14px; color: var(--folio-text-muted); }
  .gate__link {
    display: inline-flex; align-items: center; min-block-size: 24px; padding: 0; border: 0; background: none;
    font: inherit; font-size: 14px; font-weight: 500; color: var(--folio-text-title); text-decoration: none; cursor: pointer;
    transition: color var(--folio-duration-small) var(--folio-ease);
  }
  .gate__link:hover { color: var(--folio-accent); }
  .gate__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: 4px; }
  .gate__or { display: flex; align-items: center; gap: 12px; margin: 0; color: var(--folio-text-faint); font-size: 13px; }
  .gate__or::before, .gate__or::after { content: ""; flex: 1; block-size: 1px; background: var(--folio-border); }
  .gate__shake { animation: gate-shake 360ms var(--folio-ease); }
  @keyframes gate-shake { 15%, 85% { translate: -2px 0; } 30%, 70% { translate: 4px 0; } 45% { translate: -5px 0; } 60% { translate: 5px 0; } }
  @media (prefers-reduced-motion: reduce) { .gate__shake { animation: none; } }
  .check.gate__keep { min-block-size: 24px; font-size: 14.5px; }
`;
