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
  { path: '', loadComponent: () => import('./public/pages/home').then(m => m.Home), title: 'Home' },
  { path: 'work', loadComponent: () => import('./public/pages/work-index').then(m => m.WorkIndex) },
  { path: 'about', loadComponent: () => import('./public/pages/about').then(m => m.About) },
  { path: 'contact', loadComponent: () => import('./public/pages/contact').then(m => m.ContactPage) },
  // { path: 'admin', loadChildren: () => import('./admin/admin.routes').then(m => m.routes) }
  // Last: anything else is a page that does not exist yet - a case study before step 2, an
  // owner page before step 4 - and it says so inside the shell rather than as a bare "Cannot GET".
  { path: '**', loadComponent: () => import('./public/pages/not-found').then(m => m.NotFound) }
];
