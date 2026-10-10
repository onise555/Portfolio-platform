import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';
import { keepLanguage } from './core/site/language';

/**
 * Public routes are eager and server-rendered; admin is lazy, so a visitor never downloads a
 * byte of it. One application, two zones — which is also the only arrangement in which the
 * SameSite=Strict auth cookie reaches the API at all.
 *
 * Every entry is a page. FRONTEND-DESIGN §2 lists fourteen; search is the ⌘K overlay rather than
 * a route. `/{pageSlug}` is last because it is the catch-all for the owner's own pages, and it
 * sits behind every fixed route.
 */
export const routes: Routes = [
  // No route title: Home's title is the owner's name, written by SeoWriter, and a route title
  // would overwrite it on every in-page navigation - switching the profession said "Home".
  // Every public route keeps the reader's ?lang= across a link that does not name it.
  { path: '', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/home').then(m => m.Home) },
  { path: 'work', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/work-index').then(m => m.WorkIndex) },
  { path: 'work/:slug', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/case-study').then(m => m.CaseStudy) },
  // A share link: the portfolio tailored for one reader, and its case studies through the same token.
  { path: 's/:token', loadComponent: () => import('./public/pages/share').then(m => m.SharePage) },
  { path: 's/:token/work/:slug', loadComponent: () => import('./public/pages/case-study').then(m => m.CaseStudy) },
  { path: 'about', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/about').then(m => m.About) },
  { path: 'contact', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/contact').then(m => m.ContactPage) },
  { path: 'threads', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/threads').then(m => m.ThreadsPage) },
  { path: 'threads/:slug', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/threads').then(m => m.ThreadPage) },
  { path: 'cv', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/cv').then(m => m.CvPage) },
  { path: 'architecture', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/colophon').then(m => m.Colophon) },
  // The API's own address for a piece is /p/{portfolio}/{piece} - the sitemap, the structured
  // data, llms.txt, search results and the assistant's citations all name it so. This site shows
  // one portfolio at its root, so those addresses are permanent redirects to the site's own,
  // with the query string kept. Functions rather than '/work/:slug': the SSR engine substitutes a
  // string redirect's parameters by position, which put the portfolio where the piece belongs,
  // and drops the query.
  { path: 'p/:portfolio', pathMatch: 'full', redirectTo: ({ queryParams }) => inject(Router).createUrlTree(['/'], { queryParams }) },
  { path: 'p/:portfolio/:slug', redirectTo: ({ params, queryParams }) => inject(Router).createUrlTree(['/work', params['slug']], { queryParams }) },
  { path: 'admin', loadChildren: () => import('./admin/admin.routes').then(m => m.routes) },
  // The address the password-reset email contains, exactly; the token rides in ?token=.
  { path: 'reset-password', loadComponent: () => import('./admin/auth/reset-password').then(m => m.ResetPassword), title: 'A new password' },
  // The address the confirmation email contains, exactly; the token rides in ?token=.
  { path: 'confirm-email', loadComponent: () => import('./admin/auth/confirm-email').then(m => m.ConfirmEmail), title: 'Confirm your address' },
  // The owner's own pages, one segment each, behind every fixed route. An address no page
  // answers to is handed to the 404 by the page itself, which asks the redirects first.
  { path: ':pageSlug', canActivate: [keepLanguage], loadComponent: () => import('./public/pages/owner-page').then(m => m.OwnerPageView) },
  // Last: anything deeper that nothing answers says so inside the shell, after asking the
  // owner's redirects, rather than as a bare "Cannot GET".
  { path: '**', loadComponent: () => import('./public/pages/not-found').then(m => m.NotFound) }
];
