import { Routes } from '@angular/router';

/**
 * The system screens: what the owner operates rather than writes. Paths are relative to
 * `/admin/`; the shell mounts them beside the editor's screens.
 */
export const routes: Routes = [
  { path: 'notifications', loadComponent: () => import('./notifications').then(m => m.Notifications), title: 'Notifications' },
  { path: 'copilot', loadComponent: () => import('./copilot').then(m => m.Copilot), title: 'Copilot' },
  { path: 'imports', loadComponent: () => import('./imports').then(m => m.Imports), title: 'Imports' },
  { path: 'revisions', loadComponent: () => import('./revisions').then(m => m.Revisions), title: 'Revisions', data: { subject: 'portfolio' } },
  { path: 'revisions/work/:id', loadComponent: () => import('./revisions').then(m => m.Revisions), title: 'Revisions', data: { subject: 'work' } },
  { path: 'revisions/theme/:id', loadComponent: () => import('./revisions').then(m => m.Revisions), title: 'Revisions', data: { subject: 'theme' } },
  { path: 'audit', loadComponent: () => import('./audit').then(m => m.Audit), title: 'Audit and outbox' },
  { path: 'account', loadComponent: () => import('./account').then(m => m.Account), title: 'Account' },
  { path: 'users', loadComponent: () => import('./users').then(m => m.Users), title: 'Users' },
  { path: 'media-collections', loadComponent: () => import('./media-collections').then(m => m.MediaCollections), title: 'Media collections' },
  { path: 'export', loadComponent: () => import('./export').then(m => m.Export), title: 'Export and schemas' }
];
