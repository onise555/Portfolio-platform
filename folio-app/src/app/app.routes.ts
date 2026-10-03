import { Routes } from '@angular/router';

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
  { path: 'admin', loadChildren: () => import('./admin/admin.routes').then(m => m.routes) },
  // Last: anything else is a page that does not exist yet - a case study before step 2, an
  // owner page before step 4 - and it says so inside the shell rather than as a bare "Cannot GET".
  { path: '**', loadComponent: () => import('./public/pages/not-found').then(m => m.NotFound) }
];
