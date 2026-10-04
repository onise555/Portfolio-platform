import { Routes } from '@angular/router';
import { adminGuard } from './admin-session';
import { leaveHistory } from './history/list-editor';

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
      { path: '', pathMatch: 'full', loadComponent: () => import('./overview/overview').then(m => m.AdminOverview), title: 'Overview' },
      { path: 'work', loadComponent: () => import('./work-list').then(m => m.WorkList), title: 'Work' },
      { path: 'work/new', loadComponent: () => import('./work-editor').then(m => m.WorkEditor), title: 'New piece' },
      { path: 'work/:id', loadComponent: () => import('./work-editor').then(m => m.WorkEditor), title: 'Edit piece' },
      { path: 'media', loadComponent: () => import('./media-library').then(m => m.MediaLibrary), title: 'Media' },
      { path: 'profile', loadComponent: () => import('./profile-editor').then(m => m.ProfileEditor), title: 'Profile' },
      { path: 'feedback', loadComponent: () => import('./feedback/feedback-inbox').then(m => m.FeedbackInbox), title: 'Feedback' },
      { path: 'feedback/import', loadComponent: () => import('./feedback/feedback-import').then(m => m.FeedbackImport), title: 'Import a testimonial' },
      { path: 'feedback/:id', loadComponent: () => import('./feedback/feedback-detail').then(m => m.FeedbackDetail), title: 'Feedback' },
      { path: 'notifications', loadComponent: () => import('./notifications/notifications').then(m => m.NotificationsScreen), title: 'Notifications' },
      { path: 'taxonomy', loadComponent: () => import('./taxonomy/taxonomy').then(m => m.Taxonomy), title: 'Taxonomy' },
      { path: 'share-links', loadComponent: () => import('./audience/share-links').then(m => m.ShareLinks), title: 'Share links' },
      { path: 'share-links/:id', loadComponent: () => import('./audience/share-link-detail').then(m => m.ShareLinkDetail), title: 'Share link' },
      { path: 'visits', loadComponent: () => import('./audience/visits').then(m => m.VisitsDashboard), title: 'Visits' },
      { path: 'site', loadComponent: () => import('./site/site-settings').then(m => m.SiteSettingsScreen), title: 'Site & SEO' },
      { path: 'site/sections', loadComponent: () => import('./site/sections-editor').then(m => m.SectionsEditor), title: 'Sections' },
      { path: 'site/showcase', loadComponent: () => import('./site/showcase-editor').then(m => m.ShowcaseEditor), title: 'Showcase' },
      { path: 'site/redirects', loadComponent: () => import('./site/redirects').then(m => m.RedirectsScreen), title: 'Redirects' },
      { path: 'site/presets', loadComponent: () => import('./site/presets').then(m => m.PresetsScreen), title: 'Presets' },
      { path: 'site/work-seo', loadComponent: () => import('./site/work-seo').then(m => m.WorkSeoScreen), title: 'Per-piece SEO' },
      { path: 'history', pathMatch: 'full', redirectTo: 'history/experience' },
      { path: 'history/experience', loadComponent: () => import('./history/experience-editor').then(m => m.ExperienceEditor), canDeactivate: [leaveHistory], title: 'Experience' },
      { path: 'history/education', loadComponent: () => import('./history/education-editor').then(m => m.EducationEditor), canDeactivate: [leaveHistory], title: 'Education' },
      { path: 'history/certificates', loadComponent: () => import('./history/certificates-editor').then(m => m.CertificatesEditor), canDeactivate: [leaveHistory], title: 'Certificates' },
      { path: 'history/languages', loadComponent: () => import('./history/languages-editor').then(m => m.LanguagesEditor), canDeactivate: [leaveHistory], title: 'Languages' },
      { path: 'history/skills', loadComponent: () => import('./history/skills-editor').then(m => m.SkillsEditor), canDeactivate: [leaveHistory], title: 'Skills' },
      { path: 'history/awards', loadComponent: () => import('./history/awards-screen').then(m => m.AwardsScreen), canDeactivate: [leaveHistory], title: 'Awards' },
      { path: 'pages', loadComponent: () => import('./pages/page-list').then(m => m.PageList), title: 'Pages' },
      { path: 'pages/:id', loadComponent: () => import('./pages/page-editor').then(m => m.PageEditor), title: 'Edit page' },
      { path: 'threads', loadComponent: () => import('./pages/thread-list').then(m => m.ThreadList), title: 'Throughlines' },
      { path: 'threads/:id', loadComponent: () => import('./pages/thread-editor').then(m => m.ThreadEditor), title: 'Edit throughline' },
      { path: 'translations', loadComponent: () => import('./pages/translations').then(m => m.Translations), title: 'Translations' },
      { path: 'account', loadComponent: () => import('./account/account').then(m => m.AccountScreen), title: 'Account & security' },
      { path: 'account/users', loadComponent: () => import('./account/users').then(m => m.UsersScreen), title: 'Users' },
      { path: 'studio/themes', loadComponent: () => import('./studio/theme-list').then(m => m.ThemeList), title: 'Themes' },
      { path: 'studio/themes/:id', loadComponent: () => import('./studio/theme-editor').then(m => m.ThemeEditor), title: 'Theme' },
      { path: 'studio/revisions', loadComponent: () => import('./studio/revisions').then(m => m.Revisions), title: 'Revisions' },
      { path: 'studio/assistant', loadComponent: () => import('./studio/assistant').then(m => m.Assistant), title: 'Assistant' },
      { path: 'studio/copilot', loadComponent: () => import('./studio/copilot').then(m => m.Copilot), title: 'Copilot' },
      { path: 'studio/cv-import', loadComponent: () => import('./studio/cv-import').then(m => m.CvImport), title: 'Import a CV' }
    ]
  }
];
