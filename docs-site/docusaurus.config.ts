// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import {cp, readFile} from 'node:fs/promises';
import {existsSync} from 'node:fs';
import path from 'node:path';
import {themes as prismThemes} from 'prism-react-renderer';
import type {Config, LoadContext, Plugin} from '@docusaurus/types';
import type * as Preset from '@docusaurus/preset-classic';

/*
 * ContextIndex documentation site. docs-site/README.md explains previewing, building, writing and translating.
 *
 * LICENSE_URL is the target of the "License" link in the header and the footer: the published text of the ContextIndex Source
 * Available License (CISAL) 1.0 on the repository's main branch.
 */
const LICENSE_URL = 'https://github.com/context-index/ContextIndex/blob/main/LICENSE.md';

/**
 * Public URL and base path of the site: GitHub Pages of the repository, https://context-index.github.io/ContextIndex/ (no custom
 * domain yet). Override them for another deployment (DOCS_URL, DOCS_BASE_URL; the base path starts and ends with a slash).
 */
const SITE_URL = process.env.DOCS_URL ?? 'https://context-index.github.io';
const BASE_URL = process.env.DOCS_BASE_URL ?? '/ContextIndex/';

/** The nine UI languages of the product. English is the source of the documentation. */
const LOCALES = ['en', 'de', 'fr', 'es', 'it', 'pt', 'tr', 'el', 'ar'];

const licenseLink = {href: LICENSE_URL};

/*
 * The screenshots (docs-site/README.md, "Screenshots") are not part of main: `npm run fetch-screenshots` puts the branch
 * docs-screenshots into docs-site/screenshots (img/docs/<name>.<lang>.<theme>.webp). A production build copies them once to the root of
 * the build output and every language links them there (BASE_URL + img/docs/…): a static folder would be copied into the output of
 * each of the nine languages. The development server serves the folder as a static directory of its own language.
 */
const SCREENSHOTS_DIR = 'screenshots';
const DEVELOPMENT = process.env.NODE_ENV !== 'production';

/**
 * The screenshots' metadata (src/data/screenshots.json: size and numbered marks of every variant) as the plugin's global data, for the
 * Screenshot component (usePluginData): only the English entries and those of the language being built. Loaded once per language
 * (an import in the component would bundle the whole file, all nine languages, into every page that shows a screenshot).
 */
type ShotData = Record<string, Record<string, unknown>>;

function screenshotsPlugin(context: LoadContext): Plugin {
  const metadata = path.join(context.siteDir, 'src', 'data', 'screenshots.json');
  return {
    name: 'ci-screenshots',
    getPathsToWatch: () => [metadata],
    async loadContent() {
      const all = JSON.parse(await readFile(metadata, 'utf8')) as ShotData;
      const {currentLocale} = context.i18n;
      const shown: ShotData = {};
      for (const [name, languages] of Object.entries(all)) {
        shown[name] = Object.fromEntries(Object.entries(languages).filter(([language]) => language === 'en' || language === currentLocale));
      }
      return shown;
    },
    async contentLoaded({content, actions}) {
      actions.setGlobalData(content as ShotData);
    },
    async postBuild({outDir}) {
      const {currentLocale, defaultLocale, localeConfigs} = context.i18n;
      // Building all languages, the default one is built first, into the root (and clears it), the others into a folder of their own
      // (build/de): they find the images there. A single language (--locale de) is built into the root itself and copies them there.
      const inSubfolder = currentLocale !== defaultLocale && path.basename(outDir) === (localeConfigs[currentLocale]?.path ?? currentLocale);
      const root = inSubfolder ? path.dirname(outDir) : outDir;
      const from = path.join(context.siteDir, SCREENSHOTS_DIR, 'img', 'docs');
      const to = path.join(root, 'img', 'docs');
      if (inSubfolder && existsSync(to)) return;
      await cp(from, to, {recursive: true, filter: source => !path.basename(source).startsWith('.')});
    },
  };
}

const config: Config = {
  title: 'ContextIndex',
  tagline: 'Project knowledge, ready for your AI agents.',
  favicon: 'img/brand/favicon.svg',
  staticDirectories: DEVELOPMENT ? ['static', SCREENSHOTS_DIR] : ['static'],
  // Where the screenshots are linked from: the root of the site in a build, the development server's own static folder otherwise.
  customFields: {screenshotBaseUrl: DEVELOPMENT ? null : BASE_URL},
  plugins: [screenshotsPlugin],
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
  // external search service).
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
        },
        blog: false,
        theme: {customCss: './src/css/custom.css'},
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
      },
    ],
  ],

  themeConfig: {
    image: 'img/brand/social-preview.png',
    colorMode: {defaultMode: 'dark', respectPrefersColorScheme: true},
    docs: {sidebar: {hideable: true, autoCollapseCategories: false}},
    tableOfContents: {minHeadingLevel: 2, maxHeadingLevel: 3},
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
        {to: '/docs/getting-started', label: 'Get started', position: 'left', activeBaseRegex: '/docs/getting-started(/|$)'},
        {to: '/docs/user-guide', label: 'User guide', position: 'left', activeBaseRegex: '/docs/user-guide(/|$)'},
        {to: '/docs/administration', label: 'Administration', position: 'left', activeBaseRegex: '/docs/administration(/|$)'},
        {to: '/docs/developer-guide', label: 'Developers', position: 'left', activeBaseRegex: '/docs/developer-guide(/|$)'},
        {
          type: 'dropdown',
          label: 'Reference',
          position: 'left',
          items: [
            {type: 'doc', docId: 'cli/index', label: 'CLI'},
            {type: 'doc', docId: 'mcp/index', label: 'MCP'},
            {type: 'doc', docId: 'http-api/index', label: 'HTTP API'},
            {type: 'doc', docId: 'troubleshooting/index', label: 'Troubleshooting'},
            {type: 'doc', docId: 'benchmarks/index', label: 'Benchmarks'},
          ],
        },
        {...licenseLink, label: 'License', position: 'right', className: 'ci-nav-license'},
        {type: 'localeDropdown', position: 'right'},
        {type: 'search', position: 'right'},
      ],
    },
    footer: {
      style: 'dark',
      links: [
        {
          title: 'Documentation',
          items: [
            {label: 'Get started', to: '/docs/getting-started'},
            {label: 'User guide', to: '/docs/user-guide'},
            {label: 'Administration', to: '/docs/administration'},
            {label: 'Installation', to: '/docs/installation'},
          ],
        },
        {
          title: 'Reference',
          items: [
            {label: 'Developer guide', to: '/docs/developer-guide'},
            {label: 'CLI', to: '/docs/cli'},
            {label: 'MCP', to: '/docs/mcp'},
            {label: 'HTTP API', to: '/docs/http-api'},
          ],
        },
        {
          title: 'About',
          items: [
            {label: 'Troubleshooting', to: '/docs/troubleshooting'},
            {label: 'Example projects', to: '/docs/about/example-projects'},
            {...licenseLink, label: 'License'},
          ],
        },
      ],
      copyright: '© ContextIndex contributors',
    },
    mermaid: {theme: {light: 'neutral', dark: 'dark'}},
    prism: {
      theme: prismThemes.github,
      darkTheme: prismThemes.vsDark,
      additionalLanguages: ['bash', 'powershell', 'csharp', 'json', 'sql', 'docker', 'ini', 'yaml'],
    },
  } satisfies Preset.ThemeConfig,
};

export default config;
