import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * One line icon, 1em square, in the current text colour.
 *
 * Drawn here as one path each on a 24-unit grid, 1.5-unit stroke, round joins - one weight
 * across the set, so an icon beside a word reads as part of the type and not as a sticker. No
 * library: two dozen shapes do not need a dependency, and a set that lives in this file cannot
 * drift from the stroke the rest of the design uses. One `<path d>` rather than markup, because
 * the server renderer has no innerHTML for SVG and the sanitizer would strip it anyway.
 *
 * Decorative by default (`aria-hidden`): the word beside it carries the meaning. Pass `label`
 * when the icon stands alone.
 */
@Component({
  selector: 'folio-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[attr.aria-hidden]': 'label() ? null : true', '[attr.role]': 'label() ? "img" : null', '[attr.aria-label]': 'label()' },
  template: `
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round">
      <path [attr.d]="path()" />
    </svg>
  `,
  styles: `
    :host { display: inline-block; inline-size: 1em; block-size: 1em; vertical-align: -0.15em; flex-shrink: 0; }
    svg { inline-size: 100%; block-size: 100%; display: block; }
  `
})
export class Icon {
  readonly name = input.required<IconName>();
  readonly label = input<string | null>(null);

  readonly path = computed(() => PATHS[this.name()] ?? '');
}

export type IconName =
  | 'github' | 'linkedin' | 'youtube' | 'telegram' | 'x' | 'website' | 'upwork' | 'behance' | 'link'
  | 'mail' | 'phone' | 'calendar' | 'arrow' | 'download' | 'search'
  | 'code' | 'game' | 'film' | 'sequence' | 'gallery' | 'design' | 'provenance'
  | 'award' | 'certificate' | 'pin' | 'quote';

const PATHS: Record<IconName, string> = {
  github: 'M9 19c-4.3 1.4-4.3-2.5-6-3m12 5v-3.5c0-1 .1-1.4-.5-2 2.8-.3 5.5-1.4 5.5-6a4.6 4.6 0 0 0-1.3-3.2 4.2 4.2 0 0 0-.1-3.2s-1.1-.3-3.5 1.3a12.3 12.3 0 0 0-6.2 0C6.5 2.8 5.4 3.1 5.4 3.1a4.2 4.2 0 0 0-.1 3.2A4.6 4.6 0 0 0 4 9.5c0 4.6 2.7 5.7 5.5 6-.6.6-.6 1.2-.5 2V21',
  linkedin: 'M16 8a6 6 0 0 1 6 6v7h-4v-7a2 2 0 0 0-4 0v7h-4v-7a6 6 0 0 1 6-6z M2 9h4v12h-4z M2 4a2 2 0 1 0 4 0a2 2 0 1 0 -4 0',
  youtube: 'M22.5 6.4a2.8 2.8 0 0 0-2-2C18.8 4 12 4 12 4s-6.8 0-8.5.4a2.8 2.8 0 0 0-2 2A29 29 0 0 0 1 12a29 29 0 0 0 .5 5.6 2.8 2.8 0 0 0 2 2c1.7.4 8.5.4 8.5.4s6.8 0 8.5-.4a2.8 2.8 0 0 0 2-2A29 29 0 0 0 23 12a29 29 0 0 0-.5-5.6z M10 15.5V8.5l6 3.5-6 3.5z',
  telegram: 'M21.5 4.5 3 11.6c-1 .4-1 1 0 1.3l4.6 1.4 1.8 5.6c.2.6.4.8.9.8.4 0 .6-.2.9-.5l2.3-2.2 4.7 3.5c.9.5 1.5.2 1.7-.8L23 6c.3-1.3-.5-1.9-1.5-1.5z M7.6 13l9.6-6-7.5 7.2-.3 3.4',
  x: 'M4 4l16 16M20 4 4 20',
  website: 'M3 12a9 9 0 1 0 18 0a9 9 0 1 0 -18 0 M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18',
  upwork: 'M3 7v5a3 3 0 0 0 6 0V7m0 5c1.5 3 3 5 5 5a3.5 3.5 0 0 0 0-7c-2.5 0-4 3-5 6',
  behance: 'M3 6h5a2.5 2.5 0 0 1 0 5H3zm0 5h5.5a3 3 0 0 1 0 6H3zM14 9h6M14 14.5a3.5 3.5 0 0 1 7 0h-7a3.5 3.5 0 0 0 6.5 1.5',
  link: 'M10 14a5 5 0 0 0 7 0l3-3a5 5 0 0 0-7-7l-1 1 M14 10a5 5 0 0 0-7 0l-3 3a5 5 0 0 0 7 7l1-1',
  mail: 'M3 5h18v14h-18z M3 7l9 6 9-6',
  phone: 'M5 3h4l2 5-2.5 1.5a11 11 0 0 0 6 6L16 13l5 2v4a2 2 0 0 1-2 2A17 17 0 0 1 3 5a2 2 0 0 1 2-2z',
  calendar: 'M3 5h18v16h-18z M3 10h18M8 3v4M16 3v4',
  arrow: 'M5 12h14m-6-6 6 6-6 6',
  download: 'M12 4v11m-5-4 5 5 5-5M4 20h16',
  search: 'M4 11a7 7 0 1 0 14 0a7 7 0 1 0 -14 0 M20 20l-4-4',
  code: 'm8 8-5 4 5 4m8-8 5 4-5 4M14 5l-4 14',
  game: 'M6 8h12a4 4 0 0 1 4 4v3a3 3 0 0 1-5.4 1.8L15 15H9l-1.6 1.8A3 3 0 0 1 2 15v-3a4 4 0 0 1 4-4z M8 10v4M6 12h4M16 11h.01M18 13h.01',
  film: 'M3 4h18v16h-18z M7 4v16M17 4v16M3 9h4M3 15h4M17 9h4M17 15h4',
  sequence: 'M2 6h6v12h-6z M9 6h6v12h-6z M16 6h6v12h-6z',
  gallery: 'M3 4h18v16h-18z M7.5 10a1.5 1.5 0 1 0 3 0a1.5 1.5 0 1 0 -3 0 M21 16l-5-5-9 9',
  design: 'M4 20 16.5 7.5a2.1 2.1 0 0 1 3 3L7 23H4z M14 10l3 3M4 4l2 2M9 3l1 2M3 9l2 1',
  provenance: 'M4 6h6l2 3h8v9a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2z M8 13h8M8 16h5',
  award: 'M7 9a5 5 0 1 0 10 0a5 5 0 1 0 -10 0 M8.5 13l-2 8 5.5-3 5.5 3-2-8',
  certificate: 'M3 4h18v13h-18z M7 9h10M7 12h6M12 17v4l2-1 2 1v-4',
  pin: 'M12 21s-6-5.5-6-11a6 6 0 0 1 12 0c0 5.5-6 11-6 11z M10 10a2 2 0 1 0 4 0a2 2 0 1 0 -4 0',
  quote: 'M6 11a3 3 0 1 1 0 6H5v-6a6 6 0 0 1 5-6M15 11a3 3 0 1 1 0 6h-1v-6a6 6 0 0 1 5-6'
};
