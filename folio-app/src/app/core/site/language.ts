import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { LANGUAGE_PARAM } from './site';

/**
 * A reader who chose Georgian stays in Georgian. A link inside the site - a card, a related
 * piece, a footer link - names its page and not the language, so a navigation that arrives
 * without `?lang=` from a page that had one carries it over before anything is read. Redirected
 * here, before the page loads, rather than after: the page is fetched once, in the right
 * language, and the address says which.
 *
 * The language switch itself is the one navigation that may drop the parameter - choosing the
 * owner's own language - and it says so in the navigation's state.
 */
export const keepLanguage: CanActivateFn = (route, state) => {
  const router = inject(Router);
  if (router.getCurrentNavigation()?.extras.state?.['language']) return true;
  if (route.queryParamMap.has(LANGUAGE_PARAM)) return true;

  const current = new URL(router.url, 'http://folio.local').searchParams.get(LANGUAGE_PARAM);
  if (!current) return true;

  const tree = router.parseUrl(state.url);
  tree.queryParams = { ...tree.queryParams, [LANGUAGE_PARAM]: current };
  return tree;
};
