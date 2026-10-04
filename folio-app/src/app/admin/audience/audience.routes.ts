import { Routes } from '@angular/router';

/**
 * The audience screens: who wrote in, who was given a link, who came, and what the assistant
 * said. Paths are relative to `/admin/`; the shell mounts them beside the work.
 */
export const routes: Routes = [
  { path: 'feedback', loadComponent: () => import('./feedback-list').then(m => m.FeedbackList), title: 'Feedback' },
  { path: 'feedback/authors', loadComponent: () => import('./feedback-authors').then(m => m.FeedbackAuthors), title: 'Feedback authors' },
  { path: 'feedback/import', loadComponent: () => import('./feedback-import').then(m => m.FeedbackImport), title: 'Import a testimonial' },
  { path: 'feedback/:id', loadComponent: () => import('./feedback-detail').then(m => m.FeedbackDetail), title: 'Feedback' },
  { path: 'share-links', loadComponent: () => import('./share-links').then(m => m.ShareLinks), title: 'Share links' },
  { path: 'share-links/new', loadComponent: () => import('./share-link-form').then(m => m.ShareLinkForm), title: 'New share link' },
  { path: 'share-links/:id', loadComponent: () => import('./share-link-detail').then(m => m.ShareLinkDetail), title: 'Share link' },
  { path: 'visitors', loadComponent: () => import('./visitors').then(m => m.Visitors), title: 'Visitors' },
  { path: 'conversations', loadComponent: () => import('./conversations').then(m => m.Conversations), title: 'Conversations' },
  { path: 'conversations/copilot', loadComponent: () => import('./copilot').then(m => m.Copilot), title: 'Copilot' },
  { path: 'conversations/:id', loadComponent: () => import('./conversation').then(m => m.ConversationView), title: 'Conversation' }
];
