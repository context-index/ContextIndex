# Screenshot index

<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

349 screenshots, 3177 variants (9 languages: en, de, ar (RTL), tr, fr, es, it, pt, el; themes: light, dark on the pages that need it). Images: branch `{registry.Storage.Branch}`, `{registry.Storage.Pattern}`; metadata: `website/src/data/screenshots.json`. Sources scanned at `08c1e028`.

| Status | Variants |
|---|---|
| valid | 0 |
| outdated | 2367 |
| missing | 810 |
| failed | 0 |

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
| `ai-models/events` | page | `/admin/ai-models/events` | AiModelEventsPage | 69 | 450 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/gpu-panel` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | models | 0/9 | troubleshooting/gpu-not-used.mdx, user-guide/local-ai-models.mdx |
| `ai-models/model-editor` | detail | `/admin/ai-models` | RuntimeSettingsFields | 21 | 129 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/status` | page | `/admin/ai-models` | AiModelsPage | 94 | 1074 | models | 0/9 | user-guide/local-ai-models.mdx |
| `ai-models/totals` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 207 | models | 0/9 | user-guide/local-ai-models.mdx |

### api-access

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-access/create` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/9 | user-guide/api-access.mdx |
| `api-access/list` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/9 | user-guide/api-access.mdx |
| `api-access/page` | page | `/account/api-keys` | ApiKeysPage | 69 | 432 | admin | 0/9 | user-guide/api-access.mdx |
| `api-access/secret` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/9 | user-guide/api-access.mdx |

### api-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-analytics/charts` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/custom-range` | detail | `/monitoring/api?range=1h` | SystemMonitorPage | 52 | 325 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/filters` | detail | `/monitoring/api?range=1h` | ApiAnalyticsPage | 28 | 150 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/groups` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/page` | page | `/monitoring/api?range=1h` | ApiAnalyticsPage | 74 | 524 | admin | 0/9 | user-guide/api-analytics.mdx |
| `api-analytics/totals` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/api-analytics.mdx |

### api-docs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-docs/page` | page | `/api/docs` |  | 2 | 4 | admin | 0/9 | user-guide/api-docs.mdx |

### audit

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `audit/failures` | detail | `/admin/audit` | AuditPage | 25 | 79 | admin | 0/9 | administration/security-and-audit.mdx |
| `audit/page` | page | `/admin/audit` | AuditPage | 67 | 421 | admin | 0/9 | administration/security-and-audit.mdx |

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
| `chat/page` | page | `/chat` | ChatPage | 96 | 765 | workspace | 0/9 | user-guide/ai-chat.mdx |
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
| `chat/welcome` | page | `/chat` | ChatPage | 96 | 765 | workspace | 0/9 | user-guide/ai-chat.mdx |

### chat-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat-analytics/by-model` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 0/9 | user-guide/chat-analytics.mdx |
| `chat-analytics/by-user` | detail | `/monitoring/chat` | ChatAnalyticsPage | 28 | 122 | admin | 0/9 | user-guide/chat-analytics.mdx |
| `chat-analytics/page` | page | `/monitoring/chat` | ChatAnalyticsPage | 73 | 475 | admin | 0/9 | user-guide/chat-analytics.mdx |
| `chat-analytics/totals` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 0/9 | user-guide/chat-analytics.mdx |

### dark-mode

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `dark-mode/dialog-done` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 0/18 |  |
| `dark-mode/dialog-ready` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 0/18 |  |
| `dark-mode/overview` | page | `/` | Home | 73 | 509 | admin | 0/18 | plugins/dark-mode.mdx |
| `dark-mode/theme-switch` | detail | `/` | ThemeToggle | 59 | 379 | admin | 0/18 | plugins/dark-mode.mdx |

### database

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database/page` | page | `/admin/database` | DatabasePage | 66 | 468 | admin | 0/9 | administration/database.mdx |
| `database/postgres-selected` | detail | `/admin/database` | DatabasePage | 22 | 116 | admin | 0/9 | administration/database.mdx |

### database-connections

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database-connections/checks` | detail | `/admin/database-connections` | ConnectorChecks | 16 | 96 | admin | 0/9 | administration/database-connections.mdx |
| `database-connections/form` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 37 | 295 | admin | 0/9 | administration/database-connections.mdx |
| `database-connections/orphan-pending` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 37 | 295 | admin | 0/9 |  |
| `database-connections/page` | page | `/admin/database-connections` | DatabaseConnectionsPage | 76 | 628 | admin | 0/9 | administration/database-connections.mdx |
| `database-connections/project-databases` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 37 | 295 | admin | 0/9 | administration/database-connections.mdx |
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
| `developers/page` | page | `/developers` | DevelopersPage | 68 | 429 | admin | 0/9 | user-guide/integrations.mdx |
| `developers/remote` | detail | `/developers` | DevelopersPage | 23 | 81 | admin | 0/9 | user-guide/integrations.mdx |

### diagnostics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `diagnostics/page` | page | `/admin/diagnostics` | DiagnosticsPage | 67 | 456 | admin | 0/9 | administration/diagnostics.mdx |

### embeddings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `embeddings/catalog-compatibility` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/change-model` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 131 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/downloading` | detail |  | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hardware` | page | `/admin/models?tab=hardware` | ModelsPage | 104 | 1094 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-incompatible` | detail |  | HfEmbeddingSection | 27 | 277 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-ok` | detail |  | HfEmbeddingSection | 27 | 277 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-installed` | detail | `/admin/models` | HfEmbeddingSection | 27 | 277 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-search` | detail | `/admin/models` | HfEmbeddingSection | 27 | 277 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/license` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/live-usage` | detail | `/admin/models?tab=hardware` | ModelsPage | 72 | 768 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/model-card` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/page` | page | `/admin/models` | ModelsPage | 104 | 1094 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/profile-editor` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/profiles` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/projects` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 131 | admin | 0/9 | user-guide/models-and-embeddings.mdx |
| `embeddings/use-model` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/9 | user-guide/models-and-embeddings.mdx |

### explorer

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `explorer/entity` | page | `/explore/entity` | EntityPage | 84 | 518 | workspace | 0/9 | user-guide/knowledge-explorer.mdx |
| `explorer/hierarchy` | page | `/explore/hierarchy` | HierarchyPage | 66 | 399 | workspace | 0/9 | user-guide/knowledge-explorer.mdx |
| `explorer/page` | page | `/explore` | ExplorePage | 73 | 438 | workspace | 0/9 | user-guide/knowledge-explorer.mdx |
| `explorer/table` | page | `/explore/table` | TablePage | 72 | 454 | workspace | 0/9 | user-guide/knowledge-explorer.mdx |

### graph

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `graph/architecture` | page | `/graph/architecture` | GraphExplorerPage | 85 | 560 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/canvas-toolbar` | detail |  | GraphCanvas | 8 | 20 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/cross-project` | page | `/graph/cross-project` | GraphExplorerPage | 85 | 560 | workspace | 0/9 |  |
| `graph/evidence` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/files` | page | `/graph/files` | GraphExplorerPage | 85 | 560 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/knowledge` | page | `/graph/knowledge` | GraphExplorerPage | 85 | 560 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/landing` | page | `/graph` | GraphExplorerPage | 85 | 560 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/mermaid` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/table` | page | `/graph/knowledge` | GraphExplorerPage | 85 | 560 | workspace | 0/9 | user-guide/graph-explorer.mdx |
| `graph/toolbar` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/9 | user-guide/graph-explorer.mdx |

### impact

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `impact/page` | page | `/impact` | ImpactPage | 81 | 498 | workspace | 0/9 | user-guide/impact-analysis.mdx |
| `impact/report` | detail | `/impact?key=` | ImpactReportView | 22 | 83 | workspace | 0/9 | user-guide/impact-analysis.mdx |

### indexing

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `indexing/all-running` | detail | `/indexing` | IndexingPage | 40 | 210 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/diagnostics` | detail | `/indexing?project=eshop` | IndexingPage | 40 | 210 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/now` | detail |  | IndexingPage | 40 | 210 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/page` | page | `/indexing` | IndexingPage | 81 | 544 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/run` | page | `/indexing/runs/…` | IndexRunPage | 74 | 537 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/run-filters` | detail | `/indexing` | IndexingPage | 40 | 210 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/run-log` | detail | `/indexing/runs/{…}` | IndexRunPage | 32 | 200 | admin | 0/9 | user-guide/indexing-jobs.mdx |
| `indexing/runs` | detail | `/indexing` | RunsTable | 23 | 68 | admin | 0/9 | user-guide/indexing-jobs.mdx |

### interface

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `interface/collapsed` | page | `/` | Home | 73 | 509 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/dark-mode-dialog` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 0/9 | user-guide/interface.mdx |
| `interface/dark-mode-dialog-not-approved` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 0/9 |  |
| `interface/dark-mode-notice` | detail | `/` | ThemeNotice | 12 | 49 | admin | 0/9 | user-guide/interface.mdx |
| `interface/language` | detail | `/` | LanguageSwitch | 4 | 14 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/notifications` | detail | `/` | NotificationBell | 15 | 61 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/phone` | detail | `/` | Home | 33 | 347 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/phone-menu` | detail | `/` | Home | 33 | 347 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/search` | page | `/` | Home | 73 | 509 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/shell` | page | `/` | Home | 76 | 510 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/sidenav` | detail | `/` | AppShell | 9 | 70 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/switcher` | detail | `/` | Menu | 5 | 4 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/theme-switch` | detail | `/` | ThemeToggle | 59 | 379 | admin | 0/9 | user-guide/interface.mdx |
| `interface/topbar` | detail | `/` | TopBar | 59 | 379 | workspace | 0/9 | user-guide/interface.mdx |
| `interface/user-menu` | detail | `/` | UserMenu | 8 | 16 | workspace | 0/9 | user-guide/interface.mdx |

### license

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `license/page` | page | `/license` | LicensePage | 62 | 390 | admin | 0/9 | user-guide/interface.mdx |

### logs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `logs/delete-dialog` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/9 | administration/logs.mdx |
| `logs/email-dialog` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/9 | administration/logs.mdx |
| `logs/entry` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/9 | administration/logs.mdx |
| `logs/filters` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/9 | administration/logs.mdx |
| `logs/page` | page | `/admin/logs` | LogsPage | 72 | 492 | admin | 0/9 | administration/logs.mdx |
| `logs/security` | page | `/admin/logs` | LogsPage | 72 | 492 | admin | 0/9 | administration/logs.mdx |

### mcp-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `mcp-analytics/breakdowns` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage, RequestAnalyticsView | 28 | 164 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/filters` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 28 | 164 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/page` | page | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 74 | 524 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/sessions` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 28 | 164 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/tools` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/totals` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/9 | user-guide/mcp-analytics.mdx |

### model-performance

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `model-performance/page` | page | `/monitoring/models` | ModelPerformancePage | 67 | 429 | admin | 0/9 | user-guide/model-performance.mdx |

### monitoring-settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `monitoring-settings/maintenance` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/9 | administration/monitoring.mdx |
| `monitoring-settings/page` | page | `/admin/monitoring` | MonitoringSettingsPage | 67 | 481 | admin | 0/9 | administration/monitoring.mdx |
| `monitoring-settings/retention` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/9 | administration/monitoring.mdx |
| `monitoring-settings/thresholds` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/9 | administration/monitoring.mdx |

### my-notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-notifications/matrix` | detail | `/account/notifications` | Section | 7 | 21 | admin | 0/9 | user-guide/my-notifications.mdx |
| `my-notifications/page` | page | `/account/notifications` | MyNotificationsPage | 68 | 448 | admin | 0/9 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-hours` | detail | `/account/notifications` | Section | 5 | 6 | admin | 0/9 | user-guide/my-notifications.mdx |
| `my-notifications/targets` | detail | `/account/notifications` | Section | 27 | 112 | admin | 0/9 | user-guide/my-notifications.mdx |

### my-usage

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-usage/mcp` | page | `/account/usage` | MyUsagePage | 77 | 544 | admin | 0/9 | user-guide/my-usage.mdx |
| `my-usage/page` | page | `/account/usage` | MyUsagePage | 77 | 544 | admin | 0/9 | user-guide/my-usage.mdx |
| `my-usage/range` | detail | `/account/usage` | MyUsagePage | 32 | 191 | admin | 0/9 | user-guide/my-usage.mdx |
| `my-usage/tokens` | page | `/account/usage` | MyUsagePage | 77 | 544 | admin | 0/9 | user-guide/my-usage.mdx |

### notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `notifications/channel-rules` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/delivery` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/email` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/email-layout` | detail |  |  | 2 | 4 | admin | 0/9 | administration/notifications.mdx |
| `notifications/log` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/page` | page | `/admin/notifications` | NotificationsPage | 77 | 549 | admin | 0/9 | administration/notifications.mdx |
| `notifications/telegram` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/types` | detail | `/admin/notifications` | NotificationTypeMatrix | 5 | 20 | admin | 0/9 | administration/notifications.mdx |
| `notifications/webhook-editor` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |
| `notifications/webhooks` | detail | `/admin/notifications` | NotificationsPage | 39 | 217 | admin | 0/9 | administration/notifications.mdx |

### oauth-clients

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `oauth-clients/connection` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/consent` | detail | `/account/consent?client_id=vscode-mcp&redirect_uri=` | AuthLayout, MainLayout | 62 | 380 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/consent-dynamic` | detail | `/account/consent?client_id=` | AuthLayout, MainLayout | 62 | 380 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/form` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/list` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/9 | administration/oauth-clients.mdx |
| `oauth-clients/page` | page | `/admin/oauth-clients` | OAuthClientsPage | 66 | 418 | admin | 0/9 | administration/oauth-clients.mdx |

### observability

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `observability/export` | detail | `/admin/observability` | ObservabilityPage | 27 | 187 | admin | 0/9 | administration/observability.mdx |
| `observability/exported` | detail | `/admin/observability` | ExportedSignalsSection | 12 | 50 | admin | 0/9 | administration/observability.mdx |
| `observability/log-store` | detail | `/admin/observability` | ObservabilityPage | 27 | 187 | admin | 0/9 | administration/observability.mdx |
| `observability/metrics` | detail | `/admin/observability` | ObservabilityPage | 27 | 187 | admin | 0/9 | administration/observability.mdx |
| `observability/page` | page | `/admin/observability` | ObservabilityPage | 69 | 514 | admin | 0/9 | administration/observability.mdx |
| `observability/status-failing` | detail | `/admin/observability` | ObservabilityPage | 27 | 187 | admin | 0/9 | administration/observability.mdx |

### operations

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `operations/health` | detail | `/operations` | OperationsDashboardPage | 29 | 157 | admin | 0/9 | user-guide/operations-dashboard.mdx |
| `operations/kpis` | detail | `/operations` | OperationsDashboardPage | 29 | 157 | admin | 0/9 | user-guide/operations-dashboard.mdx |
| `operations/page` | page | `/operations` | OperationsDashboardPage | 72 | 486 | admin | 0/9 | user-guide/operations-dashboard.mdx |

### overview

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `overview/health` | detail | `/` | Home | 33 | 347 | workspace | 0/9 | user-guide/overview.mdx |
| `overview/page` | page | `/` | Home | 73 | 509 | workspace | 0/9 | user-guide/overview.mdx |

### plugin-ui

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugin-ui/admin-list` | detail | `/admin/plugins/features?point=ui-contributions` | PluginUiContributionsSection | 7 | 20 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/download` | detail | `/` | PluginContribution | 14 | 29 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/error-card` | detail | `/operations` | OperationsDashboardPage | 33 | 164 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/home-card` | detail | `/` | Home | 33 | 347 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/home-section` | detail | `/` | Home | 33 | 347 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/notification-type` | detail | `/account/notifications` | SubscriptionMatrix | 5 | 19 | admin | 0/9 | user-guide/my-notifications.mdx |
| `plugin-ui/notification-type-admin` | detail | `/admin/notifications` | NotificationTypeMatrix | 5 | 20 | admin | 0/9 | administration/notifications.mdx |
| `plugin-ui/page` | page | `/plugins/{…}/{…}` | PluginPage | 65 | 388 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/settings` | detail | `/account/profile` | ProfilePage | 43 | 300 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/theme-switch` | detail | `/admin/notifications` | ThemeToggle | 59 | 379 | admin | 0/9 | administration/plugin-ui.mdx |
| `plugin-ui/top-bar` | detail | `/` | TopBar | 59 | 379 | admin | 0/9 | administration/plugin-ui.mdx |

### plugins

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugins/acceleration` | detail | `/admin/plugins` | PluginAccelerationSection | 19 | 59 | admin | 0/9 | administration/plugins.mdx |
| `plugins/analyzers` | detail | `/admin/plugins` | PluginsPage | 59 | 589 | admin | 0/9 | administration/plugins.mdx |
| `plugins/approve-pending` | detail | `/admin/plugins` | PluginsPage | 59 | 589 | admin | 0/9 |  |
| `plugins/approve-permissions` | detail | `/admin/plugins` | PluginApprovalDialog | 14 | 52 | admin | 0/9 |  |
| `plugins/catalog-locked` | detail |  | PluginCatalogSection | 11 | 29 | admin | 0/9 |  |
| `plugins/catalog-source` | detail | `/admin/plugins` | PluginCatalogSection | 11 | 29 | admin | 0/9 | administration/plugins.mdx |
| `plugins/cloud` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-artifacts` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-buy` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-downloads` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-free-license` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-purchase-completed` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-purchase-pending` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-recover` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-refund` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-subscriptions` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/cloud-trial` | detail | `/admin/plugins/store` | PluginCloudSection | 27 | 195 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/data` | detail | `/admin/plugins` | PluginDataSection | 26 | 104 | admin | 0/9 | administration/plugin-data.mdx |
| `plugins/data-details` | detail | `/admin/plugins` | PluginDataSection | 26 | 104 | admin | 0/9 | administration/plugin-data.mdx |
| `plugins/data-quota-dialog` | detail | `/admin/plugins` | PluginDataSection | 26 | 104 | admin | 0/9 | administration/plugin-data.mdx |
| `plugins/extension-points-pending` | detail | `/admin/plugins/features?point=vector-search` | ExtensionPointCard | 12 | 38 | admin | 0/9 |  |
| `plugins/features` | page | `/admin/plugins/features` | PluginFeaturesPage | 80 | 633 | admin | 0/9 | administration/plugins.mdx |
| `plugins/features-licence` | detail | `/admin/plugins/features?point=vector-search` | PluginExtensionPointsSection | 40 | 297 | admin | 0/9 |  |
| `plugins/features-phone` | page | `/admin/plugins/features` | PluginFeaturesPage | 80 | 633 | admin | 0/9 |  |
| `plugins/features-review` | detail | `/admin/plugins/features?point=vector-search` | PluginApprovalDialog | 14 | 52 | admin | 0/9 |  |
| `plugins/features-search` | page | `/admin/plugins/features` | PluginFeaturesPage | 80 | 633 | admin | 0/9 |  |
| `plugins/features-search-phone` | page | `/admin/plugins/features` | PluginFeaturesPage | 80 | 633 | admin | 0/9 |  |
| `plugins/host-version` | detail |  | PluginHostVersionSection | 16 | 51 | admin | 0/9 | administration/plugins.mdx |
| `plugins/incompatible-dialog` | detail | `/admin/plugins/store` | PluginIncompatibleDialog | 8 | 19 | admin | 0/9 |  |
| `plugins/install-unavailable` | detail | `/admin/plugins` | PluginsPage | 59 | 589 | admin | 0/9 | administration/plugins.mdx |
| `plugins/installed-details` | detail | `/admin/plugins` | PluginInstalledList | 31 | 235 | admin | 0/9 | administration/plugins.mdx |
| `plugins/installed-list` | detail | `/admin/plugins` | PluginInstalledList | 31 | 235 | admin | 0/9 | administration/plugins.mdx |
| `plugins/languages` | detail | `/admin/plugins` | PluginsPage | 59 | 589 | admin | 0/9 | administration/plugins.mdx |
| `plugins/loading` | detail | `/admin/plugins` | PluginsPage | 59 | 589 | admin | 0/9 | administration/plugins.mdx |
| `plugins/page` | page | `/admin/plugins` | PluginsPage | 94 | 917 | admin | 0/9 | administration/plugins.mdx |
| `plugins/permission-endpoint` | detail | `/admin/plugins` | PluginPermissionsPanel | 12 | 68 | admin | 0/9 |  |
| `plugins/permissions` | detail | `/admin/plugins` | PluginPermissionsPanel | 12 | 68 | admin | 0/9 | administration/plugins.mdx |
| `plugins/publisher-dialog` | detail | `/admin/plugins` | PluginPublisherKeys | 19 | 70 | admin | 0/9 | administration/plugins.mdx |
| `plugins/publishers` | detail | `/admin/plugins` | PluginPublisherKeys | 19 | 70 | admin | 0/9 | administration/plugins.mdx |
| `plugins/store` | detail |  | PluginStoreBrowse | 23 | 132 | admin | 0/9 | administration/plugin-store.mdx |
| `plugins/store-detail` | detail |  | PluginStoreDetail | 10 | 79 | admin | 0/9 | administration/plugin-store.mdx |
| `plugins/store-detail-prices` | detail | `/admin/plugins/store` | PluginStoreDetail | 10 | 79 | admin | 0/9 | administration/contextindex-cloud.mdx |
| `plugins/store-empty` | detail | `/admin/plugins/store` | PluginStoreBrowse | 23 | 132 | admin | 0/9 | administration/plugin-store.mdx |
| `plugins/store-offline` | detail | `/admin/plugins/store` | PluginStoreBrowse | 23 | 132 | admin | 0/9 | administration/plugin-store.mdx |
| `plugins/vector-search-comparison` | detail | `/admin/plugins` | VectorBackendComparisonTable | 8 | 33 | admin | 0/9 |  |
| `plugins/vector-search-offer` | detail | `/admin/plugins/features?point=vector-search` | VectorSearchOfferDialog | 7 | 14 | admin | 0/9 |  |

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
| `projects/detail` | page | `/projects/fastapi` | ProjectDetailPage | 90 | 756 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/file-limits` | detail | `/projects/eshop/statistics?tab=quality` | FileLimitsPanel | 14 | 57 | workspace | 0/9 | user-guide/large-files.md |
| `projects/folder` | detail | `/projects/fastapi` | FolderEditor | 16 | 87 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/links` | detail | `/projects/fastapi` | ProjectDetailPage | 55 | 437 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/list` | page | `/projects` | ProjectListPage | 69 | 420 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/quality` | detail | `/projects/eshop/statistics?tab=quality` | ProjectStatisticsPage | 39 | 289 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/range-custom` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 119 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/savebar` | detail | `/projects/fastapi` | ProjectDetailPage | 55 | 437 | workspace | 0/9 |  |
| `projects/savebar-dirty` | detail | `/projects/fastapi` | ProjectDetailPage | 55 | 437 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/statistics` | page | `/projects/eshop/statistics` | ProjectStatisticsPage | 81 | 624 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/structure` | detail | `/projects/eshop` | ProjectStructurePanel | 10 | 35 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/usage` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 119 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-details` | page | `/projects/new` | ProjectCreatePage | 93 | 832 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-errors` | page | `/projects/new` | ProjectCreatePage | 93 | 832 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-filetypes` | detail | `/projects/new` | ProjectCreatePage | 31 | 252 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-folder` | detail | `/projects/new` | SourceFolderRow | 17 | 89 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-indexing` | page | `/projects/new` | ProjectCreatePage | 73 | 583 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-review` | page | `/projects/new` | ProjectCreatePage | 73 | 583 | workspace | 0/9 | user-guide/projects.mdx |
| `projects/wizard-sources` | page | `/projects/new` | ProjectCreatePage | 73 | 583 | workspace | 0/9 | user-guide/projects.mdx |

### release-notes

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `release-notes/new-for-you` | page | `/release-notes` | ReleaseNotesPage | 64 | 426 | admin | 0/9 | user-guide/release-notes.mdx |
| `release-notes/page` | page | `/release-notes` | ReleaseNotesPage | 64 | 426 | workspace | 0/9 | user-guide/release-notes.mdx |

### reports

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `reports/page` | page | `/reports` | ReportsPage | 72 | 447 | admin | 0/9 | user-guide/reports.mdx |
| `reports/tiles` | detail | `/reports` | ReportsPage | 25 | 95 | admin | 0/9 | user-guide/reports.mdx |

### search

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search/attachment` | page | `/documents/…` | DocumentPage | 65 | 419 | workspace | 0/9 | user-guide/attachments.md |
| `search/document` | page | `/documents/…` | DocumentPage | 65 | 419 | workspace | 0/9 | user-guide/search.mdx |
| `search/empty` | page | `/search` | SearchPage | 78 | 481 | workspace | 0/9 | user-guide/search.mdx |
| `search/filters` | detail |  | SearchPage | 35 | 134 | workspace | 0/9 | user-guide/search.mdx |
| `search/page` | page | `/search` | SearchPage | 78 | 481 | workspace | 0/9 | user-guide/search.mdx |
| `search/reranked` | detail |  | SearchRerankBadge | 5 | 12 | workspace | 0/9 |  |
| `search/result` | detail |  | SearchResultCard | 4 | 4 | workspace | 0/9 | user-guide/search.mdx |

### search-quality

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search-quality/kpis` | detail | `/monitoring/search` | SearchQualityPage | 31 | 158 | admin | 0/9 | user-guide/search-quality.mdx |
| `search-quality/page` | page | `/monitoring/search` | SearchQualityPage | 95 | 728 | admin | 0/9 | user-guide/search-quality.mdx |
| `search-quality/reference` | detail | `/monitoring/search` | SearchQualityPage | 31 | 158 | admin | 0/9 | user-guide/search-quality.mdx |

### settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `settings/file-types` | detail | `/admin/settings` | SettingsPage | 31 | 258 | admin | 0/9 | administration/settings.mdx |
| `settings/graph` | detail | `/admin/settings` | SettingsPage | 31 | 258 | admin | 0/9 | administration/settings.mdx |
| `settings/indexing` | detail | `/admin/settings` | SettingsPage | 31 | 258 | admin | 0/9 | administration/settings.mdx |
| `settings/page` | page | `/admin/settings` | SettingsPage | 72 | 541 | admin | 0/9 | administration/settings.mdx |
| `settings/privacy` | detail | `/admin/settings` | SettingsPage | 31 | 258 | admin | 0/9 | administration/settings.mdx |
| `settings/privacy-scope` | detail | `/admin/settings` | PrivacyScopeNotice | 7 | 11 | admin | 0/9 | administration/settings.mdx |
| `settings/search` | detail | `/admin/settings` | SettingsPage | 31 | 258 | admin | 0/9 | administration/settings.mdx |
| `settings/search-reranking` | detail | `/admin/settings` | SearchRerankingSection | 10 | 32 | admin | 0/9 | administration/settings.mdx |
| `settings/token-analytics` | detail | `/admin/settings` | SettingsPage | 31 | 258 | admin | 0/9 | administration/settings.mdx |
| `settings/validation` | detail | `/admin/settings` | SettingsPage | 31 | 258 | admin | 0/9 | administration/settings.mdx |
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
| `sign-in/forgot-password` | detail |  | AuthLayout, MainLayout | 74 | 535 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/page` | page | `/account/login` | Login | 29 | 193 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/recover` | detail |  | AuthLayout, MainLayout | 76 | 576 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/recovery-codes` | page | `/account/recovery-codes` | RecoveryCodes | 30 | 199 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/reset-password` | detail | `/account/reset-password?{…}` | AuthLayout, MainLayout | 75 | 548 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link` | detail | `/account/sign-in-link` | AuthLayout, MainLayout | 74 | 535 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link-confirm` | detail | `/account/sign-in-link/confirm?{…}` | AuthLayout, MainLayout | 64 | 387 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/two-factor` | detail |  | AuthLayout, MainLayout | 73 | 548 | admin | 0/9 | user-guide/signing-in.mdx |
| `sign-in/two-factor-setup` | page | `/account/two-factor/setup` | TwoFactorSetup | 31 | 212 | admin | 0/9 | user-guide/signing-in.mdx |

### sign-in-methods

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in-methods/page` | page | `/admin/sign-in` | SignInPolicyPage | 66 | 437 | admin | 0/9 | administration/sign-in-methods.mdx |
| `sign-in-methods/sms` | detail | `/admin/sign-in` | SignInPolicyPage | 21 | 80 | admin | 0/9 | administration/sign-in-methods.mdx |

### sso

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sso/login` | page | `/account/login` | Login | 29 | 193 | admin | 0/9 | administration/single-sign-on.mdx |

### support

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `support/page` | page | `/support` | SupportPage | 63 | 398 | workspace | 0/9 | user-guide/support.mdx |

### system-monitor

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `system-monitor/cpu` | detail | `/monitoring/system` | CpuPanel | 9 | 71 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/disks` | detail | `/monitoring/system` | DisksPanel | 18 | 88 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/gpu` | detail | `/monitoring/system` | GpuPanel | 14 | 75 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/gpu-wsl2` | detail | `/monitoring/system` | GpuPanel | 14 | 75 | admin | 0/9 |  |
| `system-monitor/memory` | detail | `/monitoring/system` | MemoryPanel | 10 | 56 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/network` | detail | `/monitoring/system` | NetworkPanel | 17 | 60 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/page` | page | `/monitoring/system` | SystemMonitorPage | 92 | 665 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/process` | detail | `/monitoring/system` | ProcessPanel | 7 | 53 | admin | 0/9 | user-guide/system-monitor.mdx |
| `system-monitor/sensors` | detail | `/monitoring/system` | SensorsPanel | 16 | 54 | admin | 0/9 | user-guide/system-monitor.mdx |

### token-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `token-analytics/by-channel` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/collection` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/delete` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/page` | page | `/monitoring/tokens` | TokenAnalyticsPage | 73 | 511 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/stored` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |
| `token-analytics/totals` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/9 | user-guide/token-analytics.mdx |

### troubleshooting

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `troubleshooting/checks-auth-failed` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/9 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-ready` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/9 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-refused` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/9 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/gpu-off` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | troubleshooting | 0/9 | troubleshooting/gpu-not-used.mdx |
| `troubleshooting/sign-in-locked` | detail | `/account/login?error=locked` | AuthLayout, MainLayout | 75 | 548 | troubleshooting | 0/9 | troubleshooting/sign-in-problems.mdx |

### updates

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `updates/container` | detail | `/admin/updates` | UpdatesPage | 25 | 166 | admin | 0/9 | administration/updates.mdx |
| `updates/install` | detail | `/admin/updates` | UpdateInstallPanel | 25 | 166 | admin | 0/9 | administration/updates.mdx |
| `updates/page` | page | `/admin/updates` | UpdatesPage | 67 | 512 | admin | 0/9 | administration/updates.mdx |
| `updates/security-release` | page | `/admin/updates` | UpdatesPage | 67 | 512 | admin | 0/9 | administration/updates.mdx |
| `updates/settings` | detail | `/admin/updates` | UpdatesPage | 25 | 166 | admin | 0/9 | administration/updates.mdx |

### usage-statistics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `usage-statistics/feature-usage` | detail | `/admin/usage-statistics` | UsageStatisticsPage | 23 | 133 | admin | 0/9 | administration/usage-statistics.mdx |
| `usage-statistics/last-sent` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 18 | 123 | admin | 0/9 | administration/usage-statistics.mdx |
| `usage-statistics/page` | page | `/admin/usage-statistics` | UsageStatisticsPage | 67 | 485 | admin | 0/9 | administration/usage-statistics.mdx |
| `usage-statistics/plugin-meters` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 18 | 123 | admin | 0/9 |  |
| `usage-statistics/settings` | detail | `/admin/usage-statistics` | UsageStatisticsExplanation | 18 | 123 | admin | 0/9 | administration/usage-statistics.mdx |
| `usage-statistics/status` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 18 | 123 | admin | 0/9 | administration/usage-statistics.mdx |

### users

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `users/accounts` | detail | `/admin/users` | Section | 5 | 6 | admin | 0/9 | administration/users-and-access.mdx |
| `users/edit-user` | detail | `/admin/users` | UsersPage | 33 | 140 | admin | 0/9 | administration/users-and-access.mdx |
| `users/new-user` | detail | `/admin/users` | UsersPage | 33 | 140 | admin | 0/9 | administration/users-and-access.mdx |
| `users/page` | page | `/admin/users` | UsersPage | 71 | 476 | admin | 0/9 | administration/users-and-access.mdx |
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
| DarkModePluginDialog | `dark-mode/dialog-done`, `dark-mode/dialog-ready`, `interface/dark-mode-dialog`, `interface/dark-mode-dialog-not-approved` |
| DatabaseConnectionUsage | `database-connections/usage` |
| DatabaseConnectionsPage | `database-connections/form`, `database-connections/orphan-pending`, `database-connections/page`, `database-connections/project-databases` |
| DatabasePage | `database/page`, `database/postgres-selected` |
| DevelopersPage | `developers/http-api`, `developers/local`, `developers/page`, `developers/remote` |
| DiagnosticsPage | `deployment/central-policy`, `deployment/central-system`, `diagnostics/page` |
| DisksPanel | `system-monitor/disks` |
| DocumentPage | `search/attachment`, `search/document` |
| EntityPage | `explorer/entity` |
| ErrorSummary | `settings/validation-summary` |
| ExplorePage | `explorer/page` |
| ExportedSignalsSection | `observability/exported` |
| ExtensionPointCard | `plugins/extension-points-pending` |
| FileLimitsPanel | `projects/file-limits` |
| FolderEditor | `projects/folder` |
| GpuAccelerationStatus | `ai-models/gpu-panel`, `troubleshooting/gpu-off` |
| GpuPanel | `system-monitor/gpu`, `system-monitor/gpu-wsl2` |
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
| PluginApprovalDialog | `plugins/approve-permissions`, `plugins/features-review` |
| PluginCatalogSection | `plugins/catalog-locked`, `plugins/catalog-source` |
| PluginCloudSection | `plugins/cloud`, `plugins/cloud-artifacts`, `plugins/cloud-buy`, `plugins/cloud-downloads`, `plugins/cloud-free-license`, `plugins/cloud-purchase-completed`, `plugins/cloud-purchase-pending`, `plugins/cloud-recover`, `plugins/cloud-refund`, `plugins/cloud-subscriptions`, `plugins/cloud-trial` |
| PluginContribution | `plugin-ui/download` |
| PluginDataSection | `plugins/data`, `plugins/data-details`, `plugins/data-quota-dialog` |
| PluginExtensionPointsSection | `plugins/features-licence` |
| PluginFeaturesPage | `plugins/features`, `plugins/features-phone`, `plugins/features-search`, `plugins/features-search-phone` |
| PluginHostVersionSection | `plugins/host-version` |
| PluginIncompatibleDialog | `plugins/incompatible-dialog` |
| PluginInstalledList | `plugins/installed-details`, `plugins/installed-list` |
| PluginPage | `plugin-ui/page` |
| PluginPermissionsPanel | `plugins/permission-endpoint`, `plugins/permissions` |
| PluginPublisherKeys | `plugins/publisher-dialog`, `plugins/publishers` |
| PluginStoreBrowse | `plugins/store`, `plugins/store-empty`, `plugins/store-offline` |
| PluginStoreDetail | `plugins/store-detail`, `plugins/store-detail-prices` |
| PluginUiContributionsSection | `plugin-ui/admin-list` |
| PluginsPage | `plugins/analyzers`, `plugins/approve-pending`, `plugins/install-unavailable`, `plugins/languages`, `plugins/loading`, `plugins/page` |
| PrivacyScopeNotice | `settings/privacy-scope` |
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
| App | 349 |
| Routes | 349 |
| Icon | 347 |
| Button | 326 |
| FrameSweep | 326 |
| Callout | 306 |
| Badge | 299 |
| Section | 256 |
| ErrorState | 246 |
| LogoProgress | 235 |
| Skeleton | 234 |
| Orbit | 231 |
| StatusChip | 231 |
| BrandWordmark | 228 |
| TextField | 227 |
| Checkbox | 226 |
| BrandedPageTitle | 219 |
| CopyButton | 210 |
| PageHeader | 192 |
| Dialog | 191 |
| EmptyState | 186 |
| Pagination | 182 |
| CodeBlock | 180 |
| Card | 177 |
| DataTable | 172 |
| SortHeader | 172 |
| Select | 170 |
| SelectOption | 170 |
| IndexScan | 158 |
| Menu | 148 |
| MenuItem | 148 |
| Kbd | 125 |
| RadioCards | 125 |
| BrandMark | 117 |
| Drawer | 114 |
| NumberField | 108 |
| LanguageSwitch | 102 |
| PluginSettingField | 102 |
| MadeInSwitzerland | 101 |
| Avatar | 98 |
| DarkModePluginDialog | 96 |
| PluginLifecycleSteps | 96 |
| PluginOfferDialog | 96 |
| SideNav | 93 |
| AppShell | 92 |
| InstanceCard | 92 |
| NotificationBell | 92 |
| ThemeNotice | 92 |
| TopBarSettingsDialog | 92 |
| UserMenu | 92 |
| Breadcrumbs | 91 |
| ConfirmHost | 91 |
| FeatureUsageTracker | 91 |
| GlobalSearch | 91 |
| HelpLink | 91 |
| Highlight | 91 |
| MainLayout | 91 |
| PluginNavSection | 91 |
| PluginTopBarItems | 91 |
| ProjectSwitcher | 91 |
| ReconnectModal | 91 |
| RedirectToLogin | 91 |
| SystemIndicator | 91 |
| ThemeToggle | 91 |
| ToastHost | 91 |
| TopBar | 91 |
| WhatsNewNotice | 91 |
| TabBar | 86 |
| TabPanel | 86 |
| Tabs | 86 |
| SegmentedControl | 84 |
| ErrorSummary | 77 |
| StatTile | 69 |
| FilterChip | 62 |
| ProgressBar | 60 |
| SearchField | 56 |
| RowAction | 51 |
| RowActions | 51 |
| LineChart | 46 |
| Breathe | 42 |
| Disclosure | 39 |
| PgvectorSetupGuide | 38 |
| ConnectorChecks | 36 |
| Truncated | 35 |
| UsageStatisticsExplanation | 33 |
| RunStatusChip | 31 |
| Tooltip | 30 |
| InfoHint | 29 |
| StorageBadge | 29 |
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
| PluginPermissionsPanel | 15 |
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
| PluginApprovalDialog | 13 |
| PluginInstalledDetails | 13 |
| PluginInstalledList | 13 |
| PluginLicensePanel | 13 |
| PluginLicenseSeats | 13 |
| PluginStatusChip | 13 |
| SourcePolicyPanel | 13 |
| VectorSearchOfferDialog | 13 |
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
| `ai-models/card-generating` | all | outdated | changed: code, style, text, data, capture |
| `ai-models/card-idle` | all | outdated | changed: code, style, text, data, capture |
| `ai-models/card-loading` | all | outdated | changed: code, style, text, data, capture |
| `ai-models/card-pinned` | all | outdated | changed: code, style, text, data, capture |
| `ai-models/catalog-entry` | all | missing | not generated yet |
| `ai-models/catalog-vision` | all | missing | not generated yet |
| `ai-models/events` | all | outdated | changed: code, style, text, data, capture |
| `ai-models/gpu-panel` | all | outdated | changed: code, style, data, capture |
| `ai-models/model-editor` | all | outdated | changed: code, style, data, capture |
| `ai-models/status` | all | outdated | changed: code, style, text, data, capture |
| `ai-models/totals` | all | outdated | changed: code, style, text, data, capture |
| `api-access/create` | all | outdated | changed: code, style, text, data, capture |
| `api-access/list` | all | outdated | changed: code, style, text, data, capture |
| `api-access/page` | all | outdated | changed: code, style, text, data, capture |
| `api-access/secret` | all | outdated | changed: code, style, text, data, capture |
| `api-analytics/charts` | all | outdated | changed: code, style, data, capture |
| `api-analytics/custom-range` | all | outdated | changed: code, style, text, data, capture |
| `api-analytics/filters` | all | outdated | changed: code, style, text, data, capture |
| `api-analytics/groups` | all | outdated | changed: code, style, data, capture |
| `api-analytics/page` | all | outdated | changed: code, style, text, data, capture |
| `api-analytics/totals` | all | outdated | changed: code, style, data, capture |
| `api-docs/page` | all | outdated | changed: code, style, data, capture |
| `audit/failures` | all | outdated | changed: code, style, text, data, capture |
| `audit/page` | all | outdated | changed: code, style, text, data, capture |
| `chat-analytics/by-model` | all | outdated | changed: code, style, data, capture |
| `chat-analytics/by-user` | all | outdated | changed: code, style, text, data, capture |
| `chat-analytics/page` | all | outdated | changed: code, style, text, data, capture |
| `chat-analytics/totals` | all | outdated | changed: code, style, data, capture |
| `chat/answer` | all | outdated | changed: code, style, text, data, capture |
| `chat/background` | all | outdated | changed: code, style, text, data, capture |
| `chat/composer` | all | outdated | changed: code, style, text, data, capture |
| `chat/consent` | all | outdated | changed: code, style, text, data, capture |
| `chat/header` | all | outdated | changed: code, style, text, data, capture |
| `chat/memory` | all | outdated | changed: code, style, text, data, capture |
| `chat/model-issue` | all | outdated | changed: code, style, text, data, capture |
| `chat/options` | all | outdated | changed: code, style, text, data, capture |
| `chat/page` | all | outdated | changed: code, style, text, data, capture |
| `chat/picker` | all | outdated | changed: code, style, text, data, capture |
| `chat/picker-busy` | all | outdated | changed: code, style, text, data, capture |
| `chat/picker-vision` | all | missing | not generated yet |
| `chat/queued` | all | outdated | changed: code, style, text, data, capture |
| `chat/scope` | all | outdated | changed: code, style, text, data, capture |
| `chat/sidebar` | all | outdated | changed: code, style, text, data, capture |
| `chat/sources` | all | outdated | changed: code, style, text, data, capture |
| `chat/stop` | all | outdated | changed: code, style, text, data, capture |
| `chat/think-hint` | all | outdated | changed: code, style, text, data, capture |
| `chat/unseen` | all | outdated | changed: code, style, text, data, capture |
| `chat/warmup` | all | outdated | changed: code, style, text, data |
| `chat/welcome` | all | outdated | changed: code, style, text, data, capture |
| `dark-mode/dialog-done` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | missing | not generated yet |
| `dark-mode/dialog-ready` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | missing | not generated yet |
| `dark-mode/overview` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | missing | not generated yet |
| `dark-mode/theme-switch` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | missing | not generated yet |
| `database-connections/checks` | all | outdated | changed: code, style, text, data, capture |
| `database-connections/form` | all | outdated | changed: code, style, text, data, capture |
| `database-connections/orphan-pending` | all | missing | not generated yet |
| `database-connections/page` | all | outdated | changed: code, style, text, data, capture |
| `database-connections/project-databases` | all | outdated | changed: code, style, text, data, capture |
| `database-connections/usage` | all | outdated | changed: code, style, data, capture |
| `database/page` | all | outdated | changed: code, style, text, data, capture |
| `database/postgres-selected` | all | outdated | changed: code, style, text, data, capture |
| `deployment/central-brand` | all | outdated | changed: code, style, text, data, capture |
| `deployment/central-policy` | all | outdated | changed: code, style, text, data, capture |
| `deployment/central-system` | all | outdated | changed: code, style, text, data, capture |
| `developers/credentials` | all | outdated | changed: code, style, text, data, capture |
| `developers/http-api` | all | outdated | changed: code, style, text, data, capture |
| `developers/local` | all | outdated | changed: code, style, text, data, capture |
| `developers/page` | all | outdated | changed: code, style, text, data, capture |
| `developers/remote` | all | outdated | changed: code, style, text, data, capture |
| `diagnostics/page` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/catalog-compatibility` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/change-model` | all | outdated | changed: code, style, data, capture |
| `embeddings/downloading` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/hardware` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/hf-check-incompatible` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/hf-check-ok` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/hf-installed` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/hf-search` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/license` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/live-usage` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/model-card` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/page` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/profile-editor` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/profiles` | all | outdated | changed: code, style, text, data, capture |
| `embeddings/projects` | all | outdated | changed: code, style, data, capture |
| `embeddings/use-model` | all | outdated | changed: code, style, text, data, capture |
| `explorer/entity` | all | outdated | changed: code, style, text, data, capture |
| `explorer/hierarchy` | all | outdated | changed: code, style, text, data, capture |
| `explorer/page` | all | outdated | changed: code, style, text, data, capture |
| `explorer/table` | all | outdated | changed: code, style, text, data, capture |
| `graph/architecture` | all | outdated | changed: code, style, text, data, capture |
| `graph/canvas-toolbar` | all | outdated | changed: code, style, text, data, capture |
| `graph/cross-project` | all | outdated | changed: code, style, text, data, capture |
| `graph/evidence` | all | outdated | changed: code, style, text, data, capture |
| `graph/files` | all | outdated | changed: code, style, text, data, capture |
| `graph/knowledge` | all | outdated | changed: code, style, text, data, capture |
| `graph/landing` | all | outdated | changed: code, style, text, data, capture |
| `graph/mermaid` | all | outdated | changed: code, style, text, data, capture |
| `graph/table` | all | outdated | changed: code, style, text, data, capture |
| `graph/toolbar` | all | outdated | changed: code, style, text, data, capture |
| `impact/page` | all | outdated | changed: code, style, text, data, capture |
| `impact/report` | all | outdated | changed: code, style, data, capture |
| `indexing/all-running` | all | outdated | changed: code, style, text, data, capture |
| `indexing/diagnostics` | all | outdated | changed: code, style, text, data, capture |
| `indexing/now` | all | outdated | changed: code, style, text, data, capture |
| `indexing/page` | all | outdated | changed: code, style, text, data, capture |
| `indexing/run` | all | outdated | changed: code, style, text, data, capture |
| `indexing/run-filters` | all | outdated | changed: code, style, text, data, capture |
| `indexing/run-log` | all | outdated | changed: code, style, text, data, capture |
| `indexing/runs` | all | outdated | changed: code, style, data, capture |
| `interface/collapsed` | all | outdated | changed: code, style, text, data, capture |
| `interface/dark-mode-dialog` | all | missing | not generated yet |
| `interface/dark-mode-dialog-not-approved` | all | missing | not generated yet |
| `interface/dark-mode-notice` | all | missing | not generated yet |
| `interface/language` | all | outdated | changed: code, style, text, data, capture |
| `interface/notifications` | all | outdated | changed: code, style, text, data, capture |
| `interface/phone` | all | outdated | changed: code, style, text, data, capture |
| `interface/phone-menu` | all | outdated | changed: code, style, text, data, capture |
| `interface/search` | all | outdated | changed: code, style, text, data, capture |
| `interface/shell` | all | outdated | changed: code, style, text, data, capture |
| `interface/sidenav` | all | outdated | changed: code, style, text, data, capture |
| `interface/switcher` | all | outdated | changed: code, style, data, capture |
| `interface/theme-switch` | all | missing | not generated yet |
| `interface/topbar` | all | outdated | changed: code, style, text, data, capture |
| `interface/user-menu` | all | outdated | changed: code, style, text, data, capture |
| `license/page` | all | missing | not generated yet |
| `logs/delete-dialog` | all | outdated | changed: code, style, text, data, capture |
| `logs/email-dialog` | all | outdated | changed: code, style, text, data, capture |
| `logs/entry` | all | outdated | changed: code, style, text, data |
| `logs/filters` | all | outdated | changed: code, style, text, data, capture |
| `logs/page` | all | outdated | changed: code, style, text, data, capture |
| `logs/security` | all | outdated | changed: code, style, text, data, capture |
| `mcp-analytics/breakdowns` | all | outdated | changed: code, style, text, data, capture |
| `mcp-analytics/filters` | all | outdated | changed: code, style, text, data, capture |
| `mcp-analytics/page` | all | outdated | changed: code, style, text, data, capture |
| `mcp-analytics/sessions` | all | outdated | changed: code, style, text, data, capture |
| `mcp-analytics/tools` | all | outdated | changed: code, style, data, capture |
| `mcp-analytics/totals` | all | outdated | changed: code, style, data, capture |
| `model-performance/page` | all | outdated | changed: code, style, text, data, capture |
| `monitoring-settings/maintenance` | all | outdated | changed: code, style, text, data, capture |
| `monitoring-settings/page` | all | outdated | changed: code, style, text, data, capture |
| `monitoring-settings/retention` | all | outdated | changed: code, style, text, data, capture |
| `monitoring-settings/thresholds` | all | outdated | changed: code, style, text, data, capture |
| `my-notifications/matrix` | all | outdated | changed: code, style, text, data, capture |
| `my-notifications/page` | all | outdated | changed: code, style, text, data, capture |
| `my-notifications/quiet-hours` | all | outdated | changed: code, style, data, capture |
| `my-notifications/targets` | all | outdated | changed: code, style, text, data, capture |
| `my-usage/mcp` | all | outdated | changed: code, style, text, data, capture |
| `my-usage/page` | all | outdated | changed: code, style, text, data, capture |
| `my-usage/range` | all | outdated | changed: code, style, text, data, capture |
| `my-usage/tokens` | all | missing | not generated yet |
| `notifications/channel-rules` | all | outdated | changed: code, style, text, data, capture |
| `notifications/delivery` | all | outdated | changed: code, style, text, data, capture |
| `notifications/email` | all | outdated | changed: code, style, text, data, capture |
| `notifications/email-layout` | all | outdated | changed: code, style, data, capture |
| `notifications/log` | all | outdated | changed: code, style, text, data, capture |
| `notifications/page` | all | outdated | changed: code, style, text, data, capture |
| `notifications/telegram` | all | outdated | changed: code, style, text, data, capture |
| `notifications/types` | all | outdated | changed: code, style, text, data, capture |
| `notifications/webhook-editor` | all | outdated | changed: code, style, text, data, capture |
| `notifications/webhooks` | all | outdated | changed: code, style, text, data, capture |
| `oauth-clients/connection` | all | outdated | changed: code, style, text, data, capture |
| `oauth-clients/consent` | all | outdated | changed: code, style, text, data, capture |
| `oauth-clients/consent-dynamic` | all | outdated | changed: code, style, text, data, capture |
| `oauth-clients/form` | all | outdated | changed: code, style, text, data, capture |
| `oauth-clients/list` | all | outdated | changed: code, style, text, data, capture |
| `oauth-clients/page` | all | outdated | changed: code, style, text, data, capture |
| `observability/export` | all | outdated | changed: code, style, text, data, capture |
| `observability/exported` | all | missing | not generated yet |
| `observability/log-store` | all | outdated | changed: code, style, text, data, capture |
| `observability/metrics` | all | outdated | changed: code, style, text, data, capture |
| `observability/page` | all | outdated | changed: code, style, text, data, capture |
| `observability/status-failing` | all | outdated | changed: code, style, text, data, capture |
| `operations/health` | all | outdated | changed: code, style, text, data, capture |
| `operations/kpis` | all | outdated | changed: code, style, text, data, capture |
| `operations/page` | all | outdated | changed: code, style, text, data, capture |
| `overview/health` | all | outdated | changed: code, style, text, data, capture |
| `overview/page` | all | outdated | changed: code, style, text, data, capture |
| `plugin-ui/admin-list` | all | missing | not generated yet |
| `plugin-ui/download` | all | missing | not generated yet |
| `plugin-ui/error-card` | all | missing | not generated yet |
| `plugin-ui/home-card` | all | missing | not generated yet |
| `plugin-ui/home-section` | all | missing | not generated yet |
| `plugin-ui/notification-type` | all | missing | not generated yet |
| `plugin-ui/notification-type-admin` | all | missing | not generated yet |
| `plugin-ui/page` | all | missing | not generated yet |
| `plugin-ui/settings` | all | missing | not generated yet |
| `plugin-ui/theme-switch` | all | missing | not generated yet |
| `plugin-ui/top-bar` | all | missing | not generated yet |
| `plugins/acceleration` | all | missing | not generated yet |
| `plugins/analyzers` | all | outdated | changed: code, style, text, data, capture |
| `plugins/approve-pending` | all | missing | not generated yet |
| `plugins/approve-permissions` | all | missing | not generated yet |
| `plugins/catalog-locked` | all | missing | not generated yet |
| `plugins/catalog-source` | all | missing | not generated yet |
| `plugins/cloud` | all | missing | not generated yet |
| `plugins/cloud-artifacts` | all | missing | not generated yet |
| `plugins/cloud-buy` | all | missing | not generated yet |
| `plugins/cloud-downloads` | all | missing | not generated yet |
| `plugins/cloud-free-license` | all | missing | not generated yet |
| `plugins/cloud-purchase-completed` | all | missing | not generated yet |
| `plugins/cloud-purchase-pending` | all | missing | not generated yet |
| `plugins/cloud-recover` | all | missing | not generated yet |
| `plugins/cloud-refund` | all | missing | not generated yet |
| `plugins/cloud-subscriptions` | all | missing | not generated yet |
| `plugins/cloud-trial` | all | missing | not generated yet |
| `plugins/data` | all | missing | not generated yet |
| `plugins/data-details` | all | missing | not generated yet |
| `plugins/data-quota-dialog` | all | missing | not generated yet |
| `plugins/extension-points-pending` | all | missing | not generated yet |
| `plugins/features` | all | missing | not generated yet |
| `plugins/features-licence` | all | missing | not generated yet |
| `plugins/features-phone` | all | missing | not generated yet |
| `plugins/features-review` | all | missing | not generated yet |
| `plugins/features-search` | all | missing | not generated yet |
| `plugins/features-search-phone` | all | missing | not generated yet |
| `plugins/host-version` | all | missing | not generated yet |
| `plugins/incompatible-dialog` | all | missing | not generated yet |
| `plugins/install-unavailable` | all | outdated | changed: code, style, text, data, capture |
| `plugins/installed-details` | all | missing | not generated yet |
| `plugins/installed-list` | all | missing | not generated yet |
| `plugins/languages` | all | outdated | changed: code, style, text, data, capture |
| `plugins/loading` | all | outdated | changed: code, style, text, data, capture |
| `plugins/page` | all | outdated | changed: code, style, text, data, capture |
| `plugins/permission-endpoint` | all | missing | not generated yet |
| `plugins/permissions` | all | missing | not generated yet |
| `plugins/publisher-dialog` | all | outdated | changed: code, style, text, data, capture |
| `plugins/publishers` | all | outdated | changed: code, style, text, data, capture |
| `plugins/store` | all | missing | not generated yet |
| `plugins/store-detail` | all | missing | not generated yet |
| `plugins/store-detail-prices` | all | missing | not generated yet |
| `plugins/store-empty` | all | missing | not generated yet |
| `plugins/store-offline` | all | missing | not generated yet |
| `plugins/vector-search-comparison` | all | missing | not generated yet |
| `plugins/vector-search-offer` | all | missing | not generated yet |
| `profile/recovery-codes` | all | outdated | changed: code, style, text, data, capture |
| `profile/security` | all | outdated | changed: code, style, text, data, capture |
| `projects/change-database` | all | outdated | changed: code, style, text, data, capture |
| `projects/database` | all | outdated | changed: code, style, text, data, capture |
| `projects/detail` | all | outdated | changed: code, style, text, data, capture |
| `projects/file-limits` | all | missing | not generated yet |
| `projects/folder` | all | outdated | changed: code, style, text, data, capture |
| `projects/links` | all | outdated | changed: code, style, text, data, capture |
| `projects/list` | all | outdated | changed: code, style, text, data, capture |
| `projects/quality` | all | outdated | changed: code, style, text, data, capture |
| `projects/range-custom` | all | outdated | changed: code, style, text, data, capture |
| `projects/savebar` | all | outdated | changed: code, style, text, data, capture |
| `projects/savebar-dirty` | all | outdated | changed: code, style, text, data, capture |
| `projects/statistics` | all | outdated | changed: code, style, text, data, capture |
| `projects/structure` | all | outdated | changed: code, style, text, data, capture |
| `projects/usage` | all | outdated | changed: code, style, text, data, capture |
| `projects/wizard-details` | all | outdated | changed: code, style, text, data, capture |
| `projects/wizard-errors` | all | outdated | changed: code, style, text, data, capture |
| `projects/wizard-filetypes` | all | outdated | changed: code, style, text, data, capture |
| `projects/wizard-folder` | all | outdated | changed: code, style, text, data, capture |
| `projects/wizard-indexing` | all | outdated | changed: code, style, text, data, capture |
| `projects/wizard-review` | all | outdated | changed: code, style, text, data, capture |
| `projects/wizard-sources` | all | outdated | changed: code, style, text, data, capture |
| `release-notes/new-for-you` | all | outdated | changed: code, style, text, data, capture |
| `release-notes/page` | all | outdated | changed: code, style, text, data, capture |
| `reports/page` | all | outdated | changed: code, style, text, data, capture |
| `reports/tiles` | all | outdated | changed: code, style, text, data, capture |
| `search-quality/kpis` | all | outdated | changed: code, style, text, data, capture |
| `search-quality/page` | all | outdated | changed: code, style, text, data, capture |
| `search-quality/reference` | all | outdated | changed: code, style, text, data, capture |
| `search/attachment` | all | missing | not generated yet |
| `search/document` | all | outdated | changed: code, style, text, data, capture |
| `search/empty` | all | outdated | changed: code, style, text, data, capture |
| `search/filters` | all | outdated | changed: code, style, text, data, capture |
| `search/page` | all | outdated | changed: code, style, text, data, capture |
| `search/reranked` | all | missing | not generated yet |
| `search/result` | all | outdated | changed: code, style, data, capture |
| `settings/file-types` | all | outdated | changed: code, style, text, data, capture |
| `settings/graph` | all | outdated | changed: code, style, text, data, capture |
| `settings/indexing` | all | outdated | changed: code, style, text, data, capture |
| `settings/page` | all | outdated | changed: code, style, text, data, capture |
| `settings/privacy` | all | outdated | changed: code, style, text, data, capture |
| `settings/privacy-scope` | all | missing | not generated yet |
| `settings/search` | all | outdated | changed: code, style, text, data, capture |
| `settings/search-reranking` | all | missing | not generated yet |
| `settings/token-analytics` | all | missing | not generated yet |
| `settings/validation` | all | outdated | changed: code, style, text, data, capture |
| `settings/validation-summary` | all | outdated | changed: code, style, data, capture |
| `setup/administrator` | all | outdated | changed: code, style, text, data, capture |
| `setup/administrator-create` | all | outdated | changed: code, style, text, data, capture |
| `setup/administrator-token` | all | outdated | changed: code, style, text, data, capture |
| `setup/central-administrator` | all | outdated | changed: code, style, text, data, capture |
| `setup/central-database` | all | outdated | changed: code, style, text, data, capture |
| `setup/checks-no-createdb` | all | outdated | changed: code, style, text, data, capture |
| `setup/checks-no-pgvector` | all | outdated | changed: code, style, text, data, capture |
| `setup/database-sqlite` | all | outdated | changed: code, style, text, data, capture |
| `setup/email` | all | outdated | changed: code, style, text, data, capture |
| `setup/page` | all | outdated | changed: code, style, text, data, capture |
| `setup/postgres-form` | all | outdated | changed: code, style, text, data, capture |
| `setup/postgres-invalid-name` | all | outdated | changed: code, style, text, data, capture |
| `setup/postgres-refused` | all | outdated | changed: code, style, text, data, capture |
| `setup/recovery-codes` | all | outdated | changed: code, style, text, data, capture |
| `setup/token` | all | outdated | changed: code, style, text, data, capture |
| `setup/usage-statistics-preview` | all | missing | not generated yet |
| `sign-in-methods/page` | all | outdated | changed: code, style, text, data, capture |
| `sign-in-methods/sms` | all | outdated | changed: code, style, text, data, capture |
| `sign-in/forgot-password` | all | outdated | changed: code, style, text, data, capture |
| `sign-in/page` | all | outdated | changed: code, style, text, data, capture |
| `sign-in/recover` | all | outdated | changed: code, style, text, data, capture |
| `sign-in/recovery-codes` | all | outdated | changed: code, style, text, data, capture |
| `sign-in/reset-password` | all | missing | not generated yet |
| `sign-in/sign-in-link` | all | missing | not generated yet |
| `sign-in/sign-in-link-confirm` | all | missing | not generated yet |
| `sign-in/two-factor` | all | outdated | changed: code, style, text, data, capture |
| `sign-in/two-factor-setup` | all | outdated | changed: code, style, text, data, capture |
| `sso/login` | all | outdated | changed: code, style, text, data, capture |
| `support/page` | all | outdated | changed: code, style, text, data, capture |
| `system-monitor/cpu` | all | outdated | changed: code, style, data, capture |
| `system-monitor/disks` | all | outdated | changed: code, style, data, capture |
| `system-monitor/gpu` | all | outdated | changed: code, style, text, data, capture |
| `system-monitor/gpu-wsl2` | all | missing | not generated yet |
| `system-monitor/memory` | all | outdated | changed: code, style, data, capture |
| `system-monitor/network` | all | outdated | changed: code, style, data, capture |
| `system-monitor/page` | all | outdated | changed: code, style, text, data, capture |
| `system-monitor/process` | all | outdated | changed: code, style, data, capture |
| `system-monitor/sensors` | all | outdated | changed: code, style, data, capture |
| `token-analytics/by-channel` | all | missing | not generated yet |
| `token-analytics/collection` | all | missing | not generated yet |
| `token-analytics/delete` | all | missing | not generated yet |
| `token-analytics/page` | all | missing | not generated yet |
| `token-analytics/stored` | all | missing | not generated yet |
| `token-analytics/totals` | all | missing | not generated yet |
| `troubleshooting/checks-auth-failed` | all | outdated | changed: code, style, text, data |
| `troubleshooting/checks-ready` | all | outdated | changed: code, style, text, data |
| `troubleshooting/checks-refused` | all | outdated | changed: code, style, text, data |
| `troubleshooting/gpu-off` | all | outdated | changed: code, style, data |
| `troubleshooting/sign-in-locked` | all | outdated | changed: code, style, text, data |
| `updates/container` | all | missing | not generated yet |
| `updates/install` | all | missing | not generated yet |
| `updates/page` | all | outdated | changed: code, style, text, data, capture |
| `updates/security-release` | all | outdated | changed: code, style, text, data, capture |
| `updates/settings` | all | outdated | changed: code, style, text, data, capture |
| `usage-statistics/feature-usage` | all | outdated | changed: code, style, text, data, capture |
| `usage-statistics/last-sent` | all | missing | not generated yet |
| `usage-statistics/page` | all | outdated | changed: code, style, text, data, capture |
| `usage-statistics/plugin-meters` | all | missing | not generated yet |
| `usage-statistics/settings` | all | outdated | changed: code, style, text, data, capture |
| `usage-statistics/status` | all | outdated | changed: code, style, text, data, capture |
| `users/accounts` | all | outdated | changed: code, style, data, capture |
| `users/edit-user` | all | outdated | changed: code, style, text, data, capture |
| `users/new-user` | all | outdated | changed: code, style, text, data, capture |
| `users/page` | all | outdated | changed: code, style, text, data, capture |
| `users/permissions` | all | outdated | changed: code, style, text, data, capture |
| `users/sign-in-methods` | all | outdated | changed: code, style, text, data, capture |
