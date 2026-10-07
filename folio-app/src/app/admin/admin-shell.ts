import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { ActivatedRoute, NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { filter, map, startWith } from 'rxjs';
import { Icon, IconName } from 'design';
import { AccountAccess } from './account/account-access';
import { AdminSession } from './admin-session';
import { UnsavedPrompt } from './shared/unsaved';

/** One screen inside a section: a tab under the section's heading. */
interface Tab { label: string; path: string; exact?: boolean; adminOnly?: boolean; }
/** One sidebar entry: a section, opened at its first tab. */
interface Section { key: string; label: string; icon: IconName; path: string; tabs?: Tab[]; adminOnly?: boolean; }
interface Group { title: string | null; sections: Section[]; }

/**
 * The owner's shell: the sidebar, the tabs of the section that is open, and the screen.
 *
 * The admin has some fifty screens and the sidebar names seventeen things. Screens that belong
 * together - the pages, their throughlines and their translations; the profile and the history it
 * is made of - are one section, and the section's tabs sit above the screen, so the sidebar says
 * where the owner is and the tabs say which part. Every route carries `data.section`, which is
 * what lights the sidebar and picks the tabs; a detail screen (one piece, one page) keeps its
 * section lit and shows no tabs, because its way back is its own.
 *
 * "Jump to" (or Ctrl/⌘ K) finds any screen by name. On a narrow screen the sidebar folds behind a
 * menu button and closes itself after a choice. The way back to the public site is one link.
 */
@Component({
  selector: 'folio-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  host: { '(document:keydown)': 'shortcut($event)' },
  template: `
    <div class="shell" [class.shell--open]="open()">
      <header class="shell__bar">
        <a class="shell__brand" routerLink="/admin"><span class="shell__mark" aria-hidden="true">F</span>Folio</a>
        <button type="button" class="shell__menu" [attr.aria-expanded]="open()" aria-controls="admin-nav" (click)="open.set(!open())">
          <folio-icon [name]="open() ? 'close' : 'menu'" [label]="open() ? 'Close the menu' : 'Open the menu'" />
        </button>
      </header>

      <aside class="shell__side" id="admin-nav">
        <a class="shell__brand shell__brand--side" routerLink="/admin"><span class="shell__mark" aria-hidden="true">F</span>Folio</a>

        <button type="button" class="shell__jump" (click)="openJump()">
          <folio-icon name="search" /><span>Jump to…</span><kbd>{{ mac ? '⌘' : 'Ctrl' }} K</kbd>
        </button>

        <nav class="shell__nav" aria-label="Admin">
          @for (g of visibleGroups(); track g.title) {
            @if (g.title) { <p class="shell__group">{{ g.title }}</p> }
            <ul class="shell__list">
              @for (s of g.sections; track s.key) {
                <li>
                  <a [routerLink]="s.path" [class.on]="section() === s.key" [attr.aria-current]="section() === s.key ? 'page' : null">
                    <folio-icon [name]="s.icon" />{{ s.label }}
                  </a>
                </li>
              }
            </ul>
          }
        </nav>

        <div class="shell__foot">
          @if (session.portfolio(); as p) {
            <a class="shell__site" href="/" target="_blank" rel="noopener">
              <span class="shell__dot" [class.shell__dot--live]="p.state === 'Published'" aria-hidden="true"></span>
              <span class="shell__site-text">
                <span>{{ p.state === 'Published' ? 'Site is live' : 'Site is a draft' }}</span>
                <small>Open it</small>
              </span>
              <folio-icon name="external" />
            </a>
          }
          @if (session.user(); as u) {
            <div class="shell__who">
              <span class="shell__avatar" aria-hidden="true">{{ initials(u.displayName || u.email || '') }}</span>
              <span class="shell__who-text"><b>{{ u.displayName || 'You' }}</b><small>{{ u.email }}</small></span>
              <button type="button" class="shell__out" (click)="out()"><folio-icon name="logout" label="Sign out" /></button>
            </div>
          }
        </div>
      </aside>

      <main class="shell__main">
        @if (session.portfolioMissing()) {
          <p class="shell__first">This account has no portfolio yet. <a routerLink="/admin/portfolio/new">Create it</a>; the other screens fill it in.</p>
        } @else if (session.portfolioState() === 'error') {
          <p class="shell__first" role="alert">Your portfolio could not be read just now. <button type="button" class="button button--quiet" (click)="session.ensure()">Try again</button></p>
        }
        @if (tabs(); as t) {
          <nav class="tabs" [attr.aria-label]="current()?.label">
            @for (tab of t; track tab.path) {
              <a class="tabs__tab" [routerLink]="tab.path" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: !!tab.exact }" ariaCurrentWhenActive="page">{{ tab.label }}</a>
            }
          </nav>
        }
        <router-outlet />
      </main>
    </div>

    @if (jumping()) {
      <div class="jump" role="presentation" (click)="jumping.set(false)">
        <div class="jump__box" role="dialog" aria-modal="true" aria-label="Jump to a screen" (click)="$event.stopPropagation()">
          <div class="jump__field">
            <folio-icon name="search" />
            <input #jumpInput class="jump__input" type="search" placeholder="Jump to a screen…" autocomplete="off" spellcheck="false"
                   [value]="query()" (input)="setQuery($event)" (keydown)="jumpKey($event)"
                   role="combobox" aria-expanded="true" aria-controls="jump-list" [attr.aria-activedescendant]="'jump-' + cursor()" />
          </div>
          <ul class="jump__list" id="jump-list" role="listbox">
            @for (h of hits(); track h.path; let i = $index) {
              <li [id]="'jump-' + i" role="option" [attr.aria-selected]="i === cursor()">
                <a [routerLink]="h.path" [class.on]="i === cursor()" (click)="jumping.set(false)" (mouseenter)="cursor.set(i)">
                  <folio-icon [name]="h.icon" /><span>{{ h.label }}</span>@if (h.within) { <small>{{ h.within }}</small> }
                </a>
              </li>
            } @empty {
              <li class="jump__none">No screen is called that.</li>
            }
          </ul>
        </div>
      </div>
    }

    @if (prompt.question(); as q) {
      <div class="leave" role="presentation" (click)="q.answer(false)">
        <div class="leave__box panel" role="alertdialog" aria-modal="true" aria-labelledby="leave-title" aria-describedby="leave-text" (click)="$event.stopPropagation()" (keydown.escape)="q.answer(false)">
          <h2 class="panel__title" id="leave-title">Leave without saving?</h2>
          <p class="note" id="leave-text">You have {{ q.what }} that are not saved yet. Leaving now loses them.</p>
          <div class="actions">
            <button type="button" class="button" (click)="q.answer(false)" autofocus>Stay and save</button>
            <button type="button" class="button button--danger" (click)="q.answer(true)">Leave without saving</button>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    .shell { display: grid; min-block-size: 100svh; grid-template-columns: minmax(0, 1fr); grid-template-rows: auto 1fr; }
    @media (min-width: 960px) { .shell { grid-template-columns: 248px minmax(0, 1fr); grid-template-rows: 1fr; } }

    /* Narrow: a bar with the brand and a menu button; the sidebar opens over the page. */
    .shell__bar {
      position: sticky; inset-block-start: 0; z-index: 20;
      display: flex; align-items: center; justify-content: space-between;
      padding: var(--folio-space-2) var(--folio-space-3);
      border-block-end: 1px solid var(--folio-border);
      background: var(--folio-panel); backdrop-filter: var(--folio-panel-blur); -webkit-backdrop-filter: var(--folio-panel-blur);
    }
    @media (min-width: 960px) { .shell__bar { display: none; } }
    .shell__menu { display: inline-grid; place-items: center; inline-size: 40px; block-size: 40px; font-size: 20px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); color: var(--folio-text); cursor: pointer; }

    .shell__brand { display: inline-flex; align-items: center; gap: var(--folio-space-2); font-family: var(--folio-font-display); font-weight: 600; font-size: var(--folio-step-0); text-decoration: none; color: var(--folio-text); }
    .shell__mark { display: inline-grid; place-items: center; inline-size: 28px; block-size: 28px; border-radius: 8px; background: var(--folio-text); color: var(--folio-bg); font-size: 15px; font-weight: 700; }
    .shell__brand--side { display: none; }
    @media (min-width: 960px) { .shell__brand--side { display: inline-flex; padding-inline: var(--folio-space-2); } }

    .shell__side {
      display: none;
      grid-template-rows: auto auto 1fr auto; gap: var(--folio-space-3);
      padding: var(--folio-space-4) var(--folio-space-3) var(--folio-space-3);
      border-inline-end: 1px solid var(--folio-border);
      background: var(--folio-surface);
      overflow-y: auto; scrollbar-width: thin; scrollbar-color: var(--folio-border) transparent;
    }
    .shell--open .shell__side { display: grid; position: fixed; inset: 57px 0 0 0; z-index: 19; }
    @media (min-width: 960px) {
      .shell__side, .shell--open .shell__side { display: grid; position: sticky; inset: auto; inset-block-start: 0; block-size: 100svh; }
    }

    .shell__jump {
      display: flex; align-items: center; gap: var(--folio-space-2);
      min-block-size: 38px; padding: 0 var(--folio-space-2);
      border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2);
      background: var(--folio-bg); color: var(--folio-text-muted); font: inherit; font-size: var(--folio-step--1); cursor: pointer; text-align: start;
    }
    .shell__jump span { flex: 1; }
    .shell__jump:hover { color: var(--folio-text); border-color: color-mix(in oklab, var(--folio-text) 30%, var(--folio-border)); }
    kbd { font-family: var(--folio-font-text); font-size: 11px; padding: 1px 6px; border: 1px solid var(--folio-border); border-radius: 4px; color: var(--folio-text-muted); }

    .shell__nav { display: grid; gap: 2px; align-content: start; }
    .shell__group { margin: var(--folio-space-3) 0 var(--folio-space-1); padding-inline: var(--folio-space-2); font-size: 12px; font-weight: 500; color: var(--folio-text-muted); }
    .shell__list { list-style: none; margin: 0; padding: 0; display: grid; gap: 1px; }
    .shell__list a {
      display: flex; align-items: center; gap: var(--folio-space-2);
      min-block-size: 36px; padding: 0 var(--folio-space-2);
      border-radius: var(--folio-radius-2);
      text-decoration: none; font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .shell__list a folio-icon { font-size: 17px; }
    .shell__list a:hover { color: var(--folio-text); background: color-mix(in oklab, var(--folio-text) 5%, transparent); }
    .shell__list a.on { color: var(--folio-text); background: var(--folio-bg); box-shadow: inset 0 0 0 1px var(--folio-border); font-weight: 500; }
    .shell__list a.on folio-icon { color: var(--folio-accent); }
    .shell__list a:focus-visible, .shell__jump:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 1px; }

    .shell__foot { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); font-size: var(--folio-step--1); }
    .shell__site { display: flex; align-items: center; gap: var(--folio-space-2); padding: var(--folio-space-2); border-radius: var(--folio-radius-2); text-decoration: none; color: var(--folio-text); }
    .shell__site:hover { background: color-mix(in oklab, var(--folio-text) 5%, transparent); }
    .shell__site folio-icon { color: var(--folio-text-muted); }
    .shell__site-text { flex: 1; display: grid; line-height: 1.25; }
    .shell__site-text small, .shell__who-text small { color: var(--folio-text-muted); font-size: 12px; overflow: hidden; text-overflow: ellipsis; }
    .shell__dot { inline-size: 8px; block-size: 8px; border-radius: 50%; background: var(--folio-text-muted); flex-shrink: 0; }
    .shell__dot--live { background: #2fbf71; box-shadow: 0 0 0 3px color-mix(in oklab, #2fbf71 22%, transparent); }
    .shell__who { display: flex; align-items: center; gap: var(--folio-space-2); padding: var(--folio-space-1) var(--folio-space-2); }
    .shell__avatar { display: inline-grid; place-items: center; inline-size: 32px; block-size: 32px; border-radius: 50%; background: color-mix(in oklab, var(--folio-text) 10%, var(--folio-surface)); font-weight: 600; font-size: 12px; flex-shrink: 0; }
    .shell__who-text { flex: 1; min-inline-size: 0; display: grid; line-height: 1.25; }
    .shell__who-text b { font-weight: 500; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .shell__out { display: inline-grid; place-items: center; inline-size: 34px; block-size: 34px; border: 0; border-radius: var(--folio-radius-2); background: none; color: var(--folio-text-muted); font-size: 17px; cursor: pointer; }
    .shell__out:hover { color: var(--folio-accent); background: color-mix(in oklab, var(--folio-accent) 8%, transparent); }

    .shell__main { padding: var(--folio-space-4) var(--folio-space-3); min-inline-size: 0; }
    .shell__first { margin: 0 0 var(--folio-space-4); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); font-size: var(--folio-step--1); }
    @media (min-width: 960px) { .shell__main { padding: var(--folio-space-5) var(--folio-space-6); } }

    /* The section's parts, above the screen. Scrolls sideways on a phone rather than wrapping. */
    .tabs { display: flex; gap: var(--folio-space-1); margin-block-end: var(--folio-space-4); max-inline-size: 72rem; border-block-end: 1px solid var(--folio-border); overflow-x: auto; scrollbar-width: none; }
    .tabs__tab { flex-shrink: 0; padding: var(--folio-space-2) var(--folio-space-3); margin-block-end: -1px; border-block-end: 2px solid transparent; font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text-muted); text-decoration: none; white-space: nowrap; }
    .tabs__tab:hover { color: var(--folio-text); }
    .tabs__tab.on { color: var(--folio-text); border-block-end-color: var(--folio-accent); }
    .tabs__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; border-radius: var(--folio-radius-1); }

    .jump { position: fixed; inset: 0; z-index: 60; display: grid; justify-items: center; align-items: start; padding: 12vh var(--folio-space-3) var(--folio-space-3); background: color-mix(in oklab, var(--folio-bg) 55%, transparent); backdrop-filter: blur(6px); }
    .jump__box { inline-size: min(36rem, 100%); border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-surface); box-shadow: 0 24px 80px rgb(0 0 0 / 0.35); overflow: hidden; }
    .jump__field { display: flex; align-items: center; gap: var(--folio-space-2); padding: 0 var(--folio-space-3); border-block-end: 1px solid var(--folio-border); color: var(--folio-text-muted); }
    .jump__input { flex: 1; min-block-size: 52px; border: 0; background: none; color: var(--folio-text); font: inherit; font-size: var(--folio-step-0); outline: none; }
    .jump__list { list-style: none; margin: 0; padding: var(--folio-space-1); max-block-size: 50vh; overflow-y: auto; }
    .jump__list a { display: flex; align-items: center; gap: var(--folio-space-2); min-block-size: 40px; padding: 0 var(--folio-space-2); border-radius: var(--folio-radius-2); color: var(--folio-text); text-decoration: none; font-size: var(--folio-step--1); }
    .jump__list a folio-icon { color: var(--folio-text-muted); }
    .jump__list a small { margin-inline-start: auto; color: var(--folio-text-muted); }
    .jump__list a.on { background: color-mix(in oklab, var(--folio-text) 7%, transparent); }
    .jump__none { padding: var(--folio-space-3); color: var(--folio-text-muted); font-size: var(--folio-step--1); }

    .leave { position: fixed; inset: 0; z-index: 50; display: grid; place-items: center; padding: var(--folio-space-3); background: color-mix(in oklab, var(--folio-bg) 60%, transparent); backdrop-filter: blur(4px); }
    .leave__box { max-inline-size: 28rem; box-shadow: 0 24px 64px rgb(0 0 0 / 0.35); }
  `
})
export class AdminShell {
  readonly session = inject(AdminSession);
  /** Whether this account may manage others - asked once. */
  readonly access = inject(AccountAccess);
  /** The unsaved-work question, asked by any editing screen and drawn here once. */
  readonly prompt = inject(UnsavedPrompt);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  /** The narrow screen's sidebar, open or folded. */
  readonly open = signal(false);
  readonly jumping = signal(false);
  readonly query = signal('');
  readonly cursor = signal(0);
  private readonly jumpInput = viewChild<ElementRef<HTMLInputElement>>('jumpInput');
  readonly mac = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform);

  readonly groups: Group[] = [
    { title: null, sections: [
      { key: 'overview', label: 'Overview', icon: 'dashboard', path: '/admin' }
    ] },
    { title: 'Content', sections: [
      { key: 'work', label: 'Work', icon: 'folder', path: '/admin/work', tabs: [
        { label: 'All work', path: '/admin/work', exact: true },
        { label: 'From a repository', path: '/admin/work/from-repository' },
        { label: 'Bin', path: '/admin/work/bin' }
      ] },
      { key: 'media', label: 'Media', icon: 'image', path: '/admin/media', tabs: [
        { label: 'Library', path: '/admin/media', exact: true },
        { label: 'Collections', path: '/admin/media/collections' }
      ] },
      { key: 'profile', label: 'Profile & history', icon: 'profile', path: '/admin/profile', tabs: [
        { label: 'Profile', path: '/admin/profile' },
        { label: 'Experience', path: '/admin/history/experience' },
        { label: 'Education', path: '/admin/history/education' },
        { label: 'Certificates', path: '/admin/history/certificates' },
        { label: 'Skills', path: '/admin/history/skills' },
        { label: 'Languages', path: '/admin/history/languages' },
        { label: 'Awards', path: '/admin/history/awards' },
        { label: 'Fill from a CV', path: '/admin/studio/cv-import' }
      ] },
      { key: 'pages', label: 'Pages', icon: 'page', path: '/admin/pages', tabs: [
        { label: 'Pages', path: '/admin/pages', exact: true },
        { label: 'Throughlines', path: '/admin/threads', exact: true },
        { label: 'Translations', path: '/admin/translations' }
      ] },
      { key: 'taxonomy', label: 'Tags & categories', icon: 'tag', path: '/admin/taxonomy' }
    ] },
    { title: 'Audience', sections: [
      { key: 'inbox', label: 'Inbox', icon: 'inbox', path: '/admin/feedback' },
      { key: 'visits', label: 'Visits', icon: 'chart', path: '/admin/visits' },
      { key: 'share', label: 'Share links', icon: 'share', path: '/admin/share-links' },
      { key: 'assistant', label: 'Conversations', icon: 'message', path: '/admin/studio/assistant' }
    ] },
    { title: 'Site', sections: [
      { key: 'site', label: 'Site settings', icon: 'website', path: '/admin/site', tabs: [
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
      { key: 'notifications', label: 'Notifications', icon: 'bell', path: '/admin/notifications' },
      { key: 'account', label: 'Account & security', icon: 'shield', path: '/admin/account', tabs: [
        { label: 'Account & security', path: '/admin/account', exact: true },
        { label: 'Users', path: '/admin/account/users', adminOnly: true }
      ] },
      { key: 'advanced', label: 'Advanced', icon: 'server', path: '/admin/system/integrations', tabs: [
        { label: 'Integrations', path: '/admin/system/integrations' },
        { label: 'Activity', path: '/admin/system/audit', adminOnly: true },
        { label: 'Delivery', path: '/admin/system/outbox', adminOnly: true },
        { label: 'Error codes', path: '/admin/system/errors' },
        { label: 'Composition schema', path: '/admin/system/schema' },
        { label: 'Register a stored file', path: '/admin/system/media-register', adminOnly: true },
        { label: 'Architecture', path: '/admin/system/architecture' }
      ] }
    ] }
  ];

  private readonly url = toSignal(
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(e => (e as NavigationEnd).urlAfterRedirects), startWith(this.router.url)),
    { initialValue: this.router.url }
  );

  /** The section the open route belongs to, from the deepest route's `data.section`. */
  readonly section = computed(() => {
    this.url();
    let r = this.route;
    while (r.firstChild) r = r.firstChild;
    return (r.snapshot.data['section'] as string | undefined) ?? null;
  });

  private readonly admin = computed(() => this.access.canManageUsers() === true);
  private readonly allowed = (x: { adminOnly?: boolean }) => !x.adminOnly || this.admin();

  readonly visibleGroups = computed(() =>
    this.groups.map(g => ({ ...g, sections: g.sections.filter(this.allowed) })).filter(g => g.sections.length));

  readonly current = computed(() => this.groups.flatMap(g => g.sections).find(s => s.key === this.section()) ?? null);

  /** The open section's tabs - only on its own list screens, not on a detail screen inside it. */
  readonly tabs = computed(() => {
    const tabs = this.current()?.tabs?.filter(this.allowed);
    if (!tabs || tabs.length < 2) return null;
    const path = this.url().split(/[?#]/)[0];
    return tabs.some(t => t.path === path) ? tabs : null;
  });

  /** Every screen a person can open from the sidebar, by name, with its section for context. */
  private readonly destinations = computed(() => this.visibleGroups().flatMap(g => g.sections).flatMap(s =>
    s.tabs?.length
      ? s.tabs.filter(this.allowed).map(t => ({ label: t.label, path: t.path, icon: s.icon, within: t.label === s.label ? '' : s.label }))
      : [{ label: s.label, path: s.path, icon: s.icon, within: '' }]));

  readonly hits = computed(() => {
    const q = this.query().trim().toLowerCase();
    const all = this.destinations();
    if (!q) return all.slice(0, 12);
    const starts = all.filter(d => d.label.toLowerCase().startsWith(q));
    const contains = all.filter(d => !starts.includes(d) && (d.label + ' ' + d.within).toLowerCase().includes(q));
    return [...starts, ...contains].slice(0, 12);
  });

  constructor() {
    void this.access.check();
    // A choice on a narrow screen closes the menu it was made in.
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => this.open.set(false));
  }

  initials(name: string): string {
    const parts = name.replace(/@.*/, '').split(/[\s._-]+/).filter(Boolean);
    return ((parts[0]?.[0] ?? '') + (parts[1]?.[0] ?? '')).toUpperCase() || '?';
  }

  setQuery(e: Event): void {
    this.query.set((e.target as HTMLInputElement).value);
    this.cursor.set(0);
  }

  openJump(): void {
    this.query.set('');
    this.cursor.set(0);
    this.jumping.set(true);
    setTimeout(() => this.jumpInput()?.nativeElement.focus());
  }

  shortcut(e: KeyboardEvent): void {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      if (this.jumping()) this.jumping.set(false); else this.openJump();
    } else if (e.key === 'Escape' && this.jumping()) {
      this.jumping.set(false);
    }
  }

  jumpKey(e: KeyboardEvent): void {
    const n = this.hits().length;
    if (e.key === 'ArrowDown') { e.preventDefault(); this.cursor.set(n ? (this.cursor() + 1) % n : 0); }
    else if (e.key === 'ArrowUp') { e.preventDefault(); this.cursor.set(n ? (this.cursor() - 1 + n) % n : 0); }
    else if (e.key === 'Enter') {
      const hit = this.hits()[this.cursor()];
      if (hit) { e.preventDefault(); this.jumping.set(false); void this.router.navigateByUrl(hit.path); }
    }
  }

  async out(): Promise<void> {
    this.access.forget();
    await this.session.signOut();
    await this.router.navigate(['/admin/login']);
  }
}
