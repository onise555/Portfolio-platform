import { Routes } from '@angular/router';

/**
 * The system screens: what the owner operates rather than writes. Paths are relative to
 * `/admin/`; the shell mounts them beside the editor's screens.
 */
export const routes: Routes = [
  { path: 'notifications', loadComponent: () => import('./notifications').then(m => m.Notifications), title: 'Notifications' },
  { path: 'copilot', loadComponent: () => import('./copilot').then(m => m.Copilot), title: 'Copilot' },
  { path: 'imports', loadComponent: () => import('./imports').then(m => m.Imports), title: 'Imports' }
];
