import { Routes } from '@angular/router';

/**
 * Public routes are eager and server-rendered; admin is lazy, so a visitor never downloads a
 * byte of it. One application, two zones — which is also the only arrangement in which the
 * SameSite=Strict auth cookie reaches the API at all.
 */
export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./public/home/home').then(m => m.Home)
  }
  // { path: 'admin', loadChildren: () => import('./admin/admin.routes').then(m => m.routes) }
];
