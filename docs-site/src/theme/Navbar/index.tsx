// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
import React, {useCallback, useEffect, useRef, type ReactNode} from 'react';
import clsx from 'clsx';
import Link from '@docusaurus/Link';
import useBaseUrl from '@docusaurus/useBaseUrl';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import useIsBrowser from '@docusaurus/useIsBrowser';
import {useLocation} from '@docusaurus/router';
import {translate} from '@docusaurus/Translate';
import {useActiveDocContext, useVersions} from '@docusaurus/plugin-content-docs/client';
import {useColorMode, useThemeConfig} from '@docusaurus/theme-common';
import {useAlternatePageUtils, useNavbarMobileSidebar} from '@docusaurus/theme-common/internal';
import NavbarMobileSidebar from '@theme/Navbar/MobileSidebar';
import SearchBar from '@theme/SearchBar';
import {
  PRODUCTION_PERFORMANCE,
  PRODUCTION_WEBSITE,
  REPOSITORY_URL,
  performancePage,
  siteOrigin,
  uiLanguages,
  websitePage,
  websitePages,
} from '@site/src/components/siteLinks';
import type {ThemeChoice} from '@site/src/components/themeChoice';
import {useVersionedPath} from '@site/src/components/useDocsVersion';
import {keepThemeChoice, onSharedHost, sharedThemeCookie, themeChoiceFromLink} from '@site/src/clientModules/themeSync';

/*
 * The top bar of the website (contextindex-website: Layout/MainLayout.razor, Components/LanguageSwitch.razor, wwwroot/js/site.js),
 * copied 1:1 like the performance site does, so the three sites share one navigation: Home, How it works, Performance, Docs, Download,
 * the language menu, the GitHub button and the theme menu. Here Docs is the active item. Below it, the documentation's own sections as a row of section
 * tabs (the performance site's report pages), with the search and, on narrow screens, the button of the documentation menu.
 * Styles: src/css/site.css (the website's rules) and src/css/custom.css (the tab row).
 */

/*
 * The behaviour of the website's menus (site.js): a menu closes on a click or focus outside and on Escape (focus back on the button); the
 * arrow keys, Home and End move through its items. Used by the language menu and the version menu.
 */
function useMenuKeys(menu: React.RefObject<HTMLDetailsElement | null>, itemSelector: string, shown = true): void {
  useEffect(() => {
    const picker = menu.current;
    if (!shown || !picker) return undefined;
    const outside = (event: Event) => {
      if (picker.open && !picker.contains(event.target as Node)) picker.open = false;
    };
    const keys = (event: KeyboardEvent) => {
      if (!picker.contains(event.target as Node)) return;
      if (event.key === 'Escape' && picker.open) {
        event.preventDefault();
        picker.open = false;
        picker.querySelector('summary')?.focus();
        return;
      }
      if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) return;
      event.preventDefault();
      const items = Array.from(picker.querySelectorAll<HTMLAnchorElement>(itemSelector));
      const index = items.indexOf(document.activeElement as HTMLAnchorElement);
      picker.open = true;
      let next: number;
      if (event.key === 'Home') next = 0;
      else if (event.key === 'End') next = items.length - 1;
      else if (index < 0) next = event.key === 'ArrowUp' ? items.length - 1 : 0;
      else next = (index + (event.key === 'ArrowUp' ? -1 : 1) + items.length) % items.length;
      items[next]?.focus();
    };
    document.addEventListener('pointerdown', outside);
    document.addEventListener('focusin', outside);
    document.addEventListener('keydown', keys);
    return () => {
      document.removeEventListener('pointerdown', outside);
      document.removeEventListener('focusin', outside);
      document.removeEventListener('keydown', keys);
    };
  }, [menu, itemSelector, shown]);
}

function LanguageMenu(): ReactNode {
  const {i18n} = useDocusaurusContext();
  const {search, hash, pathname} = useLocation();
  const alternate = useAlternatePageUtils();
  const flags = useBaseUrl('/img/flags/');
  const menu = useRef<HTMLDetailsElement>(null);
  const locales = uiLanguages.filter(language => i18n.locales.includes(language.code));
  const current = locales.find(language => language.code === i18n.currentLocale) ?? locales[0];
  const label = translate({id: 'ci.site.language', message: 'Language', description: 'Label of the language menu in the top bar'});

  useMenuKeys(menu, '[data-ci-langpick-item]');

  // A page change inside the documentation closes the menu.
  useEffect(() => {
    if (menu.current) menu.current.open = false;
  }, [pathname]);

  return (
    <details className="ci-langpick" data-ci-langpick data-testid="language-picker" ref={menu}>
      <summary className="ci-langpick-trigger" aria-label={`${label}: ${current.name}`} title={label} data-testid="language-picker-trigger">
        <img className="ci-flag" src={`${flags}${current.flag}.svg`} alt="" width={20} height={15} decoding="async" />
        <span className="ci-langpick-code" aria-hidden="true">
          {current.code.toUpperCase()}
        </span>
        <svg className="ci-langpick-chevron" viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="m6 9 6 6 6-6" />
        </svg>
      </summary>
      <ul className="ci-langpick-list" role="list" aria-label={label}>
        {locales.map(language => {
          const isCurrent = language === current;
          const href = `${alternate.createUrl({locale: language.code, fullyQualified: false})}${search}${hash}`;
          return (
            <li key={language.code}>
              <a
                href={href}
                className={clsx('ci-langpick-item', isCurrent && 'ci-langpick-current')}
                data-ci-langpick-item
                hrefLang={language.code}
                lang={language.code}
                aria-current={isCurrent ? 'true' : undefined}
                data-testid={`language-option-${language.code}`}>
                <img className="ci-flag" src={`${flags}${language.flag}.svg`} alt="" width={20} height={15} decoding="async" loading="lazy" />
                <bdi className="ci-langpick-name">{language.name}</bdi>
                {isCurrent && (
                  <svg className="ci-langpick-check" viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <path d="m20 6-11 11-5-5" />
                  </svg>
                )}
              </a>
            </li>
          );
        })}
      </ul>
    </details>
  );
}

/*
 * The version menu of the documentation: the latest release, older releases and Next (main). It is shown below a documentation page
 * once a version has been cut (docs-site/README.md, "Versions"), built like the language menu, and leads to the same page in the
 * chosen version, or to the version's first page when that version does not have it.
 */
function VersionMenu(): ReactNode {
  const {pathname} = useLocation();
  const versions = useVersions(undefined);
  const {activeVersion, alternateDocVersions} = useActiveDocContext(undefined);
  const menu = useRef<HTMLDetailsElement>(null);
  const label = translate({id: 'ci.site.version', message: 'Documentation version', description: 'Label of the version menu below the top bar (the documentation exists once per release)'});
  const latest = translate({id: 'ci.site.versionLatest', message: 'latest', description: 'Version menu: marks the most recent release'});
  const shown = versions.length >= 2 && activeVersion !== undefined;
  useMenuKeys(menu, '[data-ci-version-item]', shown);

  // A page change inside the documentation closes the menu.
  useEffect(() => {
    if (menu.current) menu.current.open = false;
  }, [pathname]);

  if (!shown || !activeVersion) return null;
  const target = (version: (typeof versions)[number]) =>
    (alternateDocVersions[version.name] ?? version.docs.find(doc => doc.id === version.mainDocId))?.path ?? version.path;

  return (
    <details className="ci-langpick section-tabs-version" data-testid="version-picker" ref={menu}>
      <summary className="ci-langpick-trigger" aria-label={`${label}: ${activeVersion.label}`} title={label} data-testid="version-picker-trigger">
        <span className="ci-langpick-code">{activeVersion.label}</span>
        <svg className="ci-langpick-chevron" viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="m6 9 6 6 6-6" />
        </svg>
      </summary>
      <ul className="ci-langpick-list" role="list" aria-label={label}>
        {versions.map(version => {
          const isCurrent = version.name === activeVersion.name;
          return (
            <li key={version.name}>
              <Link
                to={target(version)}
                className={clsx('ci-langpick-item', isCurrent && 'ci-langpick-current')}
                data-ci-version-item
                aria-current={isCurrent ? 'true' : undefined}
                data-testid={`version-option-${version.name}`}>
                <bdi className="ci-langpick-name">{version.label}</bdi>
                {version.isLast && <span className="section-tabs-version-tag">{latest}</span>}
                {isCurrent && (
                  <svg className="ci-langpick-check" viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <path d="m20 6-11 11-5-5" />
                  </svg>
                )}
              </Link>
            </li>
          );
        })}
      </ul>
    </details>
  );
}

/** The theme menu's options (the values of the shared ci-theme cookie): sun, moon and a monitor for the system's choice. */
const themeOptions: ReadonlyArray<{value: ThemeChoice; icon: ReactNode}> = [
  {
    value: 'light',
    icon: (
      <>
        <circle cx="12" cy="12" r="4" />
        <path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4" />
      </>
    ),
  },
  {value: 'dark', icon: <path d="M20 15.1A8.5 8.5 0 0 1 8.9 4 8.5 8.5 0 1 0 20 15.1Z" />},
  {
    value: 'system',
    icon: (
      <>
        <rect x="3" y="4" width="18" height="12" rx="2" />
        <path d="M8 20h8M12 16v4" />
      </>
    ),
  },
];

/*
 * The theme menu of the contextindex.ch sites (website Layout/MainLayout.razor and wwwroot/js/theme-init.js, copied 1:1): Light, Dark or
 * System, built like the language menu (details/summary, a role menu of menuitemradio options marked by aria-checked; the arrow keys,
 * Home and End move through them, Escape closes and returns the focus). The trigger shows the icon of the choice (CSS on
 * html[data-theme-choice], which Docusaurus sets before the first paint). Docusaurus' color mode applies the theme; the choice is shared
 * with the other sites (src/clientModules/themeSync.ts, src/components/themeChoice.ts).
 */
function ThemeMenu(): ReactNode {
  const {colorModeChoice, setColorMode} = useColorMode();
  const isBrowser = useIsBrowser();
  const {pathname} = useLocation();
  const menu = useRef<HTMLDetailsElement>(null);
  // Docusaurus' choice is null for the system's theme. Before hydration no option is marked (as on the website before theme-init.js).
  const choice: ThemeChoice | null = isBrowser ? (colorModeChoice ?? 'system') : null;
  const label = translate({id: 'ci.site.theme', message: 'Theme', description: 'Label of the theme menu in the top bar (light, dark or the system\'s theme)'});
  const labels: Record<ThemeChoice, string> = {
    light: translate({id: 'ci.site.themeLight', message: 'Light', description: 'Theme menu in the top bar: the light theme'}),
    dark: translate({id: 'ci.site.themeDark', message: 'Dark', description: 'Theme menu in the top bar: the dark theme'}),
    system: translate({id: 'ci.site.themeSystem', message: 'System', description: 'Theme menu in the top bar: follow the theme of the operating system'}),
  };

  // Applies a choice through Docusaurus (html[data-theme], html[data-theme-choice], its storage), unless it is already shown.
  const apply = useCallback(
    (value: ThemeChoice) => {
      if (value !== document.documentElement.getAttribute('data-theme-choice')) setColorMode(value === 'system' ? null : value);
    },
    [setColorMode],
  );

  const close = (focus: boolean) => {
    const picker = menu.current;
    if (!picker) return;
    picker.open = false;
    if (focus) picker.querySelector('summary')?.focus();
  };

  // theme-init.js: closes on a click or focus outside and on Escape (focus back on the trigger); the arrow keys, Home and End move
  // through the options and open the menu.
  useEffect(() => {
    const picker = menu.current;
    if (!picker) return undefined;
    const outside = (event: Event) => {
      if (picker.open && !picker.contains(event.target as Node)) picker.open = false;
    };
    const keys = (event: KeyboardEvent) => {
      if (!picker.contains(event.target as Node)) return;
      if (event.key === 'Escape' && picker.open) {
        event.preventDefault();
        picker.open = false;
        picker.querySelector('summary')?.focus();
        return;
      }
      if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) return;
      event.preventDefault();
      const options = Array.from(picker.querySelectorAll<HTMLButtonElement>('[data-ci-theme-option]'));
      const index = options.indexOf(document.activeElement as HTMLButtonElement);
      const last = options.length - 1;
      picker.open = true;
      let next: number;
      if (event.key === 'Home') next = 0;
      else if (event.key === 'End') next = last;
      else if (index < 0) next = event.key === 'ArrowUp' ? last : 0;
      else next = (index + (event.key === 'ArrowUp' ? last : 1)) % options.length;
      options[next]?.focus();
    };
    document.addEventListener('pointerdown', outside);
    document.addEventListener('focusin', outside);
    document.addEventListener('keydown', keys);
    return () => {
      document.removeEventListener('pointerdown', outside);
      document.removeEventListener('focusin', outside);
      document.removeEventListener('keydown', keys);
    };
  }, []);

  // A choice that arrived with ?ci-theme but could not be stored applies to this tab. On a contextindex.ch host the shared cookie
  // holds the choice: it is followed when it changes on another site or in another tab (cookieStore where supported, else on return,
  // as theme-init.js does).
  useEffect(() => {
    const fromLink = themeChoiceFromLink();
    if (fromLink) apply(fromLink);
    if (!onSharedHost()) return undefined;
    const follow = () => {
      const shared = sharedThemeCookie();
      if (shared && shared !== document.documentElement.getAttribute('data-theme-choice')) {
        apply(shared);
        keepThemeChoice(shared);
      }
    };
    const visible = () => {
      if (!document.hidden) follow();
    };
    const cookieStore = (window as {cookieStore?: EventTarget}).cookieStore;
    follow();
    window.addEventListener('focus', follow);
    window.addEventListener('pageshow', follow);
    document.addEventListener('visibilitychange', visible);
    cookieStore?.addEventListener?.('change', follow);
    return () => {
      window.removeEventListener('focus', follow);
      window.removeEventListener('pageshow', follow);
      document.removeEventListener('visibilitychange', visible);
      cookieStore?.removeEventListener?.('change', follow);
    };
  }, [apply]);

  // A page change inside the documentation closes the menu.
  useEffect(() => {
    if (menu.current) menu.current.open = false;
  }, [pathname]);

  return (
    <details className="ci-langpick ci-themepick" data-ci-theme-menu data-ui-id="header.theme" data-testid="theme-picker" ref={menu}>
      <summary className="header-control ci-themepick-trigger" aria-label={label} title={label} data-testid="theme-picker-trigger">
        {themeOptions.map(option => (
          <svg key={option.value} className={`ci-themepick-icon ci-themepick-icon-${option.value}`} viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
            {option.icon}
          </svg>
        ))}
      </summary>
      <div className="ci-langpick-list" role="menu" aria-label={label}>
        {themeOptions.map(option => (
          <button
            key={option.value}
            type="button"
            className="ci-langpick-item"
            role="menuitemradio"
            aria-checked={choice === option.value}
            data-ci-theme-option={option.value}
            data-testid={`theme-option-${option.value}`}
            onClick={() => {
              apply(option.value);
              keepThemeChoice(option.value);
              close(true);
            }}>
            <svg className="ci-themepick-icon" viewBox="0 0 24 24" width="18" height="18" aria-hidden="true">
              {option.icon}
            </svg>
            <span className="ci-langpick-name">{labels[option.value]}</span>
            <svg className="ci-langpick-check" viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <path d="m20 6-11 11-5-5" />
            </svg>
          </button>
        ))}
      </div>
    </details>
  );
}

function TopBar(): ReactNode {
  const {i18n, siteConfig} = useDocusaurusContext();
  const locale = i18n.currentLocale;
  const website = siteOrigin(siteConfig.customFields?.websiteOrigin, PRODUCTION_WEBSITE);
  const performance = siteOrigin(siteConfig.customFields?.performanceOrigin, PRODUCTION_PERFORMANCE);
  const home = websitePage(website, locale);
  const homeLabel = translate({id: 'ci.site.home', message: 'Home', description: 'Top bar: the website\'s home page'});
  const bar = useRef<HTMLDivElement>(null);
  const githubLabel = translate({id: 'ci.site.github', message: 'GitHub', description: 'Top bar: the button to the public repository on GitHub'});

  // site.js and theme-init.js of the website: the bar's height for scroll-padding-top (and the sticky sidebar and table of contents),
  // and html[data-scrolled] for the hairline and shadow once the page is scrolled.
  useEffect(() => {
    const root = document.documentElement;
    const scrolled = () => {
      root.dataset.scrolled = String(window.scrollY > 4);
    };
    window.addEventListener('scroll', scrolled, {passive: true});
    scrolled();
    let observer: ResizeObserver | undefined;
    if (bar.current && typeof ResizeObserver !== 'undefined') {
      const element = bar.current;
      observer = new ResizeObserver(() => root.style.setProperty('--ci-site-header-h', `${Math.ceil(element.getBoundingClientRect().height)}px`));
      observer.observe(element);
    }
    return () => {
      window.removeEventListener('scroll', scrolled);
      observer?.disconnect();
    };
  }, []);

  return (
    <div className="site-topbar" data-testid="site-topbar" ref={bar}>
      {/* Docusaurus' table of contents measures `.navbar` for its anchor offset (theme-common useTOCHighlight) and fails without one:
          an invisible marker as tall as this top bar. Inline styles override Infima's .navbar rules. */}
      <div
        className="navbar"
        aria-hidden="true"
        style={{position: 'absolute', top: 0, left: 0, width: 0, height: 'calc(var(--ci-site-header-h, 76px) + var(--ci-docs-tabs-h, 0px))', padding: 0, margin: 0,
          border: 0, boxShadow: 'none', background: 'none', visibility: 'hidden', pointerEvents: 'none'}}
      />
      <header className="site-header">
        <a className="brand" href={home} aria-label={homeLabel}>
          <img className="logo-dark" src={useBaseUrl('/img/brand/contextindex-lockup-horizontal-dark.svg')} alt="ContextIndex" width={212} height={45} />
          <img className="logo-light" src={useBaseUrl('/img/brand/contextindex-lockup-horizontal-light.svg')} alt="ContextIndex" width={212} height={45} />
        </a>
        <nav className="site-nav" aria-label={translate({id: 'ci.site.navigation', message: 'Main navigation', description: 'Label of the top bar\'s navigation'})}>
          <a href={home} data-testid="nav-home">
            {homeLabel}
          </a>
          <a href={websitePage(website, locale, websitePages.howIndexingWorks)} data-testid="nav-how-it-works">
            {translate({id: 'ci.site.howItWorks', message: 'How it works', description: 'Top bar: the website\'s explainers'})}
          </a>
          <a href={performancePage(performance, locale)} data-testid="nav-performance">
            {translate({id: 'ci.site.performance', message: 'Performance', description: 'Top bar: the performance site'})}
          </a>
          <Link to="/" aria-current="page" data-testid="nav-docs">
            {translate({id: 'ci.site.docs', message: 'Docs', description: 'Top bar: this documentation site (the active item)'})}
          </Link>
          <a href={websitePage(website, locale, websitePages.download)} data-testid="nav-download">
            {translate({id: 'ci.site.download', message: 'Download', description: 'Top bar: the website\'s download page'})}
          </a>
        </nav>
        <div className="header-settings">
          <LanguageMenu />
          <a className="header-control" href={REPOSITORY_URL} target="_blank" rel="noopener noreferrer" data-ui-id="header.github" aria-label={githubLabel} title={githubLabel} data-testid="nav-github">
            <svg viewBox="0 0 16 16" width="20" height="20" fill="var(--ci-text-2)" aria-hidden="true">
              <path d="M6.766 11.328c-2.063-.25-3.516-1.734-3.516-3.656 0-.781.281-1.625.75-2.188-.203-.515-.172-1.609.063-2.062.625-.078 1.468.25 1.968.703.594-.187 1.219-.281 1.985-.281.765 0 1.39.094 1.953.265.484-.437 1.344-.765 1.969-.687.218.422.25 1.515.046 2.047.5.593.766 1.39.766 2.203 0 1.922-1.453 3.375-3.547 3.64.531.344.89 1.094.89 1.954v1.625c0 .468.391.734.86.547C13.781 14.359 16 11.53 16 8.03 16 3.61 12.406 0 7.984 0 3.563 0 0 3.61 0 8.031a7.88 7.88 0 0 0 5.172 7.422c.422.156.828-.125.828-.547v-1.25c-.219.094-.5.156-.75.156-1.031 0-1.64-.562-2.078-1.609-.172-.422-.36-.672-.719-.719-.187-.015-.25-.093-.25-.187 0-.188.313-.328.625-.328.453 0 .844.281 1.25.86.313.452.64.655 1.031.655s.641-.14 1-.5c.266-.265.47-.5.657-.656" />
            </svg>
          </a>
          <ThemeMenu />
        </div>
      </header>
    </div>
  );
}

type TabItem = {to?: string; label?: string; activeBaseRegex?: string};

/** A section tab: it leads to its section in the version of the documentation that is open. */
function TabLink({to, active, label}: {to: string; active: boolean; label: string}): ReactNode {
  const target = useVersionedPath(to);
  return (
    <Link to={target} aria-current={active ? 'page' : undefined}>
      {label}
    </Link>
  );
}

/** The documentation's sections (themeConfig.navbar.items, translated in i18n/<locale>/docusaurus-theme-classic/navbar.json). */
function SectionTabs(): ReactNode {
  const {pathname} = useLocation();
  const {navbar} = useThemeConfig();
  const mobileSidebar = useNavbarMobileSidebar();
  const tabs = (navbar.items as TabItem[]).filter(item => item.to && item.label);
  const row = useRef<HTMLDivElement>(null);
  // The tab row stays below the top bar while the page scrolls (owner 2026-12-05); its height joins the top bar's in the offsets of
  // anchors, the sticky sidebar and the table of contents (--ifm-navbar-height in custom.css).
  useEffect(() => {
    const root = document.documentElement;
    if (!row.current || typeof ResizeObserver === 'undefined') return undefined;
    const element = row.current;
    const observer = new ResizeObserver(() => root.style.setProperty('--ci-docs-tabs-h', `${Math.ceil(element.getBoundingClientRect().height)}px`));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  return (
    <div className="section-tabs-bar" ref={row}>
      <div className="site-shell section-tabs-row">
        {!mobileSidebar.disabled && (
          <button
            type="button"
            className="header-control section-tabs-menu"
            onClick={mobileSidebar.toggle}
            aria-label={translate({id: 'theme.docs.sidebar.toggleSidebarButtonAriaLabel', message: 'Toggle navigation bar'})}
            aria-expanded={mobileSidebar.shown}>
            <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" aria-hidden="true">
              <path d="M4 7h16M4 12h16M4 17h16" />
            </svg>
          </button>
        )}
        <nav className="tabs section-tabs" aria-label={translate({id: 'home.sections', message: 'Sections of the documentation'})} data-testid="section-tabs">
          {tabs.map(tab => {
            const active = tab.activeBaseRegex ? new RegExp(tab.activeBaseRegex).test(pathname) : false;
            return (
              <TabLink key={tab.to} to={tab.to!} active={active} label={tab.label!} />
            );
          })}
        </nav>
        <VersionMenu />
        <div className="section-tabs-search">
          <SearchBar />
        </div>
      </div>
    </div>
  );
}

export default function Navbar(): ReactNode {
  const mobileSidebar = useNavbarMobileSidebar();
  return (
    <>
      <TopBar />
      <SectionTabs />
      {/* The documentation menu on narrow screens (Docusaurus' mobile sidebar: the sections and the sidebar of the page). */}
      <div className={clsx('ci-mobile-nav', mobileSidebar.shown && 'navbar-sidebar--show')}>
        <div role="presentation" className="navbar-sidebar__backdrop" onClick={mobileSidebar.toggle} />
        <NavbarMobileSidebar />
      </div>
    </>
  );
}
