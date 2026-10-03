import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, afterRenderEffect,
  inject, input, signal, viewChildren
} from '@angular/core';
import { SiteStore } from '../../core/site/site';

/**
 * The one control the site is built around: which face of the portfolio this is.
 *
 * "Fullstack developer", "Game developer", "Film director" - the owner's professions, in the
 * owner's order, one chosen. Choosing one changes the address (`?as=game`), so the choice is a
 * link and the back button undoes it, and every section narrows to that face's disciplines.
 * Not rendered when the owner defined no professions: then the portfolio has one face.
 *
 * Two sizes. In the header, a segmented control: one ink pill that slides under the chosen
 * word, measured after render (the words are the owner's, so their widths are not known in
 * advance) and again when the window resizes. On Home, `big`: the faces as a column of
 * statements under the name, the chosen one in ink with the red dot before it - the switch is
 * the hero, because switching is what this site does. ← and → move along it either way.
 */
@Component({
  selector: 'folio-profession-switch',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.switch--big]': 'big()' },
  template: `
    @if (site.professions().length > 1) {
      <div class="faces" role="group" [attr.aria-label]="label()" (keydown)="onKey($event)">
        @if (!big()) {
          <span
            class="faces__pill"
            [class.faces__pill--ready]="pill().w > 0"
            [style.--x.px]="pill().x"
            [style.--w.px]="pill().w"
            aria-hidden="true"></span>
        }
        @for (p of site.professions(); track p.slug) {
          <button
            #option
            type="button"
            class="faces__option"
            [class.faces__option--active]="site.profession()?.slug === p.slug"
            [attr.aria-pressed]="site.profession()?.slug === p.slug"
            [attr.data-slug]="p.slug"
            [style.view-transition-name]="big() ? 'face-' + p.slug : null"
            (click)="site.chooseProfession(p.slug)">
            @if (big()) { <span class="faces__dot" aria-hidden="true"></span> }
            {{ big() || !short() ? p.title : shortTitle(p.title) }}
          </button>
        }
      </div>
    }
  `,
  styles: `
    /* ---- the header's segmented control ------------------------------------------- */
    .faces {
      position: relative;
      display: inline-flex;
      flex-wrap: wrap;
      gap: 2px;
      padding: 2px;
      border: 1px solid var(--folio-border);
      border-radius: 999px;
      background: color-mix(in oklab, var(--folio-surface) 60%, transparent);
    }

    /* The pill: ink, under the chosen word, and it slides there. Hidden until measured, so the
       server-rendered header shows the plain chosen state and never a pill in the wrong place. */
    .faces__pill {
      position: absolute;
      inset-block: 2px;
      inset-inline-start: 0;
      inline-size: var(--w, 0px);
      translate: var(--x, 0px) 0;
      border-radius: 999px;
      background: var(--folio-text);
      opacity: 0;
      transition:
        translate var(--folio-duration-medium) var(--folio-ease),
        inline-size var(--folio-duration-medium) var(--folio-ease);
    }
    .faces__pill--ready { opacity: 1; }

    .faces__option {
      position: relative;
      z-index: 1;
      font-size: var(--folio-step--1);
      font-weight: 500;
      padding: var(--folio-space-1) var(--folio-space-3);
      min-block-size: 32px;
      background: transparent;
      color: var(--folio-text-muted);
      border: 0;
      border-radius: 999px;
      cursor: pointer;
      white-space: nowrap;
      transition: color var(--folio-duration-medium) var(--folio-ease);
    }

    .faces__option:hover { color: var(--folio-text); }
    /* Until the pill is measured the chosen word carries its own ink, so nothing flashes. */
    .faces__option--active, .faces__option--active:hover { color: var(--folio-bg); }
    :host(:not(.switch--big)) .faces:not(:has(.faces__pill--ready)) .faces__option--active { background: var(--folio-text); }

    /* ---- Home's column of faces ----------------------------------------------------- */
    :host(.switch--big) .faces {
      display: grid;
      gap: 0;
      padding: 0;
      border: 0;
      border-radius: 0;
      background: transparent;
      justify-items: start;
    }
    :host(.switch--big) .faces__option {
      display: inline-flex;
      align-items: center;
      gap: var(--folio-space-3);
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-3);
      font-weight: 500;
      line-height: 1.15;
      letter-spacing: -0.01em;
      padding: var(--folio-space-1) 0;
      min-block-size: 44px;
      border-radius: var(--folio-radius-1);
      white-space: normal;
      text-align: start;
      color: var(--folio-text-muted);
    }
    :host(.switch--big) .faces__option:hover { color: var(--folio-text); }
    :host(.switch--big) .faces__option--active,
    :host(.switch--big) .faces__option--active:hover { color: var(--folio-text); background: transparent; }

    /* The dot: hollow beside the others, filled red beside the chosen face. */
    .faces__dot {
      inline-size: 12px;
      block-size: 12px;
      border-radius: 50%;
      border: 1.5px solid currentColor;
      flex-shrink: 0;
      transition: background var(--folio-duration-medium) var(--folio-ease), border-color var(--folio-duration-medium) var(--folio-ease);
    }
    .faces__option--active .faces__dot { background: var(--folio-accent); border-color: var(--folio-accent); }
  `
})
export class ProfessionSwitch {
  readonly site = inject(SiteStore);
  private readonly destroy = inject(DestroyRef);
  readonly label = input('Show me as');
  /** In the header the first word is enough: "Fullstack", "Game", "Film". */
  readonly short = input(false);
  /** On Home: the faces as a column of statements, full titles, no pill. */
  readonly big = input(false);

  private readonly options = viewChildren<ElementRef<HTMLButtonElement>>('option');
  /** Where the pill stands, in pixels from the group's edge; zero width until measured. */
  readonly pill = signal({ x: 0, w: 0 });
  private readonly resized = signal(0);

  constructor() {
    afterRenderEffect(() => {
      this.resized();
      if (this.big()) return;
      const slug = this.site.profession()?.slug;
      const active = this.options().find(o => o.nativeElement.dataset['slug'] === slug)?.nativeElement;
      if (!active) return;
      const next = { x: active.offsetLeft - 2, w: active.offsetWidth };
      const now = this.pill();
      if (now.x !== next.x || now.w !== next.w) this.pill.set(next);
    });

    afterNextRender(() => {
      const win = globalThis as unknown as Window;
      if (typeof win.addEventListener !== 'function') return;
      const bump = () => this.resized.update(n => n + 1);
      win.addEventListener('resize', bump, { passive: true });
      this.destroy.onDestroy(() => win.removeEventListener('resize', bump));
    });
  }

  shortTitle(title: string): string {
    return title.split(/[\s,]+/)[0];
  }

  /** ← and → (↑ and ↓ in the column) along the faces. */
  onKey(e: KeyboardEvent): void {
    const forward = e.key === 'ArrowRight' || e.key === 'ArrowDown';
    const back = e.key === 'ArrowLeft' || e.key === 'ArrowUp';
    if (!forward && !back) return;
    const all = this.site.professions();
    const here = all.findIndex(p => p.slug === this.site.profession()?.slug);
    const to = (here + (forward ? 1 : -1) + all.length) % all.length;
    e.preventDefault();
    this.site.chooseProfession(all[to].slug);
    this.options()[to]?.nativeElement.focus();
  }
}
