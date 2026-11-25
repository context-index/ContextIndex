# Screenshot index

<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

263 screenshots, 4734 variants (9 languages: en, de, ar (RTL), tr, fr, es, it, pt, el; themes: light, dark). Images: branch `docs-screenshots`, `img/docs/{name}.{lang}.{theme}.webp`; metadata: `website/src/data/screenshots.json`. Sources scanned at `fa567c16`.

| Status | Variants |
|---|---|
| valid | 0 |
| outdated | 4734 |
| missing | 0 |
| failed | 0 |

How to read this: every screenshot has a stable id `<area>/<name>` (the site's `<Screenshot name>` and the image file stem). *Primary* are the components the capture target resolves to; *in picture* counts every component rendered in it, shared ones included. A change to any of them, to the style rules and design tokens they use, or to their strings in a language, marks exactly the affected variants outdated (`media status`, `media affected`). Details per screenshot: `media deps <id>`.

## Screenshots by area

### ai-models

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `ai-models/card-generating` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 220 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-idle` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 220 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-loading` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 199 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-pinned` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 220 | models | 0/18 | developer-guide/documentation.md, user-guide/local-ai-models.mdx |
| `ai-models/events` | page | `/admin/ai-models/events` | AiModelEventsPage | 53 | 358 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/gpu-panel` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | models | 0/18 | troubleshooting/gpu-not-used.mdx, user-guide/local-ai-models.mdx |
| `ai-models/model-editor` | detail | `/admin/ai-models` | RuntimeSettingsFields | 21 | 129 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/status` | page | `/admin/ai-models` | AiModelsPage | 77 | 905 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/totals` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 199 | models | 0/18 | user-guide/local-ai-models.mdx |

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
| `api-analytics/charts` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/custom-range` | detail | `/monitoring/api?range=1h` | SystemMonitorPage | 38 | 279 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/filters` | detail | `/monitoring/api?range=1h` | ApiAnalyticsPage | 26 | 146 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/groups` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/page` | page | `/monitoring/api?range=1h` | ApiAnalyticsPage | 59 | 433 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/totals` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/api-analytics.mdx |

### api-docs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-docs/page` | page | `/api/docs` |  | 2 | 4 | admin | 0/18 | user-guide/api-docs.mdx |

### audit

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `audit/failures` | detail | `/admin/audit` | AuditPage | 23 | 75 | admin | 0/18 | administration/security-and-audit.mdx |
| `audit/page` | page | `/admin/audit` | AuditPage | 51 | 330 | admin | 0/18 | administration/security-and-audit.mdx |

### chat

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat/answer` | detail | `/chat/{…}` | ChatAnswer | 20 | 102 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/background` | detail | `/chat` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/composer` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/consent` | detail | `/chat/{…}` | ChatConsentCard | 13 | 50 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/header` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/memory` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/model-issue` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/options` | detail | `/chat/{…}` | ChatPage | 51 | 415 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/page` | page | `/chat` | ChatPage | 78 | 662 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker` | detail | `/chat/{…}` | ChatModelPicker | 9 | 59 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker-busy` | detail | `/chat` | ChatModelPicker | 9 | 59 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/queued` | detail | `/chat/{…}` | ChatAnswer | 21 | 105 | workspace | 0/18 | user-guide/ai-chat.mdx |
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
| `chat-analytics/by-model` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/by-user` | detail | `/monitoring/chat` | ChatAnalyticsPage | 26 | 118 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/page` | page | `/monitoring/chat` | ChatAnalyticsPage | 58 | 384 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/totals` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 0/18 | user-guide/chat-analytics.mdx |

### database

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database/page` | page | `/admin/database` | DatabasePage | 53 | 382 | admin | 0/18 | administration/database.mdx |
| `database/postgres-selected` | detail | `/admin/database` | DatabasePage | 20 | 112 | admin | 0/18 | administration/database.mdx |

### database-connections

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database-connections/checks` | detail | `/admin/database-connections` | ConnectorChecks | 16 | 93 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/form` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 35 | 264 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/page` | page | `/admin/database-connections` | DatabaseConnectionsPage | 64 | 515 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/project-databases` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 35 | 264 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/usage` | detail | `/admin/database-connections` | DatabaseConnectionUsage | 16 | 80 | admin | 0/18 | administration/database-connections.mdx |

### deployment

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `deployment/central-brand` | detail | `/admin/diagnostics` | SideNav | 7 | 55 | admin | 0/18 | administration/deployment-modes.mdx |
| `deployment/central-policy` | detail | `/admin/diagnostics` | DiagnosticsPage | 24 | 121 | admin | 0/18 | administration/deployment-modes.mdx |
| `deployment/central-system` | detail | `/admin/diagnostics` | DiagnosticsPage, SourcePolicyPanel | 24 | 121 | admin | 0/18 | administration/deployment-modes.mdx |

### developers

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `developers/credentials` | detail | `/developers` | McpCredentialsPanel | 10 | 26 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/http-api` | detail | `/developers` | DevelopersPage | 21 | 73 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/local` | detail | `/developers` | DevelopersPage | 21 | 73 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/page` | page | `/developers` | DevelopersPage | 54 | 341 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/remote` | detail | `/developers` | DevelopersPage | 21 | 73 | admin | 0/18 | user-guide/integrations.mdx |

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
| `graph/canvas-toolbar` | detail |  | GraphCanvas | 8 | 17 | workspace | 0/18 | user-guide/graph-explorer.mdx |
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
| `impact/report` | detail | `/impact?key=` | ImpactReportView | 22 | 83 | workspace | 0/18 | user-guide/impact-analysis.mdx |

### indexing

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `indexing/all-running` | detail | `/indexing` | IndexingPage | 34 | 147 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/diagnostics` | detail | `/indexing?project=eshop` | IndexingPage | 34 | 147 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/now` | detail |  | IndexingPage | 34 | 147 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/page` | page | `/indexing` | IndexingPage | 61 | 395 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run` | page | `/indexing/runs/…` | IndexRunPage | 56 | 385 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-filters` | detail | `/indexing` | IndexingPage | 34 | 147 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-log` | detail | `/indexing/runs/{…}` | IndexRunPage | 27 | 134 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/runs` | detail | `/indexing` | RunsTable | 23 | 68 | admin | 0/18 | user-guide/indexing-jobs.mdx |

### interface

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `interface/collapsed` | page | `/` | Home | 56 | 416 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/language` | detail | `/` | LanguageSwitch | 4 | 11 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/notifications` | detail | `/` | NotificationBell | 15 | 58 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/phone` | detail | `/` | Home | 28 | 308 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/phone-menu` | detail | `/` | Home | 28 | 308 | workspace | 0/18 | user-guide/interface.mdx |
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
| `mcp-analytics/breakdowns` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage, RequestAnalyticsView | 26 | 160 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/filters` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 26 | 160 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/page` | page | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 59 | 433 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/sessions` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 26 | 160 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/tools` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/totals` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/mcp-analytics.mdx |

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
| `my-notifications/matrix` | detail | `/account/notifications` | Section | 7 | 16 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/page` | page | `/account/notifications` | MyNotificationsPage | 53 | 353 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-hours` | detail | `/account/notifications` | Section | 5 | 6 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/targets` | detail | `/account/notifications` | Section | 25 | 103 | admin | 0/18 | user-guide/my-notifications.mdx |

### my-usage

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-usage/mcp` | page | `/account/usage` | MyUsagePage | 61 | 424 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/page` | page | `/account/usage` | MyUsagePage | 61 | 424 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/range` | detail | `/account/usage` | MyUsagePage | 29 | 158 | admin | 0/18 | user-guide/my-usage.mdx |

### notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `notifications/channel-rules` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/delivery` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/email` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/email-layout` | detail |  |  | 2 | 4 | admin | 0/18 | administration/notifications.mdx |
| `notifications/log` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/page` | page | `/admin/notifications` | NotificationsPage | 62 | 454 | admin | 0/18 | administration/notifications.mdx |
| `notifications/telegram` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/types` | detail | `/admin/notifications` | NotificationTypeMatrix | 5 | 15 | admin | 0/18 | administration/notifications.mdx |
| `notifications/webhook-editor` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |
| `notifications/webhooks` | detail | `/admin/notifications` | NotificationsPage | 37 | 208 | admin | 0/18 | administration/notifications.mdx |

### oauth-clients

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `oauth-clients/connection` | detail | `/admin/oauth-clients` | OAuthClientsPage | 21 | 66 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent` | detail | `/account/consent?client_id=vscode-mcp&redirect_uri=` | AuthLayout, MainLayout | 44 | 289 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent-dynamic` | detail | `/account/consent?client_id=` | AuthLayout, MainLayout | 44 | 289 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/form` | detail | `/admin/oauth-clients` | OAuthClientsPage | 21 | 66 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/list` | detail | `/admin/oauth-clients` | OAuthClientsPage | 21 | 66 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/page` | page | `/admin/oauth-clients` | OAuthClientsPage | 53 | 333 | admin | 0/18 | administration/oauth-clients.mdx |

### observability

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `observability/export` | detail | `/admin/observability` | ObservabilityPage | 23 | 158 | admin | 0/18 | administration/observability.mdx |
| `observability/log-store` | detail | `/admin/observability` | ObservabilityPage | 23 | 158 | admin | 0/18 | administration/observability.mdx |
| `observability/metrics` | detail | `/admin/observability` | ObservabilityPage | 23 | 158 | admin | 0/18 | administration/observability.mdx |
| `observability/page` | page | `/admin/observability` | ObservabilityPage | 51 | 399 | admin | 0/18 | administration/observability.mdx |
| `observability/status-failing` | detail | `/admin/observability` | ObservabilityPage | 23 | 158 | admin | 0/18 | administration/observability.mdx |

### operations

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `operations/health` | detail | `/operations` | OperationsDashboardPage | 23 | 145 | admin | 0/18 | user-guide/operations-dashboard.mdx |
| `operations/kpis` | detail | `/operations` | OperationsDashboardPage | 23 | 145 | admin | 0/18 | user-guide/operations-dashboard.mdx |
| `operations/page` | page | `/operations` | OperationsDashboardPage | 52 | 389 | admin | 0/18 | user-guide/operations-dashboard.mdx |

### overview

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `overview/health` | detail | `/` | Home | 28 | 308 | workspace | 0/18 | user-guide/overview.mdx |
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
| `projects/folder` | detail | `/projects/fastapi` | FolderEditor | 16 | 83 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/links` | detail | `/projects/fastapi` | ProjectDetailPage | 48 | 364 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/list` | page | `/projects` | ProjectListPage | 53 | 331 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/quality` | detail | `/projects/eshop/statistics?tab=quality` | ProjectStatisticsPage | 35 | 227 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/range-custom` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 116 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/savebar` | detail | `/projects/fastapi` | ProjectDetailPage | 48 | 364 | workspace | 0/18 |  |
| `projects/savebar-dirty` | detail | `/projects/fastapi` | ProjectDetailPage | 48 | 364 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/statistics` | page | `/projects/eshop/statistics` | ProjectStatisticsPage | 64 | 478 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/structure` | detail | `/projects/eshop` | ProjectStructurePanel | 10 | 32 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/usage` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 116 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-details` | page | `/projects/new` | ProjectCreatePage | 75 | 685 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-errors` | page | `/projects/new` | ProjectCreatePage | 75 | 685 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-filetypes` | detail | `/projects/new` | ProjectCreatePage | 29 | 244 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-folder` | detail | `/projects/new` | SourceFolderRow | 17 | 85 | workspace | 0/18 | user-guide/projects.mdx |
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
| `reports/tiles` | detail | `/reports` | ReportsPage | 23 | 91 | admin | 0/18 | user-guide/reports.mdx |

### search

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search/document` | page | `/documents` | DocumentPage | 47 | 323 | workspace | 0/18 | user-guide/search.mdx |
| `search/empty` | page | `/search` | SearchPage | 59 | 382 | workspace | 0/18 | user-guide/search.mdx |
| `search/filters` | detail |  | SearchPage | 30 | 117 | workspace | 0/18 | user-guide/search.mdx |
| `search/page` | page | `/search` | SearchPage | 59 | 382 | workspace | 0/18 | user-guide/search.mdx |
| `search/result` | detail |  | SearchResultCard | 4 | 4 | workspace | 0/18 | user-guide/search.mdx |

### search-quality

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search-quality/kpis` | detail | `/monitoring/search` | SearchQualityPage | 29 | 154 | admin | 0/18 | user-guide/search-quality.mdx |
| `search-quality/page` | page | `/monitoring/search` | SearchQualityPage | 74 | 607 | admin | 0/18 | user-guide/search-quality.mdx |
| `search-quality/reference` | detail | `/monitoring/search` | SearchQualityPage | 29 | 154 | admin | 0/18 | user-guide/search-quality.mdx |

### settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `settings/file-types` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 0/18 | administration/settings.mdx |
| `settings/graph` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 0/18 | administration/settings.mdx |
| `settings/indexing` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 0/18 | administration/settings.mdx |
| `settings/page` | page | `/admin/settings` | SettingsPage | 50 | 316 | admin | 0/18 | administration/settings.mdx |
| `settings/privacy` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 0/18 | administration/settings.mdx |
| `settings/search` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 0/18 | administration/settings.mdx |
| `settings/validation` | detail | `/admin/settings` | SettingsPage | 18 | 85 | admin | 0/18 | administration/settings.mdx |
| `settings/validation-summary` | detail | `/admin/settings` | ErrorSummary | 5 | 6 | admin | 0/18 | administration/settings.mdx |

### setup

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `setup/administrator` | detail | `/account/setup` | Setup | 23 | 200 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-create` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-token` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/central-administrator` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/central-database` | detail | `/account/setup` | Setup | 20 | 168 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-createdb` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 93 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-pgvector` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 93 | setup | 0/18 | troubleshooting/pgvector-not-available.mdx |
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
| `sign-in-methods/sms` | detail | `/admin/sign-in` | SignInPolicyPage | 19 | 76 | admin | 0/18 | administration/sign-in-methods.mdx |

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
| `system-monitor/cpu` | detail | `/monitoring/system` | CpuPanel | 9 | 71 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/disks` | detail | `/monitoring/system` | DisksPanel | 18 | 88 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu` | detail | `/monitoring/system` | GpuPanel | 10 | 52 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/memory` | detail | `/monitoring/system` | MemoryPanel | 10 | 56 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/network` | detail | `/monitoring/system` | NetworkPanel | 17 | 60 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/page` | page | `/monitoring/system` | SystemMonitorPage | 70 | 544 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/process` | detail | `/monitoring/system` | ProcessPanel | 7 | 53 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/sensors` | detail | `/monitoring/system` | SensorsPanel | 16 | 54 | admin | 0/18 | user-guide/system-monitor.mdx |

### troubleshooting

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `troubleshooting/checks-auth-failed` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 93 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-ready` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 93 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-refused` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 93 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/gpu-off` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | troubleshooting | 0/18 | troubleshooting/gpu-not-used.mdx |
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
| `usage-statistics/feature-usage` | detail | `/admin/usage-statistics` | UsageStatisticsPage | 18 | 83 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/page` | page | `/admin/usage-statistics` | UsageStatisticsPage | 50 | 353 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/settings` | detail | `/admin/usage-statistics` | UsageStatisticsExplanation | 14 | 72 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/status` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 14 | 72 | admin | 0/18 | administration/usage-statistics.mdx |

### users

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `users/accounts` | detail | `/admin/users` | Section | 5 | 6 | admin | 0/18 | administration/users-and-access.mdx |
| `users/edit-user` | detail | `/admin/users` | UsersPage | 31 | 136 | admin | 0/18 | administration/users-and-access.mdx |
| `users/new-user` | detail | `/admin/users` | UsersPage | 31 | 136 | admin | 0/18 | administration/users-and-access.mdx |
| `users/page` | page | `/admin/users` | UsersPage | 56 | 386 | admin | 0/18 | administration/users-and-access.mdx |
| `users/permissions` | detail | `/admin/users` | UsersPage | 31 | 136 | admin | 0/18 | administration/users-and-access.mdx |
| `users/sign-in-methods` | detail | `/admin/users` | Section | 31 | 136 | admin | 0/18 | administration/users-and-access.mdx |

## Screenshots by component

Components that a screenshot shows as its subject (primary), with the screenshots.

| Component | Screenshots |
|---|---|
| AiModelEventsPage | `ai-models/events` |
| AiModelsPage | `ai-models/status` |
| ApiAnalyticsPage | `api-analytics/filters`, `api-analytics/page` |
| ApiKeysPage | `api-access/create`, `api-access/list`, `api-access/page`, `api-access/secret` |
| AppShell | `interface/sidenav` |
| AuditPage | `audit/failures`, `audit/page` |
| AuthLayout | `oauth-clients/consent`, `oauth-clients/consent-dynamic`, `sign-in/forgot-password`, `sign-in/recover`, `sign-in/two-factor`, `troubleshooting/sign-in-locked` |
| ChatAnalyticsPage | `chat-analytics/by-user`, `chat-analytics/page` |
| ChatAnswer | `chat/answer`, `chat/queued`, `chat/warmup` |
| ChatConsentCard | `chat/consent` |
| ChatModelPicker | `chat/picker`, `chat/picker-busy` |
| ChatPage | `chat/background`, `chat/composer`, `chat/header`, `chat/memory`, `chat/model-issue`, `chat/options`, `chat/page`, `chat/scope`, `chat/sidebar`, `chat/sources`, `chat/stop`, `chat/think-hint`, `chat/unseen`, `chat/warmup`, `chat/welcome` |
| ChatUsageView | `chat-analytics/by-model`, `chat-analytics/totals` |
| ConnectorChecks | `database-connections/checks`, `setup/checks-no-createdb`, `setup/checks-no-pgvector`, `troubleshooting/checks-auth-failed`, `troubleshooting/checks-ready`, `troubleshooting/checks-refused` |
| CpuPanel | `system-monitor/cpu` |
| DatabaseConnectionUsage | `database-connections/usage` |
| DatabaseConnectionsPage | `database-connections/form`, `database-connections/page`, `database-connections/project-databases` |
| DatabasePage | `database/page`, `database/postgres-selected` |
| DevelopersPage | `developers/http-api`, `developers/local`, `developers/page`, `developers/remote` |
| DiagnosticsPage | `deployment/central-policy`, `deployment/central-system`, `diagnostics/page` |
| DisksPanel | `system-monitor/disks` |
| DocumentPage | `search/document` |
| EntityPage | `explorer/entity` |
| ErrorSummary | `settings/validation-summary` |
| ExplorePage | `explorer/page` |
| FolderEditor | `projects/folder` |
| GpuAccelerationStatus | `ai-models/gpu-panel`, `troubleshooting/gpu-off` |
| GpuPanel | `system-monitor/gpu` |
| GraphCanvas | `graph/canvas-toolbar` |
| GraphExplorerPage | `graph/architecture`, `graph/cross-project`, `graph/files`, `graph/knowledge`, `graph/landing`, `graph/table` |
| GraphExplorerView | `graph/evidence`, `graph/mermaid`, `graph/toolbar` |
| HfEmbeddingSection | `embeddings/hf-check-incompatible`, `embeddings/hf-check-ok`, `embeddings/hf-installed`, `embeddings/hf-search` |
| HierarchyPage | `explorer/hierarchy` |
| Home | `interface/collapsed`, `interface/phone`, `interface/phone-menu`, `interface/search`, `interface/shell`, `overview/health`, `overview/page` |
| ImpactPage | `impact/page` |
| ImpactReportView | `impact/report` |
| IndexRunPage | `indexing/run`, `indexing/run-log` |
| IndexingPage | `indexing/all-running`, `indexing/diagnostics`, `indexing/now`, `indexing/page`, `indexing/run-filters` |
| LanguageSwitch | `interface/language` |
| Login | `sign-in/page`, `sso/login` |
| LogsPage | `logs/delete-dialog`, `logs/email-dialog`, `logs/entry`, `logs/filters`, `logs/page`, `logs/security` |
| MainLayout | `oauth-clients/consent`, `oauth-clients/consent-dynamic`, `sign-in/forgot-password`, `sign-in/recover`, `sign-in/two-factor`, `troubleshooting/sign-in-locked` |
| McpAnalyticsPage | `mcp-analytics/breakdowns`, `mcp-analytics/filters`, `mcp-analytics/page`, `mcp-analytics/sessions` |
| McpCredentialsPanel | `developers/credentials` |
| MemoryPanel | `system-monitor/memory` |
| Menu | `interface/switcher` |
| ModelPerformancePage | `model-performance/page` |
| ModelRuntimePanel | `ai-models/card-generating`, `ai-models/card-idle`, `ai-models/card-loading`, `ai-models/card-pinned`, `ai-models/totals` |
| ModelsPage | `embeddings/catalog-compatibility`, `embeddings/downloading`, `embeddings/hardware`, `embeddings/license`, `embeddings/live-usage`, `embeddings/model-card`, `embeddings/page`, `embeddings/profile-editor`, `embeddings/profiles`, `embeddings/use-model` |
| MonitoringSettingsPage | `monitoring-settings/maintenance`, `monitoring-settings/page`, `monitoring-settings/retention`, `monitoring-settings/thresholds` |
| MyNotificationsPage | `my-notifications/page` |
| MyUsagePage | `my-usage/mcp`, `my-usage/page`, `my-usage/range` |
| NetworkPanel | `system-monitor/network` |
| NotificationBell | `interface/notifications` |
| NotificationTypeMatrix | `notifications/types` |
| NotificationsPage | `notifications/channel-rules`, `notifications/delivery`, `notifications/email`, `notifications/log`, `notifications/page`, `notifications/telegram`, `notifications/webhook-editor`, `notifications/webhooks` |
| OAuthClientsPage | `oauth-clients/connection`, `oauth-clients/form`, `oauth-clients/list`, `oauth-clients/page` |
| ObservabilityPage | `observability/export`, `observability/log-store`, `observability/metrics`, `observability/page`, `observability/status-failing` |
| OperationsDashboardPage | `operations/health`, `operations/kpis`, `operations/page` |
| PluginPublisherKeys | `plugins/publisher-dialog`, `plugins/publishers` |
| PluginsPage | `plugins/analyzers`, `plugins/install-unavailable`, `plugins/languages`, `plugins/loading`, `plugins/page` |
| ProcessPanel | `system-monitor/process` |
| ProfilePage | `profile/recovery-codes` |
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
| SearchResultCard | `search/result` |
| Section | `my-notifications/matrix`, `my-notifications/quiet-hours`, `my-notifications/targets`, `users/accounts`, `users/sign-in-methods` |
| SensorsPanel | `system-monitor/sensors` |
| SettingsPage | `settings/file-types`, `settings/graph`, `settings/indexing`, `settings/page`, `settings/privacy`, `settings/search`, `settings/validation` |
| Setup | `setup/administrator`, `setup/administrator-create`, `setup/administrator-token`, `setup/central-administrator`, `setup/central-database`, `setup/database-sqlite`, `setup/page`, `setup/postgres-form`, `setup/postgres-invalid-name`, `setup/postgres-refused`, `setup/token` |
| SetupEmail | `setup/email` |
| SideNav | `deployment/central-brand` |
| SignInMethodsSection | `profile/security` |
| SignInPolicyPage | `sign-in-methods/page`, `sign-in-methods/sms` |
| SourceFolderRow | `projects/wizard-folder` |
| SourcePolicyPanel | `deployment/central-system` |
| SupportPage | `support/page` |
| SystemMonitorPage | `api-analytics/custom-range`, `system-monitor/page` |
| TablePage | `explorer/table` |
| TopBar | `interface/topbar` |
| TwoFactorSetup | `sign-in/two-factor-setup` |
| UpdatesPage | `updates/page`, `updates/security-release`, `updates/settings` |
| UsageStatisticsExplanation | `usage-statistics/settings` |
| UsageStatisticsPage | `usage-statistics/feature-usage`, `usage-statistics/page` |
| UsageStatisticsPanel | `usage-statistics/status` |
| UserMenu | `interface/user-menu` |
| UsersPage | `users/edit-user`, `users/new-user`, `users/page`, `users/permissions` |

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
| Callout | 220 |
| Section | 193 |
| LogoProgress | 184 |
| ErrorState | 183 |
| Orbit | 183 |
| StatusChip | 183 |
| Checkbox | 161 |
| EmptyState | 150 |
| Card | 149 |
| PageHeader | 148 |
| TextField | 148 |
| Skeleton | 146 |
| Pagination | 137 |
| DataTable | 134 |
| SortHeader | 134 |
| CopyButton | 133 |
| IndexScan | 133 |
| Select | 132 |
| SelectOption | 132 |
| Dialog | 122 |
| Menu | 115 |
| MenuItem | 115 |
| CodeBlock | 105 |
| BrandMark | 98 |
| Kbd | 93 |
| Drawer | 91 |
| LanguageSwitch | 83 |
| BrandWordmark | 82 |
| MadeInSwitzerland | 82 |
| NumberField | 81 |
| TabBar | 81 |
| TabPanel | 81 |
| Tabs | 81 |
| Avatar | 80 |
| SideNav | 75 |
| UserMenu | 75 |
| AppShell | 74 |
| Breadcrumbs | 74 |
| GlobalSearch | 74 |
| HelpLink | 74 |
| Highlight | 74 |
| InstanceCard | 74 |
| NotificationBell | 74 |
| SystemIndicator | 74 |
| ThemeToggle | 74 |
| TopBar | 74 |
| ConfirmHost | 73 |
| MainLayout | 73 |
| ProjectSwitcher | 73 |
| ToastHost | 73 |
| WhatsNewNotice | 73 |
| ErrorSummary | 66 |
| SegmentedControl | 62 |
| StatTile | 55 |
| RowAction | 42 |
| RowActions | 42 |
| Breathe | 40 |
| LineChart | 37 |
| SearchField | 35 |
| Truncated | 35 |
| FilterChip | 34 |
| PgvectorSetupGuide | 34 |
| ConnectorChecks | 32 |
| RadioCards | 31 |
| RunStatusChip | 31 |
| ProgressBar | 29 |
| Tooltip | 29 |
| StorageBadge | 28 |
| UsageStatisticsExplanation | 27 |
| BarList | 26 |
| Assemble | 23 |
| Setup | 23 |
| ThinkingShimmer | 23 |
| TypingIndicator | 23 |
| UsageStatisticsSetupOption | 23 |
| EmbeddingModelPicker | 22 |
| BarChart | 21 |
| ModelLoadProgressBar | 21 |
| ModelStateChip | 21 |
| ModelWarmupMeter | 21 |
| TimeRangePicker | 21 |
| SourceRef | 19 |
| AssistantMark | 18 |
| RequestAnalyticsView | 18 |
| AuraBorder | 17 |
| ChatAnswer | 17 |
| ChatModelPicker | 17 |
| ModelCapabilityIcons | 17 |
| SourcesFlyIn | 17 |
| SparkMorph | 17 |
| StreamCaret | 17 |
| CertaintyBadge | 16 |
| ChatConsentCard | 16 |
| ChatQueueHint | 16 |
| Consent | 16 |
| LiveDeviceMark | 16 |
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
| LiveIndexingOverall | 15 |
| TokenBudgetMeter | 15 |
| AuthLayout | 14 |
| BrandLogo | 14 |
| Disclosure | 14 |
| EmbeddingSpeedBlock | 14 |
| EmbeddingSpeedEstimate | 14 |
| HfEmbeddingChecks | 14 |
| HfEmbeddingHitCard | 14 |
| HfEmbeddingSection | 14 |
| InfoHint | 14 |
| LocationLink | 14 |
| ModelHardwareCompatibility | 14 |
| ResolutionBadge | 14 |
| StaticThemeToggle | 14 |
| Constellation | 12 |
| FolderEditor | 12 |
| PathInput | 12 |
| ProjectEmbeddingsPanel | 12 |
| RunsTable | 12 |
| EvidencePanel | 11 |
| ActivityList | 10 |
| DirectMlRedistributablePanel | 10 |
| EmbeddingDeviceSelect | 10 |
| EmbeddingHardwarePanel | 10 |
| EmbeddingLiveSection | 10 |
| EmbeddingLiveStatus | 10 |
| EmbeddingLiveUsage | 10 |
| EmbeddingPlacement | 10 |
| EmbeddingProfileSpeeds | 10 |
| GraphCanvas | 10 |
| ModelsPage | 10 |
| SourcePolicyPanel | 10 |
| TestOutcome | 10 |

## Not valid

| Screenshot | Variants | Status | Reason |
|---|---|---|---|
| `ai-models/card-generating` | all | outdated | changed: code, data |
| `ai-models/card-idle` | all | outdated | changed: code, data |
| `ai-models/card-loading` | all | outdated | changed: code, data |
| `ai-models/card-pinned` | all | outdated | changed: code, data |
| `ai-models/events` | all | outdated | changed: code, style, text, data |
| `ai-models/gpu-panel` | all | outdated | changed: code, data |
| `ai-models/model-editor` | all | outdated | changed: code, data |
| `ai-models/status` | all | outdated | changed: code, style, text, data |
| `ai-models/totals` | all | outdated | changed: code, data |
| `api-access/create` | all | outdated | changed: code, style, data |
| `api-access/list` | all | outdated | changed: code, style, data |
| `api-access/page` | all | outdated | changed: code, style, text, data |
| `api-access/secret` | all | outdated | changed: code, style, data |
| `api-analytics/charts` | all | outdated | changed: code, data |
| `api-analytics/custom-range` | all | outdated | changed: code, data |
| `api-analytics/filters` | all | outdated | changed: code, data |
| `api-analytics/groups` | all | outdated | changed: code, data |
| `api-analytics/page` | all | outdated | changed: code, style, text, data |
| `api-analytics/totals` | all | outdated | changed: code, data |
| `api-docs/page` | all | outdated | changed: data |
| `audit/failures` | all | outdated | changed: code, data |
| `audit/page` | all | outdated | changed: code, style, text, data |
| `chat-analytics/by-model` | all | outdated | changed: code, data |
| `chat-analytics/by-user` | all | outdated | changed: code, data |
| `chat-analytics/page` | all | outdated | changed: code, style, text, data |
| `chat-analytics/totals` | all | outdated | changed: code, data |
| `chat/answer` | all | outdated | changed: code, data |
| `chat/background` | all | outdated | changed: code, data |
| `chat/composer` | all | outdated | changed: code, data |
| `chat/consent` | all | outdated | changed: code, data |
| `chat/header` | all | outdated | changed: code, data |
| `chat/memory` | all | outdated | changed: code, data |
| `chat/model-issue` | all | outdated | changed: code, data |
| `chat/options` | all | outdated | changed: code, data |
| `chat/page` | all | outdated | changed: code, style, text, data |
| `chat/picker` | all | outdated | changed: code, data |
| `chat/picker-busy` | all | outdated | changed: code, data |
| `chat/queued` | all | outdated | changed: code, data |
| `chat/scope` | all | outdated | changed: code, data |
| `chat/sidebar` | all | outdated | changed: code, data |
| `chat/sources` | all | outdated | changed: code, data |
| `chat/stop` | all | outdated | changed: code, data |
| `chat/think-hint` | all | outdated | changed: code, data |
| `chat/unseen` | all | outdated | changed: code, data |
| `chat/warmup` | all | outdated | changed: code, data |
| `chat/welcome` | all | outdated | changed: code, style, text, data |
| `database-connections/checks` | all | outdated | changed: code, data |
| `database-connections/form` | all | outdated | changed: code, data |
| `database-connections/page` | all | outdated | changed: code, style, text, data |
| `database-connections/project-databases` | all | outdated | changed: code, data |
| `database-connections/usage` | all | outdated | changed: code, data |
| `database/page` | all | outdated | changed: code, style, text, data |
| `database/postgres-selected` | all | outdated | changed: code, data |
| `deployment/central-brand` | all | outdated | changed: data |
| `deployment/central-policy` | all | outdated | changed: code, data |
| `deployment/central-system` | all | outdated | changed: code, data |
| `developers/credentials` | all | outdated | changed: code, data |
| `developers/http-api` | all | outdated | changed: code, data |
| `developers/local` | all | outdated | changed: code, data |
| `developers/page` | all | outdated | changed: code, style, text, data |
| `developers/remote` | all | outdated | changed: code, data |
| `diagnostics/page` | all | outdated | changed: code, style, text, data |
| `embeddings/catalog-compatibility` | all | outdated | changed: code, style, data |
| `embeddings/change-model` | all | outdated | changed: code, style, data |
| `embeddings/downloading` | all | outdated | changed: code, style, data |
| `embeddings/hardware` | all | outdated | changed: code, style, text, data |
| `embeddings/hf-check-incompatible` | all | outdated | changed: code, data |
| `embeddings/hf-check-ok` | all | outdated | changed: code, data |
| `embeddings/hf-installed` | all | outdated | changed: code, data |
| `embeddings/hf-search` | all | outdated | changed: code, data |
| `embeddings/license` | all | outdated | changed: code, style, data |
| `embeddings/live-usage` | all | outdated | changed: code, style, data |
| `embeddings/model-card` | all | outdated | changed: code, style, data |
| `embeddings/page` | all | outdated | changed: code, style, text, data |
| `embeddings/profile-editor` | all | outdated | changed: code, style, data |
| `embeddings/profiles` | all | outdated | changed: code, style, data |
| `embeddings/projects` | all | outdated | changed: code, style, data |
| `embeddings/use-model` | all | outdated | changed: code, style, data |
| `explorer/entity` | all | outdated | changed: code, style, text, data |
| `explorer/hierarchy` | all | outdated | changed: code, style, text, data |
| `explorer/page` | all | outdated | changed: code, style, text, data |
| `explorer/table` | all | outdated | changed: code, style, text, data |
| `graph/architecture` | all | outdated | changed: code, style, text, data |
| `graph/canvas-toolbar` | all | outdated | changed: code, data |
| `graph/cross-project` | all | outdated | changed: code, style, text, data |
| `graph/evidence` | all | outdated | changed: code, data |
| `graph/files` | all | outdated | changed: code, style, text, data |
| `graph/knowledge` | all | outdated | changed: code, style, text, data |
| `graph/landing` | all | outdated | changed: code, style, text, data |
| `graph/mermaid` | all | outdated | changed: code, data |
| `graph/table` | all | outdated | changed: code, style, text, data |
| `graph/toolbar` | all | outdated | changed: code, data |
| `impact/page` | all | outdated | changed: code, style, text, data |
| `impact/report` | all | outdated | changed: code, data |
| `indexing/all-running` | all | outdated | changed: code, style, data |
| `indexing/diagnostics` | all | outdated | changed: code, style, data |
| `indexing/now` | all | outdated | changed: code, style, data |
| `indexing/page` | all | outdated | changed: code, style, text, data |
| `indexing/run` | all | outdated | changed: code, style, text, data |
| `indexing/run-filters` | all | outdated | changed: code, style, data |
| `indexing/run-log` | all | outdated | changed: code, data |
| `indexing/runs` | all | outdated | changed: code, style, data |
| `interface/collapsed` | all | outdated | changed: code, style, text, data |
| `interface/language` | all | outdated | changed: code, data |
| `interface/notifications` | all | outdated | changed: code, data |
| `interface/phone` | all | outdated | changed: code, data |
| `interface/phone-menu` | all | outdated | changed: code, data |
| `interface/search` | all | outdated | changed: code, style, text, data |
| `interface/shell` | all | outdated | changed: code, style, text, data |
| `interface/sidenav` | all | outdated | changed: code, style, text, data |
| `interface/switcher` | all | outdated | changed: code, style, data |
| `interface/topbar` | all | outdated | changed: code, style, text, data |
| `interface/user-menu` | all | outdated | changed: code, style, text, data |
| `logs/delete-dialog` | all | outdated | changed: code, style, data |
| `logs/email-dialog` | all | outdated | changed: code, style, data |
| `logs/entry` | all | outdated | changed: code, style, data |
| `logs/filters` | all | outdated | changed: code, style, data |
| `logs/page` | all | outdated | changed: code, style, text, data |
| `logs/security` | all | outdated | changed: code, style, text, data |
| `mcp-analytics/breakdowns` | all | outdated | changed: code, data |
| `mcp-analytics/filters` | all | outdated | changed: code, data |
| `mcp-analytics/page` | all | outdated | changed: code, style, text, data |
| `mcp-analytics/sessions` | all | outdated | changed: code, data |
| `mcp-analytics/tools` | all | outdated | changed: code, data |
| `mcp-analytics/totals` | all | outdated | changed: code, data |
| `model-performance/page` | all | outdated | changed: code, style, text, data |
| `monitoring-settings/maintenance` | all | outdated | changed: code, style, data |
| `monitoring-settings/page` | all | outdated | changed: code, style, text, data |
| `monitoring-settings/retention` | all | outdated | changed: code, style, data |
| `monitoring-settings/thresholds` | all | outdated | changed: code, style, data |
| `my-notifications/matrix` | all | outdated | changed: code, data |
| `my-notifications/page` | all | outdated | changed: code, style, text, data |
| `my-notifications/quiet-hours` | all | outdated | changed: code, data |
| `my-notifications/targets` | all | outdated | changed: code, data |
| `my-usage/mcp` | all | outdated | changed: code, style, text, data |
| `my-usage/page` | all | outdated | changed: code, style, text, data |
| `my-usage/range` | all | outdated | changed: code, data |
| `notifications/channel-rules` | all | outdated | changed: code, style, data |
| `notifications/delivery` | all | outdated | changed: code, style, data |
| `notifications/email` | all | outdated | changed: code, style, data |
| `notifications/email-layout` | all | outdated | changed: data |
| `notifications/log` | all | outdated | changed: code, style, data |
| `notifications/page` | all | outdated | changed: code, style, text, data |
| `notifications/telegram` | all | outdated | changed: code, style, data |
| `notifications/types` | all | outdated | changed: code, data |
| `notifications/webhook-editor` | all | outdated | changed: code, style, data |
| `notifications/webhooks` | all | outdated | changed: code, style, data |
| `oauth-clients/connection` | all | outdated | changed: code, data |
| `oauth-clients/consent` | all | outdated | changed: code, style, text, data |
| `oauth-clients/consent-dynamic` | all | outdated | changed: code, style, text, data |
| `oauth-clients/form` | all | outdated | changed: code, data |
| `oauth-clients/list` | all | outdated | changed: code, data |
| `oauth-clients/page` | all | outdated | changed: code, style, text, data |
| `observability/export` | all | outdated | changed: code, data |
| `observability/log-store` | all | outdated | changed: code, data |
| `observability/metrics` | all | outdated | changed: code, data |
| `observability/page` | all | outdated | changed: code, style, text, data |
| `observability/status-failing` | all | outdated | changed: code, data |
| `operations/health` | all | outdated | changed: code, data |
| `operations/kpis` | all | outdated | changed: code, data |
| `operations/page` | all | outdated | changed: code, style, text, data |
| `overview/health` | all | outdated | changed: code, data, capture |
| `overview/page` | all | outdated | changed: code, style, text, data |
| `plugins/analyzers` | all | outdated | changed: code, data |
| `plugins/install-unavailable` | all | outdated | changed: code, data |
| `plugins/languages` | all | outdated | changed: code, data |
| `plugins/loading` | all | outdated | changed: code, data |
| `plugins/page` | all | outdated | changed: code, style, text, data |
| `plugins/publisher-dialog` | all | outdated | changed: code, data |
| `plugins/publishers` | all | outdated | changed: code, data |
| `profile/recovery-codes` | all | outdated | changed: code, data |
| `profile/security` | all | outdated | changed: code, data |
| `projects/change-database` | all | outdated | changed: code, data |
| `projects/database` | all | outdated | changed: code, data |
| `projects/detail` | all | outdated | changed: code, style, text, data |
| `projects/folder` | all | outdated | changed: code, data |
| `projects/links` | all | outdated | changed: code, style, data |
| `projects/list` | all | outdated | changed: code, style, text, data |
| `projects/quality` | all | outdated | changed: code, data |
| `projects/range-custom` | all | outdated | changed: code, data |
| `projects/savebar` | all | outdated | changed: code, style, data |
| `projects/savebar-dirty` | all | outdated | changed: code, style, data |
| `projects/statistics` | all | outdated | changed: code, style, text, data |
| `projects/structure` | all | outdated | changed: code, data |
| `projects/usage` | all | outdated | changed: code, data |
| `projects/wizard-details` | all | outdated | changed: code, style, text, data |
| `projects/wizard-errors` | all | outdated | changed: code, style, text, data |
| `projects/wizard-filetypes` | all | outdated | changed: code, data |
| `projects/wizard-folder` | all | outdated | changed: code, data |
| `projects/wizard-indexing` | all | outdated | changed: code, style, text, data |
| `projects/wizard-review` | all | outdated | changed: code, style, text, data |
| `projects/wizard-sources` | all | outdated | changed: code, style, text, data |
| `release-notes/new-for-you` | all | outdated | changed: code, style, text, data |
| `release-notes/page` | all | outdated | changed: code, style, text, data |
| `reports/page` | all | outdated | changed: code, style, text, data |
| `reports/tiles` | all | outdated | changed: code, data |
| `search-quality/kpis` | all | outdated | changed: code, data |
| `search-quality/page` | all | outdated | changed: code, style, text, data |
| `search-quality/reference` | all | outdated | changed: code, data |
| `search/document` | all | outdated | changed: code, style, text, data |
| `search/empty` | all | outdated | changed: code, style, text, data |
| `search/filters` | all | outdated | changed: code, data |
| `search/page` | all | outdated | changed: code, style, text, data |
| `search/result` | all | outdated | changed: code, data |
| `settings/file-types` | all | outdated | changed: code, data |
| `settings/graph` | all | outdated | changed: code, data |
| `settings/indexing` | all | outdated | changed: code, data |
| `settings/page` | all | outdated | changed: code, style, text, data |
| `settings/privacy` | all | outdated | changed: code, data |
| `settings/search` | all | outdated | changed: code, data |
| `settings/validation` | all | outdated | changed: code, data |
| `settings/validation-summary` | all | outdated | changed: code, data |
| `setup/administrator` | all | outdated | changed: code, data |
| `setup/administrator-create` | all | outdated | changed: code, data |
| `setup/administrator-token` | all | outdated | changed: code, data |
| `setup/central-administrator` | all | outdated | changed: code, data |
| `setup/central-database` | all | outdated | changed: code, data |
| `setup/checks-no-createdb` | all | outdated | changed: code, data |
| `setup/checks-no-pgvector` | all | outdated | changed: code, data |
| `setup/database-sqlite` | all | outdated | changed: code, data |
| `setup/email` | all | outdated | changed: code, data |
| `setup/page` | all | outdated | changed: code, data |
| `setup/postgres-form` | all | outdated | changed: code, data |
| `setup/postgres-invalid-name` | all | outdated | changed: code, data |
| `setup/postgres-refused` | all | outdated | changed: code, data |
| `setup/recovery-codes` | all | outdated | changed: code, data |
| `setup/token` | all | outdated | changed: code, data |
| `sign-in-methods/page` | all | outdated | changed: code, style, text, data |
| `sign-in-methods/sms` | all | outdated | changed: code, data |
| `sign-in/forgot-password` | all | outdated | changed: code, style, text, data |
| `sign-in/page` | all | outdated | changed: code, data |
| `sign-in/recover` | all | outdated | changed: code, style, text, data |
| `sign-in/recovery-codes` | all | outdated | changed: code, data |
| `sign-in/two-factor` | all | outdated | changed: code, style, text, data |
| `sign-in/two-factor-setup` | all | outdated | changed: code, data |
| `sso/login` | all | outdated | changed: code, data |
| `support/page` | all | outdated | changed: code, style, text, data |
| `system-monitor/cpu` | all | outdated | changed: code, data |
| `system-monitor/disks` | all | outdated | changed: code, data |
| `system-monitor/gpu` | all | outdated | changed: code, data |
| `system-monitor/memory` | all | outdated | changed: code, data |
| `system-monitor/network` | all | outdated | changed: code, data |
| `system-monitor/page` | all | outdated | changed: code, style, text, data |
| `system-monitor/process` | all | outdated | changed: code, data |
| `system-monitor/sensors` | all | outdated | changed: code, data |
| `troubleshooting/checks-auth-failed` | all | outdated | changed: code, data |
| `troubleshooting/checks-ready` | all | outdated | changed: code, data |
| `troubleshooting/checks-refused` | all | outdated | changed: code, data |
| `troubleshooting/gpu-off` | all | outdated | changed: code, data |
| `troubleshooting/sign-in-locked` | all | outdated | changed: code, style, text, data |
| `updates/page` | all | outdated | changed: code, style, text, data |
| `updates/security-release` | all | outdated | changed: code, style, text, data |
| `updates/settings` | all | outdated | changed: code, data |
| `usage-statistics/feature-usage` | all | outdated | changed: code, data |
| `usage-statistics/page` | all | outdated | changed: code, style, text, data |
| `usage-statistics/settings` | all | outdated | changed: code, data |
| `usage-statistics/status` | all | outdated | changed: code, data |
| `users/accounts` | all | outdated | changed: code, data |
| `users/edit-user` | all | outdated | changed: code, style, data |
| `users/new-user` | all | outdated | changed: code, style, data |
| `users/page` | all | outdated | changed: code, style, text, data |
| `users/permissions` | all | outdated | changed: code, style, data |
| `users/sign-in-methods` | all | outdated | changed: code, style, data |
