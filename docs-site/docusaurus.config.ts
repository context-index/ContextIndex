// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
import {copyFile, mkdir, writeFile} from 'node:fs/promises';
import {existsSync, readFileSync} from 'node:fs';
import {readScreenshots, readVersionScreenshots, registryPath, metadataPath} from './scripts/current-screenshots.cjs';
import {docsVersionOptions, readVersions, versionRoutes, screenshotManifestFile} from './scripts/docs-versions.cjs';
import {writeReleaseNotesPages} from './scripts/release-notes.cjs';
import {themeInlineScript} from './src/components/themeChoice';
import path from 'node:path';
import type {Config, LoadContext, Plugin} from '@docusaurus/types';
import type * as Preset from '@docusaurus/preset-classic';

/*
 * ContextIndex documentation site. docs-site/README.md explains previewing, building, writing and translating.
 *
 * LICENSE_URL is the target of the "License" link in the footer: the published text of the ContextIndex Source
 * Available License (CISAL) 1.1 on the repository's main branch.
 */
const LICENSE_URL = 'https://github.com/context-index/ContextIndex/blob/main/LICENSE.md';

/**
 * Public URL and base path of the site: GitHub Pages of the repository with the custom domain https://docs.contextindex.ch/ at the
 * root path (the former https://context-index.github.io/ContextIndex/ addresses redirect there). Override them for another deployment
 * (DOCS_URL, DOCS_BASE_URL; the base path starts and ends with a slash), for example the staging copy https://docs-staging.contextindex.ch.
 */
const SITE_URL = process.env.DOCS_URL ?? 'https://docs.contextindex.ch';
const BASE_URL = process.env.DOCS_BASE_URL ?? '/';

/**
 * The optional version folder of a documentation address (docs/next/…, docs/0.9/…; the latest release has none): the section tabs below are
 * active in every version (src/theme/Navbar), and their links keep the version that is open (src/theme/NavbarItem).
 */
const V = '(?:next/|[0-9]+\\.[0-9]+/)?';

/** The nine UI languages of the product. English is the source of the documentation. */
const LOCALES = ['en', 'de', 'fr', 'es', 'it', 'pt', 'tr', 'el', 'ar'];

/*
 * The website and the performance site, which share the top bar and the footer with this site (src/theme/Navbar, src/theme/Footer,
 * src/components/siteLinks.ts). WEBSITE_ORIGIN and PERFORMANCE_ORIGIN point a staging build at the staging hosts (https origins without
 * a path); anything else means production.
 */
const WEBSITE_ORIGIN = process.env.WEBSITE_ORIGIN ?? 'https://contextindex.ch';
const PERFORMANCE_ORIGIN = process.env.PERFORMANCE_ORIGIN ?? 'https://performance.contextindex.ch';

/*
 * Code blocks take their colours from the design tokens (--ci-code-*, the same as the product's code views), so one theme serves the
 * light and the dark site theme.
 */
const codeTheme = {
  plain: {color: 'var(--ci-code-text)', backgroundColor: 'var(--ci-code-bg)'},
  styles: [
    {types: ['comment', 'prolog', 'doctype', 'cdata'], style: {color: 'var(--ci-code-comment)', fontStyle: 'italic' as const}},
    {types: ['keyword', 'selector', 'important', 'atrule', 'rule'], style: {color: 'var(--ci-code-keyword)'}},
    {types: ['string', 'char', 'attr-value', 'regex', 'url', 'inserted'], style: {color: 'var(--ci-code-string)'}},
    {types: ['number', 'boolean', 'constant', 'symbol'], style: {color: 'var(--ci-code-number)'}},
    {types: ['class-name', 'builtin', 'tag', 'function', 'namespace', 'maybe-class-name'], style: {color: 'var(--ci-code-type)'}},
    {types: ['attr-name', 'property', 'variable', 'parameter'], style: {color: 'var(--ci-code-attr)'}},
    {types: ['punctuation', 'operator'], style: {color: 'var(--ci-text-2)'}},
    {types: ['deleted'], style: {color: 'var(--ci-error-text)'}},
  ],
};

/*
 * The screenshots (docs-site/README.md, "Screenshots") are not part of main: `npm run fetch-screenshots` puts the branch
 * docs-screenshots into docs-site/screenshots (img/docs/<name>.<lang>.<theme>.webp). A production build copies every distinct image once
 * to the root of the build output, as img/docs/<hash of its content>.webp, and every language and every version of the documentation links
 * it there (BASE_URL + img/docs/…): a static folder would be copied into the output of each of the nine languages, and a screenshot that
 * did not change between two versions would be stored twice. The development server serves the folder as a static directory of its own
 * language, under the files' own names.
 *
 * The global data of this plugin holds the screenshots per version of the documentation: `current` (Next, the registry of main) and each
 * cut version (versioned_screenshots/version-<name>.json, the captures its pages showed when it was cut; docs-versions.cjs).
 */
const SCREENSHOTS_DIR = 'screenshots';
const DEVELOPMENT = process.env.NODE_ENV !== 'production';

/** Publish the images of every version once, under the root shared by all locales. */
function screenshotsPlugin(context: LoadContext): Plugin {
  const files = new Map<string, string>();
  return {
    name: 'ci-screenshots',
    getPathsToWatch: () => [registryPath, metadataPath],
    loadContent() {
      const {currentLocale} = context.i18n;
      const current = readScreenshots(currentLocale, context.siteDir, DEVELOPMENT);
      files.clear();
      for (const {from, to} of current.available) files.set(to, from);
      const data: Record<string, unknown> = {current: current.data};
      for (const name of readVersions(context.siteDir)) {
        if (!existsSync(screenshotManifestFile(context.siteDir, name))) continue;
        const version = readVersionScreenshots(name, currentLocale, context.siteDir, DEVELOPMENT);
        for (const {from, to} of version.available) files.set(to, from);
        data[name] = version.data;
        if (version.missing > 0) {
          console.warn(`[ci-screenshots] Version ${name}: ${version.missing} of ${version.total} screenshots are missing (npm run fetch-version-screenshots).`);
        }
      }
      return data;
    },
    async contentLoaded({content, actions}) {
      actions.setGlobalData(content as Record<string, unknown>);
    },
    async postBuild({outDir}) {
      const {currentLocale, defaultLocale, localeConfigs} = context.i18n;
      const inSubfolder = currentLocale !== defaultLocale && path.basename(outDir) === (localeConfigs[currentLocale]?.path ?? currentLocale);
      const root = inSubfolder ? path.dirname(outDir) : outDir;
      for (const [to, from] of files) {
        const destination = path.join(root, to);
        await mkdir(path.dirname(destination), {recursive: true});
        await copyFile(path.join(context.siteDir, SCREENSHOTS_DIR, from), destination);
      }
    },
  };
}

/*
 * The theme choice shared with the other contextindex.ch sites (src/components/themeChoice.ts): the script that applies ?ci-theme and the
 * shared cookie runs in <head>, before Docusaurus' own color mode script at the start of <body>, so the first paint has the right theme.
 * src/clientModules/themeSync.ts adds the choice to the links to the other sites.
 */
function themeSyncPlugin(context: LoadContext): Plugin {
  const {namespace, type} = context.siteStorage;
  return {
    name: 'ci-theme-sync',
    getClientModules: () => [path.join(__dirname, 'src/clientModules/themeSync.ts')],
    injectHtmlTags: () => ({headTags: [{tagName: 'script', innerHTML: themeInlineScript(`theme${namespace}`, type)}]}),
  };
}

/** The search reads its index compressed, as `npm run build` stores it (scripts/compress-search-index.mjs, scripts/search-index-loader.cjs). */
function compressedSearchIndexPlugin(): Plugin {
  return {
    name: 'ci-compressed-search-index',
    configureWebpack: () => ({
      module: {
        rules: [
          {
            test: /docusaurus-search-local[\\/]dist[\\/]client[\\/]client[\\/]theme[\\/]worker\.js$/,
            enforce: 'pre',
            use: [path.join(__dirname, 'scripts/search-index-loader.cjs')],
          },
        ],
      },
    }),
  };
}

/** The label of the "Get started" section tab in the build's language (i18n/<locale>/docusaurus-theme-classic/navbar.json). */
function getStartedLabel(context: LoadContext): string {
  const {currentLocale, defaultLocale} = context.i18n;
  const fallback = 'Get started';
  if (currentLocale === defaultLocale) return fallback;
  try {
    const navbar = JSON.parse(readFileSync(path.join(context.siteDir, 'i18n', currentLocale, 'docusaurus-theme-classic', 'navbar.json'), 'utf8'));
    return typeof navbar['item.label.Get started']?.message === 'string' ? navbar['item.label.Get started'].message : fallback;
  } catch {
    return fallback;
  }
}

const escapeHtml = (text: string) => text.replace(/[&<>"']/g, c => ({'&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'})[c]!);

/*
 * "/docs/" (every document lives below it) lands on the getting-started page, and so does the folder of each other version (/docs/next). "/docs" is a page of the site (src/pages/docs.tsx), but a
 * static host serves "/docs/" from docs/index.html, which no route produces: GitHub Pages answered 404. This writes that file in each
 * language: a redirect that keeps the query (?ci-theme) and the fragment, with a refresh and a plain link when scripts do not run.
 */
function docsIndexPlugin(context: LoadContext): Plugin {
  return {
    name: 'ci-docs-index',
    async postBuild({outDir}) {
      const label = escapeHtml(getStartedLabel(context));
      const {currentLocale, localeConfigs} = context.i18n;
      const lang = escapeHtml(localeConfigs[currentLocale]?.htmlLang ?? currentLocale);
      const dir = localeConfigs[currentLocale]?.direction === 'rtl' ? 'rtl' : 'ltr';
      const page = (target: string) => `<!DOCTYPE html>
<html lang="${lang}" dir="${dir}">
<head>
<meta charset="utf-8">
<meta name="robots" content="noindex">
<title>${label} | ContextIndex</title>
<link rel="canonical" href="${escapeHtml(context.siteConfig.url + target)}">
<script>window.location.replace(${JSON.stringify(target)} + window.location.search + window.location.hash);</script>
<noscript><meta http-equiv="refresh" content="0; url=${escapeHtml(target)}"></noscript>
</head>
<body><a href="${escapeHtml(target)}">${label}</a></body>
</html>
`;
      // docs/ leads to the latest version; every other version's folder (docs/next, docs/0.9) to its getting-started page.
      for (const route of versionRoutes(context.siteDir)) {
        const folder = route.path ? `docs/${route.path}` : 'docs';
        await mkdir(path.join(outDir, folder), {recursive: true});
        await writeFile(path.join(outDir, folder, 'index.html'), page(`${context.baseUrl}${folder}/getting-started`), 'utf8');
      }
    },
  };
}

/*
 * The "Release notes" page (docs/release-notes, every language) is generated from ../CHANGELOG.md each time this configuration loads
 * (start and build), before the docs plugin reads the pages: scripts/release-notes.cjs. The generated files are not committed.
 */
writeReleaseNotesPages(__dirname);

const config: Config = {
  title: 'ContextIndex',
  tagline: 'Project knowledge, ready for your AI agents.',
  favicon: 'img/brand/favicon.svg',
  staticDirectories: DEVELOPMENT && existsSync(path.join(__dirname, SCREENSHOTS_DIR)) ? ['static', SCREENSHOTS_DIR] : ['static'],
  // Where the screenshots are linked from: the root of the site in a build, the development server's own static folder otherwise.
  customFields: {
    screenshotBaseUrl: DEVELOPMENT ? null : BASE_URL,
    websiteOrigin: WEBSITE_ORIGIN,
    performanceOrigin: PERFORMANCE_ORIGIN,
    licenseUrl: LICENSE_URL,
  },
  plugins: [screenshotsPlugin, themeSyncPlugin, docsIndexPlugin, compressedSearchIndexPlugin],
  url: SITE_URL,
  baseUrl: BASE_URL,
  trailingSlash: false,

  onBrokenLinks: 'throw',
  onBrokenAnchors: 'throw',
  onDuplicateRoutes: 'throw',
  markdown: {
    // Mermaid diagrams in ```mermaid code blocks (developer guide), rendered in the browser by the bundled theme: no CDN.
    mermaid: true,
    hooks: {onBrokenMarkdownLinks: 'throw', onBrokenMarkdownImages: 'throw'},
  },

  // Preview phase: not indexed by search engines. The site loads nothing from third parties (no analytics, no font CDN, no
  // external search service). The one exception: the home page's intro video loads from YouTube, only after a click.
  noIndex: true,

  i18n: {
    defaultLocale: 'en',
    locales: LOCALES,
    localeConfigs: {
      en: {label: 'English', htmlLang: 'en'},
      de: {label: 'Deutsch', htmlLang: 'de-CH'},
      fr: {label: 'Français', htmlLang: 'fr'},
      es: {label: 'Español', htmlLang: 'es'},
      it: {label: 'Italiano', htmlLang: 'it'},
      pt: {label: 'Português', htmlLang: 'pt'},
      tr: {label: 'Türkçe', htmlLang: 'tr'},
      el: {label: 'Ελληνικά', htmlLang: 'el'},
      ar: {label: 'العربية', htmlLang: 'ar', direction: 'rtl'},
    },
  },

  presets: [
    [
      'classic',
      {
        docs: {
          routeBasePath: 'docs',
          sidebarPath: './sidebars.ts',
          breadcrumbs: true,
          // One version per minor release, cut at release time (docs-site/README.md, "Versions"): the latest release is the unprefixed
          // /docs, older ones /docs/<name>, main /docs/next. Nothing here while no version is cut.
          ...docsVersionOptions(__dirname),
        },
        blog: false,
        // The website's fonts, tokens, top bar and footer (copied 1:1), then the documentation's pages in the same visual language.
        theme: {customCss: ['./src/css/fonts.css', './src/css/tokens.css', './src/css/site.css', './src/css/custom.css']},
      } satisfies Preset.Options,
    ],
  ],

  themes: [
    '@docusaurus/theme-mermaid',
    [
      // Local search: the index is built with the site and searched in the browser. No query leaves the page.
      '@easyops-cn/docusaurus-search-local',
      {
        hashed: true,
        language: ['en', 'de', 'fr', 'es', 'it', 'pt', 'tr', 'el', 'ar'],
        indexBlog: false,
        docsRouteBasePath: 'docs',
        highlightSearchTermsOnTargetPage: true,
        explicitSearchResultPath: true,
        // Every page carries robots "noindex" while the site is in preview (see above); the plugin skips such pages as unlisted
        // unless told otherwise, which left the search index empty (no results for any query).
        forceIgnoreNoIndex: true,
      },
    ],
  ],

  themeConfig: {
    image: 'img/brand/social-preview.png',
    colorMode: {defaultMode: 'dark', respectPrefersColorScheme: true},
    docs: {sidebar: {hideable: true, autoCollapseCategories: false}},
    tableOfContents: {minHeadingLevel: 2, maxHeadingLevel: 3},
    // The top bar is the website's (src/theme/Navbar), and so is the footer (src/theme/Footer). These items are the documentation's
    // sections: the row of section tabs below the top bar and the first level of the menu on narrow screens. activeBaseRegex marks
    // the tab of the current page.
    navbar: {
      title: '',
      logo: {
        alt: 'ContextIndex',
        src: 'img/brand/contextindex-lockup-horizontal-light.svg',
        srcDark: 'img/brand/contextindex-lockup-horizontal-dark.svg',
        width: 160,
        height: 34,
      },
      items: [
        {to: '/docs/getting-started', label: 'Get started', position: 'left', activeBaseRegex: '/docs/' + V + '(getting-started|installation)(/|$)'},
        {to: '/docs/user-guide', label: 'User guide', position: 'left', activeBaseRegex: '/docs/' + V + 'user-guide(/|$)'},
        {to: '/docs/administration', label: 'Administration', position: 'left', activeBaseRegex: '/docs/' + V + '(administration|plugins)(/|$)'},
        {to: '/docs/developer-guide', label: 'Developers', position: 'left', activeBaseRegex: '/docs/' + V + 'developer-guide(/|$)'},
        {
          to: '/docs/cli',
          label: 'Reference',
          position: 'left',
          activeBaseRegex: '/docs/' + V + '(cli|mcp|http-api|troubleshooting|benchmarks|release-notes|about)(/|$)',
        },
      ],
    },
    mermaid: {theme: {light: 'neutral', dark: 'dark'}},
    prism: {
      theme: codeTheme,
      darkTheme: codeTheme,
      additionalLanguages: ['bash', 'powershell', 'csharp', 'json', 'sql', 'docker', 'ini', 'yaml'],
    },
  } satisfies Preset.ThemeConfig,
};

export default config;
