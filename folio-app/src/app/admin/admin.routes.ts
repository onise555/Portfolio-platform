import { Routes } from '@angular/router';
import { adminGuard } from './admin-session';

/**
 * The owner's zone. Lazy, so a visitor never downloads a byte of it; client-rendered, because
 * every screen here is behind a cookie the server render does not have. One shell with a
 * sidebar, the screens inside it; the sign-in page stands outside the shell.
 */
export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./login').then(m => m.AdminLogin), title: 'Sign in' },
  {
    path: '',
    canActivate: [adminGuard],
    loadComponent: () => import('./admin-shell').then(m => m.AdminShell),
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./overview').then(m => m.AdminOverview), title: 'Overview' },
      { path: 'work', loadComponent: () => import('./work-list').then(m => m.WorkList), title: 'Work' },
      { path: 'work/new', loadComponent: () => import('./work-editor').then(m => m.WorkEditor), title: 'New piece' },
      { path: 'work/:id', loadComponent: () => import('./work-editor').then(m => m.WorkEditor), title: 'Edit piece' },
      { path: 'media', loadComponent: () => import('./media-library').then(m => m.MediaLibrary), title: 'Media' },
      { path: 'profile', loadComponent: () => import('./profile-editor').then(m => m.ProfileEditor), title: 'Profile' },
      { path: '', loadChildren: () => import('./audience/audience.routes').then(m => m.routes) },
      { path: '', loadChildren: () => import('./site/site.routes').then(m => m.routes) },
      { path: '', loadChildren: () => import('./system/system.routes').then(m => m.routes) }
    ]
  }
];
