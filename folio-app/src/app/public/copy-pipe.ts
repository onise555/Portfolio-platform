import { ChangeDetectorRef, Pipe, PipeTransform, effect, inject } from '@angular/core';
import { SiteStore } from '../core/site/site';
import { copy } from './copy';

/**
 * `{{ 'See the work' | t }}`: the English the template is written in, in the reader's language.
 * Impure on purpose - the word changes with the site's language, not with its input - and cheap:
 * one dictionary lookup. The view that holds the pipe is marked for a check when the language
 * changes, so an OnPush page that stays mounted across `?lang=` re-renders its words. The
 * language is the site's `words`: the address's, else the owner's own.
 */
@Pipe({ name: 't', pure: false })
export class TPipe implements PipeTransform {
  private readonly site = inject(SiteStore);
  private readonly view = inject(ChangeDetectorRef);

  constructor() {
    effect(() => { this.site.words(); this.view.markForCheck(); });
  }

  /** `{{ 'Sent by {name}' | t: { name: p.fullName } }}` fills the placeholders after translating. */
  transform(key: string | null | undefined, params?: Readonly<Record<string, string | number | null | undefined>>): string {
    return copy(key, this.site.words(), params);
  }
}
