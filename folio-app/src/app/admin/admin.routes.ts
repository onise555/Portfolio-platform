import { Routes } from '@angular/router';
import { adminGuard, roleGuard } from './admin-session';
import { leaveHistory } from './history/list-editor';
import { leaveUnsaved } from './shared/unsaved';

/**
 * The owner's zone. Lazy, so a visitor never downloads a byte of it; client-rendered, because
 * every screen here is behind a cookie the server render does not have. One shell with a
 * sidebar, the screens inside it; the sign-in page and the forgotten-password page stand outside
 * the shell, because the person on them is not signed in.
 */
export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./login').then(m => m.AdminLogin), title: 'Sign in' },
  { path: 'forgot', loadComponent: () => import('./auth/forgot-password').then(m => m.ForgotPassword), title: 'Forgot your password?' },
  {
    path: '',
    canActivate: [adminGuard],
    // Someone who helps opens only the screens docs/ROLES.md gives them.
    canActivateChild: [roleGuard],
    loadComponent: () => import('./admin-shell').then(m => m.AdminShell),
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./overview/overview').then(m => m.AdminOverview), canDeactivate: [leaveUnsaved], title: 'Overview', data: { section: 'overview' } },
      { path: 'work', loadComponent: () => import('./work-list').then(m => m.WorkList), canDeactivate: [leaveUnsaved], title: 'Work', data: { section: 'work' } },
      { path: 'work/new', loadComponent: () => import('./work-editor').then(m => m.WorkEditor), canDeactivate: [leaveUnsaved], title: 'New piece', data: { section: 'work' } },
      { path: 'work/bin', loadComponent: () => import('./work/work-bin').then(m => m.WorkBin), canDeactivate: [leaveUnsaved], title: 'Bin', data: { section: 'work' } },
      { path: 'work/from-repository', loadComponent: () => import('./work/from-repository').then(m => m.FromRepository), canDeactivate: [leaveUnsaved], title: 'From a repository', data: { section: 'work' } },
      { path: 'work/:id', loadComponent: () => import('./work-editor').then(m => m.WorkEditor), canDeactivate: [leaveUnsaved], title: 'Edit piece', data: { section: 'work' } },
      { path: 'media', loadComponent: () => import('./media-library').then(m => m.MediaLibrary), canDeactivate: [leaveUnsaved], title: 'Media', data: { section: 'media' } },
      { path: 'media/collections', loadComponent: () => import('./media/media-collections').then(m => m.MediaCollections), canDeactivate: [leaveUnsaved], title: 'Collections', data: { section: 'media' } },
      { path: 'system/media-register', loadComponent: () => import('./media/media-register').then(m => m.MediaRegister), canDeactivate: [leaveUnsaved], title: 'Register a stored file', data: { section: 'advanced' } },
      { path: 'media/:id', loadComponent: () => import('./media/media-detail').then(m => m.MediaDetail), canDeactivate: [leaveUnsaved], title: 'Media', data: { section: 'media' } },
      { path: 'profile', loadComponent: () => import('./profile-editor').then(m => m.ProfileEditor), canDeactivate: [leaveUnsaved], title: 'Profile', data: { section: 'profile' } },
      { path: 'portfolio/new', loadComponent: () => import('./portfolio/new-portfolio').then(m => m.NewPortfolio), canDeactivate: [leaveUnsaved], title: 'A new portfolio', data: { section: 'profile' } },
      { path: 'feedback', loadComponent: () => import('./feedback/feedback-inbox').then(m => m.FeedbackInbox), canDeactivate: [leaveUnsaved], title: 'Inbox', data: { section: 'inbox' } },
      { path: 'feedback/import', loadComponent: () => import('./feedback/feedback-import').then(m => m.FeedbackImport), canDeactivate: [leaveUnsaved], title: 'Import a testimonial', data: { section: 'inbox' } },
      { path: 'feedback/:id', loadComponent: () => import('./feedback/feedback-detail').then(m => m.FeedbackDetail), canDeactivate: [leaveUnsaved], title: 'Inbox', data: { section: 'inbox' } },
      { path: 'notifications', loadComponent: () => import('./notifications/notifications').then(m => m.NotificationsScreen), canDeactivate: [leaveUnsaved], title: 'Notifications', data: { section: 'notifications' } },
      { path: 'taxonomy', loadComponent: () => import('./taxonomy/taxonomy').then(m => m.Taxonomy), canDeactivate: [leaveUnsaved], title: 'Tags & categories', data: { section: 'taxonomy' } },
      { path: 'share-links', loadComponent: () => import('./audience/share-links').then(m => m.ShareLinks), canDeactivate: [leaveUnsaved], title: 'Share links', data: { section: 'share' } },
      { path: 'share-links/:id', loadComponent: () => import('./audience/share-link-detail').then(m => m.ShareLinkDetail), canDeactivate: [leaveUnsaved], title: 'Share link', data: { section: 'share' } },
      { path: 'visits', loadComponent: () => import('./audience/visits').then(m => m.VisitsDashboard), canDeactivate: [leaveUnsaved], title: 'Visits', data: { section: 'visits' } },
      { path: 'site', loadComponent: () => import('./site/site-settings').then(m => m.SiteSettingsScreen), canDeactivate: [leaveUnsaved], title: 'Site settings', data: { section: 'site' } },
      { path: 'site/sections', loadComponent: () => import('./site/sections-editor').then(m => m.SectionsEditor), canDeactivate: [leaveUnsaved], title: 'Sections', data: { section: 'layout' } },
      { path: 'site/showcase', loadComponent: () => import('./site/showcase-editor').then(m => m.ShowcaseEditor), canDeactivate: [leaveUnsaved], title: 'Pinned work', data: { section: 'layout' } },
      { path: 'site/redirects', loadComponent: () => import('./site/redirects').then(m => m.RedirectsScreen), canDeactivate: [leaveUnsaved], title: 'Redirects', data: { section: 'site' } },
      { path: 'site/presets', loadComponent: () => import('./site/presets').then(m => m.PresetsScreen), canDeactivate: [leaveUnsaved], title: 'Saved styles', data: { section: 'layout' } },
      { path: 'site/work-seo', loadComponent: () => import('./site/work-seo').then(m => m.WorkSeoScreen), canDeactivate: [leaveUnsaved], title: 'Search, piece by piece', data: { section: 'site' } },
      { path: 'history', pathMatch: 'full', redirectTo: 'history/experience' },
      { path: 'history/experience', loadComponent: () => import('./history/experience-editor').then(m => m.ExperienceEditor), canDeactivate: [leaveHistory], title: 'Experience', data: { section: 'profile' } },
      { path: 'history/education', loadComponent: () => import('./history/education-editor').then(m => m.EducationEditor), canDeactivate: [leaveHistory], title: 'Education', data: { section: 'profile' } },
      { path: 'history/certificates', loadComponent: () => import('./history/certificates-editor').then(m => m.CertificatesEditor), canDeactivate: [leaveHistory], title: 'Certificates', data: { section: 'profile' } },
      { path: 'history/languages', loadComponent: () => import('./history/languages-editor').then(m => m.LanguagesEditor), canDeactivate: [leaveHistory], title: 'Languages', data: { section: 'profile' } },
      { path: 'history/skills', loadComponent: () => import('./history/skills-editor').then(m => m.SkillsEditor), canDeactivate: [leaveHistory], title: 'Skills', data: { section: 'profile' } },
      { path: 'history/awards', loadComponent: () => import('./history/awards-screen').then(m => m.AwardsScreen), canDeactivate: [leaveHistory], title: 'Awards', data: { section: 'profile' } },
      { path: 'history/cv', loadComponent: () => import('./history/cv-settings-screen').then(m => m.CvSettingsScreen), canDeactivate: [leaveUnsaved], title: 'CV', data: { section: 'profile' } },
      { path: 'pages', loadComponent: () => import('./pages/page-list').then(m => m.PageList), canDeactivate: [leaveUnsaved], title: 'Pages', data: { section: 'pages' } },
      { path: 'pages/:id', loadComponent: () => import('./pages/page-editor').then(m => m.PageEditor), canDeactivate: [leaveUnsaved], title: 'Edit page', data: { section: 'pages' } },
      { path: 'threads', loadComponent: () => import('./pages/thread-list').then(m => m.ThreadList), canDeactivate: [leaveUnsaved], title: 'Throughlines', data: { section: 'pages' } },
      { path: 'threads/:id', loadComponent: () => import('./pages/thread-editor').then(m => m.ThreadEditor), canDeactivate: [leaveUnsaved], title: 'Edit throughline', data: { section: 'pages' } },
      { path: 'translations', loadComponent: () => import('./pages/translations').then(m => m.Translations), canDeactivate: [leaveUnsaved], title: 'Translations', data: { section: 'pages' } },
      { path: 'account', loadComponent: () => import('./account/account').then(m => m.AccountScreen), canDeactivate: [leaveUnsaved], title: 'Account & security', data: { section: 'account' } },
      { path: 'account/users', loadComponent: () => import('./account/users').then(m => m.UsersScreen), canDeactivate: [leaveUnsaved], title: 'Users', data: { section: 'account' } },
      { path: 'studio/themes', loadComponent: () => import('./studio/theme-list').then(m => m.ThemeList), canDeactivate: [leaveUnsaved], title: 'Themes', data: { section: 'look' } },
      { path: 'studio/themes/:id', loadComponent: () => import('./studio/theme-editor').then(m => m.ThemeEditor), canDeactivate: [leaveUnsaved], title: 'Theme', data: { section: 'look' } },
      { path: 'studio/revisions', loadComponent: () => import('./studio/revisions').then(m => m.Revisions), canDeactivate: [leaveUnsaved], title: 'Version history', data: { section: 'look' } },
      { path: 'studio/assistant', loadComponent: () => import('./studio/assistant').then(m => m.Assistant), canDeactivate: [leaveUnsaved], title: 'Conversations', data: { section: 'assistant' } },
      { path: 'studio/copilot', loadComponent: () => import('./studio/copilot').then(m => m.Copilot), canDeactivate: [leaveUnsaved], title: 'Insights', data: { section: 'copilot' } },
      { path: 'studio/cv-import', loadComponent: () => import('./studio/cv-import').then(m => m.CvImport), canDeactivate: [leaveUnsaved], title: 'Fill from a CV', data: { section: 'profile' } },
      { path: 'system', pathMatch: 'full', redirectTo: 'system/integrations' },
      { path: 'system/integrations', loadComponent: () => import('./system/integrations').then(m => m.IntegrationsScreen), canDeactivate: [leaveUnsaved], title: 'Integrations', data: { section: 'advanced' } },
      { path: 'system/audit', loadComponent: () => import('./system/audit-log').then(m => m.AuditLog), canDeactivate: [leaveUnsaved], title: 'Activity', data: { section: 'advanced' } },
      { path: 'system/outbox', loadComponent: () => import('./system/outbox').then(m => m.Outbox), canDeactivate: [leaveUnsaved], title: 'Delivery', data: { section: 'advanced' } },
      { path: 'system/errors', loadComponent: () => import('./system/error-catalogue').then(m => m.ErrorCatalogue), canDeactivate: [leaveUnsaved], title: 'Error codes', data: { section: 'advanced' } },
      { path: 'system/schema', loadComponent: () => import('./system/composition-schema').then(m => m.CompositionSchema), canDeactivate: [leaveUnsaved], title: 'Composition schema', data: { section: 'advanced' } },
      { path: 'system/architecture', loadComponent: () => import('./system/architecture').then(m => m.ArchitectureScreen), canDeactivate: [leaveUnsaved], title: 'Architecture', data: { section: 'advanced' } },
      // The rail's own words, typed as an address, lead to their screens.
      { path: 'layout', pathMatch: 'full', redirectTo: 'site/sections' },
      { path: 'inbox', pathMatch: 'full', redirectTo: 'feedback' },
      { path: 'look', pathMatch: 'full', redirectTo: 'studio/themes' },
      { path: 'insights', pathMatch: 'full', redirectTo: 'studio/copilot' },
      { path: 'conversations', pathMatch: 'full', redirectTo: 'studio/assistant' },
      { path: 'advanced', pathMatch: 'full', redirectTo: 'system/integrations' },
      { path: 'settings', pathMatch: 'full', redirectTo: 'site' },
      // Anything else is answered inside the admin, not by the public site's 404.
      { path: '**', loadComponent: () => import('./not-found').then(m => m.AdminNotFound), title: 'Not found' }
    ]
  }
];
