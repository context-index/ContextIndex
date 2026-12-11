// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import type {SidebarsConfig} from '@docusaurus/plugin-content-docs';

// The information architecture of the documentation: one category per section. Every planned page is listed; pages that are
// not written yet say so at the top ("This page is being written"). Each section tab under the top bar (src/theme/Navbar) has its
// own sidebar (owner 2026-12-05: after a tab change the one long sidebar still showed the first section), built from these items.
type Items = Extract<SidebarsConfig[string], unknown[]>;

const all: Items = [
    {
      type: 'category',
      label: 'Getting started',
      collapsed: false,
      link: {type: 'doc', id: 'getting-started/index'},
      items: [
        'getting-started/what-is-contextindex',
        'getting-started/system-requirements',
        'getting-started/quick-start',
        'getting-started/first-run-setup',
        'getting-started/concepts',
        'getting-started/how-indexing-works',
      ],
    },
    {
      type: 'category',
      label: 'Installation',
      collapsed: true,
      link: {type: 'doc', id: 'installation/index'},
      items: [
        'installation/windows',
        'installation/linux',
        'installation/macos',
        'installation/docker',
        'installation/client-agent',
        'installation/client-agent-macos-linux',
        'installation/client-agent-rollout',
        'installation/verify-download',
        'installation/sqlite',
        'installation/postgresql',
        'installation/upgrading',
        'installation/backup-and-restore',
        'installation/uninstall',
      ],
    },
    {
      type: 'category',
      label: 'User guide',
      collapsed: true,
      link: {type: 'doc', id: 'user-guide/index'},
      items: [
        'user-guide/interface',
        'user-guide/signing-in',
        'user-guide/overview',
        'user-guide/projects',
        'user-guide/large-files',
        'user-guide/attachments',
        'user-guide/search',
        'user-guide/knowledge-explorer',
        'user-guide/impact-analysis',
        'user-guide/graph-explorer',
        'user-guide/ai-chat',
        'user-guide/support',
        'user-guide/release-notes',
        'user-guide/indexing-jobs',
        'user-guide/reports',
        'user-guide/integrations',
        'user-guide/api-docs',
        'user-guide/api-access',
        'user-guide/my-usage',
        'user-guide/my-notifications',
        'user-guide/client-agent',
        'user-guide/local-ai-models',
        'user-guide/models-and-embeddings',
        'user-guide/model-performance',
        {type: 'category', label: 'Monitoring', collapsed: true, items: ['user-guide/operations-dashboard', 'user-guide/system-monitor', 'user-guide/mcp-analytics', 'user-guide/chat-analytics', 'user-guide/api-analytics', 'user-guide/token-analytics', 'user-guide/search-quality']},
      ],
    },
    {
      type: 'category',
      label: 'Administration & configuration',
      collapsed: true,
      link: {type: 'doc', id: 'administration/index'},
      items: [
        'administration/deployment-modes',
        'administration/running-as-a-service',
        'administration/users-and-access',
        'administration/sign-in-methods',
        'administration/password-recovery',
        'administration/single-sign-on',
        'administration/oauth-clients',
        'administration/security-and-audit',
        'administration/client-agents',
        'administration/diagnostics',
        'administration/monitoring',
        'administration/observability',
        'administration/logs',
        'administration/notifications',
        'administration/database',
        'administration/database-connections',
        'administration/vector-search',
        'administration/settings',
        'administration/indexing-performance',
        'administration/resource-limits',
        'administration/plugin-store',
        'administration/plugins',
        'administration/plugin-data',
        'administration/plugin-ui',
        // 'administration/contextindex-cloud' is hidden on purpose (owner decision 2026-11-27): the page stays and is built (unlisted),
        // but it is not listed in the sidebar or the index pages.
        'administration/updates',
        'administration/usage-statistics',
        'administration/configuration-reference',
        'administration/data-directory',
        'administration/security-hardening',
      ],
    },
    {
      // The first-party plugins, one page each (owner decision 2026-11-28). The plugin system itself (loading, approval, licences,
      // extension points, plugin data, plugin pages) stays under Administration. The old addresses below administration/ are unlisted
      // stub pages that send the reader here.
      type: 'category',
      label: 'Plugins',
      collapsed: true,
      link: {type: 'doc', id: 'plugins/index'},
      items: [
        'plugins/nvidia-acceleration',
        'plugins/amd-acceleration',
        'plugins/intel-acceleration',
        'plugins/dark-mode',
        'plugins/gpu-support',
      ],
    },
    {
      type: 'category',
      label: 'Developer guide',
      collapsed: true,
      link: {type: 'doc', id: 'developer-guide/index'},
      items: [
        'developer-guide/visual-studio',
        'developer-guide/architecture',
        'developer-guide/analyzers',
        'developer-guide/testing',
        'developer-guide/database-migrations',
        'developer-guide/client-agent-protocol',
        'developer-guide/localization',
        'developer-guide/design-system',
        'developer-guide/documentation',
        'developer-guide/contributing',
      ],
    },
    {
      type: 'category',
      label: 'CLI reference',
      collapsed: true,
      link: {type: 'doc', id: 'cli/index'},
      items: [
        'cli/install',
        'cli/reference',
        'cli/agent',
        'cli/remote-mode',
        'cli/mcp',
        'cli/index-command',
        'cli/search',
        'cli/projects',
        'cli/users',
        'cli/models',
        'cli/plugins',
        'cli/migrate',
        'cli/backup',
        'cli/info',
        'cli/service',
      ],
    },
    {
      type: 'category',
      label: 'MCP',
      collapsed: true,
      link: {type: 'doc', id: 'mcp/index'},
      items: [
        'mcp/connect-a-client',
        'mcp/remote-mcp',
        'mcp/clickable-citations',
        'mcp/tools',
      ],
    },
    {
      type: 'category',
      label: 'HTTP API',
      collapsed: true,
      link: {type: 'doc', id: 'http-api/index'},
      items: [
        'http-api/authentication',
        'http-api/errors',
        'http-api/versioning',
        {
          // Generated from the OpenAPI document by ApiReferencePagesTests (tests/ContextIndex.IntegrationTests/OpenApi), which also
          // checks that every page is listed here.
          type: 'category',
          label: 'API reference',
          collapsed: true,
          link: {type: 'doc', id: 'http-api/reference/index'},
          items: [
            'http-api/reference/system',
            'http-api/reference/knowledge',
            'http-api/reference/graph-explorer',
            'http-api/reference/project-management',
            'http-api/reference/indexing',
            'http-api/reference/project-databases',
            'http-api/reference/api-keys',
            'http-api/reference/reports',
            'http-api/reference/chat',
            'http-api/reference/monitoring',
            'http-api/reference/my-notifications',
            'http-api/reference/account',
            'http-api/reference/client-agent',
            'http-api/reference/administration',
            'http-api/reference/users-and-access',
            'http-api/reference/sign-in-methods',
            'http-api/reference/chat-administration',
            'http-api/reference/monitoring-administration',
            'http-api/reference/observability',
            'http-api/reference/logs',
            'http-api/reference/notification-administration',
            'http-api/reference/database-connectors',
            'http-api/reference/management-database',
            'http-api/reference/plugins',
          ],
        },
      ],
    },
    {
      type: 'category',
      label: 'Troubleshooting',
      collapsed: true,
      link: {type: 'doc', id: 'troubleshooting/index'},
      items: [
        'troubleshooting/pgvector-not-available',
        'troubleshooting/postgresql-connection',
        'troubleshooting/gpu-not-used',
        'troubleshooting/indexing-problems',
        'troubleshooting/sign-in-problems',
        'troubleshooting/startup-problems',
        'troubleshooting/mcp-connection',
      ],
    },
    // A plain doc item: its label is the page's (translated) title. An empty category kept the English label in every locale.
    {type: 'doc', id: 'benchmarks/index'},
    // Generated from CHANGELOG.md at every build (scripts/release-notes.cjs); its label is the page's translated title.
    {type: 'doc', id: 'release-notes'},
    {
      type: 'category',
      label: 'About',
      collapsed: true,
      items: [
        'about/example-projects',
        'about/accessibility',
        'about/third-party-notices',
      ],
    },
];

/** The items of one section: categories by label, plain doc items by id. */
const keyOf = (item: object): string =>
  'label' in item && typeof item.label === 'string' ? item.label : 'id' in item && typeof item.id === 'string' ? item.id : '';
const section = (...keys: string[]): Items => all.filter(item => typeof item === 'object' && keys.includes(keyOf(item)));

// The ids name the translation keys (i18n/<code>/docusaurus-plugin-content-docs/current.json: sidebar.<id>.category.<label>).
const sidebars: SidebarsConfig = {
  getStarted: section('Getting started', 'Installation'),
  userGuide: section('User guide'),
  administration: section('Administration & configuration', 'Plugins'),
  developers: section('Developer guide'),
  reference: section('CLI reference', 'MCP', 'HTTP API', 'Troubleshooting', 'benchmarks/index', 'release-notes', 'About'),
};

export default sidebars;
