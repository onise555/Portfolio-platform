import { Routes } from '@angular/router';
import { adminGuard } from './admin-session';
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
  { path: 'forgot', loadComponent: () => import('./portfolio/forgot-password').then(m => m.ForgotPassword), title: 'Forgot the password' },
  {
    path: '',
    canActivate: [adminGuard],
    loadComponent: () => import('./admin-shell').then(m => m.AdminShell),
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./overview/overview').then(m => m.AdminOverview), canDeactivate: [leaveUnsaved], title: 'Overview' },
      { path: 'work', loadComponent: () => import('./work-list').then(m => m.WorkList), canDeactivate: [leaveUnsaved], title: 'Work' },
      { path: 'work/new', loadComponent: () => import('./work-editor').then(m => m.WorkEditor), canDeactivate: [leaveUnsaved], title: 'New piece' },
      { path: 'work/bin', loadComponent: () => import('./work/work-bin').then(m => m.WorkBin), canDeactivate: [leaveUnsaved], title: 'Bin' },
      { path: 'work/from-repository', loadComponent: () => import('./work/from-repository').then(m => m.FromRepository), canDeactivate: [leaveUnsaved], title: 'From a repository' },
      { path: 'work/:id', loadComponent: () => import('./work-editor').then(m => m.WorkEditor), canDeactivate: [leaveUnsaved], title: 'Edit piece' },
      { path: 'media', loadComponent: () => import('./media-library').then(m => m.MediaLibrary), canDeactivate: [leaveUnsaved], title: 'Media' },
      { path: 'media/collections', loadComponent: () => import('./media/media-collections').then(m => m.MediaCollections), canDeactivate: [leaveUnsaved], title: 'Collections' },
      { path: 'media/register', loadComponent: () => import('./media/media-register').then(m => m.MediaRegister), canDeactivate: [leaveUnsaved], title: 'Register a stored file' },
      { path: 'media/:id', loadComponent: () => import('./media/media-detail').then(m => m.MediaDetail), canDeactivate: [leaveUnsaved], title: 'Media' },
      { path: 'profile', loadComponent: () => import('./profile-editor').then(m => m.ProfileEditor), canDeactivate: [leaveUnsaved], title: 'Profile' },
      { path: 'portfolio/new', loadComponent: () => import('./portfolio/new-portfolio').then(m => m.NewPortfolio), canDeactivate: [leaveUnsaved], title: 'A new portfolio' },
      { path: 'feedback', loadComponent: () => import('./feedback/feedback-inbox').then(m => m.FeedbackInbox), canDeactivate: [leaveUnsaved], title: 'Feedback' },
      { path: 'feedback/import', loadComponent: () => import('./feedback/feedback-import').then(m => m.FeedbackImport), canDeactivate: [leaveUnsaved], title: 'Import a testimonial' },
      { path: 'feedback/:id', loadComponent: () => import('./feedback/feedback-detail').then(m => m.FeedbackDetail), canDeactivate: [leaveUnsaved], title: 'Feedback' },
      { path: 'notifications', loadComponent: () => import('./notifications/notifications').then(m => m.NotificationsScreen), canDeactivate: [leaveUnsaved], title: 'Notifications' },
      { path: 'taxonomy', loadComponent: () => import('./taxonomy/taxonomy').then(m => m.Taxonomy), canDeactivate: [leaveUnsaved], title: 'Taxonomy' },
      { path: 'share-links', loadComponent: () => import('./audience/share-links').then(m => m.ShareLinks), canDeactivate: [leaveUnsaved], title: 'Share links' },
      { path: 'share-links/:id', loadComponent: () => import('./audience/share-link-detail').then(m => m.ShareLinkDetail), canDeactivate: [leaveUnsaved], title: 'Share link' },
      { path: 'visits', loadComponent: () => import('./audience/visits').then(m => m.VisitsDashboard), canDeactivate: [leaveUnsaved], title: 'Visits' },
      { path: 'site', loadComponent: () => import('./site/site-settings').then(m => m.SiteSettingsScreen), canDeactivate: [leaveUnsaved], title: 'Site & SEO' },
      { path: 'site/sections', loadComponent: () => import('./site/sections-editor').then(m => m.SectionsEditor), canDeactivate: [leaveUnsaved], title: 'Sections' },
      { path: 'site/showcase', loadComponent: () => import('./site/showcase-editor').then(m => m.ShowcaseEditor), canDeactivate: [leaveUnsaved], title: 'Showcase' },
      { path: 'site/redirects', loadComponent: () => import('./site/redirects').then(m => m.RedirectsScreen), canDeactivate: [leaveUnsaved], title: 'Redirects' },
      { path: 'site/presets', loadComponent: () => import('./site/presets').then(m => m.PresetsScreen), canDeactivate: [leaveUnsaved], title: 'Presets' },
      { path: 'site/work-seo', loadComponent: () => import('./site/work-seo').then(m => m.WorkSeoScreen), canDeactivate: [leaveUnsaved], title: 'Per-piece SEO' },
      { path: 'history', pathMatch: 'full', redirectTo: 'history/experience' },
      { path: 'history/experience', loadComponent: () => import('./history/experience-editor').then(m => m.ExperienceEditor), canDeactivate: [leaveHistory], title: 'Experience' },
      { path: 'history/education', loadComponent: () => import('./history/education-editor').then(m => m.EducationEditor), canDeactivate: [leaveHistory], title: 'Education' },
      { path: 'history/certificates', loadComponent: () => import('./history/certificates-editor').then(m => m.CertificatesEditor), canDeactivate: [leaveHistory], title: 'Certificates' },
      { path: 'history/languages', loadComponent: () => import('./history/languages-editor').then(m => m.LanguagesEditor), canDeactivate: [leaveHistory], title: 'Languages' },
      { path: 'history/skills', loadComponent: () => import('./history/skills-editor').then(m => m.SkillsEditor), canDeactivate: [leaveHistory], title: 'Skills' },
      { path: 'history/awards', loadComponent: () => import('./history/awards-screen').then(m => m.AwardsScreen), canDeactivate: [leaveHistory], title: 'Awards' },
      { path: 'pages', loadComponent: () => import('./pages/page-list').then(m => m.PageList), canDeactivate: [leaveUnsaved], title: 'Pages' },
      { path: 'pages/:id', loadComponent: () => import('./pages/page-editor').then(m => m.PageEditor), canDeactivate: [leaveUnsaved], title: 'Edit page' },
      { path: 'threads', loadComponent: () => import('./pages/thread-list').then(m => m.ThreadList), canDeactivate: [leaveUnsaved], title: 'Throughlines' },
      { path: 'threads/:id', loadComponent: () => import('./pages/thread-editor').then(m => m.ThreadEditor), canDeactivate: [leaveUnsaved], title: 'Edit throughline' },
      { path: 'translations', loadComponent: () => import('./pages/translations').then(m => m.Translations), canDeactivate: [leaveUnsaved], title: 'Translations' },
      { path: 'account', loadComponent: () => import('./account/account').then(m => m.AccountScreen), canDeactivate: [leaveUnsaved], title: 'Account & security' },
      { path: 'account/users', loadComponent: () => import('./account/users').then(m => m.UsersScreen), canDeactivate: [leaveUnsaved], title: 'Users' },
      { path: 'studio/themes', loadComponent: () => import('./studio/theme-list').then(m => m.ThemeList), canDeactivate: [leaveUnsaved], title: 'Themes' },
      { path: 'studio/themes/:id', loadComponent: () => import('./studio/theme-editor').then(m => m.ThemeEditor), canDeactivate: [leaveUnsaved], title: 'Theme' },
      { path: 'studio/revisions', loadComponent: () => import('./studio/revisions').then(m => m.Revisions), canDeactivate: [leaveUnsaved], title: 'Revisions' },
      { path: 'studio/assistant', loadComponent: () => import('./studio/assistant').then(m => m.Assistant), canDeactivate: [leaveUnsaved], title: 'Assistant' },
      { path: 'studio/copilot', loadComponent: () => import('./studio/copilot').then(m => m.Copilot), canDeactivate: [leaveUnsaved], title: 'Copilot' },
      { path: 'studio/cv-import', loadComponent: () => import('./studio/cv-import').then(m => m.CvImport), canDeactivate: [leaveUnsaved], title: 'Import a CV' },
      { path: 'system', pathMatch: 'full', redirectTo: 'system/integrations' },
      { path: 'system/integrations', loadComponent: () => import('./system/integrations').then(m => m.IntegrationsScreen), canDeactivate: [leaveUnsaved], title: 'Integrations' },
      { path: 'system/audit', loadComponent: () => import('./system/audit-log').then(m => m.AuditLog), canDeactivate: [leaveUnsaved], title: 'Audit log' },
      { path: 'system/outbox', loadComponent: () => import('./system/outbox').then(m => m.Outbox), canDeactivate: [leaveUnsaved], title: 'Outbox' },
      { path: 'system/errors', loadComponent: () => import('./system/error-catalogue').then(m => m.ErrorCatalogue), canDeactivate: [leaveUnsaved], title: 'Error codes' },
      { path: 'system/schema', loadComponent: () => import('./system/composition-schema').then(m => m.CompositionSchema), canDeactivate: [leaveUnsaved], title: 'Composition schema' },
      { path: 'system/architecture', loadComponent: () => import('./system/architecture').then(m => m.ArchitectureScreen), canDeactivate: [leaveUnsaved], title: 'Architecture' }
    ]
  }
];
