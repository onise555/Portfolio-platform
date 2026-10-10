import { Injectable, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRouteSnapshot, NavigationEnd, Router } from '@angular/router';
import { filter, firstValueFrom, map, startWith } from 'rxjs';
import { IconName } from 'design';
import { AccountAccess } from '../account/account-access';
import { AdminApi, OwnerCounts } from '../admin-api';
import { AdminSession } from '../admin-session';
import { AdminCrumb } from './crumb';

/** One screen inside a section: a tab under the screen's head. `count` names the number beside it. */
export interface NavTab { label: string; path: string; exact?: boolean; adminOnly?: boolean; count?: keyof OwnerCounts; helpers?: boolean; }
/** One rail entry: a section, opened at its first tab. */
export interface NavSection { key: string; label: string; icon: IconName; path: string; tabs?: NavTab[]; adminOnly?: boolean; count?: keyof OwnerCounts; helpers?: boolean; }
export interface NavGroup { title: string | null; sections: NavSection[]; }
export interface NavCrumb { label: string; path: string | null; }

/**
 * Where the owner is in the admin, kept once for the shell and for every screen: the rail's
 * sections in their groups, the open section (each route's `data.section`), its tabs, the path
 * the top bar says, and the numbers beside the entries - one read of `GET /portfolios/{id}/counts`
 * per navigation, at most one every two seconds.
 *
 * The admin has some fifty screens and the rail names seventeen things. Screens that belong
 * together - the pages, their throughlines and their translations; the profile and the history it
 * is made of - are one section, and the section's screens are tabs under the screen's head
 * (`folio-admin-tabs`), so the rail says where the owner is and the tabs say which part. A detail
 * screen (one piece, one page) keeps its section lit and shows no tabs, because its way back is
 * its own.
 */
@Injectable({ providedIn: 'root' })
export class AdminNav {
  private readonly router = inject(Router);
  private readonly api = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly access = inject(AccountAccess);
  private readonly crumb = inject(AdminCrumb);

  readonly counts = signal<OwnerCounts | null>(null);
  private countsAsked = 0;

  /** A screen asking the shell to open its jump box - the count moves, the shell opens it. */
  readonly jumpAsked = signal(0);
  askJump(): void { this.jumpAsked.update(n => n + 1); }

  readonly groups: NavGroup[] = [
    { title: null, sections: [
      { key: 'overview', label: 'Overview', icon: 'dashboard', path: '/admin', helpers: true }
    ] },
    { title: 'Content', sections: [
      { key: 'work', label: 'Work', icon: 'folder', path: '/admin/work', count: 'work', helpers: true, tabs: [
        { label: 'All work', path: '/admin/work', exact: true, count: 'work', helpers: true },
        { label: 'From a repository', path: '/admin/work/from-repository', helpers: true },
        { label: 'Bin', path: '/admin/work/bin', count: 'binned' }
      ] },
      { key: 'media', label: 'Media', icon: 'image', path: '/admin/media', count: 'media', helpers: true, tabs: [
        { label: 'Library', path: '/admin/media', exact: true, count: 'media', helpers: true },
        { label: 'Collections', path: '/admin/media/collections' }
      ] },
      { key: 'profile', label: 'Profile & history', icon: 'user', path: '/admin/profile', tabs: [
        { label: 'Profile', path: '/admin/profile' },
        { label: 'Experience', path: '/admin/history/experience' },
        { label: 'Education', path: '/admin/history/education' },
        { label: 'Certificates', path: '/admin/history/certificates' },
        { label: 'Skills', path: '/admin/history/skills' },
        { label: 'Languages', path: '/admin/history/languages' },
        { label: 'Awards', path: '/admin/history/awards' },
        { label: 'CV', path: '/admin/history/cv' },
        { label: 'Fill from a CV', path: '/admin/studio/cv-import' }
      ] },
      { key: 'pages', label: 'Pages', icon: 'page', path: '/admin/pages', count: 'pages', tabs: [
        { label: 'Pages', path: '/admin/pages', exact: true, count: 'pages' },
        { label: 'Throughlines', path: '/admin/threads', exact: true },
        { label: 'Translations', path: '/admin/translations' }
      ] },
      { key: 'taxonomy', label: 'Tags & categories', icon: 'tag', path: '/admin/taxonomy' }
    ] },
    { title: 'Audience', sections: [
      { key: 'inbox', label: 'Inbox', icon: 'inbox', path: '/admin/feedback', count: 'inboxWaiting' },
      { key: 'visits', label: 'Visits', icon: 'chart', path: '/admin/visits' },
      { key: 'share', label: 'Share links', icon: 'share', path: '/admin/share-links', count: 'shareLinksActive' },
      { key: 'assistant', label: 'Conversations', icon: 'message', path: '/admin/studio/assistant' }
    ] },
    { title: 'Site', sections: [
      { key: 'site', label: 'Site settings', icon: 'sliders', path: '/admin/site', tabs: [
        { label: 'Settings', path: '/admin/site', exact: true },
        { label: 'Search, piece by piece', path: '/admin/site/work-seo' },
        { label: 'Redirects', path: '/admin/site/redirects' }
      ] },
      { key: 'layout', label: 'Layout', icon: 'layout', path: '/admin/site/sections', tabs: [
        { label: 'Sections', path: '/admin/site/sections' },
        { label: 'Pinned work', path: '/admin/site/showcase' },
        { label: 'Saved styles', path: '/admin/site/presets' }
      ] },
      { key: 'look', label: 'Look', icon: 'palette', path: '/admin/studio/themes', tabs: [
        { label: 'Themes', path: '/admin/studio/themes' },
        { label: 'Version history', path: '/admin/studio/revisions' }
      ] }
    ] },
    { title: 'You', sections: [
      { key: 'copilot', label: 'Insights', icon: 'sparkles', path: '/admin/studio/copilot' },
      { key: 'notifications', label: 'Notifications', icon: 'bell', path: '/admin/notifications', count: 'deliveriesParked' },
      { key: 'account', label: 'Account & security', icon: 'shield', path: '/admin/account', helpers: true, tabs: [
        { label: 'Account & security', path: '/admin/account', exact: true, helpers: true },
        { label: 'Users', path: '/admin/account/users', adminOnly: true, count: 'users' }
      ] },
      { key: 'advanced', label: 'Advanced', icon: 'server', path: '/admin/system/integrations', tabs: [
        { label: 'Integrations', path: '/admin/system/integrations' },
        { label: 'Activity', path: '/admin/system/audit', adminOnly: true },
        { label: 'Delivery', path: '/admin/system/outbox', adminOnly: true, count: 'deliveriesParked' },
        { label: 'Error codes', path: '/admin/system/errors' },
        { label: 'Composition schema', path: '/admin/system/schema' },
        { label: 'Register a stored file', path: '/admin/system/media-register', adminOnly: true },
        { label: 'Architecture', path: '/admin/system/architecture' }
      ] }
    ] }
  ];

  readonly url = toSignal(
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(e => (e as NavigationEnd).urlAfterRedirects), startWith(this.router.url)),
    { initialValue: this.router.url }
  );

  /** The deepest route: its `data.section` lights the rail, its title names a screen inside a section. */
  private readonly leaf = computed<ActivatedRouteSnapshot>(() => {
    this.url();
    let r = this.router.routerState.snapshot.root;
    while (r.firstChild) r = r.firstChild;
    return r;
  });

  readonly section = computed(() => (this.leaf().data['section'] as string | undefined) ?? null);

  private readonly admin = computed(() => this.access.canManageUsers() === true);
  /**
   * What the rail offers: someone who helps on the portfolio sees only what docs/ROLES.md gives
   * them; an owner sees everything but the administrator's own screens.
   */
  readonly allowed = (x: { adminOnly?: boolean; helpers?: boolean }) =>
    this.session.helping() ? !!x.helpers : !x.adminOnly || this.admin();

  readonly visibleGroups = computed(() =>
    this.groups.map(g => ({ ...g, sections: g.sections.filter(this.allowed) })).filter(g => g.sections.length));

  readonly current = computed(() => this.groups.flatMap(g => g.sections).find(s => s.key === this.section()) ?? null);

  private readonly path = computed(() => this.url().split(/[?#]/)[0]);

  /** The open section's tabs - only on its own list screens, not on a detail screen inside it. */
  readonly tabs = computed(() => {
    const tabs = this.current()?.tabs?.filter(this.allowed);
    if (!tabs || tabs.length < 2) return null;
    return tabs.some(t => t.path === this.path()) ? tabs : null;
  });

  /**
   * "Work / Relay": the section, then the screen inside it when it is not the section's own -
   * a tab other than the first, or a detail screen by its item's name (AdminCrumb), else by the
   * route's title. The section's part is a link back to it.
   */
  readonly crumbs = computed<NavCrumb[]>(() => {
    const s = this.current();
    const title = (this.leaf().title ?? '').trim();
    if (!s) return [{ label: title || 'Admin', path: null }];
    const path = this.path();
    const tab = s.tabs?.find(t => t.path === path);
    const own = path === s.path || (!!tab && tab.path === s.tabs?.[0]?.path);
    const named = this.crumb.label();
    const inner = named ?? (tab ? tab.label : title);
    if (own || !inner || inner === s.label) return [{ label: s.label, path: null }];
    return [{ label: s.label, path: s.path }, { label: inner, path: null }];
  });

  /** Every screen a person can open from the rail, by name, with its section for context. */
  readonly destinations = computed(() => this.visibleGroups().flatMap(g => g.sections).flatMap(s =>
    s.tabs?.length
      ? s.tabs.filter(this.allowed).map(t => ({ label: t.label, path: t.path, icon: s.icon, within: t.label === s.label ? '' : s.label }))
      : [{ label: s.label, path: s.path, icon: s.icon, within: '' }]));

  /** The number beside an entry or a tab, or nothing - nought is not worth saying. */
  count(x: { count?: keyof OwnerCounts }): number | null {
    const n = x.count ? this.counts()?.[x.count] : null;
    return typeof n === 'number' && n > 0 ? n : null;
  }

  /** One read for the numbers; at most one every two seconds (`force` after the screen changed one), a failure keeps the last. */
  async loadCounts(force = false): Promise<void> {
    const id = this.session.portfolio()?.id;
    const now = Date.now();
    // The numbers are the owner's - the Inbox, the visits, the deliveries - not a helper's.
    if (!id || this.session.helping() || (!force && now - this.countsAsked < 2000)) return;
    this.countsAsked = now;
    try { this.counts.set(await firstValueFrom(this.api.counts(id))); } catch { /* the rail keeps what it had */ }
  }
}
