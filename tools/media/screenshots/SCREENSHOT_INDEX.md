# Screenshot index

<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

263 screenshots, 4734 variants (9 languages: en, de, ar (RTL), tr, fr, es, it, pt, el; themes: light, dark). Images: branch `docs-screenshots`, `img/docs/{name}.{lang}.{theme}.webp`; metadata: `website/src/data/screenshots.json`. Sources scanned at `acfaa9ff`.

| Status | Variants |
|---|---|
| valid | 1602 |
| outdated | 3132 |
| missing | 0 |
| failed | 0 |

How to read this: every screenshot has a stable id `<area>/<name>` (the site's `<Screenshot name>` and the image file stem). *Primary* are the components the capture target resolves to; *in picture* counts every component rendered in it, shared ones included. A change to any of them, to the style rules and design tokens they use, or to their strings in a language, marks exactly the affected variants outdated (`media status`, `media affected`). Details per screenshot: `media deps <id>`.

## Screenshots by area

### ai-models

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `ai-models/card-generating` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 220 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-idle` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 220 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-loading` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 199 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-pinned` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 220 | models | 18/18 | developer-guide/documentation.md, user-guide/local-ai-models.mdx |
| `ai-models/events` | page | `/admin/ai-models/events` | AiModelEventsPage | 53 | 358 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/gpu-panel` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | models | 18/18 | troubleshooting/gpu-not-used.mdx, user-guide/local-ai-models.mdx |
| `ai-models/model-editor` | detail | `/admin/ai-models` | RuntimeSettingsFields | 21 | 129 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/status` | page | `/admin/ai-models` | AiModelsPage | 77 | 905 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/totals` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 199 | models | 18/18 | user-guide/local-ai-models.mdx |

### api-access

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-access/create` | detail | `/account/api-keys` | ApiKeysPage | 30 | 91 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/list` | detail | `/account/api-keys` | ApiKeysPage | 30 | 91 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/page` | page | `/account/api-keys` | ApiKeysPage | 55 | 339 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/secret` | detail | `/account/api-keys` | ApiKeysPage | 30 | 91 | admin | 0/18 | user-guide/api-access.mdx |

### api-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-analytics/charts` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/custom-range` | detail | `/monitoring/api?range=1h` | SystemMonitorPage | 38 | 279 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/filters` | detail | `/monitoring/api?range=1h` | ApiAnalyticsPage, McpAnalyticsPage | 27 | 169 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/groups` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/page` | page | `/monitoring/api?range=1h` | ApiAnalyticsPage | 59 | 433 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/totals` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 18/18 | user-guide/api-analytics.mdx |

### api-docs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-docs/page` | page | `/api/docs` |  | 2 | 4 | admin | 18/18 | user-guide/api-docs.mdx |

### audit

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `audit/failures` | detail | `/admin/audit` | AiModelEventsPage, AiModelsPage, ApiAnalyticsPage, ApiKeysPage +46 | 239 | 4436 | admin | 0/18 | administration/security-and-audit.mdx |
| `audit/page` | page | `/admin/audit` | AuditPage | 51 | 330 | admin | 0/18 | administration/security-and-audit.mdx |

### chat

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat/answer` | detail | `/chat/{…}` | ChatAnswer | 20 | 102 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/background` | detail | `/chat` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/composer` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/consent` | detail | `/chat/{…}` | ChatConsentCard | 13 | 50 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/header` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/memory` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/model-issue` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/options` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/page` | page | `/chat` | ChatPage | 78 | 662 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker` | detail | `/chat/{…}` | ChatModelPicker | 9 | 59 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker-busy` | detail | `/chat` | ChatModelPicker | 9 | 59 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/queued` | detail | `/chat/{…}` | ChatAnswer | 21 | 105 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/scope` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/sidebar` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/sources` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/stop` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/think-hint` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/unseen` | detail | `/chat` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/warmup` | detail | `/chat` | ChatAnswer, ChatPage | 51 | 415 | models | 0/18 | user-guide/ai-chat.mdx |
| `chat/welcome` | page | `/chat` | ChatPage | 78 | 662 | workspace | 0/18 | user-guide/ai-chat.mdx |

### chat-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat-analytics/by-model` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 18/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/by-user` | detail | `/monitoring/chat` | ChatAnalyticsPage | 26 | 118 | admin | 18/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/page` | page | `/monitoring/chat` | ChatAnalyticsPage | 58 | 384 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/totals` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 18/18 | user-guide/chat-analytics.mdx |

### database

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database/page` | page | `/admin/database` | DatabasePage | 53 | 382 | admin | 0/18 | administration/database.mdx |
| `database/postgres-selected` | detail | `/admin/database` | DatabasePage | 20 | 112 | admin | 18/18 | administration/database.mdx |

### database-connections

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database-connections/checks` | detail | `/admin/database-connections` | ConnectorChecks | 16 | 93 | admin | 18/18 | administration/database-connections.mdx |
| `database-connections/form` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 35 | 264 | admin | 18/18 | administration/database-connections.mdx |
| `database-connections/page` | page | `/admin/database-connections` | DatabaseConnectionsPage | 64 | 515 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/project-databases` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 35 | 264 | admin | 18/18 | administration/database-connections.mdx |
| `database-connections/usage` | detail | `/admin/database-connections` | DatabaseConnectionUsage | 16 | 80 | admin | 18/18 | administration/database-connections.mdx |

### deployment

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `deployment/central-brand` | detail | `/admin/diagnostics` | SideNav | 7 | 55 | admin | 18/18 | administration/deployment-modes.mdx |
| `deployment/central-policy` | detail | `/admin/diagnostics` | DiagnosticsPage | 24 | 121 | admin | 18/18 | administration/deployment-modes.mdx |
| `deployment/central-system` | detail | `/admin/diagnostics` | ChatUsageView, DevelopersPage, DiagnosticsPage, DisksPanel +16 | 89 | 1520 | admin | 0/18 | administration/deployment-modes.mdx |

### developers

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `developers/credentials` | detail | `/developers` | McpCredentialsPanel | 10 | 26 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/http-api` | detail | `/developers` | DevelopersPage | 21 | 73 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/local` | detail | `/developers` | DevelopersPage | 21 | 73 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/page` | page | `/developers` | DevelopersPage | 54 | 341 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/remote` | detail | `/developers` | DevelopersPage | 21 | 73 | admin | 18/18 | user-guide/integrations.mdx |

### diagnostics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `diagnostics/page` | page | `/admin/diagnostics` | DiagnosticsPage | 53 | 370 | admin | 0/18 | administration/diagnostics.mdx |

### embeddings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `embeddings/catalog-compatibility` | detail | `/admin/models` | ModelsPage | 62 | 586 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/change-model` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 131 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/downloading` | detail |  | ModelsPage | 62 | 586 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hardware` | page | `/admin/models?tab=hardware` | ModelsPage | 85 | 836 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-incompatible` | detail | `/admin/models` | HfEmbeddingSection | 26 | 269 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-ok` | detail | `/admin/models` | HfEmbeddingSection | 26 | 269 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-installed` | detail | `/admin/models` | HfEmbeddingSection | 26 | 269 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-search` | detail | `/admin/models` | HfEmbeddingSection | 26 | 269 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/license` | detail | `/admin/models` | ModelsPage | 62 | 586 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/live-usage` | detail | `/admin/models?tab=hardware` | ModelsPage | 63 | 588 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/model-card` | detail | `/admin/models` | ModelsPage | 62 | 586 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/page` | page | `/admin/models` | ModelsPage | 85 | 836 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profile-editor` | detail | `/admin/models` | ModelsPage | 62 | 586 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profiles` | detail | `/admin/models` | ModelsPage | 62 | 586 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/projects` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 131 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/use-model` | detail | `/admin/models` | ModelsPage | 62 | 586 | admin | 0/18 | user-guide/models-and-embeddings.mdx |

### explorer

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `explorer/entity` | page | `/explore/entity` | EntityPage | 70 | 432 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/hierarchy` | page | `/explore/hierarchy` | HierarchyPage | 50 | 308 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/page` | page | `/explore` | ExplorePage | 57 | 348 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/table` | page | `/explore/table` | TablePage | 59 | 369 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |

### graph

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `graph/architecture` | page | `/graph/architecture` | GraphExplorerPage | 72 | 474 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/canvas-toolbar` | detail |  | GraphCanvas | 8 | 17 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/cross-project` | page | `/graph/cross-project` | GraphExplorerPage | 72 | 474 | workspace | 0/18 |  |
| `graph/evidence` | detail |  | GraphExplorerView | 36 | 150 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/files` | page | `/graph/files` | GraphExplorerPage | 72 | 474 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/knowledge` | page | `/graph/knowledge` | GraphExplorerPage | 72 | 474 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/landing` | page | `/graph` | GraphExplorerPage | 72 | 474 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/mermaid` | detail |  | GraphExplorerView | 36 | 150 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/table` | page | `/graph/knowledge` | GraphExplorerPage | 72 | 474 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/toolbar` | detail |  | GraphExplorerView | 36 | 150 | workspace | 0/18 | user-guide/graph-explorer.mdx |

### impact

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `impact/page` | page | `/impact` | ImpactPage | 68 | 412 | workspace | 0/18 | user-guide/impact-analysis.mdx |
| `impact/report` | detail | `/impact?key=` | ImpactReportView | 22 | 83 | workspace | 18/18 | user-guide/impact-analysis.mdx |

### indexing

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `indexing/all-running` | detail | `/indexing` | IndexingPage | 34 | 147 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/diagnostics` | detail | `/indexing?project=eshop` | IndexingPage | 34 | 147 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/now` | detail |  | IndexingPage | 34 | 147 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/page` | page | `/indexing` | IndexingPage | 61 | 395 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run` | page | `/indexing/runs/…` | IndexRunPage | 56 | 385 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-filters` | detail | `/indexing` | IndexingPage | 34 | 147 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-log` | detail | `/indexing/runs/{…}` | IndexRunPage | 27 | 134 | admin | 18/18 | user-guide/indexing-jobs.mdx |
| `indexing/runs` | detail | `/indexing` | RunsTable | 23 | 68 | admin | 0/18 | user-guide/indexing-jobs.mdx |

### interface

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `interface/collapsed` | page | `/` | Home | 56 | 416 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/language` | detail | `/` | LanguageSwitch | 4 | 11 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/notifications` | detail | `/` | NotificationBell | 15 | 58 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/phone` | detail | `/` | Home | 28 | 308 | workspace | 18/18 | user-guide/interface.mdx |
| `interface/phone-menu` | detail | `/` | Home | 28 | 308 | workspace | 18/18 | user-guide/interface.mdx |
| `interface/search` | page | `/` | Home | 56 | 416 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/shell` | page | `/` | Home | 59 | 417 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/sidenav` | detail | `/` | AppShell | 9 | 68 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/switcher` | detail | `/` | Menu | 5 | 4 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/topbar` | detail | `/` | TopBar | 19 | 216 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/user-menu` | detail | `/` | UserMenu | 8 | 16 | workspace | 0/18 | user-guide/interface.mdx |

### logs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `logs/delete-dialog` | detail | `/admin/logs` | LogsPage | 30 | 140 | admin | 0/18 | administration/logs.mdx |
| `logs/email-dialog` | detail | `/admin/logs` | LogsPage | 30 | 140 | admin | 0/18 | administration/logs.mdx |
| `logs/entry` | detail | `/admin/logs` | LogsPage | 30 | 140 | admin | 0/18 | administration/logs.mdx |
| `logs/filters` | detail | `/admin/logs` | LogsPage | 30 | 140 | admin | 0/18 | administration/logs.mdx |
| `logs/page` | page | `/admin/logs` | LogsPage | 58 | 406 | admin | 0/18 | administration/logs.mdx |
| `logs/security` | page | `/admin/logs` | LogsPage | 58 | 406 | admin | 0/18 | administration/logs.mdx |

### mcp-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `mcp-analytics/breakdowns` | detail | `/monitoring/mcp?range=1h` | ChatUsageView, DevelopersPage, DiagnosticsPage, DisksPanel +16 | 89 | 1520 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/filters` | detail | `/monitoring/mcp?range=1h` | ApiAnalyticsPage, McpAnalyticsPage | 27 | 169 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/page` | page | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 59 | 433 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/sessions` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 26 | 160 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/tools` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/totals` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 18/18 | user-guide/mcp-analytics.mdx |

### model-performance

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `model-performance/page` | page | `/monitoring/models` | ModelPerformancePage | 50 | 338 | admin | 0/18 | user-guide/model-performance.mdx |

### monitoring-settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `monitoring-settings/maintenance` | detail | `/admin/monitoring` | MonitoringSettingsPage | 22 | 142 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/page` | page | `/admin/monitoring` | MonitoringSettingsPage | 51 | 391 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/retention` | detail | `/admin/monitoring` | MonitoringSettingsPage | 22 | 142 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/thresholds` | detail | `/admin/monitoring` | MonitoringSettingsPage | 22 | 142 | admin | 0/18 | administration/monitoring.mdx |

### my-notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-notifications/matrix` | detail | `/account/notifications` | Section | 7 | 16 | admin | 18/18 | user-guide/my-notifications.mdx |
| `my-notifications/page` | page | `/account/notifications` | MyNotificationsPage | 53 | 353 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-hours` | detail | `/account/notifications` | Section | 5 | 6 | admin | 18/18 | user-guide/my-notifications.mdx |
| `my-notifications/targets` | detail | `/account/notifications` | Section | 25 | 103 | admin | 18/18 | user-guide/my-notifications.mdx |

### my-usage

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-usage/mcp` | page | `/account/usage` | MyUsagePage | 61 | 424 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/page` | page | `/account/usage` | MyUsagePage | 61 | 424 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/range` | detail | `/account/usage` | MyUsagePage | 29 | 158 | admin | 18/18 | user-guide/my-usage.mdx |

### notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `notifications/channel-rules` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/delivery` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/email` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/email-layout` | detail |  |  | 2 | 4 | admin | 18/18 | administration/notifications.mdx |
| `notifications/log` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/page` | page | `/admin/notifications` | NotificationsPage | 62 | 454 | admin | 0/18 | administration/notifications.mdx |
| `notifications/telegram` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/types` | detail | `/admin/notifications` | NotificationTypeMatrix | 5 | 15 | admin | 18/18 | administration/notifications.mdx |
| `notifications/webhook-editor` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/webhooks` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |

### oauth-clients

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `oauth-clients/connection` | detail | `/admin/oauth-clients` | AiModelsPage, ApiKeysPage, AuthenticatorSetupView, ChatMemoryEditor +58 | 203 | 3517 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent` | detail | `/account/consent?client_id=vscode-mcp&redirect_uri=` | AuthLayout, MainLayout | 44 | 289 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent-dynamic` | detail | `/account/consent?client_id=` | AuthLayout, MainLayout | 44 | 289 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/form` | detail | `/admin/oauth-clients` | OAuthClientsPage | 21 | 66 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/list` | detail | `/admin/oauth-clients` | OAuthClientsPage | 21 | 66 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/page` | page | `/admin/oauth-clients` | OAuthClientsPage | 53 | 333 | admin | 0/18 | administration/oauth-clients.mdx |

### observability

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `observability/export` | detail | `/admin/observability` | ObservabilityPage | 23 | 158 | admin | 18/18 | administration/observability.mdx |
| `observability/log-store` | detail | `/admin/observability` | ObservabilityPage | 23 | 158 | admin | 18/18 | administration/observability.mdx |
| `observability/metrics` | detail | `/admin/observability` | ObservabilityPage | 23 | 158 | admin | 18/18 | administration/observability.mdx |
| `observability/page` | page | `/admin/observability` | ObservabilityPage | 51 | 399 | admin | 0/18 | administration/observability.mdx |
| `observability/status-failing` | detail | `/admin/observability` | ObservabilityPage | 23 | 158 | admin | 18/18 | administration/observability.mdx |

### operations

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `operations/health` | detail | `/operations` | OperationsDashboardPage | 23 | 145 | admin | 18/18 | user-guide/operations-dashboard.mdx |
| `operations/kpis` | detail | `/operations` | OperationsDashboardPage | 23 | 145 | admin | 18/18 | user-guide/operations-dashboard.mdx |
| `operations/page` | page | `/operations` | OperationsDashboardPage | 52 | 389 | admin | 0/18 | user-guide/operations-dashboard.mdx |

### overview

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `overview/health` | detail | `/` | Home | 28 | 308 | workspace | 18/18 | user-guide/overview.mdx |
| `overview/page` | page | `/` | Home | 56 | 416 | workspace | 0/18 | user-guide/overview.mdx |

### plugins

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugins/analyzers` | detail | `/admin/plugins` | PluginsPage | 30 | 209 | admin | 0/18 | administration/plugins.mdx |
| `plugins/install-unavailable` | detail | `/admin/plugins` | PluginsPage | 30 | 209 | admin | 0/18 | administration/plugins.mdx |
| `plugins/languages` | detail | `/admin/plugins` | PluginsPage | 30 | 209 | admin | 0/18 | administration/plugins.mdx |
| `plugins/loading` | detail | `/admin/plugins` | PluginsPage | 30 | 209 | admin | 0/18 | administration/plugins.mdx |
| `plugins/page` | page | `/admin/plugins` | PluginsPage | 57 | 459 | admin | 0/18 | administration/plugins.mdx |
| `plugins/publisher-dialog` | detail | `/admin/plugins` | PluginPublisherKeys | 19 | 67 | admin | 0/18 | administration/plugins.mdx |
| `plugins/publishers` | detail | `/admin/plugins` | PluginPublisherKeys | 19 | 67 | admin | 0/18 | administration/plugins.mdx |

### profile

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `profile/recovery-codes` | detail | `/account/profile` | ProfilePage | 35 | 285 | admin | 0/18 | user-guide/signing-in.mdx |
| `profile/security` | detail | `/account/profile` | SignInMethodsSection | 28 | 249 | admin | 0/18 | user-guide/signing-in.mdx |

### projects

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `projects/change-database` | detail | `/projects/gin` | ProjectDatabasePanel | 19 | 115 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/database` | detail | `/projects/gin` | ProjectDatabasePanel | 19 | 115 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/detail` | page | `/projects/fastapi` | ProjectDetailPage | 72 | 608 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/folder` | detail | `/projects/fastapi` | FolderEditor | 16 | 83 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/links` | detail | `/projects/fastapi` | ProjectDetailPage | 48 | 364 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/list` | page | `/projects` | ProjectListPage | 53 | 331 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/quality` | detail | `/projects/eshop/statistics?tab=quality` | ProjectStatisticsPage | 35 | 227 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/range-custom` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 116 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/savebar` | detail | `/projects/fastapi` | MonitoringSettingsPage, ObservabilityPage, ProjectDetailPage | 50 | 587 | workspace | 0/18 |  |
| `projects/savebar-dirty` | detail | `/projects/fastapi` | MonitoringSettingsPage, ObservabilityPage, ProjectDetailPage | 50 | 587 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/statistics` | page | `/projects/eshop/statistics` | ProjectStatisticsPage | 64 | 478 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/structure` | detail | `/projects/eshop` | ProjectStructurePanel | 10 | 32 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/usage` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 116 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/wizard-details` | page | `/projects/new` | ProjectCreatePage | 75 | 685 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-errors` | page | `/projects/new` | ProjectCreatePage | 75 | 685 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-filetypes` | detail | `/projects/new` | ProjectCreatePage | 29 | 244 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/wizard-folder` | detail | `/projects/new` | SourceFolderRow | 17 | 85 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/wizard-indexing` | page | `/projects/new` | ProjectCreatePage | 59 | 495 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-review` | page | `/projects/new` | ProjectCreatePage | 59 | 495 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-sources` | page | `/projects/new` | ProjectCreatePage | 59 | 495 | workspace | 0/18 | user-guide/projects.mdx |

### release-notes

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `release-notes/new-for-you` | page | `/release-notes` | ReleaseNotesPage | 47 | 335 | admin | 0/18 | user-guide/release-notes.mdx |
| `release-notes/page` | page | `/release-notes` | ReleaseNotesPage | 47 | 335 | workspace | 0/18 | user-guide/release-notes.mdx |

### reports

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `reports/page` | page | `/reports` | ReportsPage | 55 | 356 | admin | 0/18 | user-guide/reports.mdx |
| `reports/tiles` | detail | `/reports` | ChatUsageView, DatabaseConnectionUsage, DiagnosticsPage, GpuPanel +15 | 125 | 1517 | admin | 0/18 | user-guide/reports.mdx |

### search

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search/document` | page | `/documents` | DocumentPage | 47 | 323 | workspace | 0/18 | user-guide/search.mdx |
| `search/empty` | page | `/search` | SearchPage | 59 | 382 | workspace | 0/18 | user-guide/search.mdx |
| `search/filters` | detail |  | SearchPage | 30 | 117 | workspace | 18/18 | user-guide/search.mdx |
| `search/page` | page | `/search` | SearchPage | 59 | 382 | workspace | 0/18 | user-guide/search.mdx |
| `search/result` | detail |  | SearchResultCard | 4 | 4 | workspace | 18/18 | user-guide/search.mdx |

### search-quality

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search-quality/kpis` | detail | `/monitoring/search` | SearchQualityPage | 29 | 154 | admin | 18/18 | user-guide/search-quality.mdx |
| `search-quality/page` | page | `/monitoring/search` | SearchQualityPage | 74 | 607 | admin | 0/18 | user-guide/search-quality.mdx |
| `search-quality/reference` | detail | `/monitoring/search` | SearchQualityPage | 29 | 154 | admin | 18/18 | user-guide/search-quality.mdx |

### settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `settings/file-types` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 18/18 | administration/settings.mdx |
| `settings/graph` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 18/18 | administration/settings.mdx |
| `settings/indexing` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 18/18 | administration/settings.mdx |
| `settings/page` | page | `/admin/settings` | SettingsPage | 50 | 316 | admin | 0/18 | administration/settings.mdx |
| `settings/privacy` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 18/18 | administration/settings.mdx |
| `settings/search` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 18/18 | administration/settings.mdx |
| `settings/validation` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 18/18 | administration/settings.mdx |
| `settings/validation-summary` | detail | `/admin/settings` | ErrorSummary | 5 | 6 | admin | 18/18 | administration/settings.mdx |

### setup

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `setup/administrator` | detail | `/account/setup` | Setup | 23 | 200 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-create` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-token` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/central-administrator` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/central-database` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-createdb` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 93 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-pgvector` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 93 | setup | 18/18 | troubleshooting/pgvector-not-available.mdx |
| `setup/database-sqlite` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/email` | page | `/account/setup/email` | SetupEmail | 28 | 199 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/page` | page | `/account/setup` | Setup | 27 | 175 | setup | 0/18 | getting-started/first-run-setup.mdx, getting-started/quick-start.mdx |
| `setup/postgres-form` | detail | `/account/setup?database=postgresql` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-invalid-name` | detail | `/account/setup?database=postgresql` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-refused` | detail | `/account/setup?database=postgresql` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/recovery-codes` | page | `/account/recovery-codes?setup=1` | RecoveryCodes | 29 | 196 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/token` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |

### sign-in

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in/forgot-password` | detail |  | AuthLayout, MainLayout | 58 | 449 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/page` | page | `/account/login` | Login | 28 | 190 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/recover` | detail |  | AuthLayout, MainLayout | 60 | 490 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/recovery-codes` | page | `/account/recovery-codes` | RecoveryCodes | 29 | 196 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor` | detail |  | AuthLayout, MainLayout | 57 | 462 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor-setup` | page | `/account/two-factor/setup` | TwoFactorSetup | 30 | 209 | admin | 0/18 | user-guide/signing-in.mdx |

### sign-in-methods

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in-methods/page` | page | `/admin/sign-in` | SignInPolicyPage | 51 | 347 | admin | 0/18 | administration/sign-in-methods.mdx |
| `sign-in-methods/sms` | detail | `/admin/sign-in` | SignInPolicyPage | 19 | 76 | admin | 18/18 | administration/sign-in-methods.mdx |

### sso

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sso/login` | page | `/account/login` | Login | 28 | 190 | admin | 0/18 | administration/single-sign-on.mdx |

### support

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `support/page` | page | `/support` | SupportPage | 46 | 308 | workspace | 0/18 | user-guide/support.mdx |

### system-monitor

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `system-monitor/cpu` | detail | `/monitoring/system` | CpuPanel | 9 | 71 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/disks` | detail | `/monitoring/system` | DisksPanel | 18 | 88 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu` | detail | `/monitoring/system` | GpuPanel | 10 | 52 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/memory` | detail | `/monitoring/system` | MemoryPanel | 10 | 56 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/network` | detail | `/monitoring/system` | NetworkPanel | 17 | 60 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/page` | page | `/monitoring/system` | SystemMonitorPage | 70 | 544 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/process` | detail | `/monitoring/system` | ProcessPanel | 7 | 53 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/sensors` | detail | `/monitoring/system` | SensorsPanel | 16 | 54 | admin | 18/18 | user-guide/system-monitor.mdx |

### troubleshooting

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `troubleshooting/checks-auth-failed` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 93 | troubleshooting | 18/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-ready` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 93 | troubleshooting | 18/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-refused` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 93 | troubleshooting | 18/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/gpu-off` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | troubleshooting | 18/18 | troubleshooting/gpu-not-used.mdx |
| `troubleshooting/sign-in-locked` | detail | `/account/login?error=locked` | AuthLayout, MainLayout | 59 | 462 | troubleshooting | 0/18 | troubleshooting/sign-in-problems.mdx |

### updates

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `updates/page` | page | `/admin/updates` | UpdatesPage | 51 | 382 | admin | 0/18 | administration/updates.mdx |
| `updates/security-release` | page | `/admin/updates` | UpdatesPage | 51 | 382 | admin | 0/18 | administration/updates.mdx |
| `updates/settings` | detail | `/admin/updates` | UpdatesPage | 22 | 117 | admin | 0/18 | administration/updates.mdx |

### usage-statistics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `usage-statistics/feature-usage` | detail | `/admin/usage-statistics` | UsageStatisticsPage | 18 | 83 | admin | 18/18 | administration/usage-statistics.mdx |
| `usage-statistics/page` | page | `/admin/usage-statistics` | UsageStatisticsPage | 50 | 353 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/settings` | detail | `/admin/usage-statistics` | UsageStatisticsExplanation | 14 | 72 | admin | 18/18 | administration/usage-statistics.mdx |
| `usage-statistics/status` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 14 | 72 | admin | 18/18 | administration/usage-statistics.mdx |

### users

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `users/accounts` | detail | `/admin/users` | Section | 5 | 6 | admin | 18/18 | administration/users-and-access.mdx |
| `users/edit-user` | detail | `/admin/users` | UsersPage | 31 | 136 | admin | 0/18 | administration/users-and-access.mdx |
| `users/new-user` | detail | `/admin/users` | UsersPage | 31 | 136 | admin | 0/18 | administration/users-and-access.mdx |
| `users/page` | page | `/admin/users` | UsersPage | 56 | 386 | admin | 0/18 | administration/users-and-access.mdx |
| `users/permissions` | detail | `/admin/users` | UsersPage | 31 | 136 | admin | 0/18 | administration/users-and-access.mdx |
| `users/sign-in-methods` | detail | `/admin/users` | Section | 31 | 136 | admin | 0/18 | administration/users-and-access.mdx |

## Screenshots by component

Components that a screenshot shows as its subject (primary), with the screenshots.

| Component | Screenshots |
|---|---|
| AiModelEventsPage | `ai-models/events`, `audit/failures` |
| AiModelsPage | `ai-models/status`, `audit/failures`, `oauth-clients/connection` |
| ApiAnalyticsPage | `api-analytics/filters`, `api-analytics/page`, `audit/failures`, `mcp-analytics/filters` |
| ApiKeysPage | `api-access/create`, `api-access/list`, `api-access/page`, `api-access/secret`, `audit/failures`, `oauth-clients/connection` |
| AppShell | `interface/sidenav` |
| AuditPage | `audit/failures`, `audit/page` |
| AuthLayout | `oauth-clients/consent`, `oauth-clients/consent-dynamic`, `sign-in/forgot-password`, `sign-in/recover`, `sign-in/two-factor`, `troubleshooting/sign-in-locked` |
| AuthenticatorSetupView | `oauth-clients/connection` |
| ChatAnalyticsPage | `audit/failures`, `chat-analytics/by-user`, `chat-analytics/page` |
| ChatAnswer | `chat/answer`, `chat/queued`, `chat/warmup` |
| ChatConsentCard | `chat/consent` |
| ChatMemoryEditor | `oauth-clients/connection` |
| ChatModelPicker | `chat/picker`, `chat/picker-busy` |
| ChatPage | `audit/failures`, `chat/background`, `chat/composer`, `chat/header`, `chat/memory`, `chat/model-issue`, `chat/options`, `chat/page`, `chat/scope`, `chat/sidebar`, `chat/sources`, `chat/stop`, `chat/think-hint`, `chat/unseen`, `chat/warmup`, `chat/welcome`, `oauth-clients/connection` |
| ChatUsageView | `chat-analytics/by-model`, `chat-analytics/totals`, `deployment/central-system`, `mcp-analytics/breakdowns`, `oauth-clients/connection`, `reports/tiles` |
| ConnectorChecks | `database-connections/checks`, `oauth-clients/connection`, `setup/checks-no-createdb`, `setup/checks-no-pgvector`, `troubleshooting/checks-auth-failed`, `troubleshooting/checks-ready`, `troubleshooting/checks-refused` |
| CpuPanel | `system-monitor/cpu` |
| DatabaseConnectionUsage | `database-connections/usage`, `oauth-clients/connection`, `reports/tiles` |
| DatabaseConnectionsPage | `audit/failures`, `database-connections/form`, `database-connections/page`, `database-connections/project-databases`, `oauth-clients/connection` |
| DatabasePage | `audit/failures`, `database/page`, `database/postgres-selected` |
| DevelopersPage | `audit/failures`, `deployment/central-system`, `developers/http-api`, `developers/local`, `developers/page`, `developers/remote`, `mcp-analytics/breakdowns`, `oauth-clients/connection` |
| DiagnosticsPage | `audit/failures`, `deployment/central-policy`, `deployment/central-system`, `diagnostics/page`, `mcp-analytics/breakdowns`, `reports/tiles` |
| DisksPanel | `deployment/central-system`, `mcp-analytics/breakdowns`, `system-monitor/disks` |
| DocumentPage | `audit/failures`, `oauth-clients/connection`, `search/document` |
| EmbeddingLiveSection | `oauth-clients/connection` |
| EntityPage | `audit/failures`, `explorer/entity`, `oauth-clients/connection` |
| ErrorSummary | `settings/validation-summary` |
| ExplorePage | `audit/failures`, `explorer/page`, `oauth-clients/connection` |
| ExplorerTable | `oauth-clients/connection` |
| FolderEditor | `oauth-clients/connection`, `projects/folder` |
| ForgotPassword | `oauth-clients/connection` |
| GpuAccelerationStatus | `ai-models/gpu-panel`, `troubleshooting/gpu-off` |
| GpuPanel | `reports/tiles`, `system-monitor/gpu` |
| GraphCanvas | `graph/canvas-toolbar` |
| GraphExplorerPage | `audit/failures`, `graph/architecture`, `graph/cross-project`, `graph/files`, `graph/knowledge`, `graph/landing`, `graph/table` |
| GraphExplorerView | `graph/evidence`, `graph/mermaid`, `graph/toolbar` |
| GraphWorkbench | `oauth-clients/connection` |
| HfEmbeddingSection | `embeddings/hf-check-incompatible`, `embeddings/hf-check-ok`, `embeddings/hf-installed`, `embeddings/hf-search`, `oauth-clients/connection` |
| HierarchyPage | `audit/failures`, `explorer/hierarchy` |
| Home | `interface/collapsed`, `interface/phone`, `interface/phone-menu`, `interface/search`, `interface/shell`, `oauth-clients/connection`, `overview/health`, `overview/page`, `reports/tiles` |
| ImpactPage | `audit/failures`, `impact/page` |
| ImpactReportView | `impact/report` |
| IndexRunPage | `audit/failures`, `deployment/central-system`, `indexing/run`, `indexing/run-log`, `mcp-analytics/breakdowns`, `reports/tiles` |
| IndexingPage | `audit/failures`, `indexing/all-running`, `indexing/diagnostics`, `indexing/now`, `indexing/page`, `indexing/run-filters` |
| LanguageSwitch | `interface/language` |
| LicensePage | `audit/failures`, `oauth-clients/connection` |
| Login | `oauth-clients/connection`, `sign-in/page`, `sso/login` |
| LogsPage | `audit/failures`, `logs/delete-dialog`, `logs/email-dialog`, `logs/entry`, `logs/filters`, `logs/page`, `logs/security`, `oauth-clients/connection` |
| MainLayout | `oauth-clients/consent`, `oauth-clients/consent-dynamic`, `sign-in/forgot-password`, `sign-in/recover`, `sign-in/two-factor`, `troubleshooting/sign-in-locked` |
| McpAnalyticsPage | `api-analytics/filters`, `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `mcp-analytics/filters`, `mcp-analytics/page`, `mcp-analytics/sessions`, `reports/tiles` |
| McpCredentialsPanel | `developers/credentials` |
| MemoryPanel | `system-monitor/memory` |
| Menu | `interface/switcher` |
| ModelPerformancePage | `audit/failures`, `model-performance/page`, `reports/tiles` |
| ModelRuntimePanel | `ai-models/card-generating`, `ai-models/card-idle`, `ai-models/card-loading`, `ai-models/card-pinned`, `ai-models/totals` |
| ModelsPage | `audit/failures`, `embeddings/catalog-compatibility`, `embeddings/downloading`, `embeddings/hardware`, `embeddings/license`, `embeddings/live-usage`, `embeddings/model-card`, `embeddings/page`, `embeddings/profile-editor`, `embeddings/profiles`, `embeddings/use-model`, `oauth-clients/connection` |
| MonitoringSettingsPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `monitoring-settings/maintenance`, `monitoring-settings/page`, `monitoring-settings/retention`, `monitoring-settings/thresholds`, `oauth-clients/connection`, `projects/savebar`, `projects/savebar-dirty` |
| MyNotificationsPage | `audit/failures`, `my-notifications/page` |
| MyUsagePage | `audit/failures`, `my-usage/mcp`, `my-usage/page`, `my-usage/range`, `oauth-clients/connection`, `reports/tiles` |
| NetworkPanel | `system-monitor/network` |
| NotificationBell | `interface/notifications`, `oauth-clients/connection` |
| NotificationTypeMatrix | `notifications/types` |
| NotificationsPage | `audit/failures`, `notifications/channel-rules`, `notifications/delivery`, `notifications/email`, `notifications/log`, `notifications/page`, `notifications/telegram`, `notifications/webhook-editor`, `notifications/webhooks` |
| OAuthClientsPage | `audit/failures`, `oauth-clients/connection`, `oauth-clients/form`, `oauth-clients/list`, `oauth-clients/page` |
| ObservabilityPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `oauth-clients/connection`, `observability/export`, `observability/log-store`, `observability/metrics`, `observability/page`, `observability/status-failing`, `projects/savebar`, `projects/savebar-dirty` |
| OperationsDashboardPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `operations/health`, `operations/kpis`, `operations/page`, `reports/tiles` |
| PgvectorSetupGuide | `oauth-clients/connection` |
| PluginInstallSection | `oauth-clients/connection` |
| PluginPackageUpload | `oauth-clients/connection` |
| PluginPublisherKeys | `oauth-clients/connection`, `plugins/publisher-dialog`, `plugins/publishers` |
| PluginsPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `oauth-clients/connection`, `plugins/analyzers`, `plugins/install-unavailable`, `plugins/languages`, `plugins/loading`, `plugins/page` |
| ProcessPanel | `deployment/central-system`, `mcp-analytics/breakdowns`, `system-monitor/process` |
| ProfilePage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `oauth-clients/connection`, `profile/recovery-codes` |
| ProjectCreatePage | `audit/failures`, `oauth-clients/connection`, `projects/wizard-details`, `projects/wizard-errors`, `projects/wizard-filetypes`, `projects/wizard-indexing`, `projects/wizard-review`, `projects/wizard-sources`, `reports/tiles` |
| ProjectDatabasePanel | `oauth-clients/connection`, `projects/change-database`, `projects/database` |
| ProjectDetailPage | `audit/failures`, `projects/detail`, `projects/links`, `projects/savebar`, `projects/savebar-dirty`, `reports/tiles` |
| ProjectEmbeddingsPanel | `embeddings/change-model`, `embeddings/projects`, `oauth-clients/connection` |
| ProjectListPage | `audit/failures`, `projects/list` |
| ProjectStatisticsPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `oauth-clients/connection`, `projects/quality`, `projects/statistics`, `reports/tiles` |
| ProjectStructurePanel | `projects/structure` |
| ProjectUsagePanel | `oauth-clients/connection`, `projects/range-custom`, `projects/usage` |
| Recover | `oauth-clients/connection` |
| RecoveryCodes | `oauth-clients/connection`, `setup/recovery-codes`, `sign-in/recovery-codes` |
| ReleaseNotesPage | `audit/failures`, `oauth-clients/connection`, `release-notes/new-for-you`, `release-notes/page` |
| ReportsPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `reports/page`, `reports/tiles` |
| RequestAnalyticsView | `api-analytics/charts`, `api-analytics/groups`, `api-analytics/totals`, `deployment/central-system`, `mcp-analytics/breakdowns`, `mcp-analytics/tools`, `mcp-analytics/totals`, `oauth-clients/connection`, `reports/tiles` |
| ResetPassword | `oauth-clients/connection` |
| RunsTable | `indexing/runs`, `oauth-clients/connection` |
| RuntimeSettingsFields | `ai-models/model-editor` |
| SearchPage | `audit/failures`, `oauth-clients/connection`, `search/empty`, `search/filters`, `search/page` |
| SearchQualityPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `oauth-clients/connection`, `reports/tiles`, `search-quality/kpis`, `search-quality/page`, `search-quality/reference` |
| SearchResultCard | `search/result` |
| Section | `my-notifications/matrix`, `my-notifications/quiet-hours`, `my-notifications/targets`, `users/accounts`, `users/sign-in-methods` |
| SensorsPanel | `system-monitor/sensors` |
| SettingsPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `oauth-clients/connection`, `settings/file-types`, `settings/graph`, `settings/indexing`, `settings/page`, `settings/privacy`, `settings/search`, `settings/validation` |
| Setup | `oauth-clients/connection`, `setup/administrator`, `setup/administrator-create`, `setup/administrator-token`, `setup/central-administrator`, `setup/central-database`, `setup/database-sqlite`, `setup/page`, `setup/postgres-form`, `setup/postgres-invalid-name`, `setup/postgres-refused`, `setup/token` |
| SetupEmail | `oauth-clients/connection`, `setup/email` |
| SetupUsagePreview | `oauth-clients/connection` |
| SideNav | `deployment/central-brand` |
| SignInLink | `oauth-clients/connection` |
| SignInLinkConfirm | `oauth-clients/connection` |
| SignInMethodsSection | `oauth-clients/connection`, `profile/security` |
| SignInPolicyPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `sign-in-methods/page`, `sign-in-methods/sms` |
| SourceFolderRow | `projects/wizard-folder` |
| SourcePolicyPanel | `deployment/central-system`, `mcp-analytics/breakdowns`, `oauth-clients/connection` |
| SupportPage | `audit/failures`, `oauth-clients/connection`, `support/page` |
| SystemMonitorPage | `api-analytics/custom-range`, `audit/failures`, `reports/tiles`, `system-monitor/page` |
| TablePage | `audit/failures`, `explorer/table`, `oauth-clients/connection`, `reports/tiles` |
| TopBar | `interface/topbar` |
| TwoFactor | `oauth-clients/connection` |
| TwoFactorSetup | `oauth-clients/connection`, `sign-in/two-factor-setup` |
| UiKitGallery | `oauth-clients/connection`, `reports/tiles` |
| UiKitPage | `audit/failures` |
| UpdatesPage | `audit/failures`, `deployment/central-system`, `mcp-analytics/breakdowns`, `updates/page`, `updates/security-release`, `updates/settings` |
| UsageStatisticsExplanation | `oauth-clients/connection`, `usage-statistics/settings` |
| UsageStatisticsPage | `audit/failures`, `usage-statistics/feature-usage`, `usage-statistics/page` |
| UsageStatisticsPanel | `usage-statistics/status` |
| UserMenu | `interface/user-menu` |
| UsersPage | `audit/failures`, `users/edit-user`, `users/new-user`, `users/page`, `users/permissions` |

## Shared components

Components rendered in many screenshots: a change to one of them propagates to all of these (the number of screenshots).

| Component | Screenshots |
|---|---|
| App | 263 |
| Routes | 263 |
| Icon | 261 |
| Button | 246 |
| FrameSweep | 246 |
| Badge | 225 |
| Callout | 222 |
| Section | 193 |
| LogoProgress | 187 |
| Orbit | 186 |
| StatusChip | 186 |
| ErrorState | 183 |
| Checkbox | 165 |
| EmptyState | 151 |
| Card | 150 |
| TextField | 150 |
| PageHeader | 148 |
| Skeleton | 146 |
| IndexScan | 137 |
| Pagination | 137 |
| CopyButton | 136 |
| DataTable | 134 |
| Select | 134 |
| SelectOption | 134 |
| SortHeader | 134 |
| Dialog | 127 |
| Menu | 120 |
| MenuItem | 120 |
| CodeBlock | 108 |
| BrandMark | 101 |
| Kbd | 96 |
| Drawer | 94 |
| LanguageSwitch | 87 |
| NumberField | 86 |
| TabBar | 86 |
| TabPanel | 86 |
| Tabs | 86 |
| Avatar | 85 |
| BrandWordmark | 82 |
| MadeInSwitzerland | 82 |
| Highlight | 76 |
| NotificationBell | 75 |
| SideNav | 75 |
| UserMenu | 75 |
| AppShell | 74 |
| Breadcrumbs | 74 |
| GlobalSearch | 74 |
| HelpLink | 74 |
| InstanceCard | 74 |
| SystemIndicator | 74 |
| ThemeToggle | 74 |
| TopBar | 74 |
| ConfirmHost | 73 |
| MainLayout | 73 |
| ProjectSwitcher | 73 |
| ToastHost | 73 |
| WhatsNewNotice | 73 |
| ErrorSummary | 70 |
| SegmentedControl | 65 |
| StatTile | 57 |
| Breathe | 45 |
| RowAction | 45 |
| RowActions | 45 |
| LineChart | 41 |
| Truncated | 39 |
| PgvectorSetupGuide | 38 |
| SearchField | 38 |
| FilterChip | 37 |
| ConnectorChecks | 36 |
| RadioCards | 36 |
| RunStatusChip | 36 |
| ProgressBar | 34 |
| Tooltip | 32 |
| StorageBadge | 31 |
| UsageStatisticsExplanation | 31 |
| BarList | 29 |
| Assemble | 28 |
| Setup | 27 |
| UsageStatisticsSetupOption | 27 |
| ThinkingShimmer | 26 |
| TypingIndicator | 26 |
| BarChart | 25 |
| EmbeddingModelPicker | 25 |
| TimeRangePicker | 25 |
| ModelWarmupMeter | 24 |
| ModelLoadProgressBar | 23 |
| ModelStateChip | 23 |
| RequestAnalyticsView | 22 |
| SourceRef | 22 |
| AssistantMark | 21 |
| AuraBorder | 20 |
| CertaintyBadge | 20 |
| IndexProgressView | 20 |
| SourcesFlyIn | 20 |
| SparkMorph | 20 |
| StreamCaret | 20 |
| ChatAnswer | 19 |
| ChatModelPicker | 19 |
| ModelCapabilityIcons | 19 |
| ChatConsentCard | 18 |
| ChatQueueHint | 18 |
| Consent | 18 |
| LiveDeviceMark | 18 |
| TokenBudgetMeter | 18 |
| ChatConversationState | 17 |
| ChatMemoryEditor | 17 |
| ChatModelChip | 17 |
| ChatModelIssue | 17 |
| ChatOptionRow | 17 |
| ChatPage | 17 |
| ChatSources | 17 |
| ChatThinkHint | 17 |
| ChatThinkToggle | 17 |
| Disclosure | 17 |
| InfoHint | 17 |
| LiveIndexingOverall | 17 |
| LocationLink | 17 |
| ResolutionBadge | 17 |
| EmbeddingSpeedBlock | 16 |
| EmbeddingSpeedEstimate | 16 |
| HfEmbeddingChecks | 16 |
| HfEmbeddingHitCard | 16 |
| HfEmbeddingSection | 16 |
| ModelHardwareCompatibility | 16 |
| ActivityList | 15 |
| Constellation | 15 |
| FolderEditor | 15 |
| PathInput | 15 |
| RunsTable | 15 |
| AuthLayout | 14 |
| BrandLogo | 14 |
| EvidencePanel | 14 |
| ProjectEmbeddingsPanel | 14 |
| SourcePolicyPanel | 14 |
| StaticThemeToggle | 14 |
| AmbiguousCandidates | 12 |
| ChatUsageView | 12 |
| DirectMlRedistributablePanel | 12 |
| EmbeddingDeviceSelect | 12 |
| EmbeddingHardwarePanel | 12 |
| EmbeddingLiveSection | 12 |
| EmbeddingLiveStatus | 12 |
| EmbeddingLiveUsage | 12 |
| EmbeddingPlacement | 12 |
| EmbeddingProfileSpeeds | 12 |
| ModelsPage | 12 |
| ExplorerTable | 11 |
| GraphCanvas | 11 |
| ObservabilityPage | 11 |
| PluginPublisherKeys | 11 |
| ProjectDatabasePanel | 11 |
| SettingsPage | 11 |
| TestOutcome | 11 |
| ExplorerEvidencePanel | 10 |
| GraphExplorerView | 10 |
| MeterRow | 10 |
| MonitoringSettingsPage | 10 |
| NotificationTypeMatrix | 10 |
| SourceFolderRow | 10 |
| Sparkline | 10 |

## Not valid

| Screenshot | Variants | Status | Reason |
|---|---|---|---|
| `ai-models/events` | all | outdated | changed: code, style, text |
| `ai-models/model-editor` | all | outdated | changed: code |
| `ai-models/status` | all | outdated | changed: code, style, text |
| `api-access/create` | all | outdated | changed: code, style |
| `api-access/list` | all | outdated | changed: code, style |
| `api-access/page` | all | outdated | changed: code, style, text |
| `api-access/secret` | all | outdated | changed: code, style |
| `api-analytics/page` | all | outdated | changed: code, style, text |
| `audit/failures` | all | outdated | changed: code, style, text |
| `audit/page` | all | outdated | changed: code, style, text |
| `chat-analytics/page` | all | outdated | changed: code, style, text |
| `chat/background` | all | outdated | changed: code |
| `chat/composer` | all | outdated | changed: code |
| `chat/header` | all | outdated | changed: code |
| `chat/memory` | all | outdated | changed: code |
| `chat/model-issue` | all | outdated | changed: code |
| `chat/options` | all | outdated | changed: code |
| `chat/page` | all | outdated | changed: code, style, text |
| `chat/picker` | all | outdated | changed: code |
| `chat/picker-busy` | all | outdated | changed: code |
| `chat/scope` | all | outdated | changed: code |
| `chat/sidebar` | all | outdated | changed: code |
| `chat/sources` | all | outdated | changed: code |
| `chat/stop` | all | outdated | changed: code |
| `chat/think-hint` | all | outdated | changed: code |
| `chat/unseen` | all | outdated | changed: code |
| `chat/warmup` | all | outdated | changed: code |
| `chat/welcome` | all | outdated | changed: code, style, text |
| `database-connections/page` | all | outdated | changed: code, style, text |
| `database/page` | all | outdated | changed: code, style, text |
| `deployment/central-system` | all | outdated | changed: code, style |
| `developers/page` | all | outdated | changed: code, style, text |
| `diagnostics/page` | all | outdated | changed: code, style, text |
| `embeddings/catalog-compatibility` | all | outdated | changed: code, style |
| `embeddings/change-model` | all | outdated | changed: code, style |
| `embeddings/downloading` | all | outdated | changed: code, style |
| `embeddings/hardware` | all | outdated | changed: code, style, text |
| `embeddings/hf-check-incompatible` | all | outdated | changed: code |
| `embeddings/hf-check-ok` | all | outdated | changed: code |
| `embeddings/hf-installed` | all | outdated | changed: code |
| `embeddings/hf-search` | all | outdated | changed: code |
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
| `graph/cross-project` | all | outdated | changed: code, style, text |
| `graph/evidence` | all | outdated | changed: code |
| `graph/files` | all | outdated | changed: code, style, text |
| `graph/knowledge` | all | outdated | changed: code, style, text |
| `graph/landing` | all | outdated | changed: code, style, text |
| `graph/mermaid` | all | outdated | changed: code |
| `graph/table` | all | outdated | changed: code, style, text |
| `graph/toolbar` | all | outdated | changed: code |
| `impact/page` | all | outdated | changed: code, style, text |
| `indexing/all-running` | all | outdated | changed: code, style |
| `indexing/diagnostics` | all | outdated | changed: code, style |
| `indexing/now` | all | outdated | changed: code, style |
| `indexing/page` | all | outdated | changed: code, style, text |
| `indexing/run` | all | outdated | changed: code, style, text |
| `indexing/run-filters` | all | outdated | changed: code, style |
| `indexing/runs` | all | outdated | changed: code, style |
| `interface/collapsed` | all | outdated | changed: code, style, text |
| `interface/language` | all | outdated | changed: code |
| `interface/notifications` | all | outdated | changed: code |
| `interface/search` | all | outdated | changed: code, style, text |
| `interface/shell` | all | outdated | changed: code, style, text |
| `interface/sidenav` | all | outdated | changed: code, style, text |
| `interface/switcher` | all | outdated | changed: code, style |
| `interface/topbar` | all | outdated | changed: code, style, text |
| `interface/user-menu` | all | outdated | changed: code, style, text |
| `logs/delete-dialog` | all | outdated | changed: code, style |
| `logs/email-dialog` | all | outdated | changed: code, style |
| `logs/entry` | all | outdated | changed: code, style |
| `logs/filters` | all | outdated | changed: code, style |
| `logs/page` | all | outdated | changed: code, style, text |
| `logs/security` | all | outdated | changed: code, style, text |
| `mcp-analytics/breakdowns` | all | outdated | changed: code, style |
| `mcp-analytics/page` | all | outdated | changed: code, style, text |
| `model-performance/page` | all | outdated | changed: code, style, text |
| `monitoring-settings/maintenance` | all | outdated | changed: code, style |
| `monitoring-settings/page` | all | outdated | changed: code, style, text |
| `monitoring-settings/retention` | all | outdated | changed: code, style |
| `monitoring-settings/thresholds` | all | outdated | changed: code, style |
| `my-notifications/page` | all | outdated | changed: code, style, text |
| `my-usage/mcp` | all | outdated | changed: code, style, text |
| `my-usage/page` | all | outdated | changed: code, style, text |
| `notifications/channel-rules` | all | outdated | changed: code, style |
| `notifications/delivery` | all | outdated | changed: code, style |
| `notifications/email` | all | outdated | changed: code, style |
| `notifications/log` | all | outdated | changed: code, style |
| `notifications/page` | all | outdated | changed: code, style, text |
| `notifications/telegram` | all | outdated | changed: code, style |
| `notifications/webhook-editor` | all | outdated | changed: code, style |
| `notifications/webhooks` | all | outdated | changed: code, style |
| `oauth-clients/connection` | all | outdated | changed: code, style, text |
| `oauth-clients/consent` | all | outdated | changed: code, style, text |
| `oauth-clients/consent-dynamic` | all | outdated | changed: code, style, text |
| `oauth-clients/page` | all | outdated | changed: code, style, text |
| `observability/page` | all | outdated | changed: code, style, text |
| `operations/page` | all | outdated | changed: code, style, text |
| `overview/page` | all | outdated | changed: code, style, text |
| `plugins/analyzers` | all | outdated | changed: code |
| `plugins/install-unavailable` | all | outdated | changed: code |
| `plugins/languages` | all | outdated | changed: code |
| `plugins/loading` | all | outdated | changed: code |
| `plugins/page` | all | outdated | changed: code, style, text |
| `plugins/publisher-dialog` | all | outdated | changed: code |
| `plugins/publishers` | all | outdated | changed: code |
| `profile/recovery-codes` | all | outdated | changed: code |
| `profile/security` | all | outdated | changed: code |
| `projects/change-database` | all | outdated | changed: code |
| `projects/database` | all | outdated | changed: code |
| `projects/detail` | all | outdated | changed: code, style, text |
| `projects/links` | all | outdated | changed: code, style |
| `projects/list` | all | outdated | changed: code, style, text |
| `projects/savebar` | all | outdated | changed: code, style |
| `projects/savebar-dirty` | all | outdated | changed: code, style |
| `projects/statistics` | all | outdated | changed: code, style, text |
| `projects/wizard-details` | all | outdated | changed: code, style, text |
| `projects/wizard-errors` | all | outdated | changed: code, style, text |
| `projects/wizard-indexing` | all | outdated | changed: code, style, text |
| `projects/wizard-review` | all | outdated | changed: code, style, text |
| `projects/wizard-sources` | all | outdated | changed: code, style, text |
| `release-notes/new-for-you` | all | outdated | changed: code, style, text |
| `release-notes/page` | all | outdated | changed: code, style, text |
| `reports/page` | all | outdated | changed: code, style, text |
| `reports/tiles` | all | outdated | changed: code, style |
| `search-quality/page` | all | outdated | changed: code, style, text |
| `search/document` | all | outdated | changed: code, style, text |
| `search/empty` | all | outdated | changed: code, style, text |
| `search/page` | all | outdated | changed: code, style, text |
| `settings/page` | all | outdated | changed: code, style, text |
| `setup/administrator` | all | outdated | changed: code |
| `setup/administrator-create` | all | outdated | changed: code |
| `setup/administrator-token` | all | outdated | changed: code |
| `setup/central-administrator` | all | outdated | changed: code |
| `setup/central-database` | all | outdated | changed: code |
| `setup/database-sqlite` | all | outdated | changed: code |
| `setup/email` | all | outdated | changed: code |
| `setup/page` | all | outdated | changed: code |
| `setup/postgres-form` | all | outdated | changed: code |
| `setup/postgres-invalid-name` | all | outdated | changed: code |
| `setup/postgres-refused` | all | outdated | changed: code |
| `setup/recovery-codes` | all | outdated | changed: code |
| `setup/token` | all | outdated | changed: code |
| `sign-in-methods/page` | all | outdated | changed: code, style, text |
| `sign-in/forgot-password` | all | outdated | changed: code, style, text |
| `sign-in/page` | all | outdated | changed: code |
| `sign-in/recover` | all | outdated | changed: code, style, text |
| `sign-in/recovery-codes` | all | outdated | changed: code |
| `sign-in/two-factor` | all | outdated | changed: code, style, text |
| `sign-in/two-factor-setup` | all | outdated | changed: code |
| `sso/login` | all | outdated | changed: code |
| `support/page` | all | outdated | changed: code, style, text |
| `system-monitor/page` | all | outdated | changed: code, style, text |
| `troubleshooting/sign-in-locked` | all | outdated | changed: code, style, text |
| `updates/page` | all | outdated | changed: code, style, text |
| `updates/security-release` | all | outdated | changed: code, style, text |
| `updates/settings` | all | outdated | changed: code |
| `usage-statistics/page` | all | outdated | changed: code, style, text |
| `users/edit-user` | all | outdated | changed: code, style |
| `users/new-user` | all | outdated | changed: code, style |
| `users/page` | all | outdated | changed: code, style, text |
| `users/permissions` | all | outdated | changed: code, style |
| `users/sign-in-methods` | all | outdated | changed: code, style |
