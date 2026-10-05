import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';

/**
 * Public routes are eager and server-rendered; admin is lazy, so a visitor never downloads a
 * byte of it. One application, two zones — which is also the only arrangement in which the
 * SameSite=Strict auth cookie reaches the API at all.
 *
 * Every entry is a page. FRONTEND-DESIGN §2 lists fourteen; these are the ones built so far,
 * in the order §20 builds them. `/{pageSlug}` is last because it is the catch-all for the
 * owner's own pages, and it sits behind every fixed route.
 */
export const routes: Routes = [
  // No route title: Home's title is the owner's name, written by SeoWriter, and a route title
  // would overwrite it on every in-page navigation - switching the profession said "Home".
  { path: '', loadComponent: () => import('./public/pages/home').then(m => m.Home) },
  { path: 'work', loadComponent: () => import('./public/pages/work-index').then(m => m.WorkIndex) },
  { path: 'work/:slug', loadComponent: () => import('./public/pages/case-study').then(m => m.CaseStudy) },
  // A share link: the portfolio tailored for one reader, and its case studies through the same token.
  { path: 's/:token', loadComponent: () => import('./public/pages/share').then(m => m.SharePage) },
  { path: 's/:token/work/:slug', loadComponent: () => import('./public/pages/case-study').then(m => m.CaseStudy) },
  { path: 'about', loadComponent: () => import('./public/pages/about').then(m => m.About) },
  { path: 'contact', loadComponent: () => import('./public/pages/contact').then(m => m.ContactPage) },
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
  { path: 'reset-password', loadComponent: () => import('./admin/portfolio/reset-password').then(m => m.ResetPassword), title: 'A new password' },
  // Last: anything else is a page that does not exist yet - a case study before step 2, an
  // owner page before step 4 - and it says so inside the shell rather than as a bare "Cannot GET".
  { path: '**', loadComponent: () => import('./public/pages/not-found').then(m => m.NotFound) }
];
