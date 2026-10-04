import { Routes } from '@angular/router';

/**
 * The audience screens: who wrote in, who was given a link, who came, and what the assistant
 * said. Paths are relative to `/admin/`; the shell mounts them beside the work.
 */
export const routes: Routes = [
  { path: 'feedback', loadComponent: () => import('./feedback-list').then(m => m.FeedbackList), title: 'Feedback' },
  { path: 'feedback/authors', loadComponent: () => import('./feedback-authors').then(m => m.FeedbackAuthors), title: 'Feedback authors' },
  { path: 'feedback/import', loadComponent: () => import('./feedback-import').then(m => m.FeedbackImport), title: 'Import a testimonial' },
  { path: 'feedback/:id', loadComponent: () => import('./feedback-detail').then(m => m.FeedbackDetail), title: 'Feedback' }
];
