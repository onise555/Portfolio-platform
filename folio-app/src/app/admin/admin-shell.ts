import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { ActivatedRoute, NavigationEnd, NavigationStart, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { filter, firstValueFrom, map, startWith } from 'rxjs';
import { Icon, IconName } from 'design';
import { AccountAccess } from './account/account-access';
import { AdminApi, OwnerCounts } from './admin-api';
import { AdminSession } from './admin-session';
import { AdminCrumb } from './shared/crumb';
import { UnsavedPrompt } from './shared/unsaved';
import { ToastHost } from './shared/ui/toasts';

/** One screen inside a section: a tab under the section's heading. */
interface Tab { label: string; path: string; exact?: boolean; adminOnly?: boolean; }
/** One sidebar entry: a section, opened at its first tab. `count` names the number beside it. */
interface Section { key: string; label: string; icon: IconName; path: string; tabs?: Tab[]; adminOnly?: boolean; count?: keyof OwnerCounts; }
interface Group { title: string | null; sections: Section[]; }
interface Crumb { label: string; path: string | null; }

/**
 * The owner's shell, as the design sheet draws it (v13, section 14): a rail, a top bar, the
 * screen.
 *
 * The rail is 240px on the panel ground from 1024, grouped Content · Audience · Site · You, the
 * open section a white card, a count beside the entries that have one (pieces, files, pages,
 * what waits in the inbox, live share links, deliveries that stopped) - one read of
 * `GET /portfolios/{id}/counts` per navigation. Between 601 and 1023 the rail is 64px of icons and
 * says a name when one is pointed at or focused. On a phone it is gone, and Menu opens the same
 * list over the whole screen.
 *
 * The top bar is 56px over every screen: the path ("Work / Relay" - a detail screen names its
 * item through AdminCrumb), Jump to (Ctrl/⌘ K, any screen by name) and the bell, which leads to
 * the notifications and carries a dot while a delivery waits for a person. The screen below is
 * at most 1120 wide. Sections that hold several screens show them as tabs above the screen.
 */
@Component({
  selector: 'folio-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon, ToastHost],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  host: { '(document:keydown)': 'shortcut($event)' },
  template: `
    <div class="shell">
      <aside class="rail" aria-label="Admin">
        <a class="brand" routerLink="/admin" (mouseenter)="tipAt($event, 'Overview')" (mouseleave)="tip.set(null)">
          <span class="mark" aria-hidden="true">F</span><span class="rail__text">Folio</span>
        </a>
        <nav class="nav" aria-label="Admin sections">
          @for (g of visibleGroups(); track g.title) {
            <div class="nav__g">
              @if (g.title) { <p class="nav__h">{{ g.title }}</p> }
              @for (s of g.sections; track s.key) {
                <a class="nav__a" [routerLink]="s.path" [class.on]="section() === s.key" [attr.aria-current]="section() === s.key ? 'page' : null"
                   (mouseenter)="tipAt($event, s.label)" (mouseleave)="tip.set(null)" (focus)="tipAt($event, s.label)" (blur)="tip.set(null)">
                  <folio-icon [name]="s.icon" /><span class="rail__text">{{ s.label }}</span>
                  @if (count(s); as n) { <small class="nav__n" [attr.aria-label]="n + ' ' + s.label">{{ n }}</small> }
                </a>
              }
            </div>
          }
        </nav>
        <div class="foot">
          <a class="foot__site" href="/" target="_blank" rel="noopener" (mouseenter)="tipAt($event, 'View the site')" (mouseleave)="tip.set(null)">
            <folio-icon name="website" /><span class="rail__text">View the site</span>
          </a>
          @if (session.user(); as u) {
            <div class="who">
              <span class="who__i" aria-hidden="true">{{ initials(u.displayName || u.email || '') }}</span>
              <span class="who__t rail__text">{{ who() }}</span>
              <button type="button" class="ibtn who__out" (click)="out()" aria-label="Sign out"
                      (mouseenter)="tipAt($event, 'Sign out')" (mouseleave)="tip.set(null)"><folio-icon name="logout" /></button>
            </div>
          }
        </div>
      </aside>

      <div class="main">
        <header class="top">
          <button type="button" class="ibtn top__menu" aria-label="Menu" aria-controls="admin-menu" [attr.aria-expanded]="open()" (click)="openMenu()">
            <folio-icon name="menu" />
          </button>
          <nav class="crumb" aria-label="Where you are">
            @for (c of crumbs(); track $index; let last = $last) {
              @if (last) {
                <b aria-current="page">{{ c.label }}</b>
              } @else {
                <a [routerLink]="c.path">{{ c.label }}</a><span class="crumb__sep" aria-hidden="true">/</span>
              }
            }
          </nav>
          <button type="button" class="search" (click)="openJump()" aria-label="Jump to a screen">
            <folio-icon name="search" /><span class="search__t">Jump to…</span><kbd class="search__k">{{ mac ? '⌘K' : 'Ctrl K' }}</kbd>
          </button>
          <a class="ibtn bell" routerLink="/admin/notifications" [attr.aria-label]="bellLabel()">
            <folio-icon name="bell" />@if (stuck()) { <i class="bell__dot" aria-hidden="true"></i> }
          </a>
        </header>

        <!-- Not <main>: the app shell already has one, and a page has one main landmark. -->
        <div class="body">
          @if (session.portfolioMissing()) {
            <p class="first"><span>This account has no portfolio yet. Make it first; every other screen fills it in.</span>
              <a class="button button--small" routerLink="/admin/portfolio/new">Create your portfolio</a></p>
          } @else if (session.portfolioState() === 'error') {
            <p class="first first--bad" role="alert"><span>Your portfolio could not be read just now.</span>
              <button type="button" class="button button--quiet button--small" (click)="session.ensure()">Try again</button></p>
          }
          @if (tabs(); as t) {
            <nav class="tabs" [attr.aria-label]="current()?.label">
              @for (tab of t; track tab.path) {
                <a class="tabs__tab" [routerLink]="tab.path" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: !!tab.exact }" ariaCurrentWhenActive="page">{{ tab.label }}</a>
              }
            </nav>
          }
          <router-outlet />
        </div>
      </div>
    </div>

    @if (open()) {
      <div class="menu" id="admin-menu" role="dialog" aria-modal="true" aria-label="Menu" (keydown.escape)="open.set(false)">
        <div class="menu__top">
          <a class="brand" routerLink="/admin"><span class="mark" aria-hidden="true">F</span><span>Folio</span></a>
          <button #menuClose type="button" class="ibtn" aria-label="Close the menu" (click)="open.set(false)"><folio-icon name="close" /></button>
        </div>
        <nav class="nav" aria-label="Admin sections">
          @for (g of visibleGroups(); track g.title) {
            <div class="nav__g">
              @if (g.title) { <p class="nav__h">{{ g.title }}</p> }
              @for (s of g.sections; track s.key) {
                <a class="nav__a" [routerLink]="s.path" [class.on]="section() === s.key" [attr.aria-current]="section() === s.key ? 'page' : null">
                  <folio-icon [name]="s.icon" /><span>{{ s.label }}</span>
                  @if (count(s); as n) { <small class="nav__n">{{ n }}</small> }
                </a>
              }
            </div>
          }
          <div class="foot">
            <a class="foot__site" href="/" target="_blank" rel="noopener"><folio-icon name="website" /><span>View the site</span></a>
            @if (session.user(); as u) {
              <div class="who">
                <span class="who__i" aria-hidden="true">{{ initials(u.displayName || u.email || '') }}</span>
                <span class="who__t">{{ who() }}</span>
                <button type="button" class="ibtn who__out" (click)="out()" aria-label="Sign out"><folio-icon name="logout" /></button>
              </div>
            }
          </div>
        </nav>
      </div>
    }

    @if (tip(); as t) {
      <span class="tip" role="presentation" [style.top.px]="t.y" [style.left.px]="t.x">{{ t.text }}</span>
    }

    <folio-admin-toasts />

    @if (jumping()) {
      <div class="jump" role="presentation" (click)="jumping.set(false)">
        <div class="jump__box" role="dialog" aria-modal="true" aria-label="Jump to a screen" (click)="$event.stopPropagation()">
          <div class="jump__field">
            <folio-icon name="search" />
            <input #jumpInput class="jump__input" type="search" placeholder="Jump to a screen…" autocomplete="off" spellcheck="false"
                   [value]="query()" (input)="setQuery($event)" (keydown)="jumpKey($event)"
                   role="combobox" aria-expanded="true" aria-controls="jump-list" [attr.aria-activedescendant]="'jump-' + cursor()" />
            <kbd>Esc</kbd>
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
      <div class="dlg" role="presentation" (click)="q.answer(false)">
        <div class="dlg__c" role="alertdialog" aria-modal="true" aria-labelledby="leave-title" aria-describedby="leave-text" (click)="$event.stopPropagation()" (keydown.escape)="q.answer(false)">
          <h2 class="dlg__t" id="leave-title">Leave without saving?</h2>
          <p class="dlg__p" id="leave-text">You have {{ q.what }} that are not saved yet. Leaving now loses them.</p>
          <div class="dlg__a">
            <button type="button" class="button button--quiet" (click)="q.answer(false)" autofocus>Stay and save</button>
            <button type="button" class="button button--danger" (click)="q.answer(true)">Leave without saving</button>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    :host { display: block; }
    .shell { display: grid; grid-template-columns: 240px minmax(0, 1fr); min-block-size: 100svh; background: var(--folio-bg); }

    /* ---- the rail ------------------------------------------------------------------------- */
    .rail {
      position: sticky; inset-block-start: 0; block-size: 100svh;
      display: grid; grid-template-rows: auto minmax(0, 1fr) auto; gap: 10px; min-inline-size: 0;
      padding: 12px; border-inline-end: 1px solid var(--folio-border); background: var(--folio-ground);
    }
    .brand {
      display: flex; align-items: center; gap: 10px; block-size: 44px; padding: 0 8px;
      font-weight: 600; font-size: 14.5px; color: var(--folio-text-title); text-decoration: none; white-space: nowrap;
      border-radius: 9px;
    }
    .mark {
      display: inline-grid; place-items: center; flex: none; inline-size: 28px; block-size: 28px; border-radius: 7px;
      background: var(--folio-text-title); color: var(--folio-bg); font-size: 13px; font-weight: 600; letter-spacing: -0.04em;
    }
    .nav { display: grid; align-content: start; gap: 12px; min-block-size: 0; overflow-y: auto; scrollbar-width: none; overscroll-behavior: contain; }
    .nav::-webkit-scrollbar { display: none; }
    .nav__g { display: grid; gap: 2px; }
    .nav__h {
      margin: 0; padding: 6px 10px 4px;
      font-family: var(--folio-font-mono); font-size: 11px; font-weight: 500;
      letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint);
    }
    .nav__a {
      display: flex; align-items: center; gap: 10px; block-size: 38px; padding: 0 10px; min-inline-size: 0;
      border: 1px solid transparent; border-radius: 9px;
      color: var(--folio-text-muted); font-size: 14px; font-weight: 500; text-decoration: none; white-space: nowrap;
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .nav__a folio-icon { flex: none; font-size: 18px; color: var(--folio-text-faint); transition: color var(--folio-duration-small) var(--folio-ease); }
    .nav__a:hover { background: var(--folio-raised); color: var(--folio-text-title); }
    .nav__a:hover folio-icon { color: var(--folio-text-title); }
    .nav__a.on { background: var(--folio-surface); color: var(--folio-text-title); border-color: var(--folio-border); box-shadow: 0 1px 2px rgb(0 0 0 / 0.05); }
    .nav__a.on folio-icon { color: var(--folio-text-title); }
    .nav__n { margin-inline-start: auto; font-family: var(--folio-font-mono); font-size: 11.5px; font-weight: 500; color: var(--folio-text-faint); font-variant-numeric: tabular-nums; }
    .foot { display: grid; gap: 4px; padding-block-start: 10px; border-block-start: 1px solid var(--folio-border); }
    .foot__site {
      display: flex; align-items: center; gap: 10px; block-size: 36px; padding: 0 10px; border-radius: 9px;
      font-size: 13.5px; font-weight: 500; color: var(--folio-text-muted); text-decoration: none; white-space: nowrap;
    }
    .foot__site folio-icon { flex: none; font-size: 16px; }
    .foot__site:hover { background: var(--folio-raised); color: var(--folio-text-title); }
    .who { display: flex; align-items: center; gap: 10px; min-inline-size: 0; padding: 4px 0 0 8px; font-size: 13.5px; color: var(--folio-text-title); }
    .who__i {
      display: inline-grid; place-items: center; flex: none; inline-size: 28px; block-size: 28px; border-radius: 50%;
      background: var(--folio-raised); border: 1px solid var(--folio-border); font-size: 11px; font-weight: 600;
    }
    .who__t { flex: 1; min-inline-size: 0; overflow-wrap: anywhere; }
    .who__out { flex: none; color: var(--folio-text-faint); }
    .who__out:hover { color: var(--admin-danger); }

    .ibtn {
      position: relative; display: inline-grid; place-items: center; flex: none; inline-size: 36px; block-size: 36px;
      padding: 0; border: 0; border-radius: 10px; background: transparent; color: var(--folio-text-title);
      font-size: 18px; cursor: pointer; text-decoration: none;
      transition: background var(--folio-duration-small) var(--folio-ease), transform 120ms var(--folio-ease);
    }
    .ibtn::after { content: ""; position: absolute; inset: -4px; }
    .ibtn:hover { background: var(--folio-raised); }
    .ibtn:active { transform: scale(0.94); }
    :is(.ibtn, .brand, .nav__a, .foot__site, .search, .crumb a):focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    /* ---- the top bar and the body ------------------------------------------------------------ */
    .main { display: grid; grid-template-rows: auto minmax(0, 1fr); min-inline-size: 0; }
    .top {
      position: sticky; inset-block-start: 0; z-index: 30;
      display: flex; align-items: center; gap: 12px; block-size: 56px; padding: 0 24px;
      border-block-end: 1px solid var(--folio-border);
      background: color-mix(in oklab, var(--folio-bg) 90%, transparent);
      backdrop-filter: blur(12px); -webkit-backdrop-filter: blur(12px);
    }
    .top__menu { display: none; }
    .crumb { display: flex; align-items: center; flex-wrap: wrap; gap: 0 8px; min-inline-size: 0; font-size: 14px; color: var(--folio-text-muted); }
    .crumb a { color: inherit; text-decoration: none; border-radius: 4px; }
    .crumb a:hover { color: var(--folio-text-title); }
    .crumb b { color: var(--folio-text-title); font-weight: 600; overflow-wrap: anywhere; }
    .crumb__sep { color: var(--folio-text-faint); }
    .search {
      margin-inline-start: auto; display: flex; align-items: center; gap: 8px; flex: none;
      inline-size: 220px; block-size: 36px; padding: 0 10px;
      border: 1px solid var(--folio-border); border-radius: 9px; background: var(--folio-surface);
      color: var(--folio-text-faint); font: inherit; font-size: 13.5px; text-align: start; cursor: pointer;
      transition: border-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .search folio-icon { font-size: 16px; flex: none; }
    .search:hover { border-color: var(--folio-control); color: var(--folio-text-muted); }
    .search__t { flex: 1; }
    .search__k { margin-inline-start: auto; padding: 0; border: 0; background: none; font-family: var(--folio-font-mono); font-size: 11px; letter-spacing: var(--folio-tracking-meta); color: var(--folio-text-faint); }
    .bell__dot {
      position: absolute; inset-block-start: 7px; inset-inline-end: 7px; inline-size: 7px; block-size: 7px; border-radius: 50%;
      background: var(--admin-danger); box-shadow: 0 0 0 2px var(--folio-bg);
    }
    .body { display: grid; gap: 20px; align-content: start; inline-size: 100%; max-inline-size: 1120px; min-inline-size: 0; padding: 24px 24px 48px; }
    .first {
      display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 10px 16px; margin: 0;
      padding: 12px 16px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface); font-size: 14.5px;
    }
    .first--bad { border-color: color-mix(in oklab, var(--admin-danger) 35%, var(--folio-border)); background: var(--admin-danger-soft); color: var(--admin-danger); }
    @media (max-width: 559.98px) { .first .button { inline-size: 100%; } }

    /* The section's screens: 40 tall, the open one underlined in the ink, a phone wraps them. */
    .tabs { display: flex; flex-wrap: wrap; gap: 2px; border-block-end: 1px solid var(--folio-border); }
    .tabs__tab {
      position: relative; display: inline-flex; align-items: center; block-size: 40px; padding: 0 12px;
      color: var(--folio-text-muted); font-size: 14px; font-weight: 500; text-decoration: none; white-space: nowrap;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .tabs__tab:hover { color: var(--folio-text-title); }
    .tabs__tab.on { color: var(--folio-text-title); }
    .tabs__tab.on::after { content: ""; position: absolute; inset-inline: 10px; inset-block-end: -1px; block-size: 2px; border-radius: 2px; background: var(--folio-text-title); }
    .tabs__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; border-radius: 6px; }

    /* ---- a tablet: 64px of icons, the names on hover and focus ----------------------------- */
    @media (max-width: 1023.98px) {
      .shell { grid-template-columns: 64px minmax(0, 1fr); }
      .rail { padding: 12px 10px; }
      .rail .rail__text, .rail .nav__h, .rail .nav__n { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
      .rail .nav__g { gap: 2px; }
      .rail .nav__g + .nav__g { padding-block-start: 10px; border-block-start: 1px solid var(--folio-border); }
      .rail .brand, .rail .nav__a, .rail .foot__site { justify-content: center; padding: 0; }
      .rail .who { flex-direction: column; padding: 4px 0 0; gap: 6px; }
      .search { inline-size: 180px; }
    }
    .tip {
      position: fixed; z-index: 70; translate: 0 -50%; pointer-events: none;
      padding: 6px 10px; border-radius: 8px; background: var(--folio-text-title); color: var(--folio-bg);
      font-size: 13px; font-weight: 500; white-space: nowrap; box-shadow: var(--admin-float);
    }

    /* ---- a phone: no rail; Menu opens the list over the whole screen ----------------------- */
    @media (max-width: 600px) {
      .shell { grid-template-columns: minmax(0, 1fr); }
      .rail { display: none; }
      .top { padding: 0 16px; gap: 8px; }
      .top__menu { display: inline-grid; margin-inline-start: -6px; }
      .crumb { font-size: 14.5px; }
      .search { inline-size: 36px; padding: 0; justify-content: center; border-color: transparent; background: transparent; color: var(--folio-text-title); }
      .search folio-icon { font-size: 18px; }
      .search__t, .search__k { display: none; }
      .body { padding: 16px 16px 40px; gap: 16px; }
    }
    .menu {
      position: fixed; inset: 0; z-index: 65; display: grid; grid-template-rows: auto minmax(0, 1fr);
      padding: 0 16px 20px; padding-block-end: calc(20px + env(safe-area-inset-bottom, 0px));
      background: var(--folio-bg); animation: shell-in var(--folio-duration-medium) var(--folio-ease) both;
    }
    .menu__top { display: flex; align-items: center; justify-content: space-between; block-size: 56px; }
    .menu__top .brand { padding: 0; }
    .menu .nav { padding-block-start: 8px; }
    .menu .nav__a { block-size: 44px; font-size: 15.5px; }
    .menu .foot { margin-block-start: 4px; }
    @keyframes shell-in { from { opacity: 0; translate: 0 8px; } to { opacity: 1; translate: 0 0; } }

    /* ---- Jump to: a floating command box over a dimmed page ---------------------------------- */
    .jump { position: fixed; inset: 0; z-index: 60; display: grid; justify-items: center; align-items: start; padding: 12vh 16px 16px; background: color-mix(in oklab, var(--folio-text-title) 40%, transparent); }
    .jump__box { inline-size: min(36rem, 100%); border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); box-shadow: var(--admin-float); overflow: hidden; animation: shell-in var(--folio-duration-medium) var(--folio-ease) both; }
    .jump__field { display: flex; align-items: center; gap: 10px; padding: 0 16px; border-block-end: 1px solid var(--folio-border); color: var(--folio-text-faint); font-size: 18px; }
    .jump__field kbd { font-size: 11px; }
    .jump__input { flex: 1; min-inline-size: 0; min-block-size: 56px; border: 0; background: none; color: var(--folio-text-title); font: inherit; font-size: 16px; outline: none; }
    .jump__input::placeholder { color: var(--folio-text-faint); }
    .jump__list { list-style: none; margin: 0; padding: 6px; max-block-size: 50vh; overflow-y: auto; }
    .jump__list a { display: flex; align-items: center; gap: 10px; min-block-size: 44px; padding: 0 10px; border-radius: 9px; color: var(--folio-text); text-decoration: none; font-size: 14.5px; }
    .jump__list a folio-icon { flex: none; color: var(--folio-text-faint); font-size: 18px; }
    .jump__list a small { margin-inline-start: auto; color: var(--folio-text-faint); font-size: 12.5px; }
    .jump__list a.on { background: var(--folio-raised); color: var(--folio-text-title); }
    .jump__list a.on folio-icon { color: var(--folio-text-title); }
    .jump__none { padding: 16px; color: var(--folio-text-muted); font-size: 14.5px; }

    /* ---- a question that needs an answer: the sheet's dialog --------------------------------- */
    .dlg { position: fixed; inset: 0; z-index: 66; display: grid; place-items: center; padding: 16px; background: color-mix(in oklab, var(--folio-text-title) 40%, transparent); }
    .dlg__c {
      inline-size: min(440px, 100%); display: grid; gap: 14px; padding: 24px;
      border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); box-shadow: var(--admin-float);
      animation: shell-in var(--folio-duration-medium) var(--folio-ease) both;
    }
    .dlg__t { margin: 0; font-size: 18px; font-weight: 600; letter-spacing: -0.01em; color: var(--folio-text-title); }
    .dlg__p { margin: 0; color: var(--folio-text-muted); font-size: 14.5px; line-height: 1.5; }
    .dlg__a { display: flex; flex-wrap: wrap; justify-content: flex-end; gap: 8px; }
    @media (max-width: 420px) { .dlg__a .button { flex: 1 1 100%; } }
    @media (prefers-reduced-motion: reduce) { .menu, .jump__box, .dlg__c { animation: none; } }
  `
})
export class AdminShell {
  readonly session = inject(AdminSession);
  /** Whether this account may manage others - asked once. */
  readonly access = inject(AccountAccess);
  /** The unsaved-work question, asked by any editing screen and drawn here once. */
  readonly prompt = inject(UnsavedPrompt);
  private readonly crumb = inject(AdminCrumb);
  private readonly api = inject(AdminApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** The phone's menu, over the whole screen. */
  readonly open = signal(false);
  readonly jumping = signal(false);
  readonly query = signal('');
  readonly cursor = signal(0);
  /** The compact rail's name for what the pointer or the focus is on. */
  readonly tip = signal<{ text: string; x: number; y: number } | null>(null);
  readonly counts = signal<OwnerCounts | null>(null);
  private readonly jumpInput = viewChild<ElementRef<HTMLInputElement>>('jumpInput');
  private readonly menuClose = viewChild<ElementRef<HTMLButtonElement>>('menuClose');
  readonly mac = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform);
  private countsAsked = 0;

  readonly groups: Group[] = [
    { title: null, sections: [
      { key: 'overview', label: 'Overview', icon: 'dashboard', path: '/admin' }
    ] },
    { title: 'Content', sections: [
      { key: 'work', label: 'Work', icon: 'folder', path: '/admin/work', count: 'work', tabs: [
        { label: 'All work', path: '/admin/work', exact: true },
        { label: 'From a repository', path: '/admin/work/from-repository' },
        { label: 'Bin', path: '/admin/work/bin' }
      ] },
      { key: 'media', label: 'Media', icon: 'image', path: '/admin/media', count: 'media', tabs: [
        { label: 'Library', path: '/admin/media', exact: true },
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
        { label: 'Pages', path: '/admin/pages', exact: true },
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

  /** The deepest route: its `data.section` lights the rail, its title names a screen inside a section. */
  private readonly leaf = computed(() => {
    this.url();
    let r = this.route;
    while (r.firstChild) r = r.firstChild;
    return r.snapshot;
  });

  readonly section = computed(() => (this.leaf().data['section'] as string | undefined) ?? null);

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

  /**
   * "Work / Relay": the section, then the screen inside it when it is not the section's own -
   * a tab other than the first, or a detail screen by its item's name (AdminCrumb), else by the
   * route's title. The section's part is a link back to it.
   */
  readonly crumbs = computed<Crumb[]>(() => {
    const s = this.current();
    const title = (this.leaf().title ?? '').trim();
    if (!s) return [{ label: title || 'Admin', path: null }];
    const path = this.url().split(/[?#]/)[0];
    const tab = s.tabs?.find(t => t.path === path);
    const own = path === s.path || (!!tab && tab.path === s.tabs?.[0]?.path);
    const named = this.crumb.label();
    const inner = named ?? (tab ? tab.label : title);
    if (own || !inner || inner === s.label) return [{ label: s.label, path: null }];
    return [{ label: s.label, path: s.path }, { label: inner, path: null }];
  });

  /** The first name and the role, as the rail's foot says it. */
  readonly who = computed(() => {
    const u = this.session.user();
    const first = (u?.displayName || u?.email?.replace(/@.*/, '') || 'You').trim().split(/\s+/)[0];
    return this.session.portfolio() ? `${first} · owner` : first;
  });

  /** A delivery stopped and waits for a person: the bell's dot. */
  readonly stuck = computed(() => (this.counts()?.deliveriesParked ?? 0) > 0);
  readonly bellLabel = computed(() => {
    const n = this.counts()?.deliveriesParked ?? 0;
    return n > 0 ? `Notifications - ${n} ${n === 1 ? 'delivery waits' : 'deliveries wait'} for you` : 'Notifications';
  });

  /** Every screen a person can open from the rail, by name, with its section for context. */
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
    const destroyed = inject(DestroyRef);
    // A name belongs to the screen that set it; the phone's menu closes after its choice.
    this.router.events.pipe(filter(e => e instanceof NavigationStart), takeUntilDestroyed()).subscribe(() => this.crumb.set(null));
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => {
      this.open.set(false);
      this.tip.set(null);
      void this.loadCounts();
      this.labelTables();
    });
    afterNextRender(() => {
      void this.loadCounts();
      // Every table on a phone reads as cards; each cell needs its column's name for that.
      let queued = 0;
      const watch = new MutationObserver(() => {
        if (queued) return;
        queued = requestAnimationFrame(() => { queued = 0; this.labelTables(); });
      });
      watch.observe(this.host.nativeElement, { childList: true, subtree: true });
      destroyed.onDestroy(() => { watch.disconnect(); cancelAnimationFrame(queued); });
      const refresh = () => { if (document.visibilityState === 'visible') void this.loadCounts(); };
      document.addEventListener('visibilitychange', refresh);
      destroyed.onDestroy(() => document.removeEventListener('visibilitychange', refresh));
    });
  }

  /** The number beside a rail entry, or nothing - nought is not worth saying. */
  count(s: Section): number | null {
    const n = s.count ? this.counts()?.[s.count] : null;
    return typeof n === 'number' && n > 0 ? n : null;
  }

  /** The compact rail names what is pointed at; the full rail already says it. */
  tipAt(e: Event, text: string): void {
    if (typeof window === 'undefined' || !window.matchMedia('(min-width: 601px) and (max-width: 1023.98px)').matches) return;
    const r = (e.currentTarget as HTMLElement).getBoundingClientRect();
    this.tip.set({ text, x: Math.round(r.right + 10), y: Math.round(r.top + r.height / 2) });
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
    this.open.set(false);
    this.jumping.set(true);
    setTimeout(() => this.jumpInput()?.nativeElement.focus());
  }

  shortcut(e: KeyboardEvent): void {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      if (this.jumping()) this.jumping.set(false); else this.openJump();
    } else if (e.key === 'Escape' && this.jumping()) {
      this.jumping.set(false);
    } else if (e.key === 'Escape' && this.open()) {
      this.open.set(false);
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

  /** One read for the rail's numbers; at most one every two seconds, and a failure keeps the last. */
  private async loadCounts(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const now = Date.now();
    if (!id || now - this.countsAsked < 2000) return;
    this.countsAsked = now;
    try { this.counts.set(await firstValueFrom(this.api.counts(id))); } catch { /* the rail keeps what it had */ }
  }

  /** Each table cell gets its column's name, which a phone shows in front of the value. */
  private labelTables(): void {
    for (const table of Array.from(this.host.nativeElement.querySelectorAll<HTMLTableElement>('table.table'))) {
      const heads = Array.from(table.querySelectorAll('thead th')).map(th => (th.textContent ?? '').trim());
      if (!heads.length) continue;
      for (const row of Array.from(table.querySelectorAll('tbody tr'))) {
        Array.from(row.children).forEach((cell, i) => {
          const label = heads[i];
          if (label && cell.getAttribute('data-label') !== label) cell.setAttribute('data-label', label);
        });
      }
    }
  }

  /** The phone's menu, with the focus on its close button so Escape and Tab start there. */
  openMenu(): void {
    this.open.set(true);
    setTimeout(() => this.menuClose()?.nativeElement.focus());
  }
}
