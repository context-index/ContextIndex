// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {useEffect, useRef, type ReactNode} from 'react';
import clsx from 'clsx';
import Link from '@docusaurus/Link';
import useBaseUrl from '@docusaurus/useBaseUrl';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import {useLocation} from '@docusaurus/router';
import {translate} from '@docusaurus/Translate';
import {useColorMode, useThemeConfig} from '@docusaurus/theme-common';
import {useAlternatePageUtils, useNavbarMobileSidebar} from '@docusaurus/theme-common/internal';
import NavbarMobileSidebar from '@theme/Navbar/MobileSidebar';
import SearchBar from '@theme/SearchBar';
import {
  PRODUCTION_PERFORMANCE,
  PRODUCTION_WEBSITE,
  performancePage,
  siteOrigin,
  uiLanguages,
  websitePage,
  websitePages,
} from '@site/src/components/siteLinks';

/*
 * The top bar of the website (contextindex-website: Layout/MainLayout.razor, Components/LanguageSwitch.razor, wwwroot/js/site.js),
 * copied 1:1 like the performance site does, so the three sites share one navigation: Home, How it works, Performance, Docs, the
 * language menu and the theme toggle. Here Docs is the active item. Below it, the documentation's own sections as a row of section
 * tabs (the performance site's report pages), with the search and, on narrow screens, the button of the documentation menu.
 * Styles: src/css/site.css (the website's rules) and src/css/custom.css (the tab row).
 */

function LanguageMenu(): ReactNode {
  const {i18n} = useDocusaurusContext();
  const {search, hash, pathname} = useLocation();
  const alternate = useAlternatePageUtils();
  const flags = useBaseUrl('/img/flags/');
  const menu = useRef<HTMLDetailsElement>(null);
  const locales = uiLanguages.filter(language => i18n.locales.includes(language.code));
  const current = locales.find(language => language.code === i18n.currentLocale) ?? locales[0];
  const label = translate({id: 'ci.site.language', message: 'Language', description: 'Label of the language menu in the top bar'});

  // The website's behaviour (site.js): closes on a click or focus outside and on Escape (focus back on the button); the arrow keys,
  // Home and End move through the languages. A language is another build of the site, so its link is a full page load.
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
      const items = Array.from(picker.querySelectorAll<HTMLAnchorElement>('[data-ci-langpick-item]'));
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
  }, []);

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

function ThemeToggle(): ReactNode {
  const {colorMode, setColorMode} = useColorMode();
  const dark = colorMode === 'dark';
  const label = translate({id: 'ci.site.theme', message: 'Toggle dark theme', description: 'Label of the theme button in the top bar'});
  return (
    <button className="header-control theme-toggle" type="button" onClick={() => setColorMode(dark ? 'light' : 'dark')} aria-label={label} title={label} aria-pressed={dark}>
      <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
        <path d="M20 15.1A8.5 8.5 0 0 1 8.9 4 8.5 8.5 0 1 0 20 15.1Z" />
      </svg>
    </button>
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
        </nav>
        <div className="header-settings">
          <LanguageMenu />
          <ThemeToggle />
        </div>
      </header>
    </div>
  );
}

type TabItem = {to?: string; label?: string; activeBaseRegex?: string};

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
              <Link key={tab.to} to={tab.to!} aria-current={active ? 'page' : undefined}>
                {tab.label}
              </Link>
            );
          })}
        </nav>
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
