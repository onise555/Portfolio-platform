import { Routes } from '@angular/router';

/**
 * The site half of the admin: the owner's pages, the throughlines, the vocabulary, redirects,
 * themes and the portfolio's settings. Paths are relative to `/admin/`; the shell spreads them
 * among its children. Every screen is lazy, and nothing here is reachable without the guard the
 * shell already stands behind.
 */
export const routes: Routes = [
  { path: 'pages', loadComponent: () => import('./pages-list').then(m => m.PagesList), title: 'Pages' },
  { path: 'pages/new', loadComponent: () => import('./page-editor').then(m => m.PageEditor), title: 'New page' },
  { path: 'pages/:id', loadComponent: () => import('./page-editor').then(m => m.PageEditor), title: 'Edit page' },
  { path: 'threads', loadComponent: () => import('./threads-list').then(m => m.ThreadsList), title: 'Throughlines' },
  { path: 'threads/new', loadComponent: () => import('./thread-editor').then(m => m.ThreadEditor), title: 'New throughline' },
  { path: 'threads/:id', loadComponent: () => import('./thread-editor').then(m => m.ThreadEditor), title: 'Edit throughline' },
  { path: 'taxonomy', loadComponent: () => import('./taxonomy').then(m => m.Taxonomy), title: 'Vocabulary' },
  { path: 'redirects', loadComponent: () => import('./redirects').then(m => m.Redirects), title: 'Redirects' },
  { path: 'themes', loadComponent: () => import('./themes').then(m => m.Themes), title: 'Themes' },
  { path: 'themes/new', loadComponent: () => import('./theme-editor').then(m => m.ThemeEditor), title: 'New theme' },
  { path: 'themes/:id', loadComponent: () => import('./theme-editor').then(m => m.ThemeEditor), title: 'Edit theme' },
  { path: 'settings', loadComponent: () => import('./settings').then(m => m.Settings), title: 'Settings' },
  { path: 'settings/cv', loadComponent: () => import('./cv-editor').then(m => m.CvEditor), title: 'CV' }
];
