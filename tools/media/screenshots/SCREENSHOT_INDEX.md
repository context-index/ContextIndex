# Screenshot index

<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

271 screenshots, 4878 variants (9 languages: en, de, ar (RTL), tr, fr, es, it, pt, el; themes: light, dark). Images: branch `docs-screenshots`, `img/docs/{name}.{lang}.{theme}.webp`; metadata: `website/src/data/screenshots.json`. Sources scanned at `29b521ca`.

| Status | Variants |
|---|---|
| valid | 0 |
| outdated | 4734 |
| missing | 144 |
| failed | 0 |

How to read this: every screenshot has a stable id `<area>/<name>` (the site's `<Screenshot name>` and the image file stem). *Primary* are the components the capture target resolves to; *in picture* counts every component rendered in it, shared ones included. A change to any of them, to the style rules and design tokens they use, or to their strings in a language, marks exactly the affected variants outdated (`media status`, `media affected`). Details per screenshot: `media deps <id>`.

## Screenshots by area

### ai-models

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `ai-models/card-generating` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 228 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-idle` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 228 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-loading` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 207 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-pinned` | detail | `/admin/ai-models` | ModelRuntimePanel | 23 | 228 | models | 0/18 | developer-guide/documentation.md, user-guide/local-ai-models.mdx |
| `ai-models/events` | page | `/admin/ai-models/events` | AiModelEventsPage | 57 | 397 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/gpu-panel` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | models | 0/18 | troubleshooting/gpu-not-used.mdx, user-guide/local-ai-models.mdx |
| `ai-models/model-editor` | detail | `/admin/ai-models` | RuntimeSettingsFields | 21 | 129 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/status` | page | `/admin/ai-models` | AiModelsPage | 84 | 979 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/totals` | detail | `/admin/ai-models` | ModelRuntimePanel | 20 | 207 | models | 0/18 | user-guide/local-ai-models.mdx |

### api-access

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-access/create` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/list` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/page` | page | `/account/api-keys` | ApiKeysPage | 58 | 384 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/secret` | detail | `/account/api-keys` | ApiKeysPage | 32 | 102 | admin | 0/18 | user-guide/api-access.mdx |

### api-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-analytics/charts` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/custom-range` | detail | `/monitoring/api?range=1h` | SystemMonitorPage | 47 | 312 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/filters` | detail | `/monitoring/api?range=1h` | ApiAnalyticsPage | 28 | 150 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/groups` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/page` | page | `/monitoring/api?range=1h` | ApiAnalyticsPage | 62 | 471 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/totals` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/api-analytics.mdx |

### api-docs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-docs/page` | page | `/api/docs` |  | 2 | 4 | admin | 0/18 | user-guide/api-docs.mdx |

### audit

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `audit/failures` | detail | `/admin/audit` | AuditPage | 25 | 79 | admin | 0/18 | administration/security-and-audit.mdx |
| `audit/page` | page | `/admin/audit` | AuditPage | 55 | 368 | admin | 0/18 | administration/security-and-audit.mdx |

### chat

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat/answer` | detail | `/chat/{…}` | ChatAnswer | 22 | 106 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/background` | detail | `/chat` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/composer` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/consent` | detail | `/chat/{…}` | ChatConsentCard | 15 | 54 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/header` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/memory` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/model-issue` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/options` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/page` | page | `/chat` | ChatPage | 84 | 708 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker` | detail | `/chat/{…}` | ChatModelPicker | 9 | 62 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker-busy` | detail | `/chat` | ChatModelPicker | 9 | 62 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/queued` | detail | `/chat/{…}` | ChatAnswer | 23 | 109 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/scope` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/sidebar` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/sources` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/stop` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/think-hint` | detail | `/chat/{…}` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/unseen` | detail | `/chat` | ChatPage | 55 | 428 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/warmup` | detail | `/chat` | ChatAnswer, ChatPage | 55 | 428 | models | 0/18 | user-guide/ai-chat.mdx |
| `chat/welcome` | page | `/chat` | ChatPage | 84 | 708 | workspace | 0/18 | user-guide/ai-chat.mdx |

### chat-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat-analytics/by-model` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/by-user` | detail | `/monitoring/chat` | ChatAnalyticsPage | 28 | 122 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/page` | page | `/monitoring/chat` | ChatAnalyticsPage | 61 | 422 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/totals` | detail | `/monitoring/chat` | ChatUsageView | 19 | 62 | admin | 0/18 | user-guide/chat-analytics.mdx |

### database

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database/page` | page | `/admin/database` | DatabasePage | 56 | 420 | admin | 0/18 | administration/database.mdx |
| `database/postgres-selected` | detail | `/admin/database` | DatabasePage | 22 | 116 | admin | 0/18 | administration/database.mdx |

### database-connections

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database-connections/checks` | detail | `/admin/database-connections` | ConnectorChecks | 16 | 96 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/form` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 37 | 292 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/page` | page | `/admin/database-connections` | DatabaseConnectionsPage | 66 | 577 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/project-databases` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 37 | 292 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/usage` | detail | `/admin/database-connections` | DatabaseConnectionUsage | 16 | 80 | admin | 0/18 | administration/database-connections.mdx |

### deployment

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `deployment/central-brand` | detail | `/admin/diagnostics` | SideNav | 7 | 56 | admin | 0/18 | administration/deployment-modes.mdx |
| `deployment/central-policy` | detail | `/admin/diagnostics` | DiagnosticsPage | 26 | 125 | admin | 0/18 | administration/deployment-modes.mdx |
| `deployment/central-system` | detail | `/admin/diagnostics` | DiagnosticsPage, SourcePolicyPanel | 26 | 125 | admin | 0/18 | administration/deployment-modes.mdx |

### developers

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `developers/credentials` | detail | `/developers` | McpCredentialsPanel | 10 | 29 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/http-api` | detail | `/developers` | DevelopersPage | 23 | 81 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/local` | detail | `/developers` | DevelopersPage | 23 | 81 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/page` | page | `/developers` | DevelopersPage | 57 | 381 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/remote` | detail | `/developers` | DevelopersPage | 23 | 81 | admin | 0/18 | user-guide/integrations.mdx |

### diagnostics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `diagnostics/page` | page | `/admin/diagnostics` | DiagnosticsPage | 56 | 408 | admin | 0/18 | administration/diagnostics.mdx |

### embeddings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `embeddings/catalog-compatibility` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/change-model` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 131 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/downloading` | detail |  | ModelsPage | 71 | 766 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hardware` | page | `/admin/models?tab=hardware` | ModelsPage | 94 | 1047 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-incompatible` | detail | `/admin/models` | HfEmbeddingSection | 27 | 277 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-ok` | detail | `/admin/models` | HfEmbeddingSection | 27 | 277 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-installed` | detail | `/admin/models` | HfEmbeddingSection | 27 | 277 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-search` | detail | `/admin/models` | HfEmbeddingSection | 27 | 277 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/license` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/live-usage` | detail | `/admin/models?tab=hardware` | ModelsPage | 72 | 768 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/model-card` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/page` | page | `/admin/models` | ModelsPage | 94 | 1047 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profile-editor` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profiles` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/projects` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 131 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/use-model` | detail | `/admin/models` | ModelsPage | 71 | 766 | admin | 0/18 | user-guide/models-and-embeddings.mdx |

### explorer

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `explorer/entity` | page | `/explore/entity` | EntityPage | 73 | 470 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/hierarchy` | page | `/explore/hierarchy` | HierarchyPage | 54 | 346 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/page` | page | `/explore` | ExplorePage | 61 | 385 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/table` | page | `/explore/table` | TablePage | 62 | 406 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |

### graph

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `graph/architecture` | page | `/graph/architecture` | GraphExplorerPage | 75 | 512 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/canvas-toolbar` | detail |  | GraphCanvas | 8 | 20 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/cross-project` | page | `/graph/cross-project` | GraphExplorerPage | 75 | 512 | workspace | 0/18 |  |
| `graph/evidence` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/files` | page | `/graph/files` | GraphExplorerPage | 75 | 512 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/knowledge` | page | `/graph/knowledge` | GraphExplorerPage | 75 | 512 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/landing` | page | `/graph` | GraphExplorerPage | 75 | 512 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/mermaid` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/table` | page | `/graph/knowledge` | GraphExplorerPage | 75 | 512 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/toolbar` | detail |  | GraphExplorerView | 36 | 153 | workspace | 0/18 | user-guide/graph-explorer.mdx |

### impact

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `impact/page` | page | `/impact` | ImpactPage | 71 | 450 | workspace | 0/18 | user-guide/impact-analysis.mdx |
| `impact/report` | detail | `/impact?key=` | ImpactReportView | 22 | 83 | workspace | 0/18 | user-guide/impact-analysis.mdx |

### indexing

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `indexing/all-running` | detail | `/indexing` | IndexingPage | 40 | 210 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/diagnostics` | detail | `/indexing?project=eshop` | IndexingPage | 40 | 210 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/now` | detail |  | IndexingPage | 40 | 210 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/page` | page | `/indexing` | IndexingPage | 69 | 491 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run` | page | `/indexing/runs/…` | IndexRunPage | 62 | 485 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-filters` | detail | `/indexing` | IndexingPage | 40 | 210 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-log` | detail | `/indexing/runs/{…}` | IndexRunPage | 32 | 200 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/runs` | detail | `/indexing` | RunsTable | 23 | 68 | admin | 0/18 | user-guide/indexing-jobs.mdx |

### interface

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `interface/collapsed` | page | `/` | Home | 59 | 454 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/language` | detail | `/` | LanguageSwitch | 4 | 14 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/notifications` | detail | `/` | NotificationBell | 15 | 61 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/phone` | detail | `/` | Home | 30 | 338 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/phone-menu` | detail | `/` | Home | 30 | 338 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/search` | page | `/` | Home | 59 | 454 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/shell` | page | `/` | Home | 62 | 455 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/sidenav` | detail | `/` | AppShell | 9 | 69 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/switcher` | detail | `/` | Menu | 5 | 4 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/topbar` | detail | `/` | TopBar | 25 | 257 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/user-menu` | detail | `/` | UserMenu | 8 | 16 | workspace | 0/18 | user-guide/interface.mdx |

### logs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `logs/delete-dialog` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/18 | administration/logs.mdx |
| `logs/email-dialog` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/18 | administration/logs.mdx |
| `logs/entry` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/18 | administration/logs.mdx |
| `logs/filters` | detail | `/admin/logs` | LogsPage | 32 | 144 | admin | 0/18 | administration/logs.mdx |
| `logs/page` | page | `/admin/logs` | LogsPage | 61 | 444 | admin | 0/18 | administration/logs.mdx |
| `logs/security` | page | `/admin/logs` | LogsPage | 61 | 444 | admin | 0/18 | administration/logs.mdx |

### mcp-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `mcp-analytics/breakdowns` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage, RequestAnalyticsView | 28 | 164 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/filters` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 28 | 164 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/page` | page | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 62 | 471 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/sessions` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 28 | 164 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/tools` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/totals` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 18 | 78 | admin | 0/18 | user-guide/mcp-analytics.mdx |

### model-performance

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `model-performance/page` | page | `/monitoring/models` | ModelPerformancePage | 54 | 376 | admin | 0/18 | user-guide/model-performance.mdx |

### monitoring-settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `monitoring-settings/maintenance` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/page` | page | `/admin/monitoring` | MonitoringSettingsPage | 54 | 428 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/retention` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/thresholds` | detail | `/admin/monitoring` | MonitoringSettingsPage | 24 | 146 | admin | 0/18 | administration/monitoring.mdx |

### my-notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-notifications/matrix` | detail | `/account/notifications` | Section | 7 | 16 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/page` | page | `/account/notifications` | MyNotificationsPage | 56 | 390 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-hours` | detail | `/account/notifications` | Section | 5 | 6 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/targets` | detail | `/account/notifications` | Section | 27 | 107 | admin | 0/18 | user-guide/my-notifications.mdx |

### my-usage

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-usage/mcp` | page | `/account/usage` | MyUsagePage | 65 | 491 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/page` | page | `/account/usage` | MyUsagePage | 65 | 491 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/range` | detail | `/account/usage` | MyUsagePage | 32 | 191 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/tokens` | page | `/account/usage` | MyUsagePage | 65 | 491 | admin | 0/18 | user-guide/my-usage.mdx |

### notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `notifications/channel-rules` | detail | `/admin/notifications` | NotificationsPage | 39 | 212 | admin | 0/18 | administration/notifications.mdx |
| `notifications/delivery` | detail | `/admin/notifications` | NotificationsPage | 39 | 212 | admin | 0/18 | administration/notifications.mdx |
| `notifications/email` | detail | `/admin/notifications` | NotificationsPage | 39 | 212 | admin | 0/18 | administration/notifications.mdx |
| `notifications/email-layout` | detail |  |  | 2 | 4 | admin | 0/18 | administration/notifications.mdx |
| `notifications/log` | detail | `/admin/notifications` | NotificationsPage | 39 | 212 | admin | 0/18 | administration/notifications.mdx |
| `notifications/page` | page | `/admin/notifications` | NotificationsPage | 65 | 491 | admin | 0/18 | administration/notifications.mdx |
| `notifications/telegram` | detail | `/admin/notifications` | NotificationsPage | 39 | 212 | admin | 0/18 | administration/notifications.mdx |
| `notifications/types` | detail | `/admin/notifications` | NotificationTypeMatrix | 5 | 15 | admin | 0/18 | administration/notifications.mdx |
| `notifications/webhook-editor` | detail | `/admin/notifications` | NotificationsPage | 39 | 212 | admin | 0/18 | administration/notifications.mdx |
| `notifications/webhooks` | detail | `/admin/notifications` | NotificationsPage | 39 | 212 | admin | 0/18 | administration/notifications.mdx |

### oauth-clients

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `oauth-clients/connection` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent` | detail | `/account/consent?client_id=vscode-mcp&redirect_uri=` | AuthLayout, MainLayout | 48 | 327 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent-dynamic` | detail | `/account/consent?client_id=` | AuthLayout, MainLayout | 48 | 327 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/form` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/list` | detail | `/admin/oauth-clients` | OAuthClientsPage | 23 | 70 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/page` | page | `/admin/oauth-clients` | OAuthClientsPage | 56 | 370 | admin | 0/18 | administration/oauth-clients.mdx |

### observability

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `observability/export` | detail | `/admin/observability` | ObservabilityPage | 25 | 162 | admin | 0/18 | administration/observability.mdx |
| `observability/log-store` | detail | `/admin/observability` | ObservabilityPage | 25 | 162 | admin | 0/18 | administration/observability.mdx |
| `observability/metrics` | detail | `/admin/observability` | ObservabilityPage | 25 | 162 | admin | 0/18 | administration/observability.mdx |
| `observability/page` | page | `/admin/observability` | ObservabilityPage | 55 | 436 | admin | 0/18 | administration/observability.mdx |
| `observability/status-failing` | detail | `/admin/observability` | ObservabilityPage | 25 | 162 | admin | 0/18 | administration/observability.mdx |

### operations

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `operations/health` | detail | `/operations` | OperationsDashboardPage | 25 | 149 | admin | 0/18 | user-guide/operations-dashboard.mdx |
| `operations/kpis` | detail | `/operations` | OperationsDashboardPage | 25 | 149 | admin | 0/18 | user-guide/operations-dashboard.mdx |
| `operations/page` | page | `/operations` | OperationsDashboardPage | 55 | 426 | admin | 0/18 | user-guide/operations-dashboard.mdx |

### overview

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `overview/health` | detail | `/` | Home | 30 | 338 | workspace | 0/18 | user-guide/overview.mdx |
| `overview/page` | page | `/` | Home | 59 | 454 | workspace | 0/18 | user-guide/overview.mdx |

### plugins

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugins/analyzers` | detail | `/admin/plugins` | PluginsPage | 47 | 515 | admin | 0/18 | administration/plugins.mdx |
| `plugins/install-unavailable` | detail | `/admin/plugins` | PluginsPage | 47 | 515 | admin | 0/18 | administration/plugins.mdx |
| `plugins/languages` | detail | `/admin/plugins` | PluginsPage | 47 | 515 | admin | 0/18 | administration/plugins.mdx |
| `plugins/loading` | detail | `/admin/plugins` | PluginsPage | 47 | 515 | admin | 0/18 | administration/plugins.mdx |
| `plugins/page` | page | `/admin/plugins` | PluginsPage | 73 | 796 | admin | 0/18 | administration/plugins.mdx |
| `plugins/publisher-dialog` | detail | `/admin/plugins` | PluginPublisherKeys | 19 | 70 | admin | 0/18 | administration/plugins.mdx |
| `plugins/publishers` | detail | `/admin/plugins` | PluginPublisherKeys | 19 | 70 | admin | 0/18 | administration/plugins.mdx |

### profile

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `profile/recovery-codes` | detail | `/account/profile` | ProfilePage | 37 | 289 | admin | 0/18 | user-guide/signing-in.mdx |
| `profile/security` | detail | `/account/profile` | SignInMethodsSection | 30 | 253 | admin | 0/18 | user-guide/signing-in.mdx |

### projects

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `projects/change-database` | detail | `/projects/gin` | ProjectDatabasePanel | 19 | 118 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/database` | detail | `/projects/gin` | ProjectDatabasePanel | 19 | 118 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/detail` | page | `/projects/fastapi` | ProjectDetailPage | 76 | 704 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/folder` | detail | `/projects/fastapi` | FolderEditor | 16 | 87 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/links` | detail | `/projects/fastapi` | ProjectDetailPage | 52 | 431 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/list` | page | `/projects` | ProjectListPage | 57 | 367 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/quality` | detail | `/projects/eshop/statistics?tab=quality` | ProjectStatisticsPage | 39 | 289 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/range-custom` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 119 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/savebar` | detail | `/projects/fastapi` | ProjectDetailPage | 52 | 431 | workspace | 0/18 |  |
| `projects/savebar-dirty` | detail | `/projects/fastapi` | ProjectDetailPage | 52 | 431 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/statistics` | page | `/projects/eshop/statistics` | ProjectStatisticsPage | 69 | 572 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/structure` | detail | `/projects/eshop` | ProjectStructurePanel | 10 | 35 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/usage` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 22 | 119 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-details` | page | `/projects/new` | ProjectCreatePage | 79 | 781 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-errors` | page | `/projects/new` | ProjectCreatePage | 79 | 781 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-filetypes` | detail | `/projects/new` | ProjectCreatePage | 31 | 252 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-folder` | detail | `/projects/new` | SourceFolderRow | 17 | 89 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-indexing` | page | `/projects/new` | ProjectCreatePage | 62 | 537 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-review` | page | `/projects/new` | ProjectCreatePage | 62 | 537 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-sources` | page | `/projects/new` | ProjectCreatePage | 62 | 537 | workspace | 0/18 | user-guide/projects.mdx |

### release-notes

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `release-notes/new-for-you` | page | `/release-notes` | ReleaseNotesPage | 51 | 373 | admin | 0/18 | user-guide/release-notes.mdx |
| `release-notes/page` | page | `/release-notes` | ReleaseNotesPage | 51 | 373 | workspace | 0/18 | user-guide/release-notes.mdx |

### reports

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `reports/page` | page | `/reports` | ReportsPage | 59 | 394 | admin | 0/18 | user-guide/reports.mdx |
| `reports/tiles` | detail | `/reports` | ReportsPage | 25 | 95 | admin | 0/18 | user-guide/reports.mdx |

### search

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search/document` | page | `/documents` | DocumentPage | 53 | 371 | workspace | 0/18 | user-guide/search.mdx |
| `search/empty` | page | `/search` | SearchPage | 65 | 425 | workspace | 0/18 | user-guide/search.mdx |
| `search/filters` | detail |  | SearchPage | 34 | 126 | workspace | 0/18 | user-guide/search.mdx |
| `search/page` | page | `/search` | SearchPage | 65 | 425 | workspace | 0/18 | user-guide/search.mdx |
| `search/result` | detail |  | SearchResultCard | 4 | 4 | workspace | 0/18 | user-guide/search.mdx |

### search-quality

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search-quality/kpis` | detail | `/monitoring/search` | SearchQualityPage | 31 | 158 | admin | 0/18 | user-guide/search-quality.mdx |
| `search-quality/page` | page | `/monitoring/search` | SearchQualityPage | 80 | 667 | admin | 0/18 | user-guide/search-quality.mdx |
| `search-quality/reference` | detail | `/monitoring/search` | SearchQualityPage | 31 | 158 | admin | 0/18 | user-guide/search-quality.mdx |

### settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `settings/file-types` | detail | `/admin/settings` | SettingsPage | 23 | 222 | admin | 0/18 | administration/settings.mdx |
| `settings/graph` | detail | `/admin/settings` | SettingsPage | 23 | 222 | admin | 0/18 | administration/settings.mdx |
| `settings/indexing` | detail | `/admin/settings` | SettingsPage | 23 | 222 | admin | 0/18 | administration/settings.mdx |
| `settings/page` | page | `/admin/settings` | SettingsPage | 56 | 459 | admin | 0/18 | administration/settings.mdx |
| `settings/privacy` | detail | `/admin/settings` | SettingsPage | 23 | 222 | admin | 0/18 | administration/settings.mdx |
| `settings/search` | detail | `/admin/settings` | SettingsPage | 23 | 222 | admin | 0/18 | administration/settings.mdx |
| `settings/token-analytics` | detail | `/admin/settings` | SettingsPage | 23 | 222 | admin | 0/18 | administration/settings.mdx |
| `settings/validation` | detail | `/admin/settings` | SettingsPage | 23 | 222 | admin | 0/18 | administration/settings.mdx |
| `settings/validation-summary` | detail | `/admin/settings` | ErrorSummary | 5 | 6 | admin | 0/18 | administration/settings.mdx |

### setup

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `setup/administrator` | detail | `/account/setup` | Setup | 25 | 204 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-create` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-token` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/central-administrator` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/central-database` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-createdb` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 96 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-pgvector` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 96 | setup | 0/18 | troubleshooting/pgvector-not-available.mdx |
| `setup/database-sqlite` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/email` | page | `/account/setup/email` | SetupEmail | 29 | 202 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/page` | page | `/account/setup` | Setup | 28 | 178 | setup | 0/18 | getting-started/first-run-setup.mdx, getting-started/quick-start.mdx |
| `setup/postgres-form` | detail | `/account/setup?database=postgresql` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-invalid-name` | detail | `/account/setup?database=postgresql` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-refused` | detail | `/account/setup?database=postgresql` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/recovery-codes` | page | `/account/recovery-codes?setup=1` | RecoveryCodes | 30 | 199 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/token` | detail | `/account/setup` | Setup | 22 | 172 | setup | 0/18 | getting-started/first-run-setup.mdx |

### sign-in

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in/forgot-password` | detail |  | AuthLayout, MainLayout | 62 | 487 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/page` | page | `/account/login` | Login | 29 | 193 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/recover` | detail |  | AuthLayout, MainLayout | 64 | 528 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/recovery-codes` | page | `/account/recovery-codes` | RecoveryCodes | 30 | 199 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor` | detail |  | AuthLayout, MainLayout | 61 | 500 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor-setup` | page | `/account/two-factor/setup` | TwoFactorSetup | 31 | 212 | admin | 0/18 | user-guide/signing-in.mdx |

### sign-in-methods

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in-methods/page` | page | `/admin/sign-in` | SignInPolicyPage | 54 | 384 | admin | 0/18 | administration/sign-in-methods.mdx |
| `sign-in-methods/sms` | detail | `/admin/sign-in` | SignInPolicyPage | 21 | 80 | admin | 0/18 | administration/sign-in-methods.mdx |

### sso

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sso/login` | page | `/account/login` | Login | 29 | 193 | admin | 0/18 | administration/single-sign-on.mdx |

### support

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `support/page` | page | `/support` | SupportPage | 50 | 346 | workspace | 0/18 | user-guide/support.mdx |

### system-monitor

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `system-monitor/cpu` | detail | `/monitoring/system` | CpuPanel | 9 | 71 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/disks` | detail | `/monitoring/system` | DisksPanel | 18 | 88 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu` | detail | `/monitoring/system` | GpuPanel | 14 | 74 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/memory` | detail | `/monitoring/system` | MemoryPanel | 10 | 56 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/network` | detail | `/monitoring/system` | NetworkPanel | 17 | 60 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/page` | page | `/monitoring/system` | SystemMonitorPage | 76 | 604 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/process` | detail | `/monitoring/system` | ProcessPanel | 7 | 53 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/sensors` | detail | `/monitoring/system` | SensorsPanel | 16 | 54 | admin | 0/18 | user-guide/system-monitor.mdx |

### token-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `token-analytics/by-channel` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/collection` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/delete` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/page` | page | `/monitoring/tokens` | TokenAnalyticsPage | 61 | 458 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/stored` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/totals` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 31 | 160 | admin | 0/18 | user-guide/token-analytics.mdx |

### troubleshooting

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `troubleshooting/checks-auth-failed` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-ready` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-refused` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 96 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/gpu-off` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 50 | troubleshooting | 0/18 | troubleshooting/gpu-not-used.mdx |
| `troubleshooting/sign-in-locked` | detail | `/account/login?error=locked` | AuthLayout, MainLayout | 63 | 500 | troubleshooting | 0/18 | troubleshooting/sign-in-problems.mdx |

### updates

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `updates/page` | page | `/admin/updates` | UpdatesPage | 55 | 419 | admin | 0/18 | administration/updates.mdx |
| `updates/security-release` | page | `/admin/updates` | UpdatesPage | 55 | 419 | admin | 0/18 | administration/updates.mdx |
| `updates/settings` | detail | `/admin/updates` | UpdatesPage | 24 | 121 | admin | 0/18 | administration/updates.mdx |

### usage-statistics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `usage-statistics/feature-usage` | detail | `/admin/usage-statistics` | UsageStatisticsPage | 20 | 87 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/page` | page | `/admin/usage-statistics` | UsageStatisticsPage | 53 | 391 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/settings` | detail | `/admin/usage-statistics` | UsageStatisticsExplanation | 14 | 75 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/status` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 14 | 75 | admin | 0/18 | administration/usage-statistics.mdx |

### users

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `users/accounts` | detail | `/admin/users` | Section | 5 | 6 | admin | 0/18 | administration/users-and-access.mdx |
| `users/edit-user` | detail | `/admin/users` | UsersPage | 33 | 140 | admin | 0/18 | administration/users-and-access.mdx |
| `users/new-user` | detail | `/admin/users` | UsersPage | 33 | 140 | admin | 0/18 | administration/users-and-access.mdx |
| `users/page` | page | `/admin/users` | UsersPage | 59 | 423 | admin | 0/18 | administration/users-and-access.mdx |
| `users/permissions` | detail | `/admin/users` | UsersPage | 33 | 140 | admin | 0/18 | administration/users-and-access.mdx |
| `users/sign-in-methods` | detail | `/admin/users` | Section | 33 | 140 | admin | 0/18 | administration/users-and-access.mdx |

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
| MyUsagePage | `my-usage/mcp`, `my-usage/page`, `my-usage/range`, `my-usage/tokens` |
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
| SettingsPage | `settings/file-types`, `settings/graph`, `settings/indexing`, `settings/page`, `settings/privacy`, `settings/search`, `settings/token-analytics`, `settings/validation` |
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
| TokenAnalyticsPage | `token-analytics/by-channel`, `token-analytics/collection`, `token-analytics/delete`, `token-analytics/page`, `token-analytics/stored`, `token-analytics/totals` |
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
| App | 271 |
| Routes | 271 |
| Icon | 269 |
| Button | 254 |
| FrameSweep | 254 |
| Callout | 239 |
| Badge | 235 |
| BrandWordmark | 201 |
| Section | 201 |
| BrandedPageTitle | 197 |
| ErrorState | 190 |
| LogoProgress | 186 |
| Orbit | 185 |
| StatusChip | 185 |
| Skeleton | 178 |
| Checkbox | 171 |
| PageHeader | 156 |
| TextField | 156 |
| Card | 152 |
| EmptyState | 152 |
| Pagination | 144 |
| Select | 144 |
| SelectOption | 144 |
| DataTable | 141 |
| SortHeader | 141 |
| Dialog | 138 |
| IndexScan | 136 |
| CopyButton | 133 |
| Menu | 126 |
| MenuItem | 126 |
| CodeBlock | 105 |
| BrandMark | 100 |
| RadioCards | 97 |
| Kbd | 95 |
| Drawer | 93 |
| LanguageSwitch | 85 |
| MadeInSwitzerland | 84 |
| Avatar | 82 |
| NumberField | 82 |
| TabBar | 82 |
| TabPanel | 82 |
| Tabs | 82 |
| SideNav | 77 |
| TopBarSettingsDialog | 77 |
| UserMenu | 77 |
| AppShell | 76 |
| Breadcrumbs | 76 |
| GlobalSearch | 76 |
| HelpLink | 76 |
| Highlight | 76 |
| InstanceCard | 76 |
| NotificationBell | 76 |
| SystemIndicator | 76 |
| ThemeToggle | 76 |
| TopBar | 76 |
| ConfirmHost | 75 |
| MainLayout | 75 |
| ProjectSwitcher | 75 |
| ToastHost | 75 |
| WhatsNewNotice | 75 |
| SegmentedControl | 70 |
| ErrorSummary | 67 |
| StatTile | 62 |
| RowAction | 47 |
| RowActions | 47 |
| LineChart | 44 |
| Breathe | 40 |
| ProgressBar | 37 |
| SearchField | 35 |
| Truncated | 35 |
| FilterChip | 34 |
| PgvectorSetupGuide | 34 |
| ConnectorChecks | 32 |
| RunStatusChip | 31 |
| InfoHint | 29 |
| Tooltip | 29 |
| StorageBadge | 28 |
| TimeRangePicker | 28 |
| BarList | 27 |
| UsageStatisticsExplanation | 27 |
| Assemble | 23 |
| Setup | 23 |
| ThinkingShimmer | 23 |
| TypingIndicator | 23 |
| UsageStatisticsSetupOption | 23 |
| BarChart | 22 |
| EmbeddingModelPicker | 22 |
| AttachmentCard | 21 |
| LiveDeviceMark | 21 |
| ModelLoadProgressBar | 21 |
| ModelStateChip | 21 |
| ModelWarmupMeter | 21 |
| Disclosure | 20 |
| NpuPluginDialog | 19 |
| RequestAnalyticsView | 19 |
| SourceRef | 19 |
| AssistantMark | 18 |
| AttachmentList | 18 |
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
| ChatConversationState | 15 |
| ChatMemoryEditor | 15 |
| ChatModelChip | 15 |
| ChatModelIssue | 15 |
| ChatOptionRow | 15 |
| ChatPage | 15 |
| ChatSources | 15 |
| ChatThinkHint | 15 |
| ChatThinkToggle | 15 |
| HfSearchStart | 15 |
| IndexProgressView | 15 |
| IndexingServerUse | 15 |
| LiveIndexingOverall | 15 |
| TokenBudgetMeter | 15 |
| AuthLayout | 14 |
| BrandLogo | 14 |
| EmbeddingSpeedBlock | 14 |
| EmbeddingSpeedEstimate | 14 |
| HfEmbeddingChecks | 14 |
| HfEmbeddingHitCard | 14 |
| HfEmbeddingSection | 14 |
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
| ModelResourceLimits | 11 |
| ModelResourceLimitsDialog | 11 |
| ActivityList | 10 |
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
| ModelsPage | 10 |
| NpuAccelerationPanel | 10 |
| SourcePolicyPanel | 10 |
| TestOutcome | 10 |
| TokenUsageSummaryView | 10 |

## Not valid

| Screenshot | Variants | Status | Reason |
|---|---|---|---|
| `ai-models/card-generating` | all | outdated | changed: code, style, text |
| `ai-models/card-idle` | all | outdated | changed: code, style, text |
| `ai-models/card-loading` | all | outdated | changed: code, style, text |
| `ai-models/card-pinned` | all | outdated | changed: code, style, text |
| `ai-models/events` | all | outdated | changed: code, style, text |
| `ai-models/gpu-panel` | all | outdated | changed: code |
| `ai-models/model-editor` | all | outdated | changed: code |
| `ai-models/status` | all | outdated | changed: code, style, text |
| `ai-models/totals` | all | outdated | changed: code, style, text |
| `api-access/create` | all | outdated | changed: code, style, text |
| `api-access/list` | all | outdated | changed: code, style, text |
| `api-access/page` | all | outdated | changed: code, style, text |
| `api-access/secret` | all | outdated | changed: code, style, text |
| `api-analytics/charts` | all | outdated | changed: code, capture |
| `api-analytics/custom-range` | all | outdated | changed: code, style, text, capture |
| `api-analytics/filters` | all | outdated | changed: code, style, text, capture |
| `api-analytics/groups` | all | outdated | changed: code, capture |
| `api-analytics/page` | all | outdated | changed: code, style, text, capture |
| `api-analytics/totals` | all | outdated | changed: code, capture |
| `api-docs/page` | all | outdated | changed: code |
| `audit/failures` | all | outdated | changed: code, style, text |
| `audit/page` | all | outdated | changed: code, style, text |
| `chat-analytics/by-model` | all | outdated | changed: code, capture |
| `chat-analytics/by-user` | all | outdated | changed: code, style, text, capture |
| `chat-analytics/page` | all | outdated | changed: code, style, text, capture |
| `chat-analytics/totals` | all | outdated | changed: code, capture |
| `chat/answer` | all | outdated | changed: code, style, text |
| `chat/background` | all | outdated | changed: code, style, text |
| `chat/composer` | all | outdated | changed: code, style, text |
| `chat/consent` | all | outdated | changed: code, style, text |
| `chat/header` | all | outdated | changed: code, style, text |
| `chat/memory` | all | outdated | changed: code, style, text |
| `chat/model-issue` | all | outdated | changed: code, style, text |
| `chat/options` | all | outdated | changed: code, style, text |
| `chat/page` | all | outdated | changed: code, style, text |
| `chat/picker` | all | outdated | changed: code, text |
| `chat/picker-busy` | all | outdated | changed: code, text |
| `chat/queued` | all | outdated | changed: code, style, text |
| `chat/scope` | all | outdated | changed: code, style, text |
| `chat/sidebar` | all | outdated | changed: code, style, text |
| `chat/sources` | all | outdated | changed: code, style, text |
| `chat/stop` | all | outdated | changed: code, style, text |
| `chat/think-hint` | all | outdated | changed: code, style, text |
| `chat/unseen` | all | outdated | changed: code, style, text |
| `chat/warmup` | all | outdated | changed: code, style, text |
| `chat/welcome` | all | outdated | changed: code, style, text |
| `database-connections/checks` | all | outdated | changed: code, text |
| `database-connections/form` | all | outdated | changed: code, style, text |
| `database-connections/page` | all | outdated | changed: code, style, text |
| `database-connections/project-databases` | all | outdated | changed: code, style, text |
| `database-connections/usage` | all | outdated | changed: code |
| `database/page` | all | outdated | changed: code, style, text |
| `database/postgres-selected` | all | outdated | changed: code, style, text |
| `deployment/central-brand` | all | outdated | changed: code, text |
| `deployment/central-policy` | all | outdated | changed: code, style, text |
| `deployment/central-system` | all | outdated | changed: code, style, text |
| `developers/credentials` | all | outdated | changed: code, text |
| `developers/http-api` | all | outdated | changed: code, style, text |
| `developers/local` | all | outdated | changed: code, style, text |
| `developers/page` | all | outdated | changed: code, style, text |
| `developers/remote` | all | outdated | changed: code, style, text |
| `diagnostics/page` | all | outdated | changed: code, style, text |
| `embeddings/catalog-compatibility` | all | outdated | changed: code, style, text |
| `embeddings/change-model` | all | outdated | changed: code, style, capture |
| `embeddings/downloading` | all | outdated | changed: code, style, text, capture |
| `embeddings/hardware` | all | outdated | changed: code, style, text |
| `embeddings/hf-check-incompatible` | all | outdated | changed: code, style, text |
| `embeddings/hf-check-ok` | all | outdated | changed: code, style, text |
| `embeddings/hf-installed` | all | outdated | changed: code, style, text |
| `embeddings/hf-search` | all | outdated | changed: code, style, text |
| `embeddings/license` | all | outdated | changed: code, style, text, capture |
| `embeddings/live-usage` | all | outdated | changed: code, style, text |
| `embeddings/model-card` | all | outdated | changed: code, style, text, capture |
| `embeddings/page` | all | outdated | changed: code, style, text, capture |
| `embeddings/profile-editor` | all | outdated | changed: code, style, text, capture |
| `embeddings/profiles` | all | outdated | changed: code, style, text, capture |
| `embeddings/projects` | all | outdated | changed: code, style, capture |
| `embeddings/use-model` | all | outdated | changed: code, style, text, capture |
| `explorer/entity` | all | outdated | changed: code, style, text |
| `explorer/hierarchy` | all | outdated | changed: code, style, text |
| `explorer/page` | all | outdated | changed: code, style, text |
| `explorer/table` | all | outdated | changed: code, style, text |
| `graph/architecture` | all | outdated | changed: code, style, text |
| `graph/canvas-toolbar` | all | outdated | changed: code, text |
| `graph/cross-project` | all | outdated | changed: code, style, text |
| `graph/evidence` | all | outdated | changed: code, text |
| `graph/files` | all | outdated | changed: code, style, text |
| `graph/knowledge` | all | outdated | changed: code, style, text |
| `graph/landing` | all | outdated | changed: code, style, text |
| `graph/mermaid` | all | outdated | changed: code, text |
| `graph/table` | all | outdated | changed: code, style, text |
| `graph/toolbar` | all | outdated | changed: code, text |
| `impact/page` | all | outdated | changed: code, style, text |
| `impact/report` | all | outdated | changed: code |
| `indexing/all-running` | all | outdated | changed: code, style, text |
| `indexing/diagnostics` | all | outdated | changed: code, style, text, capture |
| `indexing/now` | all | outdated | changed: code, style, text, capture |
| `indexing/page` | all | outdated | changed: code, style, text, capture |
| `indexing/run` | all | outdated | changed: code, style, text, capture |
| `indexing/run-filters` | all | outdated | changed: code, style, text, capture |
| `indexing/run-log` | all | outdated | changed: code, style, text, capture |
| `indexing/runs` | all | outdated | changed: code, style, capture |
| `interface/collapsed` | all | outdated | changed: code, style, text |
| `interface/language` | all | outdated | changed: code, text |
| `interface/notifications` | all | outdated | changed: code, text |
| `interface/phone` | all | outdated | changed: code, style, text |
| `interface/phone-menu` | all | outdated | changed: code, style, text |
| `interface/search` | all | outdated | changed: code, style, text |
| `interface/shell` | all | outdated | changed: code, style, text |
| `interface/sidenav` | all | outdated | changed: code, style, text |
| `interface/switcher` | all | outdated | changed: code, style |
| `interface/topbar` | all | outdated | changed: code, style, text |
| `interface/user-menu` | all | outdated | changed: code, style, text |
| `logs/delete-dialog` | all | outdated | changed: code, style, text |
| `logs/email-dialog` | all | outdated | changed: code, style, text |
| `logs/entry` | all | outdated | changed: code, style, text |
| `logs/filters` | all | outdated | changed: code, style, text |
| `logs/page` | all | outdated | changed: code, style, text |
| `logs/security` | all | outdated | changed: code, style, text |
| `mcp-analytics/breakdowns` | all | outdated | changed: code, style, text, capture |
| `mcp-analytics/filters` | all | outdated | changed: code, style, text, capture |
| `mcp-analytics/page` | all | outdated | changed: code, style, text, capture |
| `mcp-analytics/sessions` | all | outdated | changed: code, style, text, capture |
| `mcp-analytics/tools` | all | outdated | changed: code, capture |
| `mcp-analytics/totals` | all | outdated | changed: code, capture |
| `model-performance/page` | all | outdated | changed: code, style, text, capture |
| `monitoring-settings/maintenance` | all | outdated | changed: code, style, text |
| `monitoring-settings/page` | all | outdated | changed: code, style, text |
| `monitoring-settings/retention` | all | outdated | changed: code, style, text |
| `monitoring-settings/thresholds` | all | outdated | changed: code, style, text |
| `my-notifications/matrix` | all | outdated | changed: code, capture |
| `my-notifications/page` | all | outdated | changed: code, style, text, capture |
| `my-notifications/quiet-hours` | all | outdated | changed: code, capture |
| `my-notifications/targets` | all | outdated | changed: code, style, text, capture |
| `my-usage/mcp` | all | outdated | changed: code, style, text, capture |
| `my-usage/page` | all | outdated | changed: code, style, text, capture |
| `my-usage/range` | all | outdated | changed: code, style, text, capture |
| `my-usage/tokens` | all | missing | not generated yet |
| `notifications/channel-rules` | all | outdated | changed: code, style, text |
| `notifications/delivery` | all | outdated | changed: code, style, text |
| `notifications/email` | all | outdated | changed: code, style, text |
| `notifications/email-layout` | all | outdated | changed: code |
| `notifications/log` | all | outdated | changed: code, style, text |
| `notifications/page` | all | outdated | changed: code, style, text |
| `notifications/telegram` | all | outdated | changed: code, style, text |
| `notifications/types` | all | outdated | changed: code |
| `notifications/webhook-editor` | all | outdated | changed: code, style, text |
| `notifications/webhooks` | all | outdated | changed: code, style, text |
| `oauth-clients/connection` | all | outdated | changed: code, style, text |
| `oauth-clients/consent` | all | outdated | changed: code, style, text |
| `oauth-clients/consent-dynamic` | all | outdated | changed: code, style, text |
| `oauth-clients/form` | all | outdated | changed: code, style, text |
| `oauth-clients/list` | all | outdated | changed: code, style, text |
| `oauth-clients/page` | all | outdated | changed: code, style, text |
| `observability/export` | all | outdated | changed: code, style, text |
| `observability/log-store` | all | outdated | changed: code, style, text |
| `observability/metrics` | all | outdated | changed: code, style, text |
| `observability/page` | all | outdated | changed: code, style, text |
| `observability/status-failing` | all | outdated | changed: code, style, text |
| `operations/health` | all | outdated | changed: code, style, text, capture |
| `operations/kpis` | all | outdated | changed: code, style, text, capture |
| `operations/page` | all | outdated | changed: code, style, text, capture |
| `overview/health` | all | outdated | changed: code, style, text |
| `overview/page` | all | outdated | changed: code, style, text |
| `plugins/analyzers` | all | outdated | changed: code, style, text |
| `plugins/install-unavailable` | all | outdated | changed: code, style, text |
| `plugins/languages` | all | outdated | changed: code, style, text |
| `plugins/loading` | all | outdated | changed: code, style, text |
| `plugins/page` | all | outdated | changed: code, style, text |
| `plugins/publisher-dialog` | all | outdated | changed: code, text |
| `plugins/publishers` | all | outdated | changed: code, text |
| `profile/recovery-codes` | all | outdated | changed: code, style, text |
| `profile/security` | all | outdated | changed: code, style, text |
| `projects/change-database` | all | outdated | changed: code, text |
| `projects/database` | all | outdated | changed: code, text |
| `projects/detail` | all | outdated | changed: code, style, text |
| `projects/folder` | all | outdated | changed: code, text |
| `projects/links` | all | outdated | changed: code, style, text |
| `projects/list` | all | outdated | changed: code, style, text |
| `projects/quality` | all | outdated | changed: code, style, text |
| `projects/range-custom` | all | outdated | changed: code, text |
| `projects/savebar` | all | outdated | changed: code, style, text |
| `projects/savebar-dirty` | all | outdated | changed: code, style, text |
| `projects/statistics` | all | outdated | changed: code, style, text |
| `projects/structure` | all | outdated | changed: code, text |
| `projects/usage` | all | outdated | changed: code, text |
| `projects/wizard-details` | all | outdated | changed: code, style, text |
| `projects/wizard-errors` | all | outdated | changed: code, style, text |
| `projects/wizard-filetypes` | all | outdated | changed: code, style, text |
| `projects/wizard-folder` | all | outdated | changed: code, text |
| `projects/wizard-indexing` | all | outdated | changed: code, style, text |
| `projects/wizard-review` | all | outdated | changed: code, style, text |
| `projects/wizard-sources` | all | outdated | changed: code, style, text |
| `release-notes/new-for-you` | all | outdated | changed: code, style, text |
| `release-notes/page` | all | outdated | changed: code, style, text |
| `reports/page` | all | outdated | changed: code, style, text, capture |
| `reports/tiles` | all | outdated | changed: code, style, text, capture |
| `search-quality/kpis` | all | outdated | changed: code, style, text, capture |
| `search-quality/page` | all | outdated | changed: code, style, text, capture |
| `search-quality/reference` | all | outdated | changed: code, style, text, capture |
| `search/document` | all | outdated | changed: code, style, text |
| `search/empty` | all | outdated | changed: code, style, text |
| `search/filters` | all | outdated | changed: code, style, text |
| `search/page` | all | outdated | changed: code, style, text |
| `search/result` | all | outdated | changed: code |
| `settings/file-types` | all | outdated | changed: code, style, text, capture |
| `settings/graph` | all | outdated | changed: code, style, text, capture |
| `settings/indexing` | all | outdated | changed: code, style, text, capture |
| `settings/page` | all | outdated | changed: code, style, text, capture |
| `settings/privacy` | all | outdated | changed: code, style, text, capture |
| `settings/search` | all | outdated | changed: code, style, text, capture |
| `settings/token-analytics` | all | missing | not generated yet |
| `settings/validation` | all | outdated | changed: code, style, text, capture |
| `settings/validation-summary` | all | outdated | changed: code, capture |
| `setup/administrator` | all | outdated | changed: code, style, text |
| `setup/administrator-create` | all | outdated | changed: code, style, text |
| `setup/administrator-token` | all | outdated | changed: code, style, text |
| `setup/central-administrator` | all | outdated | changed: code, style, text |
| `setup/central-database` | all | outdated | changed: code, style, text |
| `setup/checks-no-createdb` | all | outdated | changed: code, text |
| `setup/checks-no-pgvector` | all | outdated | changed: code, text |
| `setup/database-sqlite` | all | outdated | changed: code, style, text |
| `setup/email` | all | outdated | changed: code, text |
| `setup/page` | all | outdated | changed: code, text |
| `setup/postgres-form` | all | outdated | changed: code, style, text |
| `setup/postgres-invalid-name` | all | outdated | changed: code, style, text |
| `setup/postgres-refused` | all | outdated | changed: code, style, text |
| `setup/recovery-codes` | all | outdated | changed: code, text |
| `setup/token` | all | outdated | changed: code, style, text |
| `sign-in-methods/page` | all | outdated | changed: code, style, text |
| `sign-in-methods/sms` | all | outdated | changed: code, style, text |
| `sign-in/forgot-password` | all | outdated | changed: code, style, text |
| `sign-in/page` | all | outdated | changed: code, text |
| `sign-in/recover` | all | outdated | changed: code, style, text |
| `sign-in/recovery-codes` | all | outdated | changed: code, text |
| `sign-in/two-factor` | all | outdated | changed: code, style, text |
| `sign-in/two-factor-setup` | all | outdated | changed: code, text |
| `sso/login` | all | outdated | changed: code, text |
| `support/page` | all | outdated | changed: code, style, text |
| `system-monitor/cpu` | all | outdated | changed: code, capture |
| `system-monitor/disks` | all | outdated | changed: code, style, capture |
| `system-monitor/gpu` | all | outdated | changed: code, style, text, capture |
| `system-monitor/memory` | all | outdated | changed: code, style, capture |
| `system-monitor/network` | all | outdated | changed: code, capture |
| `system-monitor/page` | all | outdated | changed: code, style, text, capture |
| `system-monitor/process` | all | outdated | changed: code, capture |
| `system-monitor/sensors` | all | outdated | changed: code, capture |
| `token-analytics/by-channel` | all | missing | not generated yet |
| `token-analytics/collection` | all | missing | not generated yet |
| `token-analytics/delete` | all | missing | not generated yet |
| `token-analytics/page` | all | missing | not generated yet |
| `token-analytics/stored` | all | missing | not generated yet |
| `token-analytics/totals` | all | missing | not generated yet |
| `troubleshooting/checks-auth-failed` | all | outdated | changed: code, text |
| `troubleshooting/checks-ready` | all | outdated | changed: code, text |
| `troubleshooting/checks-refused` | all | outdated | changed: code, text |
| `troubleshooting/gpu-off` | all | outdated | changed: code |
| `troubleshooting/sign-in-locked` | all | outdated | changed: code, style, text |
| `updates/page` | all | outdated | changed: code, style, text |
| `updates/security-release` | all | outdated | changed: code, style, text |
| `updates/settings` | all | outdated | changed: code, style, text |
| `usage-statistics/feature-usage` | all | outdated | changed: code, style, text |
| `usage-statistics/page` | all | outdated | changed: code, style, text |
| `usage-statistics/settings` | all | outdated | changed: code, text |
| `usage-statistics/status` | all | outdated | changed: code, text |
| `users/accounts` | all | outdated | changed: code |
| `users/edit-user` | all | outdated | changed: code, style, text |
| `users/new-user` | all | outdated | changed: code, style, text |
| `users/page` | all | outdated | changed: code, style, text |
| `users/permissions` | all | outdated | changed: code, style, text |
| `users/sign-in-methods` | all | outdated | changed: code, style, text |
