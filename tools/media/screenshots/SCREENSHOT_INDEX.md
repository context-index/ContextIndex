# Screenshot index

<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

332 screenshots, 3006 variants (9 languages: en, de, ar (RTL), tr, fr, es, it, pt, el; themes: light, dark on the pages that need it). Images: branch `{registry.Storage.Branch}`, `{registry.Storage.Pattern}`; metadata: `website/src/data/screenshots.json`. Sources scanned at `7dd825a4`.

| Status | Variants |
|---|---|
| valid | 0 |
| outdated | 2889 |
| missing | 108 |
| failed | 9 |

How to read this: every screenshot has a stable id `<area>/<name>` (the site's `<Screenshot name>` and the image file stem). *Primary* are the components the capture target resolves to; *in picture* counts every component rendered in it, shared ones included. A change to any of them, to the style rules and design tokens they use, or to their strings in a language, marks exactly the affected variants outdated (`media status`, `media affected`). Details per screenshot: `media deps <id>`.

## Screenshots by area

### ai-models

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `ai-models/card-generating` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 228 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/card-idle` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 228 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/card-loading` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 207 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/card-pinned` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 228 | models | 0/9 | developer-guide/documentation.md, user-guide/local-ai-models.mdx |
| `ai-models/catalog-entry` | detail | `/admin/ai-models` | AiModelsPage | 58 | 746 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/catalog-vision` | detail | `/admin/ai-models` | AiModelsPage | 58 | 746 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/events` | page | `/admin/ai-models/events` | AiModelEventsPage | 67 | 433 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/gpu-panel` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | models | 0/9 | troubleshooting/gpu-not-used.mdx, user-guide/local-ai-models.mdx |
| `ai-models/model-editor` | detail | `/admin/ai-models` | RuntimeSettingsFields | 21 | 129 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/status` | page | `/admin/ai-models` | AiModelsPage | 92 | 1058 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/totals` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 207 | models | 0/9 | user-guide/local-ai-models.mdx |

### api-access

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-access/create` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/9 | user-guide/api-access.mdx |
| `api-access/list` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/9 | user-guide/api-access.mdx |
| `api-access/page` | page | `/account/api-keys` | ApiKeysPage | 67 | 415 | admin | 0/9 | user-guide/api-access.mdx |
| `api-access/secret` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/9 | user-guide/api-access.mdx |

### api-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-analytics/charts` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/custom-range` | detail | `/monitoring/api?range=1h` | SystemMonitorPage | 52 | 324 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/filters` | detail | `/monitoring/api?range=1h` | ApiAnalyticsPage | 28 | 150 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/groups` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/page` | page | `/monitoring/api?range=1h` | ApiAnalyticsPage | 72 | 507 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/totals` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/api-analytics.mdx |

### api-docs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-docs/page` | page | `/api/docs` |  | 2 | 4 | admin | 0/9 | user-guide/api-docs.mdx |

### audit

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `audit/failures` | detail | `/admin/audit` | AuditPage | 25 | 79 | admin | 0/9 | administration/security-and-audit.mdx |
| `audit/page` | page | `/admin/audit` | AuditPage | 65 | 404 | admin | 0/9 | administration/security-and-audit.mdx |

### chat

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat/answer` | detail | `/chat/{…}` | ChatAnswer | 22 | 106 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/background` | detail | `/chat` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/composer` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/consent` | detail | `/chat/{…}` | ChatConsentCard | 15 | 54 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/header` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/memory` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/model-issue` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/options` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/page` | page | `/chat` | ChatPage | 94 | 748 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/picker` | detail | `/chat/{…}` | ChatModelPicker | 10 | 71 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/picker-busy` | detail | `/chat` | ChatModelPicker | 10 | 71 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/picker-vision` | detail | `/chat/{…}` | ChatModelPicker | 10 | 71 | workspace | 0/9 |  |
| `chat/queued` | detail | `/chat/{…}` | ChatAnswer | 23 | 109 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/scope` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/sidebar` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/sources` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/stop` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/think-hint` | detail | `/chat/{…}` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/unseen` | detail | `/chat` | ChatPage | 56 | 437 | workspace | 0/9 | user-guide/ai-chat.mdx |
| `chat/warmup` | detail | `/chat` | ChatAnswer, ChatPage | 56 | 437 | models | 0/9 | user-guide/ai-chat.mdx |
| `chat/welcome` | page | `/chat` | ChatPage | 94 | 748 | workspace | 0/9 | user-guide/ai-chat.mdx |

### chat-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat-analytics/by-model` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 0/9 | user-guide/chat-analytics.mdx |
| `chat-analytics/by-user` | detail | `/monitoring/chat` | ChatAnalyticsPage | 28 | 122 | admin | 0/9 | user-guide/chat-analytics.mdx |
| `chat-analytics/page` | page | `/monitoring/chat` | ChatAnalyticsPage | 71 | 458 | admin | 0/9 | user-guide/chat-analytics.mdx |
| `chat-analytics/totals` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 0/9 | user-guide/chat-analytics.mdx |

### dark-mode

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `dark-mode/overview` | page | `/` | Home | 70 | 492 | admin | 0/18 | plugins/dark-mode.mdx |
| `dark-mode/theme-switch` | detail | `/` | ThemeToggle | 56 | 362 | admin | 0/18 | plugins/dark-mode.mdx |

### database

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database/page` | page | `/admin/database` | DatabasePage | 64 | 451 | admin | 0/9 | administration/database.mdx |
| `database/postgres-selected` | detail | `/admin/database` | DatabasePage | 22 | 116 | admin | 0/9 | administration/database.mdx |

### database-connections

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database-connections/checks` | detail | `/admin/database-connections` | ConnectorChecks | 16 | 96 | admin | 0/9 | administration/database-connections.mdx |
| `database-connections/form` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 37 | 292 | admin | 0/9 | administration/database-connections.mdx |
| `database-connections/page` | page | `/admin/database-connections` | DatabaseConnectionsPage | 74 | 608 | admin | 0/9 | administration/database-connections.mdx |
| `database-connections/project-databases` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 37 | 292 | admin | 0/9 | administration/database-connections.mdx |
| `database-connections/usage` | detail | `/admin/database-connections` | DatabaseConnectionUsage | 16 | 80 | admin | 0/9 | administration/database-connections.mdx |

### deployment

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `deployment/central-brand` | detail | `/admin/diagnostics` | SideNav | 7 | 57 | admin | 0/9 | administration/deployment-modes.mdx |
| `deployment/central-policy` | detail | `/admin/diagnostics` | DiagnosticsPage | 26 | 125 | admin | 0/9 | administration/deployment-modes.mdx |
| `deployment/central-system` | detail | `/admin/diagnostics` | DiagnosticsPage, SourcePolicyPanel | 26 | 125 | admin | 0/9 | administration/deployment-modes.mdx |

### developers

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `developers/credentials` | detail | `/developers` | McpCredentialsPanel | 10 | 29 | admin | 0/9 | user-guide/integrations.mdx |
| `developers/http-api` | detail | `/developers` | DevelopersPage | 23 | 81 | admin | 0/9 | user-guide/integrations.mdx |
| `developers/local` | detail | `/developers` | DevelopersPage | 23 | 81 | admin | 0/9 | user-guide/integrations.mdx |
| `developers/page` | page | `/developers` | DevelopersPage | 65 | 412 | admin | 0/9 | user-guide/integrations.mdx |
| `developers/remote` | detail | `/developers` | DevelopersPage | 23 | 81 | admin | 0/9 | user-guide/integrations.mdx |

### diagnostics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `diagnostics/page` | page | `/admin/diagnostics` | DiagnosticsPage | 64 | 439 | admin | 0/9 | administration/diagnostics.mdx |

### embeddings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `embeddings/catalog-compatibility` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/change-model` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 131 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/downloading` | detail |  | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hardware` | page | `/admin/models?tab=hardware` | ModelsPage | 102 | 1078 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-incompatible` | detail |  | HfEmbeddingSection | 27 | 277 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-ok` | detail |  | HfEmbeddingSection | 27 | 277 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-installed` | detail | `/admin/models` | HfEmbeddingSection | 27 | 277 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-search` | detail | `/admin/models` | HfEmbeddingSection | 27 | 277 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/license` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/live-usage` | detail | `/admin/models?tab=hardware` | ModelsPage | 72 | 768 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/model-card` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/page` | page | `/admin/models` | ModelsPage | 102 | 1078 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/profile-editor` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/profiles` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/projects` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 131 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/use-model` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |

### explorer

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `explorer/entity` | page | `/explore/entity` | EntityPage | 81 | 501 | workspace | 0/9 | user-guide/knowledge-explorer.mdx |
| `explorer/hierarchy` | page | `/explore/hierarchy` | HierarchyPage | 64 | 382 | workspace | 0/9 | user-guide/knowledge-explorer.mdx |
| `explorer/page` | page | `/explore` | ExplorePage | 71 | 421 | workspace | 0/9 | user-guide/knowledge-explorer.mdx |
| `explorer/table` | page | `/explore/table` | TablePage | 70 | 437 | workspace | 0/9 | user-guide/knowledge-explorer.mdx |

### graph

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `graph/architecture` | page | `/graph/architecture` | GraphExplorerPage | 83 | 543 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/canvas-toolbar` | detail |  | GraphCanvas | 8 | 20 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/cross-project` | page | `/graph/cross-project` | GraphExplorerPage | 83 | 543 | workspace | 0/9 |  |
| `graph/evidence` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/files` | page | `/graph/files` | GraphExplorerPage | 83 | 543 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/knowledge` | page | `/graph/knowledge` | GraphExplorerPage | 83 | 543 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/landing` | page | `/graph` | GraphExplorerPage | 83 | 543 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/mermaid` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/table` | page | `/graph/knowledge` | GraphExplorerPage | 83 | 543 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/toolbar` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/9 | user-guide/graph-explorer.mdx |

### impact

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `impact/page` | page | `/impact` | ImpactPage | 79 | 481 | workspace | 0/9 | user-guide/impact-analysis.mdx |
| `impact/report` | detail | `/impact?key=` | ImpactReportView | 22 | 83 | workspace | 0/9 | user-guide/impact-analysis.mdx |

### indexing

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `indexing/all-running` | detail | `/indexing` | IndexingPage | 40 | 210 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/diagnostics` | detail | `/indexing?project=eshop` | IndexingPage | 40 | 210 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/now` | detail |  | IndexingPage | 40 | 210 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/page` | page | `/indexing` | IndexingPage | 79 | 527 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/run` | page | `/indexing/runs/…` | IndexRunPage | 72 | 520 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/run-filters` | detail | `/indexing` | IndexingPage | 40 | 210 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/run-log` | detail | `/indexing/runs/{…}` | IndexRunPage | 32 | 200 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/runs` | detail | `/indexing` | RunsTable | 23 | 68 | admin | 0/9 | user-guide/indexing-jobs.mdx |

### interface

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `interface/collapsed` | page | `/` | Home | 70 | 492 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/dark-mode-dialog` | detail | `/` | DarkModePluginDialog | 7 | 16 | admin | 0/9 | user-guide/interface.mdx |
| `interface/dark-mode-dialog-installed` | detail | `/` | DarkModePluginDialog | 7 | 16 | admin | 0/9 |  |
| `interface/dark-mode-notice` | detail | `/` | ThemeNotice | 8 | 19 | admin | 0/9 | user-guide/interface.mdx |
| `interface/language` | detail | `/` | LanguageSwitch | 4 | 14 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/notifications` | detail | `/` | NotificationBell | 15 | 61 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/phone` | detail | `/` | Home | 33 | 347 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/phone-menu` | detail | `/` | Home | 33 | 347 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/search` | page | `/` | Home | 70 | 492 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/shell` | page | `/` | Home | 73 | 493 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/sidenav` | detail | `/` | AppShell | 9 | 70 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/switcher` | detail | `/` | Menu | 5 | 4 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/theme-switch` | detail | `/` | ThemeToggle | 56 | 362 | admin | 0/9 | user-guide/interface.mdx |
| `interface/topbar` | detail | `/` | TopBar | 56 | 362 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/user-menu` | detail | `/` | UserMenu | 8 | 16 | workspace | 0/9 | user-guide/interface.mdx |

### license

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `license/page` | page | `/license` | LicensePage | 59 | 373 | admin | 0/9 | user-guide/interface.mdx |

### logs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `logs/delete-dialog` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/9 | administration/logs.mdx |
| `logs/email-dialog` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/9 | administration/logs.mdx |
| `logs/entry` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/9 | administration/logs.mdx |
| `logs/filters` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/9 | administration/logs.mdx |
| `logs/page` | page | `/admin/logs` | LogsPage | 70 | 475 | admin | 0/9 | administration/logs.mdx |
| `logs/security` | page | `/admin/logs` | LogsPage | 70 | 475 | admin | 0/9 | administration/logs.mdx |

### mcp-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `mcp-analytics/breakdowns` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage, RequestAnalyticsView | 28 | 164 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/filters` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 28 | 164 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/page` | page | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 72 | 507 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/sessions` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 28 | 164 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/tools` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/totals` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/mcp-analytics.mdx |

### model-performance

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `model-performance/page` | page | `/monitoring/models` | ModelPerformancePage | 64 | 412 | admin | 0/9 | user-guide/model-performance.mdx |

### monitoring-settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `monitoring-settings/maintenance` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/9 | administration/monitoring.mdx |
| `monitoring-settings/page` | page | `/admin/monitoring` | MonitoringSettingsPage | 64 | 464 | admin | 0/9 | administration/monitoring.mdx |
| `monitoring-settings/retention` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/9 | administration/monitoring.mdx |
| `monitoring-settings/thresholds` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/9 | administration/monitoring.mdx |

### my-notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-notifications/matrix` | detail | `/account/notifications` | Section | 7 | 21 | admin | 0/9 | user-guide/my-notifications.mdx |
| `my-notifications/page` | page | `/account/notifications` | MyNotificationsPage | 66 | 431 | admin | 0/9 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-hours` | detail | `/account/notifications` | Section | 5 | 6 | admin | 0/9 | user-guide/my-notifications.mdx |
| `my-notifications/targets` | detail | `/account/notifications` | Section | 27 | 112 | admin | 0/9 | user-guide/my-notifications.mdx |

### my-usage

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-usage/mcp` | page | `/account/usage` | MyUsagePage | 75 | 527 | admin | 0/9 | user-guide/my-usage.mdx |
| `my-usage/page` | page | `/account/usage` | MyUsagePage | 75 | 527 | admin | 0/9 | user-guide/my-usage.mdx |
| `my-usage/range` | detail | `/account/usage` | MyUsagePage | 32 | 191 | admin | 0/9 | user-guide/my-usage.mdx |
| `my-usage/tokens` | page | `/account/usage` | MyUsagePage | 75 | 527 | admin | 0/9 | user-guide/my-usage.mdx |

### notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `notifications/channel-rules` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/delivery` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/email` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/email-layout` | detail |  |  | 2 | 4 | admin | 0/9 | administration/notifications.mdx |
| `notifications/log` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/page` | page | `/admin/notifications` | NotificationsPage | 75 | 532 | admin | 0/9 | administration/notifications.mdx |
| `notifications/telegram` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/types` | detail | `/admin/notifications` | NotificationTypeMatrix | 5 | 20 | admin | 0/9 | administration/notifications.mdx |
| `notifications/webhook-editor` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/webhooks` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |

### oauth-clients

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `oauth-clients/connection` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/consent` | detail | `/account/consent?client_id=vscode-mcp&redirect_uri=` | AuthLayout, MainLayout | 59 | 363 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/consent-dynamic` | detail | `/account/consent?client_id=` | AuthLayout, MainLayout | 59 | 363 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/form` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/list` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/page` | page | `/admin/oauth-clients` | OAuthClientsPage | 64 | 401 | admin | 0/9 | administration/oauth-clients.mdx |

### observability

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `observability/export` | detail | `/admin/observability` | ObservabilityPage | 25 | 162 | admin | 0/9 | administration/observability.mdx |
| `observability/log-store` | detail | `/admin/observability` | ObservabilityPage | 25 | 162 | admin | 0/9 | administration/observability.mdx |
| `observability/metrics` | detail | `/admin/observability` | ObservabilityPage | 25 | 162 | admin | 0/9 | administration/observability.mdx |
| `observability/page` | page | `/admin/observability` | ObservabilityPage | 65 | 472 | admin | 0/9 | administration/observability.mdx |
| `observability/status-failing` | detail | `/admin/observability` | ObservabilityPage | 25 | 162 | admin | 0/9 | administration/observability.mdx |

### operations

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `operations/health` | detail | `/operations` | OperationsDashboardPage | 29 | 157 | admin | 0/9 | user-guide/operations-dashboard.mdx |
| `operations/kpis` | detail | `/operations` | OperationsDashboardPage | 29 | 157 | admin | 0/9 | user-guide/operations-dashboard.mdx |
| `operations/page` | page | `/operations` | OperationsDashboardPage | 69 | 469 | admin | 0/9 | user-guide/operations-dashboard.mdx |

### overview

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `overview/health` | detail | `/` | Home | 33 | 347 | workspace | 0/9 | user-guide/overview.mdx |
| `overview/page` | page | `/` | Home | 70 | 492 | workspace | 0/9 | user-guide/overview.mdx |

### plugin-ui

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugin-ui/admin-list` | detail | `/admin/plugins` | PluginUiContributionsSection | 13 | 41 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/download` | detail | `/` | PluginContribution | 14 | 29 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/error-card` | detail | `/operations` | OperationsDashboardPage | 33 | 164 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/home-card` | detail | `/` | Home | 33 | 347 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/home-section` | detail | `/` | Home | 33 | 347 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/notification-type` | detail | `/account/notifications` | SubscriptionMatrix | 5 | 19 | admin | 0/9 | user-guide/my-notifications.mdx |
| `plugin-ui/notification-type-admin` | detail | `/admin/notifications` | NotificationTypeMatrix | 5 | 20 | admin | 0/9 | administration/notifications.mdx |
| `plugin-ui/page` | page | `/plugins/{…}/{…}` | PluginPage | 62 | 371 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/settings` | detail | `/account/profile` | ProfilePage | 43 | 300 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/theme-switch` | detail | `/admin/notifications` | ThemeToggle | 56 | 362 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/top-bar` | detail | `/` | TopBar | 56 | 362 | admin | 0/9 | administration/plugin-ui.mdx |

### plugins

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugins/acceleration` | detail | `/admin/plugins` | PluginAccelerationSection | 19 | 59 | admin | 0/9 | administration/plugins.mdx |
| `plugins/analyzers` | detail | `/admin/plugins` | PluginsPage | 54 | 583 | admin | 0/9 | administration/plugins.mdx |
| `plugins/approve-permissions` | detail | `/admin/plugins` | PluginsPage | 54 | 583 | admin | 0/9 |  |
| `plugins/catalog-locked` | detail |  | PluginCatalogSection | 11 | 29 | admin | 0/9 |  |
| `plugins/catalog-source` | detail | `/admin/plugins` | PluginCatalogSection | 11 | 29 | admin | 0/9 | administration/plugins.mdx |
| `plugins/cloud` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-artifacts` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-buy` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-downloads` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-free-license` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-purchase-completed` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-purchase-pending` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-recover` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-refund` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-subscriptions` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-trial` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 194 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/data` | detail | `/admin/plugins` | PluginDataSection | 26 | 104 | admin | 0/9 | administration/plugin-data.mdx |
| `plugins/data-details` | detail | `/admin/plugins` | PluginDataSection | 26 | 104 | admin | 0/9 | administration/plugin-data.mdx |
| `plugins/data-quota-dialog` | detail | `/admin/plugins` | PluginDataSection | 26 | 104 | admin | 0/9 | administration/plugin-data.mdx |
| `plugins/host-version` | detail |  | PluginHostVersionSection | 16 | 51 | admin | 0/9 | administration/plugins.mdx |
| `plugins/incompatible-dialog` | detail | `/admin/plugins/store` | PluginIncompatibleDialog | 8 | 19 | admin | 0/9 |  |
| `plugins/install-unavailable` | detail | `/admin/plugins` | PluginsPage | 54 | 583 | admin | 0/9 | administration/plugins.mdx |
| `plugins/languages` | detail | `/admin/plugins` | PluginsPage | 54 | 583 | admin | 0/9 | administration/plugins.mdx |
| `plugins/loading` | detail | `/admin/plugins` | PluginsPage | 54 | 583 | admin | 0/9 | administration/plugins.mdx |
| `plugins/page` | page | `/admin/plugins` | PluginsPage | 88 | 894 | admin | 0/9 | administration/plugins.mdx |
| `plugins/permission-endpoint` | detail | `/admin/plugins` | PluginPermissionsPanel | 12 | 68 | admin | 0/9 |  |
| `plugins/permissions` | detail | `/admin/plugins` | PluginPermissionsPanel | 12 | 68 | admin | 0/9 | administration/plugins.mdx |
| `plugins/publisher-dialog` | detail | `/admin/plugins` | PluginPublisherKeys | 19 | 70 | admin | 0/9 | administration/plugins.mdx |
| `plugins/publishers` | detail | `/admin/plugins` | PluginPublisherKeys | 19 | 70 | admin | 0/9 | administration/plugins.mdx |
| `plugins/store` | detail |  | PluginStoreBrowse | 23 | 129 | admin | 0/9 | administration/plugin-store.mdx |
| `plugins/store-detail` | detail |  | PluginStoreDetail | 10 | 76 | admin | 0/9 | administration/plugin-store.mdx |
| `plugins/store-empty` | detail | `/admin/plugins/store` | PluginStoreBrowse | 23 | 129 | admin | 0/9 | administration/plugin-store.mdx |
| `plugins/store-offline` | detail | `/admin/plugins/store` | PluginStoreBrowse | 23 | 129 | admin | 0/9 | administration/plugin-store.mdx |
| `plugins/vector-search-comparison` | detail | `/admin/plugins/store` | VectorBackendComparisonTable | 8 | 33 | admin | 0/9 |  |
| `plugins/vector-search-offer` | detail | `/admin/plugins/store` | VectorSearchOfferDialog | 7 | 14 | admin | 0/9 |  |

### profile

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `profile/recovery-codes` | detail | `/account/profile` | ProfilePage | 43 | 300 | admin | 0/9 | user-guide/signing-in.mdx |
| `profile/security` | detail | `/account/profile` | SignInMethodsSection | 30 | 253 | admin | 0/9 | user-guide/signing-in.mdx |

### projects

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `projects/change-database` | detail | `/projects/gin` | ProjectDatabasePanel | 19 | 118 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/database` | detail | `/projects/gin` | ProjectDatabasePanel | 19 | 118 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/detail` | page | `/projects/fastapi` | ProjectDetailPage | 88 | 740 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/file-limits` | detail | `/projects/eshop/statistics?tab=quality` | FileLimitsPanel | 14 | 57 | workspace | 0/9 | user-guide/large-files.md |
| `projects/folder` | detail | `/projects/fastapi` | FolderEditor | 16 | 87 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/links` | detail | `/projects/fastapi` | ProjectDetailPage | 55 | 437 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/list` | page | `/projects` | ProjectListPage | 67 | 403 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/quality` | detail | `/projects/eshop/statistics?tab=quality` | ProjectStatisticsPage | 39 | 289 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/range-custom` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 119 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/savebar` | detail | `/projects/fastapi` | ProjectDetailPage | 55 | 437 | workspace | 0/9 |  |
| `projects/savebar-dirty` | detail | `/projects/fastapi` | ProjectDetailPage | 55 | 437 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/statistics` | page | `/projects/eshop/statistics` | ProjectStatisticsPage | 79 | 607 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/structure` | detail | `/projects/eshop` | ProjectStructurePanel | 10 | 35 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/usage` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 119 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-details` | page | `/projects/new` | ProjectCreatePage | 91 | 817 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-errors` | page | `/projects/new` | ProjectCreatePage | 91 | 817 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-filetypes` | detail | `/projects/new` | ProjectCreatePage | 31 | 252 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-folder` | detail | `/projects/new` | SourceFolderRow | 17 | 89 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-indexing` | page | `/projects/new` | ProjectCreatePage | 71 | 568 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-review` | page | `/projects/new` | ProjectCreatePage | 71 | 568 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-sources` | page | `/projects/new` | ProjectCreatePage | 71 | 568 | workspace | 0/9 | user-guide/projects.mdx |

### release-notes

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `release-notes/new-for-you` | page | `/release-notes` | ReleaseNotesPage | 61 | 409 | admin | 0/9 | user-guide/release-notes.mdx |
| `release-notes/page` | page | `/release-notes` | ReleaseNotesPage | 61 | 409 | workspace | 0/9 | user-guide/release-notes.mdx |

### reports

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `reports/page` | page | `/reports` | ReportsPage | 69 | 430 | admin | 0/9 | user-guide/reports.mdx |
| `reports/tiles` | detail | `/reports` | ReportsPage | 25 | 95 | admin | 0/9 | user-guide/reports.mdx |

### search

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search/attachment` | page | `/documents/…` | DocumentPage | 62 | 402 | workspace | 0/9 | user-guide/attachments.md |
| `search/document` | page | `/documents/…` | DocumentPage | 62 | 402 | workspace | 0/9 | user-guide/search.mdx |
| `search/empty` | page | `/search` | SearchPage | 76 | 464 | workspace | 0/9 | user-guide/search.mdx |
| `search/filters` | detail |  | SearchPage | 35 | 134 | workspace | 0/9 | user-guide/search.mdx |
| `search/page` | page | `/search` | SearchPage | 76 | 464 | workspace | 0/9 | user-guide/search.mdx |
| `search/reranked` | detail |  | SearchRerankBadge | 5 | 12 | workspace | 0/9 |  |
| `search/result` | detail |  | SearchResultCard | 4 | 4 | workspace | 0/9 | user-guide/search.mdx |

### search-quality

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search-quality/kpis` | detail | `/monitoring/search` | SearchQualityPage | 31 | 158 | admin | 0/9 | user-guide/search-quality.mdx |
| `search-quality/page` | page | `/monitoring/search` | SearchQualityPage | 93 | 710 | admin | 0/9 | user-guide/search-quality.mdx |
| `search-quality/reference` | detail | `/monitoring/search` | SearchQualityPage | 31 | 158 | admin | 0/9 | user-guide/search-quality.mdx |

### settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `settings/file-types` | detail | `/admin/settings` | SettingsPage | 30 | 250 | admin | 0/9 | administration/settings.mdx |
| `settings/graph` | detail | `/admin/settings` | SettingsPage | 30 | 250 | admin | 0/9 | administration/settings.mdx |
| `settings/indexing` | detail | `/admin/settings` | SettingsPage | 30 | 250 | admin | 0/9 | administration/settings.mdx |
| `settings/page` | page | `/admin/settings` | SettingsPage | 69 | 516 | admin | 0/9 | administration/settings.mdx |
| `settings/privacy` | detail | `/admin/settings` | SettingsPage | 30 | 250 | admin | 0/9 | administration/settings.mdx |
| `settings/search` | detail | `/admin/settings` | SettingsPage | 30 | 250 | admin | 0/9 | administration/settings.mdx |
| `settings/search-reranking` | detail | `/admin/settings` | SearchRerankingSection | 10 | 32 | admin | 0/9 | administration/settings.mdx |
| `settings/token-analytics` | detail | `/admin/settings` | SettingsPage | 30 | 250 | admin | 0/9 | administration/settings.mdx |
| `settings/validation` | detail | `/admin/settings` | SettingsPage | 30 | 250 | admin | 0/9 | administration/settings.mdx |
| `settings/validation-summary` | detail | `/admin/settings` | ErrorSummary | 5 | 6 | admin | 0/9 | administration/settings.mdx |

### setup

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `setup/administrator` | detail | `/account/setup` | Setup | 25 | 204 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/administrator-create` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/administrator-token` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/central-administrator` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/central-database` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/checks-no-createdb` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 96 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/checks-no-pgvector` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 96 | setup | 0/9 | troubleshooting/pgvector-not-available.mdx |
| `setup/database-sqlite` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/email` | page | `/account/setup/email` | SetupEmail | 29 | 202 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/page` | page | `/account/setup` | Setup | 28 | 178 | setup | 0/9 | getting-started/first-run-setup.mdx, getting-started/quick-start.mdx |
| `setup/postgres-form` | detail | `/account/setup?database=postgresql` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/postgres-invalid-name` | detail | `/account/setup?database=postgresql` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/postgres-refused` | detail | `/account/setup?database=postgresql` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/recovery-codes` | page | `/account/recovery-codes?setup=1` | RecoveryCodes | 30 | 199 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/token` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/9 | getting-started/first-run-setup.mdx |
| `setup/usage-statistics-preview` | page | `/account/setup/usage-statistics` | SetupUsagePreview | 17 | 36 | setup | 0/9 | getting-started/first-run-setup.mdx |

### sign-in

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in/forgot-password` | detail |  | AuthLayout, MainLayout | 71 | 518 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/page` | page | `/account/login` | Login | 29 | 193 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/recover` | detail |  | AuthLayout, MainLayout | 73 | 559 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/recovery-codes` | page | `/account/recovery-codes` | RecoveryCodes | 30 | 199 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/reset-password` | detail | `/account/reset-password?{…}` | AuthLayout, MainLayout | 72 | 531 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link` | detail | `/account/sign-in-link` | AuthLayout, MainLayout | 71 | 518 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link-confirm` | detail | `/account/sign-in-link/confirm?{…}` | AuthLayout, MainLayout | 61 | 370 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/two-factor` | detail |  | AuthLayout, MainLayout | 70 | 531 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/two-factor-setup` | page | `/account/two-factor/setup` | TwoFactorSetup | 31 | 212 | admin | 0/9 | user-guide/signing-in.mdx |

### sign-in-methods

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in-methods/page` | page | `/admin/sign-in` | SignInPolicyPage | 64 | 420 | admin | 0/9 | administration/sign-in-methods.mdx |
| `sign-in-methods/sms` | detail | `/admin/sign-in` | SignInPolicyPage | 21 | 80 | admin | 0/9 | administration/sign-in-methods.mdx |

### sso

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sso/login` | page | `/account/login` | Login | 29 | 193 | admin | 0/9 | administration/single-sign-on.mdx |

### support

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `support/page` | page | `/support` | SupportPage | 60 | 381 | workspace | 0/9 | user-guide/support.mdx |

### system-monitor

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `system-monitor/cpu` | detail | `/monitoring/system` | CpuPanel | 9 | 71 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/disks` | detail | `/monitoring/system` | DisksPanel | 18 | 88 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/gpu` | detail | `/monitoring/system` | GpuPanel | 14 | 74 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/memory` | detail | `/monitoring/system` | MemoryPanel | 10 | 56 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/network` | detail | `/monitoring/system` | NetworkPanel | 17 | 60 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/page` | page | `/monitoring/system` | SystemMonitorPage | 90 | 647 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/process` | detail | `/monitoring/system` | ProcessPanel | 7 | 53 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/sensors` | detail | `/monitoring/system` | SensorsPanel | 16 | 54 | admin | 0/9 | user-guide/system-monitor.mdx |

### token-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `token-analytics/by-channel` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/collection` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/delete` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/page` | page | `/monitoring/tokens` | TokenAnalyticsPage | 71 | 494 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/stored` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/totals` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |

### troubleshooting

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `troubleshooting/checks-auth-failed` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/9 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-ready` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/9 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-refused` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/9 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/gpu-off` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | troubleshooting | 0/9 | troubleshooting/gpu-not-used.mdx |
| `troubleshooting/sign-in-locked` | detail | `/account/login?error=locked` | AuthLayout, MainLayout | 72 | 531 | troubleshooting | 0/9 | troubleshooting/sign-in-problems.mdx |

### updates

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `updates/container` | detail | `/admin/updates` | UpdatesPage | 25 | 166 | admin | 0/9 | administration/updates.mdx |
| `updates/install` | detail | `/admin/updates` | UpdateInstallPanel | 25 | 166 | admin | 0/9 | administration/updates.mdx |
| `updates/page` | page | `/admin/updates` | UpdatesPage | 64 | 495 | admin | 0/9 | administration/updates.mdx |
| `updates/security-release` | page | `/admin/updates` | UpdatesPage | 64 | 495 | admin | 0/9 | administration/updates.mdx |
| `updates/settings` | detail | `/admin/updates` | UpdatesPage | 25 | 166 | admin | 0/9 | administration/updates.mdx |

### usage-statistics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `usage-statistics/feature-usage` | detail | `/admin/usage-statistics` | UsageStatisticsPage | 23 | 133 | admin | 0/9 | administration/usage-statistics.mdx |
| `usage-statistics/last-sent` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 18 | 123 | admin | 0/9 | administration/usage-statistics.mdx |
| `usage-statistics/page` | page | `/admin/usage-statistics` | UsageStatisticsPage | 64 | 468 | admin | 0/9 | administration/usage-statistics.mdx |
| `usage-statistics/plugin-meters` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 18 | 123 | admin | 0/9 |  |
| `usage-statistics/settings` | detail | `/admin/usage-statistics` | UsageStatisticsExplanation | 18 | 123 | admin | 0/9 | administration/usage-statistics.mdx |
| `usage-statistics/status` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 18 | 123 | admin | 0/9 | administration/usage-statistics.mdx |

### users

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `users/accounts` | detail | `/admin/users` | Section | 5 | 6 | admin | 0/9 | administration/users-and-access.mdx |
| `users/edit-user` | detail | `/admin/users` | UsersPage | 33 | 140 | admin | 0/9 | administration/users-and-access.mdx |
| `users/new-user` | detail | `/admin/users` | UsersPage | 33 | 140 | admin | 0/9 | administration/users-and-access.mdx |
| `users/page` | page | `/admin/users` | UsersPage | 69 | 459 | admin | 0/9 | administration/users-and-access.mdx |
| `users/permissions` | detail | `/admin/users` | UsersPage | 33 | 140 | admin | 0/9 | administration/users-and-access.mdx |
| `users/sign-in-methods` | detail | `/admin/users` | Section | 33 | 140 | admin | 0/9 | administration/users-and-access.mdx |

## Screenshots by component

Components that a screenshot shows as its subject (primary), with the screenshots.

| Component | Screenshots |
|---|---|
| AiModelEventsPage | `ai-models/events` |
| AiModelsPage | `ai-models/catalog-entry`, `ai-models/catalog-vision`, `ai-models/status` |
| ApiAnalyticsPage | `api-analytics/filters`, `api-analytics/page` |
| ApiKeysPage | `api-access/create`, `api-access/list`, `api-access/page`, `api-access/secret` |
| AppShell | `interface/sidenav` |
| AuditPage | `audit/failures`, `audit/page` |
| AuthLayout | `oauth-clients/consent`, `oauth-clients/consent-dynamic`, `sign-in/forgot-password`, `sign-in/recover`, `sign-in/reset-password`, `sign-in/sign-in-link`, `sign-in/sign-in-link-confirm`, `sign-in/two-factor`, `troubleshooting/sign-in-locked` |
| ChatAnalyticsPage | `chat-analytics/by-user`, `chat-analytics/page` |
| ChatAnswer | `chat/answer`, `chat/queued`, `chat/warmup` |
| ChatConsentCard | `chat/consent` |
| ChatModelPicker | `chat/picker`, `chat/picker-busy`, `chat/picker-vision` |
| ChatPage | `chat/background`, `chat/composer`, `chat/header`, `chat/memory`, `chat/model-issue`, `chat/options`, `chat/page`, `chat/scope`, `chat/sidebar`, `chat/sources`, `chat/stop`, `chat/think-hint`, `chat/unseen`, `chat/warmup`, `chat/welcome` |
| ChatUsageView | `chat-analytics/by-model`, `chat-analytics/totals` |
| ConnectorChecks | `database-connections/checks`, `setup/checks-no-createdb`, `setup/checks-no-pgvector`, `troubleshooting/checks-auth-failed`, `troubleshooting/checks-ready`, `troubleshooting/checks-refused` |
| CpuPanel | `system-monitor/cpu` |
| DarkModePluginDialog | `interface/dark-mode-dialog`, `interface/dark-mode-dialog-installed` |
| DatabaseConnectionUsage | `database-connections/usage` |
| DatabaseConnectionsPage | `database-connections/form`, `database-connections/page`, `database-connections/project-databases` |
| DatabasePage | `database/page`, `database/postgres-selected` |
| DevelopersPage | `developers/http-api`, `developers/local`, `developers/page`, `developers/remote` |
| DiagnosticsPage | `deployment/central-policy`, `deployment/central-system`, `diagnostics/page` |
| DisksPanel | `system-monitor/disks` |
| DocumentPage | `search/attachment`, `search/document` |
| EntityPage | `explorer/entity` |
| ErrorSummary | `settings/validation-summary` |
| ExplorePage | `explorer/page` |
| FileLimitsPanel | `projects/file-limits` |
| FolderEditor | `projects/folder` |
| GpuAccelerationStatus | `ai-models/gpu-panel`, `troubleshooting/gpu-off` |
| GpuPanel | `system-monitor/gpu` |
| GraphCanvas | `graph/canvas-toolbar` |
| GraphExplorerPage | `graph/architecture`, `graph/cross-project`, `graph/files`, `graph/knowledge`, `graph/landing`, `graph/table` |
| GraphExplorerView | `graph/evidence`, `graph/mermaid`, `graph/toolbar` |
| HfEmbeddingSection | `embeddings/hf-check-incompatible`, `embeddings/hf-check-ok`, `embeddings/hf-installed`, `embeddings/hf-search` |
| HierarchyPage | `explorer/hierarchy` |
| Home | `dark-mode/overview`, `interface/collapsed`, `interface/phone`, `interface/phone-menu`, `interface/search`, `interface/shell`, `overview/health`, `overview/page`, `plugin-ui/home-card`, `plugin-ui/home-section` |
| ImpactPage | `impact/page` |
| ImpactReportView | `impact/report` |
| IndexRunPage | `indexing/run`, `indexing/run-log` |
| IndexingPage | `indexing/all-running`, `indexing/diagnostics`, `indexing/now`, `indexing/page`, `indexing/run-filters` |
| LanguageSwitch | `interface/language` |
| LicensePage | `license/page` |
| Login | `sign-in/page`, `sso/login` |
| LogsPage | `logs/delete-dialog`, `logs/email-dialog`, `logs/entry`, `logs/filters`, `logs/page`, `logs/security` |
| MainLayout | `oauth-clients/consent`, `oauth-clients/consent-dynamic`, `sign-in/forgot-password`, `sign-in/recover`, `sign-in/reset-password`, `sign-in/sign-in-link`, `sign-in/sign-in-link-confirm`, `sign-in/two-factor`, `troubleshooting/sign-in-locked` |
| McpAnalyticsPage | `mcp-analytics/breakdowns`, `mcp-analytics/filters`, `mcp-analytics/page`, `mcp-analytics/sessions` |
| McpCredentialsPanel | `developers/credentials` |
| MemoryPanel | `system-monitor/memory` |
| Menu | `interface/switcher` |
| ModelPerformancePage | `model-performance/page` |
| ModelRuntimePanel | `ai-models/card-generating`, `ai-models/card-idle`, `ai-models/card-loading`, `ai-models/card-pinned`, `ai-models/totals` |
| ModelsPage | `embeddings/catalog-compatibility`, `embeddings/downloading`, `embeddings/hardware`, `embeddings/license`, `embeddings/live-usage`, `embeddings/model-card`, `embeddings/page`, `embeddings/profile-editor`, `embeddings/profiles`, `embeddings/use-model` |
| MonitoringSettingsPage | `monitoring-settings/maintenance`, `monitoring-settings/page`, `monitoring-settings/retention`, `monitoring-settings/thresholds` |
| MyNotificationsPage | `my-notifications/page` |
| MyUsagePage | `my-usage/mcp`, `my-usage/page`, `my-usage/range`, `my-usage/tokens` |
| NetworkPanel | `system-monitor/network` |
| NotificationBell | `interface/notifications` |
| NotificationTypeMatrix | `notifications/types`, `plugin-ui/notification-type-admin` |
| NotificationsPage | `notifications/channel-rules`, `notifications/delivery`, `notifications/email`, `notifications/log`, `notifications/page`, `notifications/telegram`, `notifications/webhook-editor`, `notifications/webhooks` |
| OAuthClientsPage | `oauth-clients/connection`, `oauth-clients/form`, `oauth-clients/list`, `oauth-clients/page` |
| ObservabilityPage | `observability/export`, `observability/log-store`, `observability/metrics`, `observability/page`, `observability/status-failing` |
| OperationsDashboardPage | `operations/health`, `operations/kpis`, `operations/page`, `plugin-ui/error-card` |
| PluginAccelerationSection | `plugins/acceleration` |
| PluginCatalogSection | `plugins/catalog-locked`, `plugins/catalog-source` |
| PluginCloudSection | `plugins/cloud`, `plugins/cloud-artifacts`, `plugins/cloud-buy`, `plugins/cloud-downloads`, `plugins/cloud-free-license`, `plugins/cloud-purchase-completed`, `plugins/cloud-purchase-pending`, `plugins/cloud-recover`, `plugins/cloud-refund`, `plugins/cloud-subscriptions`, `plugins/cloud-trial` |
| PluginContribution | `plugin-ui/download` |
| PluginDataSection | `plugins/data`, `plugins/data-details`, `plugins/data-quota-dialog` |
| PluginHostVersionSection | `plugins/host-version` |
| PluginIncompatibleDialog | `plugins/incompatible-dialog` |
| PluginPage | `plugin-ui/page` |
| PluginPermissionsPanel | `plugins/permission-endpoint`, `plugins/permissions` |
| PluginPublisherKeys | `plugins/publisher-dialog`, `plugins/publishers` |
| PluginStoreBrowse | `plugins/store`, `plugins/store-empty`, `plugins/store-offline` |
| PluginStoreDetail | `plugins/store-detail` |
| PluginUiContributionsSection | `plugin-ui/admin-list` |
| PluginsPage | `plugins/analyzers`, `plugins/approve-permissions`, `plugins/install-unavailable`, `plugins/languages`, `plugins/loading`, `plugins/page` |
| ProcessPanel | `system-monitor/process` |
| ProfilePage | `plugin-ui/settings`, `profile/recovery-codes` |
| ProjectCreatePage | `projects/wizard-details`, `projects/wizard-errors`, `projects/wizard-filetypes`, `projects/wizard-indexing`, `projects/wizard-review`, `projects/wizard-sources` |
| ProjectDatabasePanel | `projects/change-database`, `projects/database` |
| ProjectDetailPage | `projects/detail`, `projects/links`, `projects/savebar`, `projects/savebar-dirty` |
| ProjectEmbeddingsPanel | `embeddings/change-model`, `embeddings/projects` |
| ProjectListPage | `projects/list` |
| ProjectStatisticsPage | `projects/quality`, `projects/statistics` |
| ProjectStructurePanel | `projects/structure` |
| ProjectUsagePanel | `projects/range-custom`, `projects/usage` |
| RecoveryCodes | `setup/recovery-codes`, `sign-in/recovery-codes` |
| ReleaseNotesPage | `release-notes/new-for-you`, `release-notes/page` |
| ReportsPage | `reports/page`, `reports/tiles` |
| RequestAnalyticsView | `api-analytics/charts`, `api-analytics/groups`, `api-analytics/totals`, `mcp-analytics/breakdowns`, `mcp-analytics/tools`, `mcp-analytics/totals` |
| RunsTable | `indexing/runs` |
| RuntimeSettingsFields | `ai-models/model-editor` |
| SearchPage | `search/empty`, `search/filters`, `search/page` |
| SearchQualityPage | `search-quality/kpis`, `search-quality/page`, `search-quality/reference` |
| SearchRerankBadge | `search/reranked` |
| SearchRerankingSection | `settings/search-reranking` |
| SearchResultCard | `search/result` |
| Section | `my-notifications/matrix`, `my-notifications/quiet-hours`, `my-notifications/targets`, `users/accounts`, `users/sign-in-methods` |
| SensorsPanel | `system-monitor/sensors` |
| SettingsPage | `settings/file-types`, `settings/graph`, `settings/indexing`, `settings/page`, `settings/privacy`, `settings/search`, `settings/token-analytics`, `settings/validation` |
| Setup | `setup/administrator`, `setup/administrator-create`, `setup/administrator-token`, `setup/central-administrator`, `setup/central-database`, `setup/database-sqlite`, `setup/page`, `setup/postgres-form`, `setup/postgres-invalid-name`, `setup/postgres-refused`, `setup/token` |
| SetupEmail | `setup/email` |
| SetupUsagePreview | `setup/usage-statistics-preview` |
| SideNav | `deployment/central-brand` |
| SignInMethodsSection | `profile/security` |
| SignInPolicyPage | `sign-in-methods/page`, `sign-in-methods/sms` |
| SourceFolderRow | `projects/wizard-folder` |
| SourcePolicyPanel | `deployment/central-system` |
| SubscriptionMatrix | `plugin-ui/notification-type` |
| SupportPage | `support/page` |
| SystemMonitorPage | `api-analytics/custom-range`, `system-monitor/page` |
| TablePage | `explorer/table` |
| ThemeNotice | `interface/dark-mode-notice` |
| ThemeToggle | `dark-mode/theme-switch`, `interface/theme-switch`, `plugin-ui/theme-switch` |
| TokenAnalyticsPage | `token-analytics/by-channel`, `token-analytics/collection`, `token-analytics/delete`, `token-analytics/page`, `token-analytics/stored`, `token-analytics/totals` |
| TopBar | `interface/topbar`, `plugin-ui/top-bar` |
| TwoFactorSetup | `sign-in/two-factor-setup` |
| UpdateInstallPanel | `updates/install` |
| UpdatesPage | `updates/container`, `updates/page`, `updates/security-release`, `updates/settings` |
| UsageStatisticsExplanation | `usage-statistics/settings` |
| UsageStatisticsPage | `usage-statistics/feature-usage`, `usage-statistics/page` |
| UsageStatisticsPanel | `usage-statistics/last-sent`, `usage-statistics/plugin-meters`, `usage-statistics/status` |
| UserMenu | `interface/user-menu` |
| UsersPage | `users/edit-user`, `users/new-user`, `users/page`, `users/permissions` |
| VectorBackendComparisonTable | `plugins/vector-search-comparison` |
| VectorSearchOfferDialog | `plugins/vector-search-offer` |

## Shared components

Components rendered in many screenshots: a change to one of them propagates to all of these (the number of screenshots).

| Component | Screenshots |
|---|---|
| App | 332 |
| Routes | 332 |
| Icon | 330 |
| Button | 311 |
| FrameSweep | 311 |
| Badge | 287 |
| Callout | 287 |
| Section | 249 |
| ErrorState | 242 |
| Skeleton | 227 |
| LogoProgress | 224 |
| BrandWordmark | 223 |
| Orbit | 220 |
| StatusChip | 220 |
| Checkbox | 215 |
| BrandedPageTitle | 214 |
| CopyButton | 202 |
| PageHeader | 187 |
| Dialog | 180 |
| EmptyState | 178 |
| CodeBlock | 175 |
| Pagination | 175 |
| TextField | 175 |
| DataTable | 172 |
| SortHeader | 172 |
| Card | 170 |
| Select | 162 |
| SelectOption | 162 |
| IndexScan | 153 |
| Menu | 141 |
| MenuItem | 141 |
| RadioCards | 118 |
| BrandMark | 113 |
| Kbd | 113 |
| Drawer | 109 |
| NumberField | 107 |
| LanguageSwitch | 98 |
| PluginSettingField | 98 |
| MadeInSwitzerland | 97 |
| Avatar | 94 |
| DarkModePluginDialog | 90 |
| SideNav | 89 |
| AppShell | 88 |
| InstanceCard | 88 |
| NotificationBell | 88 |
| ThemeNotice | 88 |
| TopBarSettingsDialog | 88 |
| UserMenu | 88 |
| Breadcrumbs | 87 |
| ConfirmHost | 87 |
| FeatureUsageTracker | 87 |
| GlobalSearch | 87 |
| HelpLink | 87 |
| Highlight | 87 |
| MainLayout | 87 |
| PluginNavSection | 87 |
| PluginTopBarItems | 87 |
| ProjectSwitcher | 87 |
| ReconnectModal | 87 |
| RedirectToLogin | 87 |
| SystemIndicator | 87 |
| ThemeToggle | 87 |
| ToastHost | 87 |
| TopBar | 87 |
| WhatsNewNotice | 87 |
| TabBar | 85 |
| TabPanel | 85 |
| Tabs | 85 |
| SegmentedControl | 83 |
| ErrorSummary | 69 |
| StatTile | 68 |
| ProgressBar | 59 |
| FilterChip | 57 |
| RowAction | 51 |
| RowActions | 51 |
| LineChart | 45 |
| SearchField | 43 |
| Breathe | 42 |
| PgvectorSetupGuide | 37 |
| ConnectorChecks | 35 |
| Truncated | 35 |
| UsageStatisticsExplanation | 33 |
| RunStatusChip | 31 |
| Tooltip | 30 |
| InfoHint | 29 |
| StorageBadge | 28 |
| TimeRangePicker | 28 |
| BarList | 27 |
| Assemble | 26 |
| BarChart | 26 |
| Setup | 26 |
| UsageStatisticsSetupOption | 26 |
| PluginContent | 25 |
| PluginContribution | 25 |
| ThinkingShimmer | 25 |
| TypingIndicator | 25 |
| LiveDeviceMark | 23 |
| ModelLoadProgressBar | 23 |
| ModelStateChip | 23 |
| ModelWarmupMeter | 23 |
| PluginSlot | 23 |
| AttachmentCard | 22 |
| EmbeddingModelPicker | 22 |
| NpuPluginDialog | 21 |
| Disclosure | 20 |
| SourceRef | 20 |
| RequestAnalyticsView | 19 |
| AssistantMark | 18 |
| AttachmentList | 18 |
| AuthLayout | 18 |
| BrandLogo | 18 |
| ChatModelPicker | 18 |
| ModelCapabilityIcons | 18 |
| StaticThemeToggle | 18 |
| AuraBorder | 17 |
| ChatAnswer | 17 |
| HfSearchStart | 17 |
| SourcesFlyIn | 17 |
| SparkMorph | 17 |
| StreamCaret | 17 |
| CertaintyBadge | 16 |
| ChatConsentCard | 16 |
| ChatQueueHint | 16 |
| Consent | 16 |
| ChatConversationState | 15 |
| ChatMemoryEditor | 15 |
| ChatModelChip | 15 |
| ChatModelIssue | 15 |
| ChatOptionRow | 15 |
| ChatPage | 15 |
| ChatSources | 15 |
| ChatThinkHint | 15 |
| ChatThinkToggle | 15 |
| IndexProgressView | 15 |
| IndexingServerUse | 15 |
| LiveIndexingOverall | 15 |
| PluginIncompatibleDialog | 15 |
| TokenBudgetMeter | 15 |
| ActivityList | 14 |
| EmbeddingSpeedBlock | 14 |
| EmbeddingSpeedEstimate | 14 |
| HfEmbeddingChecks | 14 |
| HfEmbeddingHitCard | 14 |
| HfEmbeddingSection | 14 |
| LocationLink | 14 |
| ModelHardwareCompatibility | 14 |
| ResolutionBadge | 14 |
| ModelResourceLimits | 13 |
| ModelResourceLimitsDialog | 13 |
| SourcePolicyPanel | 13 |
| Constellation | 12 |
| FolderEditor | 12 |
| PathInput | 12 |
| ProjectEmbeddingsPanel | 12 |
| RunsTable | 12 |
| EvidencePanel | 11 |
| PluginCloudSection | 11 |
| PluginSettingsSection | 11 |
| DirectMlRedistributablePanel | 10 |
| EmbeddingDeviceSelect | 10 |
| EmbeddingHardwarePanel | 10 |
| EmbeddingLiveSection | 10 |
| EmbeddingLiveStatus | 10 |
| EmbeddingLiveUsage | 10 |
| EmbeddingPlacement | 10 |
| EmbeddingProfileSpeeds | 10 |
| EmbeddingVectorSpaceState | 10 |
| GraphCanvas | 10 |
| Home | 10 |
| ModelsPage | 10 |
| NotificationTypeMatrix | 10 |
| NpuAccelerationPanel | 10 |
| PluginSettingsSlot | 10 |
| TestOutcome | 10 |
| TokenUsageSummaryView | 10 |

## Not valid

| Screenshot | Variants | Status | Reason |
|---|---|---|---|
| `ai-models/card-generating` | all | outdated | changed: code, style |
| `ai-models/card-idle` | all | outdated | changed: code, style |
| `ai-models/card-loading` | all | outdated | changed: code, style |
| `ai-models/card-pinned` | all | outdated | changed: code, style |
| `ai-models/catalog-entry` | all | outdated | changed: code, style |
| `ai-models/catalog-vision` | all | outdated | changed: code, style |
| `ai-models/events` | all | outdated | changed: code, style, text |
| `ai-models/gpu-panel` | all | outdated | changed: code, style |
| `ai-models/model-editor` | all | outdated | changed: code |
| `ai-models/status` | all | outdated | changed: code, style, text |
| `ai-models/totals` | all | outdated | changed: code, style |
| `api-access/create` | all | outdated | changed: code, style, capture |
| `api-access/list` | all | outdated | changed: code, style, capture |
| `api-access/page` | all | outdated | changed: code, style, text, capture |
| `api-access/secret` | all | outdated | changed: code, style, capture |
| `api-analytics/charts` | all | outdated | changed: code, style |
| `api-analytics/custom-range` | all | outdated | changed: code, style |
| `api-analytics/filters` | all | outdated | changed: code, style |
| `api-analytics/groups` | all | outdated | changed: code, style |
| `api-analytics/page` | all | outdated | changed: code, style, text |
| `api-analytics/totals` | all | outdated | changed: code, style |
| `api-docs/page` | all | outdated | changed: code, capture |
| `audit/failures` | all | outdated | changed: code |
| `audit/page` | all | outdated | changed: code, style, text |
| `chat-analytics/by-model` | all | outdated | changed: code, style |
| `chat-analytics/by-user` | all | outdated | changed: code, style |
| `chat-analytics/page` | all | outdated | changed: code, style, text |
| `chat-analytics/totals` | all | outdated | changed: code, style |
| `chat/answer` | all | outdated | changed: code, style |
| `chat/background` | all | outdated | changed: code, style |
| `chat/composer` | all | outdated | changed: code, style |
| `chat/consent` | all | outdated | changed: code, style |
| `chat/header` | all | outdated | changed: code, style |
| `chat/memory` | all | outdated | changed: code, style |
| `chat/model-issue` | all | outdated | changed: code, style |
| `chat/options` | all | outdated | changed: code, style |
| `chat/page` | all | outdated | changed: code, style, text |
| `chat/picker` | all | outdated | changed: code |
| `chat/picker-busy` | all | outdated | changed: code |
| `chat/picker-vision` | all | missing | not generated yet |
| `chat/queued` | all | outdated | changed: code, style |
| `chat/scope` | all | outdated | changed: code, style |
| `chat/sidebar` | all | outdated | changed: code, style |
| `chat/sources` | all | outdated | changed: code, style |
| `chat/stop` | all | outdated | changed: code, style |
| `chat/think-hint` | all | outdated | changed: code, style |
| `chat/unseen` | all | outdated | changed: code, style |
| `chat/warmup` | all | outdated | changed: code, style |
| `chat/welcome` | all | outdated | changed: code, style, text |
| `dark-mode/overview` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `dark-mode/theme-switch` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `database-connections/checks` | all | outdated | changed: code, style |
| `database-connections/form` | all | outdated | changed: code, style |
| `database-connections/page` | all | outdated | changed: code, style, text |
| `database-connections/project-databases` | all | outdated | changed: code, style |
| `database-connections/usage` | all | outdated | changed: code, style |
| `database/page` | all | outdated | changed: code, style, text |
| `database/postgres-selected` | all | outdated | changed: code, style |
| `deployment/central-brand` | all | outdated | changed: code, text |
| `deployment/central-policy` | all | outdated | changed: code, style |
| `deployment/central-system` | all | outdated | changed: code, style |
| `developers/credentials` | all | outdated | changed: code, capture |
| `developers/http-api` | all | outdated | changed: code, style, capture |
| `developers/local` | all | outdated | changed: code, style, capture |
| `developers/page` | all | outdated | changed: code, style, text, capture |
| `developers/remote` | all | outdated | changed: code, style, capture |
| `diagnostics/page` | all | outdated | changed: code, style, text |
| `embeddings/catalog-compatibility` | all | outdated | changed: code, style |
| `embeddings/change-model` | all | outdated | changed: code, style |
| `embeddings/downloading` | all | outdated | changed: code, style |
| `embeddings/hardware` | all | outdated | changed: code, style, text |
| `embeddings/hf-check-incompatible` | all | outdated | changed: code, style |
| `embeddings/hf-check-ok` | all | outdated | changed: code, style |
| `embeddings/hf-installed` | all | outdated | changed: code, style |
| `embeddings/hf-search` | all | outdated | changed: code, style |
| `embeddings/license` | all | outdated | changed: code, style |
| `embeddings/live-usage` | all | outdated | changed: code, style |
| `embeddings/model-card` | all | outdated | changed: code, style |
| `embeddings/page` | all | outdated | changed: code, style, text |
| `embeddings/profile-editor` | all | outdated | changed: code, style |
| `embeddings/profiles` | all | outdated | changed: code, style |
| `embeddings/projects` | all | outdated | changed: code, style |
| `embeddings/use-model` | all | outdated | changed: code, style |
| `explorer/entity` | all | outdated | changed: code, style, text |
| `explorer/hierarchy` | all | outdated | changed: code, style, text |
| `explorer/page` | all | outdated | changed: code, style, text |
| `explorer/table` | all | outdated | changed: code, style, text |
| `graph/architecture` | all | outdated | changed: code, style, text |
| `graph/canvas-toolbar` | all | outdated | changed: code, style |
| `graph/cross-project` | all | outdated | changed: code, style, text |
| `graph/evidence` | all | outdated | changed: code, style |
| `graph/files` | all | outdated | changed: code, style, text |
| `graph/knowledge` | all | outdated | changed: code, style, text |
| `graph/landing` | all | outdated | changed: code, style, text |
| `graph/mermaid` | all | outdated | changed: code, style |
| `graph/table` | all | outdated | changed: code, style, text |
| `graph/toolbar` | all | outdated | changed: code, style |
| `impact/page` | all | outdated | changed: code, style, text |
| `impact/report` | all | outdated | changed: code, style |
| `indexing/all-running` | all | outdated | changed: code |
| `indexing/diagnostics` | all | outdated | changed: code |
| `indexing/now` | all | failed | last generation failed: generator exited with -532462766 |
| `indexing/page` | all | outdated | changed: code, style, text |
| `indexing/run` | all | outdated | changed: code, style, text |
| `indexing/run-filters` | all | outdated | changed: code |
| `indexing/run-log` | all | outdated | changed: code, style |
| `indexing/runs` | all | outdated | changed: code |
| `interface/collapsed` | all | outdated | changed: code, style, text |
| `interface/dark-mode-dialog` | all | outdated | changed: code, style, text, capture |
| `interface/dark-mode-dialog-installed` | all | missing | not generated yet |
| `interface/dark-mode-notice` | all | outdated | changed: code, style, text, capture |
| `interface/language` | all | outdated | changed: code |
| `interface/notifications` | all | outdated | changed: code |
| `interface/phone` | all | outdated | changed: code, style, text |
| `interface/phone-menu` | all | outdated | changed: code, style, text |
| `interface/search` | all | outdated | changed: code, style, text |
| `interface/shell` | all | outdated | changed: code, style, text |
| `interface/sidenav` | all | outdated | changed: code, text |
| `interface/switcher` | all | outdated | changed: code |
| `interface/theme-switch` | all | outdated | changed: code, style, text, capture |
| `interface/topbar` | all | outdated | changed: code, style, text |
| `interface/user-menu` | all | outdated | changed: code |
| `license/page` | all | missing | not generated yet |
| `logs/delete-dialog` | all | outdated | changed: code, style |
| `logs/email-dialog` | all | outdated | changed: code, style |
| `logs/entry` | all | outdated | changed: code, style |
| `logs/filters` | all | outdated | changed: code, style |
| `logs/page` | all | outdated | changed: code, style, text |
| `logs/security` | all | outdated | changed: code, style, text |
| `mcp-analytics/breakdowns` | all | outdated | changed: code, style |
| `mcp-analytics/filters` | all | outdated | changed: code, style |
| `mcp-analytics/page` | all | outdated | changed: code, style, text |
| `mcp-analytics/sessions` | all | outdated | changed: code, style |
| `mcp-analytics/tools` | all | outdated | changed: code, style |
| `mcp-analytics/totals` | all | outdated | changed: code, style |
| `model-performance/page` | all | outdated | changed: code, style, text |
| `monitoring-settings/maintenance` | all | outdated | changed: code, style |
| `monitoring-settings/page` | all | outdated | changed: code, style, text |
| `monitoring-settings/retention` | all | outdated | changed: code, style |
| `monitoring-settings/thresholds` | all | outdated | changed: code, style |
| `my-notifications/matrix` | all | outdated | changed: code |
| `my-notifications/page` | all | outdated | changed: code, style, text |
| `my-notifications/quiet-hours` | all | outdated | changed: code |
| `my-notifications/targets` | all | outdated | changed: code, style |
| `my-usage/mcp` | all | outdated | changed: code, style, text |
| `my-usage/page` | all | outdated | changed: code, style, text |
| `my-usage/range` | all | outdated | changed: code, style |
| `my-usage/tokens` | all | outdated | changed: code, style, text |
| `notifications/channel-rules` | all | outdated | changed: code, style |
| `notifications/delivery` | all | outdated | changed: code, style |
| `notifications/email` | all | outdated | changed: code, style |
| `notifications/email-layout` | all | outdated | changed: code |
| `notifications/log` | all | outdated | changed: code, style |
| `notifications/page` | all | outdated | changed: code, style, text |
| `notifications/telegram` | all | outdated | changed: code, style |
| `notifications/types` | all | outdated | changed: code |
| `notifications/webhook-editor` | all | outdated | changed: code, style |
| `notifications/webhooks` | all | outdated | changed: code, style |
| `oauth-clients/connection` | all | outdated | changed: code, style, capture |
| `oauth-clients/consent` | all | outdated | changed: code, style, text, capture |
| `oauth-clients/consent-dynamic` | all | outdated | changed: code, style, text, capture |
| `oauth-clients/form` | all | outdated | changed: code, style, capture |
| `oauth-clients/list` | all | outdated | changed: code, style, capture |
| `oauth-clients/page` | all | outdated | changed: code, style, text, capture |
| `observability/export` | all | outdated | changed: code, style |
| `observability/log-store` | all | outdated | changed: code, style |
| `observability/metrics` | all | outdated | changed: code, style |
| `observability/page` | all | outdated | changed: code, style, text |
| `observability/status-failing` | all | outdated | changed: code, style |
| `operations/health` | all | outdated | changed: code, style |
| `operations/kpis` | all | outdated | changed: code, style |
| `operations/page` | all | outdated | changed: code, style, text |
| `overview/health` | all | outdated | changed: code, style, text |
| `overview/page` | all | outdated | changed: code, style, text |
| `plugin-ui/admin-list` | all | outdated | changed: code |
| `plugin-ui/download` | all | outdated | changed: code, style |
| `plugin-ui/error-card` | all | outdated | changed: code, style |
| `plugin-ui/home-card` | all | outdated | changed: code, style, text |
| `plugin-ui/home-section` | all | outdated | changed: code, style, text |
| `plugin-ui/notification-type` | all | outdated | changed: code |
| `plugin-ui/notification-type-admin` | all | outdated | changed: code |
| `plugin-ui/page` | all | outdated | changed: code, style, text |
| `plugin-ui/settings` | all | outdated | changed: code, style |
| `plugin-ui/theme-switch` | all | outdated | changed: code, style, text |
| `plugin-ui/top-bar` | all | outdated | changed: code, style, text |
| `plugins/acceleration` | all | outdated | changed: code, style, capture |
| `plugins/analyzers` | all | outdated | changed: code, style, text, capture |
| `plugins/approve-permissions` | all | outdated | changed: code, style, text |
| `plugins/catalog-locked` | all | missing | not generated yet |
| `plugins/catalog-source` | all | missing | not generated yet |
| `plugins/cloud` | all | outdated | changed: code, style, capture |
| `plugins/cloud-artifacts` | all | outdated | changed: code, style, capture |
| `plugins/cloud-buy` | all | outdated | changed: code, style, capture |
| `plugins/cloud-downloads` | all | outdated | changed: code, style, capture |
| `plugins/cloud-free-license` | all | outdated | changed: code, style, capture |
| `plugins/cloud-purchase-completed` | all | outdated | changed: code, style, capture |
| `plugins/cloud-purchase-pending` | all | outdated | changed: code, style, capture |
| `plugins/cloud-recover` | all | outdated | changed: code, style, capture |
| `plugins/cloud-refund` | all | outdated | changed: code, style, capture |
| `plugins/cloud-subscriptions` | all | missing | not generated yet |
| `plugins/cloud-trial` | all | outdated | changed: code, style, capture |
| `plugins/data` | all | outdated | changed: code, style, capture |
| `plugins/data-details` | all | outdated | changed: code, style, capture |
| `plugins/data-quota-dialog` | all | outdated | changed: code, style, capture |
| `plugins/host-version` | all | outdated | changed: code, style, capture |
| `plugins/incompatible-dialog` | all | missing | not generated yet |
| `plugins/install-unavailable` | all | outdated | changed: code, style, text, capture |
| `plugins/languages` | all | outdated | changed: code, style, text |
| `plugins/loading` | all | outdated | changed: code, style, text, capture |
| `plugins/page` | all | outdated | changed: code, style, text, capture |
| `plugins/permission-endpoint` | all | outdated | changed: code |
| `plugins/permissions` | all | outdated | changed: code |
| `plugins/publisher-dialog` | all | outdated | changed: code, style, capture |
| `plugins/publishers` | all | outdated | changed: code, style, capture |
| `plugins/store` | all | missing | not generated yet |
| `plugins/store-detail` | all | missing | not generated yet |
| `plugins/store-empty` | all | missing | not generated yet |
| `plugins/store-offline` | all | missing | not generated yet |
| `plugins/vector-search-comparison` | all | outdated | changed: code, capture |
| `plugins/vector-search-offer` | all | outdated | changed: code, capture |
| `profile/recovery-codes` | all | outdated | changed: code, style |
| `profile/security` | all | outdated | changed: code, style |
| `projects/change-database` | all | outdated | changed: code, style |
| `projects/database` | all | outdated | changed: code, style |
| `projects/detail` | all | outdated | changed: code, style, text |
| `projects/file-limits` | all | outdated | changed: code, style |
| `projects/folder` | all | outdated | changed: code, style |
| `projects/links` | all | outdated | changed: code, style |
| `projects/list` | all | outdated | changed: code, style, text |
| `projects/quality` | all | outdated | changed: code, style |
| `projects/range-custom` | all | outdated | changed: code, style |
| `projects/savebar` | all | outdated | changed: code, style |
| `projects/savebar-dirty` | all | outdated | changed: code, style |
| `projects/statistics` | all | outdated | changed: code, style, text |
| `projects/structure` | all | outdated | changed: code |
| `projects/usage` | all | outdated | changed: code, style |
| `projects/wizard-details` | all | outdated | changed: code, style, text |
| `projects/wizard-errors` | all | outdated | changed: code, style, text |
| `projects/wizard-filetypes` | all | outdated | changed: code, style |
| `projects/wizard-folder` | all | outdated | changed: code, style |
| `projects/wizard-indexing` | all | outdated | changed: code, style, text |
| `projects/wizard-review` | all | outdated | changed: code, style, text |
| `projects/wizard-sources` | all | outdated | changed: code, style, text |
| `release-notes/new-for-you` | all | outdated | changed: code, style, text |
| `release-notes/page` | all | outdated | changed: code, style, text |
| `reports/page` | all | outdated | changed: code, style, text |
| `reports/tiles` | all | outdated | changed: code |
| `search-quality/kpis` | all | outdated | changed: code, style |
| `search-quality/page` | all | outdated | changed: code, style, text |
| `search-quality/reference` | all | outdated | changed: code, style |
| `search/attachment` | all | outdated | changed: code, style, text |
| `search/document` | all | outdated | changed: code, style, text |
| `search/empty` | all | outdated | changed: code, style, text |
| `search/filters` | all | outdated | changed: code, style |
| `search/page` | all | outdated | changed: code, style, text |
| `search/reranked` | all | missing | not generated yet |
| `search/result` | all | outdated | changed: code |
| `settings/file-types` | all | outdated | changed: code, style |
| `settings/graph` | all | outdated | changed: code, style |
| `settings/indexing` | all | outdated | changed: code, style |
| `settings/page` | all | outdated | changed: code, style, text |
| `settings/privacy` | all | outdated | changed: code, style |
| `settings/search` | all | outdated | changed: code, style |
| `settings/search-reranking` | all | outdated | changed: code, style |
| `settings/token-analytics` | all | outdated | changed: code, style |
| `settings/validation` | all | outdated | changed: code, style |
| `settings/validation-summary` | all | outdated | changed: code, style |
| `setup/administrator` | all | outdated | changed: code, style |
| `setup/administrator-create` | all | outdated | changed: code, style |
| `setup/administrator-token` | all | outdated | changed: code, style |
| `setup/central-administrator` | all | outdated | changed: code, style |
| `setup/central-database` | all | outdated | changed: code, style |
| `setup/checks-no-createdb` | all | outdated | changed: code, style |
| `setup/checks-no-pgvector` | all | outdated | changed: code, style |
| `setup/database-sqlite` | all | outdated | changed: code, style |
| `setup/email` | all | outdated | changed: code, style |
| `setup/page` | all | outdated | changed: code, style |
| `setup/postgres-form` | all | outdated | changed: code, style |
| `setup/postgres-invalid-name` | all | outdated | changed: code, style |
| `setup/postgres-refused` | all | outdated | changed: code, style |
| `setup/recovery-codes` | all | outdated | changed: code, style |
| `setup/token` | all | outdated | changed: code, style |
| `setup/usage-statistics-preview` | all | outdated | changed: code |
| `sign-in-methods/page` | all | outdated | changed: code, style, text |
| `sign-in-methods/sms` | all | outdated | changed: code, style |
| `sign-in/forgot-password` | all | outdated | changed: code, style, text |
| `sign-in/page` | all | outdated | changed: code, style |
| `sign-in/recover` | all | outdated | changed: code, style, text |
| `sign-in/recovery-codes` | all | outdated | changed: code, style |
| `sign-in/reset-password` | all | outdated | changed: code, style, text |
| `sign-in/sign-in-link` | all | outdated | changed: code, style, text |
| `sign-in/sign-in-link-confirm` | all | outdated | changed: code, style, text |
| `sign-in/two-factor` | all | outdated | changed: code, style, text |
| `sign-in/two-factor-setup` | all | outdated | changed: code, style |
| `sso/login` | all | outdated | changed: code, style |
| `support/page` | all | outdated | changed: code, style, text |
| `system-monitor/cpu` | all | outdated | changed: code |
| `system-monitor/disks` | all | outdated | changed: code |
| `system-monitor/gpu` | all | outdated | changed: code |
| `system-monitor/memory` | all | outdated | changed: code |
| `system-monitor/network` | all | outdated | changed: code |
| `system-monitor/page` | all | outdated | changed: code, style, text |
| `system-monitor/process` | all | outdated | changed: code |
| `system-monitor/sensors` | all | outdated | changed: code |
| `token-analytics/by-channel` | all | outdated | changed: code, style |
| `token-analytics/collection` | all | outdated | changed: code, style |
| `token-analytics/delete` | all | outdated | changed: code, style |
| `token-analytics/page` | all | outdated | changed: code, style, text |
| `token-analytics/stored` | all | outdated | changed: code, style |
| `token-analytics/totals` | all | outdated | changed: code, style |
| `troubleshooting/checks-auth-failed` | all | outdated | changed: code, style |
| `troubleshooting/checks-ready` | all | outdated | changed: code, style |
| `troubleshooting/checks-refused` | all | outdated | changed: code, style |
| `troubleshooting/gpu-off` | all | outdated | changed: code, style |
| `troubleshooting/sign-in-locked` | all | outdated | changed: code, style, text |
| `updates/container` | all | outdated | changed: code, style |
| `updates/install` | all | outdated | changed: code, style |
| `updates/page` | all | outdated | changed: code, style, text, capture |
| `updates/security-release` | all | outdated | changed: code, style, text |
| `updates/settings` | all | outdated | changed: code, style, capture |
| `usage-statistics/feature-usage` | all | outdated | changed: code, style |
| `usage-statistics/last-sent` | all | outdated | changed: code, style, capture |
| `usage-statistics/page` | all | outdated | changed: code, style, text, capture |
| `usage-statistics/plugin-meters` | all | outdated | changed: code, style |
| `usage-statistics/settings` | all | outdated | changed: code, style, capture |
| `usage-statistics/status` | all | outdated | changed: code, style, capture |
| `users/accounts` | all | outdated | changed: code |
| `users/edit-user` | all | outdated | changed: code, style |
| `users/new-user` | all | outdated | changed: code, style |
| `users/page` | all | outdated | changed: code, style, text |
| `users/permissions` | all | outdated | changed: code, style |
| `users/sign-in-methods` | all | outdated | changed: code, style |
