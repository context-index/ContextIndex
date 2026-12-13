# Screenshot index

<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

491 screenshots, 8784 variants (9 languages: en, de, ar (RTL), tr, fr, es, it, pt, el; themes: light, dark). Images: branch `{registry.Storage.Branch}`, `{registry.Storage.Pattern}`; metadata: `docs-site/src/data/screenshots.json`. Sources scanned at `5cd9e39e`.

| Status | Variants |
|---|---|
| valid | 7391 |
| outdated | 1063 |
| missing | 54 |
| failed | 276 |

How to read this: every screenshot has a stable id `<area>/<name>` (the site's `<Screenshot name>` and the image file stem). *Primary* are the components the capture target resolves to; *in picture* counts every component rendered in it, shared ones included. A change to any of them, to the style rules and design tokens they use, or to their strings in a language, marks exactly the affected variants outdated (`media status`, `media affected`). Details per screenshot: `media deps <id>`.

## Screenshots by area

### ai-models

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `ai-models/accelerators` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 18/18 |  |
| `ai-models/card-generating` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 81 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-idle` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 98 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-loading` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 92 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-pinned` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 111 | models | 18/18 | developer-guide/documentation.md, user-guide/local-ai-models.mdx |
| `ai-models/catalog-activate` | detail | `/admin/ai-models?tab=installed` | AiModelsPage | 67 | 99 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/catalog-entry` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 87 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/catalog-vision` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 64 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/chat-defaults` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 28 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool` | detail | `/admin/ai-models#hardware` | PluginDevicePoolSection | 13 | 45 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool-save-bar` | detail | `/admin/ai-models#hardware` | AiModelsPage | 67 | 7 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool-selection` | detail | `/admin/ai-models#hardware` | PluginDevicePoolSection | 13 | 54 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/endpoints` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 28 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/energy-schedules` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 63 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/events` | page | `/admin/ai-models/events` | AiModelEventsPage | 74 | 176 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/gpu-panel` | detail | `/admin/ai-models?tab=loaded` | GpuAccelerationStatus | 10 | 35 | models | 18/18 | troubleshooting/gpu-not-used.mdx, user-guide/local-ai-models.mdx |
| `ai-models/hf-license` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 94 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/hf-search` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 73 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/installed-licences` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 6 | models | 18/18 |  |
| `ai-models/license-dialog` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 37 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/memory-settings` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 27 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/model-editor` | detail | `/admin/ai-models?tab=loaded` | RuntimeSettingsFields | 21 | 34 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/nvidia-vulkan` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 18/18 |  |
| `ai-models/offline` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 13 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/project-models` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 24 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/remote-consent` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 18 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/search-filters` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 25 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/settings-save-bar` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 7 | models | 18/18 |  |
| `ai-models/status` | page | `/admin/ai-models` | AiModelsPage | 107 | 306 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/tab-find` | page | `/admin/ai-models?tab=find` | AiModelsPage | 107 | 244 | models | 18/18 |  |
| `ai-models/tab-installed` | page | `/admin/ai-models?tab=installed` | AiModelsPage | 107 | 241 | models | 18/18 |  |
| `ai-models/tab-loaded` | page | `/admin/ai-models?tab=loaded` | AiModelsPage | 107 | 302 | models | 18/18 |  |
| `ai-models/tab-settings` | page | `/admin/ai-models?tab=settings` | AiModelsPage | 107 | 423 | models | 18/18 |  |
| `ai-models/totals` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 20 | 38 | models | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/vulkan-driver` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 18/18 |  |
| `ai-models/web-consent` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 15 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `ai-models/web-search` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 44 | admin | 18/18 | user-guide/local-ai-models.mdx |

### api-access

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-access/create` | detail | `/account/api-keys` | ApiKeysPage | 33 | 36 | admin | 18/18 | user-guide/api-access.mdx |
| `api-access/list` | detail | `/account/api-keys` | ApiKeysPage | 33 | 46 | admin | 18/18 | user-guide/api-access.mdx |
| `api-access/page` | page | `/account/api-keys` | ApiKeysPage | 74 | 209 | admin | 18/18 | user-guide/api-access.mdx |
| `api-access/secret` | detail | `/account/api-keys` | ApiKeysPage | 33 | 9 | admin | 18/18 | user-guide/api-access.mdx |

### api-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-analytics/charts` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 40 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/custom-range` | detail | `/monitoring/api?range=1h` | SystemMonitorPage | 58 | 31 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/filters` | detail | `/monitoring/api?range=1h` | ApiAnalyticsPage | 62 | 57 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/groups` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 21 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/page` | page | `/monitoring/api?range=1h` | ApiAnalyticsPage | 106 | 252 | admin | 10/18 | user-guide/api-analytics.mdx |
| `api-analytics/totals` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 26 | admin | 18/18 | user-guide/api-analytics.mdx |

### api-docs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-docs/page` | page | `/api/docs` |  | 2 | 116 | admin | 10/18 | user-guide/api-docs.mdx |

### audit

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `audit/failures` | detail | `/admin/audit` | AuditPage | 28 | 77 | admin | 18/18 | administration/security-and-audit.mdx |
| `audit/page` | page | `/admin/audit` | AuditPage | 72 | 248 | admin | 10/18 | administration/security-and-audit.mdx |

### chat

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat/answer` | detail | `/chat/{…}` | ChatAnswer | 28 | 25 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/background` | detail | `/chat` | ChatPage | 58 | 10 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/composer` | detail | `/chat/{…}` | ChatPage | 58 | 50 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/consent` | detail | `/chat/{…}` | ChatConsentCard | 15 | 18 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/header` | detail | `/chat/{…}` | ChatPage | 58 | 3 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/memory` | detail | `/chat/{…}` | ChatPage | 58 | 37 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/model-issue` | detail | `/chat/{…}` | ChatPage | 58 | 53 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/options` | detail | `/chat/{…}` | ChatPage | 58 | 29 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/page` | page | `/chat` | ChatPage | 101 | 213 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/picker` | detail | `/chat/{…}` | ChatModelPicker | 10 | 16 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/picker-busy` | detail | `/chat` | ChatModelPicker | 10 | 14 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/picker-vision` | detail | `/chat/{…}` | ChatModelPicker | 10 | 71 | workspace | 18/18 |  |
| `chat/queued` | detail | `/chat/{…}` | ChatAnswer | 29 | 14 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/scope` | detail | `/chat/{…}` | ChatPage | 58 | 22 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/sidebar` | detail | `/chat/{…}` | ChatPage | 58 | 7 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/sources` | detail | `/chat/{…}` | ChatPage | 58 | 34 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/stop` | detail | `/chat/{…}` | ChatPage | 58 | 41 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/think-hint` | detail | `/chat/{…}` | ChatPage | 58 | 51 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/unseen` | detail | `/chat` | ChatPage | 58 | 8 | workspace | 18/18 | user-guide/ai-chat.mdx |
| `chat/warmup` | detail | `/chat` | ChatAnswer, ChatPage | 58 | 39 | models | 18/18 | user-guide/ai-chat.mdx |
| `chat/welcome` | page | `/chat` | ChatPage | 101 | 218 | workspace | 18/18 | user-guide/ai-chat.mdx |

### chat-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat-analytics/by-model` | detail | `/monitoring/chat` | ChatUsageView | 21 | 26 | admin | 18/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/by-user` | detail | `/monitoring/chat` | ChatAnalyticsPage | 30 | 29 | admin | 18/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/page` | page | `/monitoring/chat` | ChatAnalyticsPage | 105 | 218 | admin | 10/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/totals` | detail | `/monitoring/chat` | ChatUsageView | 21 | 31 | admin | 18/18 | user-guide/chat-analytics.mdx |

### client-agents

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `client-agents/account-approve` | page |  | Home | 78 | 530 | admin | 14/18 | user-guide/client-agent.mdx |
| `client-agents/account-code` | detail | `/account/agent` | ClientAgentPage | 37 | 139 | admin | 14/18 | user-guide/client-agent.mdx |
| `client-agents/account-page` | page | `/account/agent` | ClientAgentPage | 76 | 487 | admin | 14/18 | user-guide/client-agent.mdx |
| `client-agents/admin-areas` | page | `/admin/client-agents?tab=areas` | ClientAgentsPage | 88 | 635 | admin | 14/18 | administration/client-agents.mdx |
| `client-agents/admin-devices` | page | `/admin/client-agents?tab=devices` | ClientAgentsPage | 88 | 635 | admin | 14/18 | administration/client-agents.mdx |
| `client-agents/admin-diagnostics` | detail | `/admin/client-agents?tab=devices` | ClientAgentsPage | 49 | 294 | admin | 14/18 | administration/client-agents.mdx |
| `client-agents/admin-downloads` | page | `/admin/client-agents?tab=downloads` | ClientAgentsPage | 88 | 635 | admin | 12/18 | administration/client-agents.mdx |
| `client-agents/admin-notice` | page | `/admin/client-agents` | ClientAgentsPage | 88 | 635 | admin | 14/18 | administration/client-agents.mdx |
| `client-agents/admin-policy` | page | `/admin/client-agents?tab=policy` | ClientAgentsPage | 88 | 635 | admin | 14/18 | administration/client-agents.mdx |
| `client-agents/admin-policy-notifications` | detail | `/admin/client-agents?tab=policy` | ClientAgentsPage | 49 | 294 | admin | 14/18 |  |

### dark-mode

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `dark-mode/dialog-done` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 9/9 |  |
| `dark-mode/dialog-ready` | detail | `/` | DarkModePluginDialog | 11 | 48 | admin | 9/9 |  |
| `dark-mode/overview` | page | `/` | Home | 78 | 274 | admin | 18/18 | plugins/dark-mode.mdx |
| `dark-mode/theme-switch` | detail | `/` | ThemeToggle | 64 | 2 | admin | 18/18 | plugins/dark-mode.mdx |

### database

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database/page` | page | `/admin/database` | DatabasePage | 72 | 178 | admin | 10/18 | administration/database.mdx |
| `database/postgres-selected` | detail | `/admin/database` | DatabasePage | 25 | 47 | admin | 18/18 | administration/database.mdx |
| `database/save-bar` | detail | `/admin/database` | DatabasePage | 25 | 4 | admin | 18/18 |  |

### database-connections

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database-connections/checks` | detail | `/admin/database-connections` | ConnectorChecks | 16 | 65 | admin | 18/18 | administration/database-connections.mdx |
| `database-connections/defaults-save-bar` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 6 | admin | 18/18 |  |
| `database-connections/form` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 121 | admin | 18/18 | administration/database-connections.mdx |
| `database-connections/orphan-pending` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 306 | admin | 18/18 |  |
| `database-connections/page` | page | `/admin/database-connections` | DatabaseConnectionsPage | 82 | 330 | admin | 10/18 | administration/database-connections.mdx |
| `database-connections/project-databases` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 35 | admin | 18/18 | administration/database-connections.mdx |
| `database-connections/save-bar` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 4 | admin | 18/18 |  |
| `database-connections/usage` | detail | `/admin/database-connections` | DatabaseConnectionUsage | 18 | 32 | admin | 18/18 | administration/database-connections.mdx |

### deployment

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `deployment/central-brand` | detail | `/admin/diagnostics` | SideNav | 7 | 5 | admin | 18/18 | administration/deployment-modes.mdx |
| `deployment/central-policy` | detail | `/admin/diagnostics` | DiagnosticsPage | 28 | 10 | admin | 18/18 | administration/deployment-modes.mdx |
| `deployment/central-system` | detail | `/admin/diagnostics` | DiagnosticsPage, SourcePolicyPanel | 28 | 81 | admin | 18/18 | administration/deployment-modes.mdx |

### developers

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `developers/credentials` | detail | `/developers?tab=local` | McpCredentialsPanel | 13 | 24 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/http-api` | detail | `/developers?tab=local` | DevelopersPage | 27 | 17 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/local` | detail | `/developers?tab=local` | DevelopersPage | 27 | 48 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/page` | page | `/developers` | DevelopersPage | 75 | 224 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/remote` | detail | `/developers?tab=local` | DevelopersPage | 40 | 35 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/tab-api` | detail | `/developers?tab=local` | DevelopersPage | 27 | 20 | admin | 18/18 |  |
| `developers/tab-cli` | detail | `/developers?tab=local` | DevelopersPage | 27 | 31 | admin | 18/18 |  |
| `developers/tab-local` | detail | `/developers?tab=local` | DevelopersPage | 27 | 76 | admin | 18/18 |  |
| `developers/tab-remote` | detail | `/developers?tab=local` | DevelopersPage | 40 | 84 | admin | 18/18 |  |

### diagnostics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `diagnostics/page` | page | `/admin/diagnostics` | DiagnosticsPage | 72 | 266 | admin | 10/18 | administration/diagnostics.mdx |

### embeddings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `embeddings/accelerators` | detail |  |  (unresolved) | 374 | 6403 | admin | 2/18 |  |
| `embeddings/calibration` | detail |  |  (unresolved) | 374 | 6403 | admin | 2/18 |  |
| `embeddings/catalog-compatibility` | detail | `/admin/models` | ModelsPage | 77 | 67 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/change-model` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 81 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/downloading` | detail |  | ModelsPage | 77 | 40 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hardware` | page | `/admin/models?tab=hardware` | ModelsPage | 115 | 329 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-incompatible` | detail |  | HfEmbeddingSection | 29 | 103 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-ok` | detail |  | HfEmbeddingSection | 29 | 100 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-installed` | detail | `/admin/models` | HfEmbeddingSection | 29 | 71 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-search` | detail | `/admin/models` | HfEmbeddingSection | 29 | 51 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-unusable` | detail | `/admin/models` | HfEmbeddingSection | 29 | 74 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/license` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 20 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/live-usage` | detail | `/admin/models?tab=hardware` | ModelsPage | 78 | 34 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/model-card` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 82 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/nvidia-vulkan` | detail |  |  (unresolved) | 374 | 6403 | admin | 2/18 |  |
| `embeddings/page` | page | `/admin/models` | ModelsPage | 114 | 338 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profile-editor` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 53 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profiles` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 68 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/projects` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 45 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/tab-acceleration` | page | `/admin/models?tab=acceleration` | ModelsPage | 114 | 266 | admin | 18/18 |  |
| `embeddings/tab-models` | page | `/admin/models?tab=models` | ModelsPage | 114 | 338 | admin | 18/18 |  |
| `embeddings/tab-providers` | page | `/admin/models?tab=providers` | ModelsPage | 114 | 233 | admin | 18/18 |  |
| `embeddings/tab-vector-spaces` | page | `/admin/models?tab=vector-spaces` | ModelsPage | 114 | 225 | admin | 18/18 |  |
| `embeddings/use-model` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 27 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/vulkan-driver` | detail |  |  (unresolved) | 374 | 6403 | admin | 2/18 |  |

### explorer

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `explorer/entity` | page | `/explore/entity` | EntityPage | 90 | 203 | workspace | 18/18 | user-guide/knowledge-explorer.mdx |
| `explorer/entity-tab-diagram` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 48 | 45 | workspace | 18/18 |  |
| `explorer/entity-tab-impact` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 50 | workspace | 18/18 |  |
| `explorer/entity-tab-overview` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 13 | workspace | 18/18 |  |
| `explorer/entity-tab-relationships` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 46 | workspace | 18/18 |  |
| `explorer/entity-tab-trace` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 77 | workspace | 18/18 |  |
| `explorer/hierarchy` | page | `/explore/hierarchy` | HierarchyPage | 71 | 170 | workspace | 18/18 | user-guide/knowledge-explorer.mdx |
| `explorer/page` | page | `/explore` | ExplorePage | 78 | 201 | workspace | 18/18 | user-guide/knowledge-explorer.mdx |
| `explorer/table` | page | `/explore/table` | TablePage | 81 | 176 | workspace | 18/18 | user-guide/knowledge-explorer.mdx |
| `explorer/table-tab-columns` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 22 | workspace | 17/18 |  |
| `explorer/table-tab-definitions` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 21 | workspace | 17/18 |  |
| `explorer/table-tab-relationships` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 37 | workspace | 17/18 |  |

### graph

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `graph/architecture` | page | `/graph/architecture` | GraphExplorerPage | 90 | 202 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/canvas-toolbar` | detail |  | GraphCanvas | 8 | 5 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/cross-project` | page | `/graph/cross-project` | GraphExplorerPage | 90 | 204 | workspace | 18/18 |  |
| `graph/evidence` | detail |  | GraphExplorerView | 36 | 13 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/files` | page | `/graph/files` | GraphExplorerPage | 90 | 219 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/knowledge` | page | `/graph/knowledge` | GraphExplorerPage | 90 | 225 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/landing` | page | `/graph` | GraphExplorerPage | 90 | 170 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/mermaid` | detail |  | GraphExplorerView | 36 | 9 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/reset-expansions` | detail |  | GraphExplorerPage | 45 | 29 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/table` | page | `/graph/knowledge` | GraphExplorerPage | 90 | 254 | workspace | 18/18 | user-guide/graph-explorer.mdx |
| `graph/toolbar` | detail |  | GraphExplorerView | 36 | 17 | workspace | 18/18 | user-guide/graph-explorer.mdx |

### impact

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `impact/page` | page | `/impact` | ImpactPage | 86 | 215 | workspace | 12/18 | user-guide/impact-analysis.mdx |
| `impact/report` | detail | `/impact?key=` | ImpactReportView | 25 | 35 | workspace | 13/18 | user-guide/impact-analysis.mdx |

### indexing

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `indexing/all-running` | detail | `/indexing` | IndexingPage | 43 | 74 | admin | 2/18 | user-guide/indexing-jobs.mdx |
| `indexing/diagnostics` | detail | `/indexing?project=eshop` | IndexingPage | 43 | 21 | admin | 18/18 | user-guide/indexing-jobs.mdx |
| `indexing/now` | detail |  | IndexingPage | 43 | 305 | admin | 18/18 | user-guide/indexing-jobs.mdx |
| `indexing/page` | page | `/indexing` | IndexingPage | 86 | 360 | admin | 18/18 | user-guide/indexing-jobs.mdx |
| `indexing/run` | page | `/indexing/runs/…` | IndexRunPage | 79 | 316 | admin | 18/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-filters` | detail | `/indexing` | IndexingPage | 43 | 33 | admin | 18/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-log` | detail | `/indexing/runs/{…}` | IndexRunPage | 34 | 34 | admin | 18/18 | user-guide/indexing-jobs.mdx |
| `indexing/runs` | detail | `/indexing` | RunsTable | 23 | 97 | admin | 18/18 | user-guide/indexing-jobs.mdx |

### interface

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `interface/build-state` | detail | `/` | UserMenu | 9 | 3 | workspace | 18/18 |  |
| `interface/collapsed` | page | `/` | Home | 78 | 254 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/dark-mode-dialog` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 9/9 | user-guide/interface.mdx |
| `interface/dark-mode-dialog-not-approved` | detail | `/` | DarkModePluginDialog | 11 | 39 | admin | 9/9 |  |
| `interface/dark-mode-notice` | detail | `/` | ThemeNotice | 12 | 5 | admin | 9/9 | user-guide/interface.mdx |
| `interface/language` | detail | `/` | LanguageSwitch | 4 | 14 | workspace | 18/18 | user-guide/interface.mdx |
| `interface/notifications` | detail | `/` | NotificationBell | 15 | 61 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/phone` | detail | `/` | Home | 35 | 361 | workspace | 18/18 | user-guide/interface.mdx |
| `interface/phone-menu` | detail | `/` | Home | 35 | 361 | workspace | 18/18 | user-guide/interface.mdx |
| `interface/search` | page | `/` | Home | 78 | 299 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/shell` | page | `/` | Home | 81 | 270 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/sidenav` | detail | `/` | AppShell | 12 | 140 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/switcher` | detail | `/` | Menu | 5 | 2 | workspace | 18/18 | user-guide/interface.mdx |
| `interface/theme-switch` | detail | `/` | ThemeToggle | 64 | 9 | admin | 6/9 | user-guide/interface.mdx |
| `interface/topbar` | detail | `/` | TopBar | 64 | 13 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/user-menu` | detail | `/` | UserMenu | 9 | 33 | workspace | 18/18 | user-guide/interface.mdx |
| `interface/user-menu-cloud` | detail | `/admin/plugins/store` | UserMenuCloudItem | 9 | 38 | admin | 10/18 | administration/contextindex-cloud.mdx |

### license

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `license/page` | page | `/license` | LicensePage | 68 | 165 | admin | 10/18 | user-guide/interface.mdx |

### logs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `logs/delete-dialog` | detail | `/admin/logs` | LogsPage | 33 | 29 | admin | 18/18 | administration/logs.mdx |
| `logs/email-dialog` | detail | `/admin/logs` | LogsPage | 33 | 26 | admin | 18/18 | administration/logs.mdx |
| `logs/entry` | detail | `/admin/logs` | LogsPage | 33 | 49 | admin | 18/18 | administration/logs.mdx |
| `logs/filters` | detail | `/admin/logs` | LogsPage | 33 | 41 | admin | 18/18 | administration/logs.mdx |
| `logs/page` | page | `/admin/logs` | LogsPage | 77 | 187 | admin | 10/18 | administration/logs.mdx |
| `logs/security` | page | `/admin/logs` | LogsPage | 77 | 190 | admin | 10/18 | administration/logs.mdx |

### mcp-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `mcp-analytics/breakdowns` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage, RequestAnalyticsView | 30 | 46 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/filters` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 62 | 48 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/page` | page | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 108 | 270 | admin | 10/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/sessions` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 40 | 14 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/tools` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 20 | 17 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/totals` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 20 | 29 | admin | 18/18 | user-guide/mcp-analytics.mdx |

### model-performance

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `model-performance/page` | page | `/monitoring/models` | ModelPerformancePage | 72 | 220 | admin | 10/18 | user-guide/model-performance.mdx |

### monitoring-settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `monitoring-settings/maintenance` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 66 | admin | 18/18 | administration/monitoring.mdx |
| `monitoring-settings/page` | page | `/admin/monitoring` | MonitoringSettingsPage | 73 | 297 | admin | 10/18 | administration/monitoring.mdx |
| `monitoring-settings/retention` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 71 | admin | 18/18 | administration/monitoring.mdx |
| `monitoring-settings/save-bar` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 7 | admin | 18/18 |  |
| `monitoring-settings/thresholds` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 42 | admin | 18/18 | administration/monitoring.mdx |

### my-notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-notifications/matrix` | detail | `/account/notifications` | Section | 12 | 162 | admin | 10/18 | user-guide/my-notifications.mdx |
| `my-notifications/page` | page | `/account/notifications` | MyNotificationsPage | 74 | 323 | admin | 10/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-hours` | detail | `/account/notifications` | Section | 10 | 32 | admin | 18/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-save-bar` | detail | `/account/notifications` | MyNotificationsPage | 30 | 7 | admin | 18/18 |  |
| `my-notifications/subscription-save-bar` | detail | `/account/notifications` | MyNotificationsPage | 30 | 7 | admin | 18/18 |  |
| `my-notifications/targets` | detail | `/account/notifications` | Section | 30 | 20 | admin | 18/18 | user-guide/my-notifications.mdx |

### my-usage

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-usage/mcp` | page | `/account/usage` | MyUsagePage | 108 | 218 | admin | 10/18 | user-guide/my-usage.mdx |
| `my-usage/page` | page | `/account/usage` | MyUsagePage | 108 | 214 | admin | 10/18 | user-guide/my-usage.mdx |
| `my-usage/range` | detail | `/account/usage` | MyUsagePage | 64 | 31 | admin | 18/18 | user-guide/my-usage.mdx |
| `my-usage/tokens` | page | `/account/usage` | MyUsagePage | 108 | 205 | admin | 10/18 | user-guide/my-usage.mdx |

### notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `notifications/channel-rules` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 43 | admin | 18/18 | administration/notifications.mdx |
| `notifications/channel-save-bar` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 7 | admin | 18/18 |  |
| `notifications/delivery` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 24 | admin | 18/18 | administration/notifications.mdx |
| `notifications/email` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 47 | admin | 18/18 | administration/notifications.mdx |
| `notifications/email-layout` | detail |  |  | 2 | 21 | admin | 18/18 | administration/notifications.mdx |
| `notifications/log` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 122 | admin | 18/18 | administration/notifications.mdx |
| `notifications/mail-capture` | detail | `/admin/notifications` | DevelopmentMailNotice | 5 | 2 | admin | 18/18 | administration/notifications.mdx |
| `notifications/page` | page | `/admin/notifications` | NotificationsPage | 85 | 302 | admin | 10/18 | administration/notifications.mdx |
| `notifications/rules-save-bar` | detail | `/admin/notifications?tab=channels` | NotificationsPage | 43 | 7 | admin | 18/18 |  |
| `notifications/tab-channels` | page | `/admin/notifications?tab=channels` | NotificationsPage | 85 | 312 | admin | 10/18 |  |
| `notifications/tab-log` | page | `/admin/notifications?tab=log` | NotificationsPage | 85 | 273 | admin | 10/18 |  |
| `notifications/tab-templates` | page | `/admin/notifications?tab=templates` | NotificationsPage | 85 | 305 | admin | 10/18 |  |
| `notifications/tab-types` | page | `/admin/notifications?tab=types` | NotificationsPage | 85 | 340 | admin | 10/18 |  |
| `notifications/telegram` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 27 | admin | 18/18 | administration/notifications.mdx |
| `notifications/types` | detail | `/admin/notifications?tab=types` | NotificationTypeMatrix | 6 | 174 | admin | 18/18 | administration/notifications.mdx |
| `notifications/webhook-editor` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 176 | admin | 18/18 | administration/notifications.mdx |
| `notifications/webhooks` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 68 | admin | 18/18 | administration/notifications.mdx |

### oauth-clients

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `oauth-clients/connection` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 13 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent` | detail | `/account/consent?client_id=vscode-mcp&redirect_uri=` | AuthLayout, MainLayout | 67 | 21 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent-dynamic` | detail | `/account/consent?client_id=` | AuthLayout, MainLayout | 67 | 25 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/form` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 14 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/list` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 6 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/page` | page | `/admin/oauth-clients` | OAuthClientsPage | 71 | 171 | admin | 18/18 | administration/oauth-clients.mdx |

### observability

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `observability/export` | detail | `/admin/observability` | ObservabilityPage | 34 | 45 | admin | 18/18 | administration/observability.mdx |
| `observability/exported` | detail | `/admin/observability` | ExportedSignalsSection | 17 | 69 | admin | 18/18 | administration/observability.mdx |
| `observability/log-store` | detail | `/admin/observability` | ObservabilityPage | 34 | 52 | admin | 18/18 | administration/observability.mdx |
| `observability/metrics` | detail | `/admin/observability` | ObservabilityPage | 34 | 95 | admin | 18/18 | administration/observability.mdx |
| `observability/page` | page | `/admin/observability` | ObservabilityPage | 79 | 224 | admin | 10/18 | administration/observability.mdx |
| `observability/save-bar` | detail | `/admin/observability?tab=export` | ObservabilityPage | 34 | 7 | admin | 18/18 |  |
| `observability/status-failing` | detail | `/admin/observability?tab=status` | ObservabilityPage | 34 | 28 | admin | 18/18 | administration/observability.mdx |
| `observability/tab-export` | page | `/admin/observability?tab=export` | ObservabilityPage | 79 | 264 | admin | 10/18 |  |
| `observability/tab-exported` | page | `/admin/observability?tab=exported` | ObservabilityPage | 79 | 245 | admin | 10/18 |  |
| `observability/tab-grafana` | page | `/admin/observability?tab=grafana` | ObservabilityPage | 79 | 158 | admin | 10/18 |  |
| `observability/tab-status` | page | `/admin/observability?tab=status` | ObservabilityPage | 79 | 227 | admin | 10/18 |  |

### operations

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `operations/health` | detail | `/operations` | OperationsDashboardPage | 31 | 70 | admin | 18/18 | user-guide/operations-dashboard.mdx |
| `operations/kpis` | detail | `/operations` | OperationsDashboardPage | 31 | 28 | admin | 18/18 | user-guide/operations-dashboard.mdx |
| `operations/page` | page | `/operations` | OperationsDashboardPage | 77 | 313 | admin | 10/18 | user-guide/operations-dashboard.mdx |

### overview

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `overview/health` | detail | `/` | Home | 35 | 20 | workspace | 18/18 | user-guide/overview.mdx |
| `overview/page` | page | `/` | Home | 78 | 277 | workspace | 0/18 | user-guide/overview.mdx |

### plugin-store

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugin-store/card-states` | detail |  | PluginStoreGrid | 19 | 40 | admin | 18/18 |  |

### plugin-ui

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugin-ui/admin-list` | detail | `/admin/plugins/features?point=ui-contributions` | PluginUiContributionsSection | 7 | 19 | admin | 18/18 | administration/plugin-ui.mdx |
| `plugin-ui/download` | detail | `/` | PluginContribution | 16 | 14 | admin | 18/18 | administration/plugin-ui.mdx |
| `plugin-ui/error-card` | detail | `/operations` | OperationsDashboardPage | 36 | 9 | admin | 18/18 | administration/plugin-ui.mdx |
| `plugin-ui/home-card` | detail | `/` | Home | 35 | 1 | admin | 18/18 | administration/plugin-ui.mdx |
| `plugin-ui/home-section` | detail | `/` | Home | 35 | 3 | admin | 18/18 | administration/plugin-ui.mdx |
| `plugin-ui/notification-type` | detail | `/account/notifications` | SubscriptionMatrix | 5 | 5 | admin | 18/18 | user-guide/my-notifications.mdx |
| `plugin-ui/notification-type-admin` | detail | `/admin/notifications` | NotificationTypeMatrix | 6 | 12 | admin | 18/18 | administration/notifications.mdx |
| `plugin-ui/page` | page | `/plugins/{…}/{…}` | PluginPage | 70 | 156 | admin | 18/18 | administration/plugin-ui.mdx |
| `plugin-ui/settings` | detail | `/account/profile` | ProfilePage | 51 | 14 | admin | 18/18 | administration/plugin-ui.mdx |
| `plugin-ui/theme-switch` | detail | `/admin/notifications` | ThemeToggle | 64 | 2 | admin | 18/18 | administration/plugin-ui.mdx |
| `plugin-ui/top-bar` | detail | `/` | TopBar | 64 | 13 | admin | 18/18 | administration/plugin-ui.mdx |

### plugins

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugins/acceleration` | detail | `/admin/ai-models#hardware` | PluginAccelerationSection | 20 | 43 | admin | 18/18 | user-guide/local-ai-models.mdx |
| `plugins/analyzers` | detail | `/admin/settings#code-extensions` | CodeExtensionRegistries | 20 | 37 | admin | 18/18 | administration/settings.mdx |
| `plugins/approval-help` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 15 | admin | 18/18 |  |
| `plugins/approval-records` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 19 | admin | 18/18 |  |
| `plugins/approval-review` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginApprovePanel | 15 | 38 | admin | 18/18 |  |
| `plugins/approve-pending` | detail | `/admin/plugins` | PluginAttentionStrip | 30 | 6 | admin | 18/18 |  |
| `plugins/approve-permissions` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginApprovePanel | 15 | 51 | admin | 18/18 | administration/plugins.mdx |
| `plugins/approve-verified` | detail | `/admin/plugins/sample-proto` | PluginApprovePanel | 15 | 38 | admin | 18/18 | administration/plugins.mdx |
| `plugins/attention` | detail | `/admin/plugins` | PluginAttentionStrip | 30 | 6 | admin | 18/18 |  |
| `plugins/catalog-locked` | detail | `/admin/plugins/settings` | PluginCatalogSection | 14 | 42 | admin | 18/18 |  |
| `plugins/catalog-save-bar` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 7 | admin | 18/18 |  |
| `plugins/catalog-source` | detail | `/admin/plugins/settings` | PluginCatalogSection | 14 | 21 | admin | 18/18 | administration/plugins.mdx |
| `plugins/cloud-artifacts` | detail | `/admin/plugins/store` | PluginCloudSection | 34 | 25 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-free-licence-declaration` | detail | `/admin/plugins/store` | FreeLicenseDeclarationPanel | 10 | 39 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-free-licence-declaration-dialog` | detail | `/admin/plugins/store` | FreeLicenseDeclarationPanel | 10 | 39 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-install-free-terms` | detail | `/admin/plugins/store` | PluginCloudSection | 34 | 234 | admin | 18/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-licensing-change` | detail | `/admin/plugins/store` | PluginCloudSection | 34 | 234 | admin | 18/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-pending` | detail | `/admin/plugins/store` | PluginCloudSection | 34 | 6 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-settings-save-bar` | detail | `/admin/plugins/store` | PluginStorePage | 55 | 7 | admin | 18/18 |  |
| `plugins/credential-remove` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginDetailPage | 51 | 12 | admin | 18/18 | administration/plugins.mdx |
| `plugins/data` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 56 | admin | 18/18 | administration/plugin-data.mdx |
| `plugins/data-details` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 38 | admin | 18/18 | administration/plugin-data.mdx |
| `plugins/data-quota-dialog` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 27 | admin | 18/18 | administration/plugin-data.mdx |
| `plugins/detail` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 87 | admin | 18/18 |  |
| `plugins/detail-usage-sharing` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 14 | admin | 18/18 |  |
| `plugins/detail-where` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 2 | admin | 18/18 |  |
| `plugins/extension-points-pending` | detail | `/admin/plugins/features?point=vector-search` | ExtensionPointCard | 12 | 9 | admin | 18/18 | administration/plugins.mdx |
| `plugins/features` | page | `/admin/plugins/features` | PluginFeaturesPage | 86 | 252 | admin | 18/18 | administration/plugins.mdx |
| `plugins/features-licence` | detail | `/admin/plugins/features?point=vector-search` | PluginExtensionPointsSection | 40 | 16 | admin | 18/18 |  |
| `plugins/features-no-match` | detail | `/admin/plugins/features` | PluginExtensionPointsSection | 40 | 27 | admin | 18/18 | administration/plugins.mdx |
| `plugins/features-phone` | page | `/admin/plugins/features` | PluginFeaturesPage | 86 | 91 | admin | 18/18 |  |
| `plugins/features-review` | detail | `/admin/plugins/features?point=vector-search` | PluginApprovePanel | 15 | 51 | admin | 18/18 |  |
| `plugins/features-search` | page | `/admin/plugins/features` | PluginFeaturesPage | 86 | 200 | admin | 18/18 |  |
| `plugins/features-search-phone` | page | `/admin/plugins/features` | PluginFeaturesPage | 86 | 91 | admin | 18/18 |  |
| `plugins/free-licence` | detail | `/admin/plugins/example.free?tab=licence` | PluginLicensePanel | 15 | 7 | admin | 18/18 | administration/plugins.mdx |
| `plugins/free-licence-declaration-notification` | detail | `/admin/plugins/store` | NotificationBell | 15 | 64 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/host-version` | detail | `/admin/plugins` | PluginHostVersionSection | 19 | 60 | admin | 18/18 | administration/plugins.mdx |
| `plugins/incompatible-dialog` | detail | `/admin/plugins/store` | PluginIncompatibleDialog | 8 | 19 | admin | 18/18 |  |
| `plugins/install` | detail | `/admin/plugins` | PluginsPage | 52 | 215 | admin | 18/18 | administration/plugins.mdx |
| `plugins/installed-built-in` | detail | `/admin/plugins` | PluginInstalledList | 30 | 92 | admin | 18/18 | administration/plugins.mdx |
| `plugins/installed-details` | detail | `/admin/plugins/example.search-connector?tab=technical` | PluginInstalledDetails | 19 | 21 | admin | 18/18 | administration/plugins.mdx |
| `plugins/installed-list` | detail | `/admin/plugins` | PluginInstalledList | 30 | 87 | admin | 18/18 | administration/plugins.mdx |
| `plugins/installed-menu` | detail | `/admin/plugins` | PluginInstalledList | 30 | 9 | admin | 18/18 | administration/plugins.mdx |
| `plugins/installed-test-detail` | detail | `/admin/plugins/sample-proto` | PluginDetailPage | 50 | 92 | admin | 18/18 |  |
| `plugins/installed-test-package` | detail | `/admin/plugins` | PluginInstalledList | 30 | 21 | admin | 18/18 |  |
| `plugins/languages` | detail | `/admin/settings#supported-languages` | CodeExtensionRegistries | 20 | 49 | admin | 18/18 | administration/settings.mdx |
| `plugins/license-settings-account` | detail | `/admin/plugins/settings` | PluginLicensesSection | 27 | 26 | admin | 18/18 | administration/plugins.mdx |
| `plugins/license-settings-save-bar` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 7 | admin | 18/18 |  |
| `plugins/loading` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 17 | admin | 18/18 | administration/plugins.mdx |
| `plugins/overview` | detail | `/admin/plugins` | PluginsPage | 52 | 88 | admin | 18/18 | administration/plugins.mdx |
| `plugins/page` | page | `/admin/plugins` | PluginsPage | 91 | 269 | admin | 18/18 |  |
| `plugins/permission-endpoint` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginPermissionsPanel | 12 | 20 | admin | 18/18 | administration/plugins.mdx |
| `plugins/permissions` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginPermissionsPanel | 12 | 45 | admin | 18/18 | administration/plugins.mdx |
| `plugins/settings` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 131 | admin | 18/18 |  |
| `plugins/store` | detail |  | PluginStoreBrowse | 50 | 78 | admin | 18/18 | administration/plugin-store.mdx |
| `plugins/store-cloud-link` | detail | `/admin/plugins/store` | PluginStorePage | 55 | 6 | admin | 18/18 |  |
| `plugins/store-detail` | detail | `/admin/plugins/store` | PluginStoreDetail | 42 | 74 | admin | 18/18 | administration/plugin-store.mdx |
| `plugins/store-detail-licensing-change` | detail | `/admin/plugins/store` | PluginStoreDetail | 42 | 315 | admin | 18/18 | administration/contextindex-cloud.mdx |
| `plugins/store-empty` | detail | `/admin/plugins/store` | PluginStoreBrowse | 50 | 38 | admin | 18/18 | administration/plugin-store.mdx |
| `plugins/store-offline` | detail | `/admin/plugins/store` | PluginStoreBrowse | 50 | 34 | admin | 18/18 | administration/plugin-store.mdx |
| `plugins/store-test-card` | detail |  | PluginStoreCard | 12 | 29 | admin | 18/18 |  |
| `plugins/store-test-detail` | detail |  | PluginStoreDetail | 42 | 57 | admin | 18/18 |  |
| `plugins/store-untested` | detail | `/admin/plugins/store` | PluginStoreDetail | 42 | 315 | admin | 18/18 |  |
| `plugins/tabs` | detail | `/admin/plugins` | PluginTabs | 3 | 30 | admin | 18/18 |  |
| `plugins/test-index-download` | detail |  | PluginCloudSection | 34 | 11 | admin | 18/18 |  |
| `plugins/upload-free-terms` | detail | `/admin/plugins` | PluginPackageUpload | 14 | 8 | admin | 18/18 | administration/plugins.mdx |

### profile

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `profile/account` | detail | `/account/profile` | ProfilePage | 51 | 17 | admin | 18/18 | user-guide/signing-in.mdx |
| `profile/citation-links` | detail | `/account/profile` | CitationLinkSettings | 14 | 2 | admin | 18/18 | mcp/clickable-citations.md |
| `profile/password-fields` | detail | `/account/profile` | ProfilePage | 51 | 11 | admin | 18/18 |  |
| `profile/recovery-codes` | detail | `/account/profile` | ProfilePage | 51 | 16 | admin | 18/18 | user-guide/signing-in.mdx |
| `profile/rename-method` | detail | `/account/profile` | SignInMethodsSection | 35 | 8 | admin | 18/18 | user-guide/signing-in.mdx |
| `profile/security` | detail | `/account/profile` | SignInMethodsSection | 35 | 35 | admin | 18/18 | user-guide/signing-in.mdx |

### projects

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `projects/change-database` | detail | `/projects/gin?tab=settings` | ProjectDatabasePanel | 20 | 53 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/compositions` | detail | `/projects/my-blog#compositions` | PluginCompositionsSection | 26 | 14 | admin | 18/18 |  |
| `projects/database` | detail | `/projects/gin?tab=settings` | ProjectDatabasePanel | 20 | 34 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/detail` | page | `/projects/fastapi` | ProjectDetailPage | 102 | 320 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/file-limits` | detail | `/projects/eshop/statistics?tab=quality` | FileLimitsPanel | 16 | 33 | workspace | 18/18 | user-guide/large-files.md |
| `projects/folder` | detail |  | FolderEditor | 16 | 65 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/links` | detail | `/projects/fastapi?tab=sources` | ProjectDetailPage | 63 | 14 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/list` | page | `/projects` | ProjectListPage | 74 | 206 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/quality` | detail | `/projects/eshop/statistics?tab=quality` | ProjectStatisticsPage | 42 | 39 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/range-custom` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 61 | 31 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/savebar` | detail | `/projects/fastapi?tab=sources` | ProjectDetailPage | 63 | 7 | workspace | 0/18 |  |
| `projects/savebar-dirty` | detail | `/projects/fastapi?tab=sources` | SettingsSaveBar | 7 | 7 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/statistics` | page | `/projects/eshop/statistics` | ProjectStatisticsPage | 87 | 299 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/statistics-tab-indexing` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 91 | workspace | 0/18 |  |
| `projects/statistics-tab-overview` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 146 | workspace | 0/18 |  |
| `projects/statistics-tab-quality` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 50 | workspace | 0/18 |  |
| `projects/statistics-tab-usage` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 70 | 65 | workspace | 0/18 |  |
| `projects/structure` | detail | `/projects/eshop?tab=overview` | ProjectStructurePanel | 13 | 25 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/tab-indexing` | detail |  | ProjectDetailPage | 63 | 116 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/tab-overview` | detail |  | ProjectDetailPage | 63 | 74 | workspace | 0/18 |  |
| `projects/tab-search` | detail |  | ProjectDetailPage | 63 | 91 | workspace | 0/18 |  |
| `projects/tab-settings` | detail |  | ProjectDetailPage | 63 | 64 | workspace | 0/18 |  |
| `projects/tab-sources` | detail |  | ProjectDetailPage | 63 | 83 | workspace | 0/18 |  |
| `projects/usage` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 61 | 65 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/wizard-details` | page | `/projects/new` | ProjectCreatePage | 105 | 201 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-errors` | page | `/projects/new` | ProjectCreatePage | 105 | 213 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-filetypes` | detail | `/projects/new` | ProjectCreatePage | 33 | 22 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/wizard-folder` | detail | `/projects/new` | SourceFolderRow | 17 | 14 | workspace | 18/18 | user-guide/projects.mdx |
| `projects/wizard-indexing` | page | `/projects/new` | ProjectCreatePage | 78 | 272 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-review` | page | `/projects/new` | ProjectCreatePage | 78 | 222 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-sources` | page | `/projects/new` | ProjectCreatePage | 78 | 238 | workspace | 0/18 | user-guide/projects.mdx |

### release-notes

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `release-notes/new-for-you` | page | `/release-notes` | ReleaseNotesPage | 70 | 220 | admin | 10/18 | user-guide/release-notes.mdx |
| `release-notes/page` | page | `/release-notes` | ReleaseNotesPage | 70 | 202 | workspace | 0/18 | user-guide/release-notes.mdx |

### reports

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `reports/page` | page | `/reports` | ReportsPage | 82 | 192 | admin | 10/18 | user-guide/reports.mdx |
| `reports/tab-api-mcp` | detail | `/reports?tab=search` | ReportsPage | 33 | 19 | admin | 18/18 |  |
| `reports/tab-indexing` | detail | `/reports?tab=search` | ReportsPage | 33 | 60 | admin | 18/18 |  |
| `reports/tab-knowledge` | detail | `/reports?tab=search` | ReportsPage | 33 | 28 | admin | 18/18 |  |
| `reports/tab-search` | detail | `/reports?tab=search` | ReportsPage | 33 | 21 | admin | 18/18 |  |
| `reports/tiles` | detail | `/reports?tab=search` | ReportsPage | 33 | 6 | admin | 18/18 | user-guide/reports.mdx |

### search

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search/attachment` | page | `/documents/…` | DocumentPage | 70 | 207 | workspace | 0/18 | user-guide/attachments.md |
| `search/attachment-link` | detail | `/documents/{…}` | DocumentPage | 21 | 21 | workspace | 18/18 | user-guide/attachments.md |
| `search/document` | page | `/documents/…` | DocumentPage | 70 | 200 | workspace | 0/18 | user-guide/search.mdx |
| `search/document-load-more` | detail | `/documents/{…}` | AttachmentCard, DocumentPage | 21 | 71 | workspace | 18/18 | user-guide/search.mdx |
| `search/empty` | page | `/search` | SearchPage | 83 | 171 | workspace | 0/18 | user-guide/search.mdx |
| `search/filters` | detail |  | SearchPage | 37 | 28 | workspace | 18/18 | user-guide/search.mdx |
| `search/page` | page | `/search` | SearchPage | 83 | 209 | workspace | 0/18 | user-guide/search.mdx |
| `search/reranked` | detail |  |  (unresolved) | 374 | 6403 | workspace | 0/18 |  |
| `search/result` | detail |  | SearchResultCard | 6 | 9 | workspace | 18/18 | user-guide/search.mdx |

### search-quality

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search-quality/kpis` | detail | `/monitoring/search` | SearchQualityPage | 33 | 18 | admin | 18/18 | user-guide/search-quality.mdx |
| `search-quality/page` | page | `/monitoring/search` | SearchQualityPage | 105 | 249 | admin | 10/18 | user-guide/search-quality.mdx |
| `search-quality/reference` | detail | `/monitoring/search` | SearchQualityPage | 33 | 43 | admin | 18/18 | user-guide/search-quality.mdx |

### settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `settings/code-extensions` | detail | `/admin/settings#code-extensions` | CodeExtensionRegistries | 20 | 82 | admin | 18/18 |  |
| `settings/embedding-scope` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 50 | admin | 18/18 | administration/indexing-performance.mdx |
| `settings/file-types` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 8 | admin | 18/18 | administration/settings.mdx |
| `settings/graph` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 8 | admin | 18/18 | administration/settings.mdx |
| `settings/indexing` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 29 | admin | 18/18 | administration/settings.mdx |
| `settings/page` | page | `/admin/settings` | SettingsPage | 86 | 201 | admin | 10/18 | administration/settings.mdx |
| `settings/privacy` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 38 | admin | 18/18 | administration/settings.mdx |
| `settings/privacy-scope` | detail | `/admin/settings?tab=general` | PrivacyScopeNotice | 7 | 17 | admin | 18/18 | administration/settings.mdx |
| `settings/resource-limits` | detail | `/admin/settings?tab=general` | ResourceLimitsPanel | 14 | 70 | admin | 18/18 | administration/resource-limits.mdx |
| `settings/save-bar` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 11 | admin | 18/18 |  |
| `settings/search` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 22 | admin | 18/18 | administration/settings.mdx |
| `settings/search-reranking` | detail | `/admin/settings?tab=general` | SearchRerankingSection | 14 | 16 | admin | 18/18 | administration/settings.mdx |
| `settings/tab-code-extensions` | page | `/admin/settings?tab=code-extensions` | SettingsPage | 86 | 222 | admin | 10/18 |  |
| `settings/tab-general` | page | `/admin/settings?tab=general` | SettingsPage | 86 | 201 | admin | 10/18 |  |
| `settings/tab-indexing-search` | page | `/admin/settings?tab=indexing-search` | SettingsPage | 86 | 286 | admin | 10/18 |  |
| `settings/tab-privacy-retention` | page | `/admin/settings?tab=privacy-retention` | SettingsPage | 86 | 184 | admin | 10/18 |  |
| `settings/token-analytics` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 16 | admin | 18/18 | administration/settings.mdx |
| `settings/validation` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 25 | admin | 18/18 | administration/settings.mdx |
| `settings/validation-summary` | detail | `/admin/settings?tab=general` | ErrorSummary | 5 | 5 | admin | 18/18 | administration/settings.mdx |

### setup

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `setup/administrator` | detail | `/account/setup?step=administrator` | SetupWizard | 30 | 39 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-error` | detail | `/account/setup?step=administrator` | SetupWizard | 29 | 212 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/central-database` | detail | `/account/setup` | SetupWizard | 27 | 10 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-createdb` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 69 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-pgvector` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 66 | setup | 18/18 | troubleshooting/pgvector-not-available.mdx |
| `setup/database-sqlite` | detail | `/account/setup` | SetupWizard | 27 | 9 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/email` | page | `/account/setup/email` | SetupEmail | 34 | 45 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/page` | page | `/account/setup` | Setup | 33 | 65 | setup | 18/18 | getting-started/first-run-setup.mdx, getting-started/quick-start.mdx |
| `setup/postgres-docker-hint` | detail | `/account/setup?database=postgresql` | SetupWizard | 27 | 194 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-form` | detail | `/account/setup?database=postgresql` | SetupWizard | 27 | 36 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-invalid-name` | detail | `/account/setup?database=postgresql` | SetupWizard | 27 | 1 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-refused` | detail | `/account/setup?database=postgresql` | SetupWizard | 27 | 98 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-test-failed` | detail | `/account/setup?database=postgresql` | SetupWizard | 27 | 194 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/recovery-codes` | page | `/account/recovery-codes?setup=1` | RecoveryCodes | 35 | 36 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/token` | detail | `/account/setup` | SetupWizard | 27 | 15 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/token-error` | detail | `/account/setup` | SetupWizard | 27 | 194 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/usage` | detail | `/account/setup?step=usage` | SetupWizard | 27 | 194 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/usage-statistics-preview` | page | `/account/setup/usage-statistics` | SetupUsagePreview | 17 | 26 | setup | 18/18 | getting-started/first-run-setup.mdx |

### sign-in

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in/forgot-password` | detail |  | AuthLayout, MainLayout | 83 | 22 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/page` | page | `/account/login` | Login | 34 | 29 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/recover` | detail |  | AuthLayout, MainLayout | 85 | 30 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/recovery-codes` | page | `/account/recovery-codes` | RecoveryCodes | 35 | 33 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/reset-password` | detail | `/account/reset-password?{…}` | AuthLayout, MainLayout | 84 | 22 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link` | detail | `/account/sign-in-link` | AuthLayout, MainLayout | 83 | 15 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link-confirm` | detail | `/account/sign-in-link/confirm?{…}` | AuthLayout, MainLayout | 69 | 15 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor` | detail |  | AuthLayout, MainLayout | 82 | 37 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor-setup` | page | `/account/two-factor/setup` | TwoFactorSetup | 36 | 47 | admin | 18/18 | user-guide/signing-in.mdx |

### sign-in-methods

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in-methods/page` | page | `/admin/sign-in` | SignInPolicyPage | 72 | 200 | admin | 18/18 | administration/sign-in-methods.mdx |
| `sign-in-methods/save-bar` | detail | `/admin/sign-in` | SignInPolicyPage | 24 | 7 | admin | 18/18 |  |
| `sign-in-methods/sms` | detail | `/admin/sign-in` | SignInPolicyPage | 24 | 27 | admin | 18/18 | administration/sign-in-methods.mdx |

### sso

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sso/login` | page | `/account/login` | Login | 34 | 24 | admin | 18/18 | administration/single-sign-on.mdx |

### support

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `support/page` | page | `/support` | SupportPage | 68 | 171 | workspace | 0/18 | user-guide/support.mdx |

### system-monitor

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `system-monitor/cpu` | detail | `/monitoring/system?tab=overview` | CpuPanel | 15 | 82 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/disks` | detail | `/monitoring/system?tab=overview` | DisksPanel | 22 | 67 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu` | detail | `/monitoring/system?tab=overview` | GpuPanel | 20 | 70 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu-wsl2` | detail | `/monitoring/system?tab=overview` | GpuPanel | 20 | 72 | admin | 18/18 |  |
| `system-monitor/memory` | detail | `/monitoring/system?tab=overview` | MemoryPanel | 15 | 45 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/network` | detail | `/monitoring/system?tab=overview` | NetworkPanel | 21 | 23 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/page` | page | `/monitoring/system` | SystemMonitorPage | 102 | 286 | admin | 10/18 | user-guide/system-monitor.mdx |
| `system-monitor/process` | detail | `/monitoring/system?tab=overview` | ProcessPanel | 12 | 63 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/sensors` | detail | `/monitoring/system?tab=overview` | SensorsPanel | 20 | 24 | admin | 18/18 | user-guide/system-monitor.mdx |
| `system-monitor/tab-disk` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 67 | admin | 18/18 |  |
| `system-monitor/tab-gpu` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 72 | admin | 18/18 |  |
| `system-monitor/tab-memory` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 45 | admin | 18/18 |  |
| `system-monitor/tab-overview` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 92 | admin | 18/18 |  |
| `system-monitor/tab-processor` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 125 | admin | 18/18 |  |

### token-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `token-analytics/by-channel` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 33 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/collection` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 23 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/delete` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 19 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/page` | page | `/monitoring/tokens` | TokenAnalyticsPage | 105 | 241 | admin | 10/18 | user-guide/token-analytics.mdx |
| `token-analytics/stored` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 16 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/totals` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 20 | admin | 18/18 | user-guide/token-analytics.mdx |

### troubleshooting

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `troubleshooting/checks-auth-failed` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 58 | troubleshooting | 18/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-ready` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 65 | troubleshooting | 18/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-refused` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 58 | troubleshooting | 18/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/gpu-off` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 19 | troubleshooting | 18/18 | troubleshooting/gpu-not-used.mdx |
| `troubleshooting/sign-in-locked` | detail | `/account/login?error=locked` | AuthLayout, MainLayout | 84 | 28 | troubleshooting | 18/18 | troubleshooting/sign-in-problems.mdx |

### updates

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `updates/container` | detail | `/admin/updates?tab=available` | UpdatesPage | 33 | 21 | admin | 10/18 | administration/updates.mdx |
| `updates/install` | detail | `/admin/updates?tab=available` | UpdateInstallPanel | 33 | 22 | admin | 10/18 | administration/updates.mdx |
| `updates/notification-turn-off` | detail |  | NotificationBell | 15 | 64 | admin | 10/18 | administration/updates.mdx |
| `updates/package` | detail | `/admin/updates?tab=available` | UpdatesPage | 33 | 188 | admin | 10/18 | administration/updates.mdx |
| `updates/page` | page | `/admin/updates` | UpdatesPage | 77 | 203 | admin | 10/18 | administration/updates.mdx |
| `updates/save-bar` | detail | `/admin/updates?tab=current` | UpdatesPage | 33 | 7 | admin | 10/18 |  |
| `updates/security-release` | page | `/admin/updates` | UpdatesPage | 77 | 209 | admin | 10/18 | administration/updates.mdx |
| `updates/settings` | detail | `/admin/updates?tab=current` | UpdatesPage | 33 | 30 | admin | 10/18 | administration/updates.mdx |
| `updates/tab-available` | page | `/admin/updates?tab=available` | UpdatesPage | 77 | 209 | admin | 10/18 |  |
| `updates/tab-current` | page | `/admin/updates?tab=current` | UpdatesPage | 77 | 203 | admin | 10/18 |  |
| `updates/tab-history` | page | `/admin/updates?tab=history` | UpdatesPage | 77 | 166 | admin | 10/18 |  |

### usage-statistics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `usage-statistics/feature-usage` | detail | `/admin/usage-statistics` | UsageStatisticsPage | 25 | 96 | admin | 18/18 | administration/usage-statistics.mdx |
| `usage-statistics/last-sent` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 45 | admin | 18/18 | administration/usage-statistics.mdx |
| `usage-statistics/page` | page | `/admin/usage-statistics` | UsageStatisticsPage | 72 | 245 | admin | 10/18 | administration/usage-statistics.mdx |
| `usage-statistics/plugin-meters` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 11 | admin | 18/18 |  |
| `usage-statistics/plugin-sharing` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 23 | admin | 18/18 |  |
| `usage-statistics/settings` | detail | `/admin/usage-statistics` | UsageStatisticsExplanation | 20 | 27 | admin | 18/18 | administration/usage-statistics.mdx |
| `usage-statistics/status` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 44 | admin | 18/18 | administration/usage-statistics.mdx |

### users

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `users/accounts` | detail | `/admin/users` | Section | 34 | 55 | admin | 18/18 | administration/users-and-access.mdx |
| `users/edit-user` | detail | `/admin/users` | UsersPage | 34 | 32 | admin | 18/18 | administration/users-and-access.mdx |
| `users/new-user` | detail | `/admin/users` | UsersPage | 34 | 25 | admin | 18/18 | administration/users-and-access.mdx |
| `users/page` | page | `/admin/users` | UsersPage | 76 | 229 | admin | 18/18 | administration/users-and-access.mdx |
| `users/permissions` | detail | `/admin/users` | UsersPage | 34 | 42 | admin | 18/18 | administration/users-and-access.mdx |
| `users/sign-in-methods` | detail | `/admin/users` | Section | 34 | 59 | admin | 18/18 | administration/users-and-access.mdx |

## Screenshots by component

Components that a screenshot shows as its subject (primary), with the screenshots.

| Component | Screenshots |
|---|---|
| AiModelEventsPage | `ai-models/accelerators`, `ai-models/events`, `ai-models/nvidia-vulkan`, `ai-models/vulkan-driver` |
| AiModelsPage | `ai-models/catalog-activate`, `ai-models/catalog-entry`, `ai-models/catalog-vision`, `ai-models/chat-defaults`, `ai-models/device-pool-save-bar`, `ai-models/endpoints`, `ai-models/energy-schedules`, `ai-models/hf-license`, `ai-models/hf-search`, `ai-models/installed-licences`, `ai-models/license-dialog`, `ai-models/memory-settings`, `ai-models/offline`, `ai-models/project-models`, `ai-models/remote-consent`, `ai-models/search-filters`, `ai-models/settings-save-bar`, `ai-models/status`, `ai-models/tab-find`, `ai-models/tab-installed`, `ai-models/tab-loaded`, `ai-models/tab-settings`, `ai-models/web-consent`, `ai-models/web-search` |
| ApiAnalyticsPage | `api-analytics/filters`, `api-analytics/page` |
| ApiKeysPage | `api-access/create`, `api-access/list`, `api-access/page`, `api-access/secret` |
| AppShell | `interface/sidenav` |
| AttachmentCard | `search/document-load-more` |
| AuditPage | `audit/failures`, `audit/page` |
| AuthLayout | `oauth-clients/consent`, `oauth-clients/consent-dynamic`, `sign-in/forgot-password`, `sign-in/recover`, `sign-in/reset-password`, `sign-in/sign-in-link`, `sign-in/sign-in-link-confirm`, `sign-in/two-factor`, `troubleshooting/sign-in-locked` |
| ChatAnalyticsPage | `chat-analytics/by-user`, `chat-analytics/page` |
| ChatAnswer | `chat/answer`, `chat/queued`, `chat/warmup` |
| ChatConsentCard | `chat/consent` |
| ChatModelPicker | `chat/picker`, `chat/picker-busy`, `chat/picker-vision` |
| ChatPage | `chat/background`, `chat/composer`, `chat/header`, `chat/memory`, `chat/model-issue`, `chat/options`, `chat/page`, `chat/scope`, `chat/sidebar`, `chat/sources`, `chat/stop`, `chat/think-hint`, `chat/unseen`, `chat/warmup`, `chat/welcome` |
| ChatUsageView | `chat-analytics/by-model`, `chat-analytics/totals` |
| CitationLinkSettings | `profile/citation-links` |
| ClientAgentPage | `client-agents/account-code`, `client-agents/account-page` |
| ClientAgentsPage | `client-agents/admin-areas`, `client-agents/admin-devices`, `client-agents/admin-diagnostics`, `client-agents/admin-downloads`, `client-agents/admin-notice`, `client-agents/admin-policy`, `client-agents/admin-policy-notifications` |
| CodeExtensionRegistries | `plugins/analyzers`, `plugins/languages`, `settings/code-extensions` |
| ConnectorChecks | `database-connections/checks`, `setup/checks-no-createdb`, `setup/checks-no-pgvector`, `troubleshooting/checks-auth-failed`, `troubleshooting/checks-ready`, `troubleshooting/checks-refused` |
| CpuPanel | `system-monitor/cpu` |
| DarkModePluginDialog | `dark-mode/dialog-done`, `dark-mode/dialog-ready`, `interface/dark-mode-dialog`, `interface/dark-mode-dialog-not-approved` |
| DatabaseConnectionUsage | `database-connections/usage` |
| DatabaseConnectionsPage | `database-connections/defaults-save-bar`, `database-connections/form`, `database-connections/orphan-pending`, `database-connections/page`, `database-connections/project-databases`, `database-connections/save-bar` |
| DatabasePage | `database/page`, `database/postgres-selected`, `database/save-bar` |
| DevelopersPage | `developers/http-api`, `developers/local`, `developers/page`, `developers/remote`, `developers/tab-api`, `developers/tab-cli`, `developers/tab-local`, `developers/tab-remote` |
| DevelopmentMailNotice | `notifications/mail-capture` |
| DiagnosticsPage | `deployment/central-policy`, `deployment/central-system`, `diagnostics/page` |
| DisksPanel | `system-monitor/disks` |
| DocumentPage | `search/attachment`, `search/attachment-link`, `search/document`, `search/document-load-more` |
| EntityPage | `explorer/entity`, `explorer/entity-tab-diagram`, `explorer/entity-tab-impact`, `explorer/entity-tab-overview`, `explorer/entity-tab-relationships`, `explorer/entity-tab-trace` |
| ErrorSummary | `settings/validation-summary` |
| ExplorePage | `explorer/page` |
| ExportedSignalsSection | `observability/exported` |
| ExtensionPointCard | `plugins/extension-points-pending` |
| FileLimitsPanel | `projects/file-limits` |
| FolderEditor | `projects/folder` |
| FreeLicenseDeclarationPanel | `plugins/cloud-free-licence-declaration`, `plugins/cloud-free-licence-declaration-dialog` |
| GpuAccelerationStatus | `ai-models/gpu-panel`, `troubleshooting/gpu-off` |
| GpuPanel | `system-monitor/gpu`, `system-monitor/gpu-wsl2` |
| GraphCanvas | `graph/canvas-toolbar` |
| GraphExplorerPage | `graph/architecture`, `graph/cross-project`, `graph/files`, `graph/knowledge`, `graph/landing`, `graph/reset-expansions`, `graph/table` |
| GraphExplorerView | `graph/evidence`, `graph/mermaid`, `graph/toolbar` |
| HfEmbeddingSection | `embeddings/hf-check-incompatible`, `embeddings/hf-check-ok`, `embeddings/hf-installed`, `embeddings/hf-search`, `embeddings/hf-unusable` |
| HierarchyPage | `explorer/hierarchy` |
| Home | `client-agents/account-approve`, `dark-mode/overview`, `interface/collapsed`, `interface/phone`, `interface/phone-menu`, `interface/search`, `interface/shell`, `overview/health`, `overview/page`, `plugin-ui/home-card`, `plugin-ui/home-section` |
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
| ModelsPage | `embeddings/catalog-compatibility`, `embeddings/downloading`, `embeddings/hardware`, `embeddings/license`, `embeddings/live-usage`, `embeddings/model-card`, `embeddings/page`, `embeddings/profile-editor`, `embeddings/profiles`, `embeddings/tab-acceleration`, `embeddings/tab-models`, `embeddings/tab-providers`, `embeddings/tab-vector-spaces`, `embeddings/use-model` |
| MonitoringSettingsPage | `monitoring-settings/maintenance`, `monitoring-settings/page`, `monitoring-settings/retention`, `monitoring-settings/save-bar`, `monitoring-settings/thresholds` |
| MyNotificationsPage | `my-notifications/page`, `my-notifications/quiet-save-bar`, `my-notifications/subscription-save-bar` |
| MyUsagePage | `my-usage/mcp`, `my-usage/page`, `my-usage/range`, `my-usage/tokens` |
| NetworkPanel | `system-monitor/network` |
| NotificationBell | `interface/notifications`, `plugins/free-licence-declaration-notification`, `updates/notification-turn-off` |
| NotificationTypeMatrix | `notifications/types`, `plugin-ui/notification-type-admin` |
| NotificationsPage | `notifications/channel-rules`, `notifications/channel-save-bar`, `notifications/delivery`, `notifications/email`, `notifications/log`, `notifications/page`, `notifications/rules-save-bar`, `notifications/tab-channels`, `notifications/tab-log`, `notifications/tab-templates`, `notifications/tab-types`, `notifications/telegram`, `notifications/webhook-editor`, `notifications/webhooks` |
| OAuthClientsPage | `oauth-clients/connection`, `oauth-clients/form`, `oauth-clients/list`, `oauth-clients/page` |
| ObservabilityPage | `observability/export`, `observability/log-store`, `observability/metrics`, `observability/page`, `observability/save-bar`, `observability/status-failing`, `observability/tab-export`, `observability/tab-exported`, `observability/tab-grafana`, `observability/tab-status` |
| OperationsDashboardPage | `operations/health`, `operations/kpis`, `operations/page`, `plugin-ui/error-card` |
| PluginAccelerationSection | `plugins/acceleration` |
| PluginApprovePanel | `plugins/approval-review`, `plugins/approve-permissions`, `plugins/approve-verified`, `plugins/features-review` |
| PluginAttentionStrip | `plugins/approve-pending`, `plugins/attention` |
| PluginCatalogSection | `plugins/catalog-locked`, `plugins/catalog-source` |
| PluginCloudSection | `plugins/cloud-artifacts`, `plugins/cloud-install-free-terms`, `plugins/cloud-licensing-change`, `plugins/cloud-pending`, `plugins/test-index-download` |
| PluginCompositionsSection | `projects/compositions` |
| PluginContribution | `plugin-ui/download` |
| PluginDataSection | `plugins/data`, `plugins/data-details`, `plugins/data-quota-dialog` |
| PluginDetailPage | `plugins/credential-remove`, `plugins/detail`, `plugins/detail-usage-sharing`, `plugins/detail-where`, `plugins/installed-test-detail` |
| PluginDevicePoolSection | `ai-models/device-pool`, `ai-models/device-pool-selection` |
| PluginExtensionPointsSection | `plugins/features-licence`, `plugins/features-no-match` |
| PluginFeaturesPage | `plugins/features`, `plugins/features-phone`, `plugins/features-search`, `plugins/features-search-phone` |
| PluginHostVersionSection | `plugins/host-version` |
| PluginIncompatibleDialog | `plugins/incompatible-dialog` |
| PluginInstalledDetails | `plugins/installed-details` |
| PluginInstalledList | `plugins/installed-built-in`, `plugins/installed-list`, `plugins/installed-menu`, `plugins/installed-test-package` |
| PluginLicensePanel | `plugins/free-licence` |
| PluginLicensesSection | `plugins/license-settings-account` |
| PluginPackageUpload | `plugins/upload-free-terms` |
| PluginPage | `plugin-ui/page` |
| PluginPermissionsPanel | `plugins/permission-endpoint`, `plugins/permissions` |
| PluginSettingsPage | `plugins/approval-help`, `plugins/approval-records`, `plugins/catalog-save-bar`, `plugins/license-settings-save-bar`, `plugins/loading`, `plugins/settings` |
| PluginStoreBrowse | `plugins/store`, `plugins/store-empty`, `plugins/store-offline` |
| PluginStoreCard | `plugins/store-test-card` |
| PluginStoreDetail | `plugins/store-detail`, `plugins/store-detail-licensing-change`, `plugins/store-test-detail`, `plugins/store-untested` |
| PluginStoreGrid | `plugin-store/card-states` |
| PluginStorePage | `plugins/cloud-settings-save-bar`, `plugins/store-cloud-link` |
| PluginTabs | `plugins/tabs` |
| PluginUiContributionsSection | `plugin-ui/admin-list` |
| PluginsPage | `plugins/install`, `plugins/overview`, `plugins/page` |
| PrivacyScopeNotice | `settings/privacy-scope` |
| ProcessPanel | `system-monitor/process` |
| ProfilePage | `plugin-ui/settings`, `profile/account`, `profile/password-fields`, `profile/recovery-codes` |
| ProjectCreatePage | `projects/wizard-details`, `projects/wizard-errors`, `projects/wizard-filetypes`, `projects/wizard-indexing`, `projects/wizard-review`, `projects/wizard-sources` |
| ProjectDatabasePanel | `projects/change-database`, `projects/database` |
| ProjectDetailPage | `projects/detail`, `projects/links`, `projects/savebar`, `projects/tab-indexing`, `projects/tab-overview`, `projects/tab-search`, `projects/tab-settings`, `projects/tab-sources` |
| ProjectEmbeddingsPanel | `embeddings/change-model`, `embeddings/projects` |
| ProjectListPage | `projects/list` |
| ProjectStatisticsPage | `projects/quality`, `projects/statistics`, `projects/statistics-tab-indexing`, `projects/statistics-tab-overview`, `projects/statistics-tab-quality`, `projects/statistics-tab-usage` |
| ProjectStructurePanel | `projects/structure` |
| ProjectUsagePanel | `projects/range-custom`, `projects/usage` |
| RecoveryCodes | `setup/recovery-codes`, `sign-in/recovery-codes` |
| ReleaseNotesPage | `release-notes/new-for-you`, `release-notes/page` |
| ReportsPage | `reports/page`, `reports/tab-api-mcp`, `reports/tab-indexing`, `reports/tab-knowledge`, `reports/tab-search`, `reports/tiles` |
| RequestAnalyticsView | `api-analytics/charts`, `api-analytics/groups`, `api-analytics/totals`, `mcp-analytics/breakdowns`, `mcp-analytics/tools`, `mcp-analytics/totals` |
| ResourceLimitsPanel | `settings/resource-limits` |
| RunsTable | `indexing/runs` |
| RuntimeSettingsFields | `ai-models/model-editor` |
| SearchPage | `search/empty`, `search/filters`, `search/page` |
| SearchQualityPage | `search-quality/kpis`, `search-quality/page`, `search-quality/reference` |
| SearchRerankingSection | `settings/search-reranking` |
| SearchResultCard | `search/result` |
| Section | `my-notifications/matrix`, `my-notifications/quiet-hours`, `my-notifications/targets`, `users/accounts`, `users/sign-in-methods` |
| SensorsPanel | `system-monitor/sensors` |
| SettingsPage | `settings/embedding-scope`, `settings/file-types`, `settings/graph`, `settings/indexing`, `settings/page`, `settings/privacy`, `settings/save-bar`, `settings/search`, `settings/tab-code-extensions`, `settings/tab-general`, `settings/tab-indexing-search`, `settings/tab-privacy-retention`, `settings/token-analytics`, `settings/validation` |
| SettingsSaveBar | `projects/savebar-dirty` |
| Setup | `setup/page` |
| SetupEmail | `setup/email` |
| SetupUsagePreview | `setup/usage-statistics-preview` |
| SetupWizard | `setup/administrator`, `setup/administrator-error`, `setup/central-database`, `setup/database-sqlite`, `setup/postgres-docker-hint`, `setup/postgres-form`, `setup/postgres-invalid-name`, `setup/postgres-refused`, `setup/postgres-test-failed`, `setup/token`, `setup/token-error`, `setup/usage` |
| SideNav | `deployment/central-brand` |
| SignInMethodsSection | `profile/rename-method`, `profile/security` |
| SignInPolicyPage | `sign-in-methods/page`, `sign-in-methods/save-bar`, `sign-in-methods/sms` |
| SourceFolderRow | `projects/wizard-folder` |
| SourcePolicyPanel | `deployment/central-system` |
| SubscriptionMatrix | `plugin-ui/notification-type` |
| SupportPage | `support/page` |
| SystemMonitorPage | `api-analytics/custom-range`, `system-monitor/page`, `system-monitor/tab-disk`, `system-monitor/tab-gpu`, `system-monitor/tab-memory`, `system-monitor/tab-overview`, `system-monitor/tab-processor` |
| TablePage | `explorer/table`, `explorer/table-tab-columns`, `explorer/table-tab-definitions`, `explorer/table-tab-relationships` |
| ThemeNotice | `interface/dark-mode-notice` |
| ThemeToggle | `dark-mode/theme-switch`, `interface/theme-switch`, `plugin-ui/theme-switch` |
| TokenAnalyticsPage | `token-analytics/by-channel`, `token-analytics/collection`, `token-analytics/delete`, `token-analytics/page`, `token-analytics/stored`, `token-analytics/totals` |
| TopBar | `interface/topbar`, `plugin-ui/top-bar` |
| TwoFactorSetup | `sign-in/two-factor-setup` |
| UpdateInstallPanel | `updates/install` |
| UpdatesPage | `updates/container`, `updates/package`, `updates/page`, `updates/save-bar`, `updates/security-release`, `updates/settings`, `updates/tab-available`, `updates/tab-current`, `updates/tab-history` |
| UsageStatisticsExplanation | `usage-statistics/settings` |
| UsageStatisticsPage | `usage-statistics/feature-usage`, `usage-statistics/page` |
| UsageStatisticsPanel | `usage-statistics/last-sent`, `usage-statistics/plugin-meters`, `usage-statistics/plugin-sharing`, `usage-statistics/status` |
| UserMenu | `interface/build-state`, `interface/user-menu` |
| UserMenuCloudItem | `interface/user-menu-cloud` |
| UsersPage | `users/edit-user`, `users/new-user`, `users/page`, `users/permissions` |

## Shared components

Components rendered in many screenshots: a change to one of them propagates to all of these (the number of screenshots).

| Component | Screenshots |
|---|---|
| App | 491 |
| Routes | 491 |
| Icon | 488 |
| Button | 475 |
| FrameSweep | 475 |
| Callout | 462 |
| Badge | 437 |
| Dialog | 418 |
| PluginTeaser | 399 |
| Section | 386 |
| TextField | 368 |
| ErrorState | 364 |
| BrandWordmark | 352 |
| LogoProgress | 352 |
| Skeleton | 351 |
| Checkbox | 349 |
| Orbit | 345 |
| StatusChip | 345 |
| BrandedPageTitle | 343 |
| PageHeader | 311 |
| CopyButton | 300 |
| EmptyState | 299 |
| Pagination | 297 |
| Card | 285 |
| DataTable | 282 |
| Select | 282 |
| SelectOption | 282 |
| SortHeader | 282 |
| CodeBlock | 263 |
| IndexScan | 239 |
| TabBar | 230 |
| TabPanel | 230 |
| Tabs | 230 |
| Menu | 211 |
| MenuItem | 211 |
| RadioCards | 203 |
| NumberField | 190 |
| Kbd | 185 |
| ErrorSummary | 159 |
| PageTabs | 159 |
| Drawer | 155 |
| BrandMark | 152 |
| PluginSettingField | 152 |
| SettingsSaveBar | 147 |
| LanguageSwitch | 139 |
| SegmentedControl | 139 |
| Avatar | 138 |
| TopBarSettingsDialog | 138 |
| MadeInSwitzerland | 136 |
| PluginLifecycleSteps | 136 |
| ProgressBar | 132 |
| DarkModePluginDialog | 131 |
| PluginOfferDialog | 131 |
| NotificationBell | 129 |
| UserMenu | 129 |
| UserMenuCloudItem | 129 |
| SideNav | 128 |
| AppShell | 127 |
| ConfirmHost | 127 |
| InstanceCard | 127 |
| ProjectSwitcher | 127 |
| ThemeNotice | 127 |
| Breadcrumbs | 126 |
| FeatureUsageTracker | 126 |
| GlobalSearch | 126 |
| HelpLink | 126 |
| Highlight | 126 |
| MainLayout | 126 |
| PluginNavSection | 126 |
| PluginTopBarItems | 126 |
| ReconnectModal | 126 |
| RedirectToLogin | 126 |
| ShellBreadcrumbs | 126 |
| ShellSidebar | 126 |
| ShellTopBar | 126 |
| SystemIndicator | 126 |
| ThemeToggle | 126 |
| ToastHost | 126 |
| TopBar | 126 |
| WhatsNewNotice | 126 |
| Disclosure | 111 |
| FilterChip | 111 |
| Breathe | 104 |
| StatTile | 103 |
| SearchField | 93 |
| RowAction | 86 |
| RowActions | 86 |
| Truncated | 69 |
| LineChart | 62 |
| NpuPluginDialog | 58 |
| RunStatusChip | 57 |
| LiveDeviceMark | 53 |
| PluginContent | 53 |
| PluginContribution | 53 |
| PgvectorSetupGuide | 51 |
| PluginSlot | 51 |
| ThinkingShimmer | 51 |
| TypingIndicator | 51 |
| ModelLoadProgressBar | 49 |
| ModelStateChip | 49 |
| ModelWarmupMeter | 49 |
| ConnectorChecks | 48 |
| HfSearchStart | 48 |
| InfoHint | 47 |
| PageListSearch | 47 |
| TimeRangePicker | 47 |
| PluginAccelerationSection | 44 |
| UsageStatisticsExplanation | 44 |
| ModelResourceLimits | 43 |
| ModelResourceLimitsDialog | 43 |
| StorageBadge | 43 |
| BarList | 42 |
| Stepper | 42 |
| BarChart | 40 |
| PluginStatusChip | 40 |
| Tooltip | 39 |
| PluginNextActionButton | 38 |
| Assemble | 36 |
| ChatLiveUsage | 36 |
| Setup | 36 |
| SetupWizard | 36 |
| UsageStatisticsSetupOption | 36 |
| EmbeddingModelPicker | 35 |
| CertaintyBadge | 34 |
| ModelRuntimePanel | 34 |
| ModelDeviceSelect | 33 |
| PluginApprovePanel | 32 |
| GpuAccelerationStatus | 31 |
| PluginDevicePoolSection | 31 |
| MeterRow | 30 |
| ModelRuntimeEditor | 30 |
| RequestAnalyticsView | 30 |
| RuntimeSettingsFields | 30 |
| Sparkline | 30 |
| AiModelsPage | 29 |
| AttachmentCard | 29 |
| DownloadRow | 29 |
| GpuSettingsFields | 29 |
| HfDetailsPane | 29 |
| HfHitCard | 29 |
| ModelCapabilityBadges | 29 |
| GpuDeviceCard | 28 |
| GpuKindBadge | 28 |
| GpuPanel | 28 |
| IndexProgressView | 28 |
| LocationLink | 28 |
| ResolutionBadge | 28 |
| StackedBar | 28 |
| CoreGrid | 27 |
| CpuPanel | 27 |
| DisksPanel | 27 |
| MemoryPanel | 27 |
| NetworkPanel | 27 |
| ProcessPanel | 27 |
| SensorsPanel | 27 |
| SourceRef | 27 |
| ContainerPanel | 26 |
| PluginTabs | 26 |
| SystemMonitorPage | 26 |
| TopBarSettingsButton | 26 |
| FreeLicenseDeclarationFields | 25 |
| PluginLicensePanel | 25 |
| PluginLicenseSeats | 25 |
| PluginUsageSharingSwitch | 25 |
| EmbeddingSpeedBlock | 24 |
| EmbeddingSpeedEstimate | 24 |
| FreePluginTermsNotice | 24 |
| HfEmbeddingChecks | 24 |
| HfEmbeddingHitCard | 24 |
| HfEmbeddingSection | 24 |
| IndexingServerUse | 24 |
| LiveIndexingOverall | 24 |
| ModelHardwareCompatibility | 24 |
| ModelSupportLink | 24 |
| PluginSettingsSection | 24 |
| AmbiguousCandidates | 23 |
| AssistantMark | 23 |
| AttachmentList | 23 |
| AuthLayout | 23 |
| BrandLogo | 23 |
| ChatConsentCard | 23 |
| ChatModelPicker | 23 |
| Consent | 23 |
| Constellation | 23 |
| EmbeddingLiveUsage | 23 |
| FreeLicenseDeclarationGate | 23 |
| ModelCapabilityIcons | 23 |
| PluginSettingsSlot | 23 |
| StaticThemeToggle | 23 |
| TestOutcome | 23 |
| AuraBorder | 22 |
| ChatAnswer | 22 |
| CodeExtensionRegistries | 22 |
| EvidencePanel | 22 |
| QrCode | 22 |
| SourcesFlyIn | 22 |
| SparkMorph | 22 |
| StreamCaret | 22 |
| ChatQueueHint | 21 |
| FolderEditor | 21 |
| FreeLicenseDeclarationPanel | 21 |
| NotificationTypeMatrix | 21 |
| PathInput | 21 |
| ProjectEmbeddingsPanel | 21 |
| RunsTable | 21 |
| ActivityList | 20 |
| ChatConversationState | 20 |
| ChatMemoryEditor | 20 |
| ChatModelChip | 20 |
| ChatModelIssue | 20 |
| ChatOptionRow | 20 |
| ChatPage | 20 |
| ChatSources | 20 |
| ChatThinkHint | 20 |
| ChatThinkToggle | 20 |
| DevelopmentMailNotice | 20 |
| PluginAttentionStrip | 20 |
| PluginCompatibilityStateBadge | 20 |
| PluginIncompatibleDialog | 20 |
| PluginInstalledList | 20 |
| PrivacyScopeNotice | 20 |
| ResourceLimitsPanel | 20 |
| SearchRerankingSection | 20 |
| TokenBudgetMeter | 20 |
| AccelerationPackSuggestions | 19 |
| AcceleratorHints | 19 |
| DirectMlRedistributablePanel | 19 |
| EmbeddingDeviceSelect | 19 |
| EmbeddingHardwarePanel | 19 |
| EmbeddingLiveSection | 19 |
| EmbeddingLiveStatus | 19 |
| EmbeddingPlacement | 19 |
| EmbeddingProfileSpeeds | 19 |
| EmbeddingVectorSpaceState | 19 |
| ModelsPage | 19 |
| NotificationsPage | 19 |
| NpuAccelerationPanel | 19 |
| PluginApprovalDialog | 19 |
| PluginCloudSection | 19 |
| PluginDataSection | 19 |
| SettingsPage | 19 |
| SourcePolicyPanel | 19 |
| EdgeTable | 18 |
| PluginCatalogSection | 18 |
| PluginUiContributionsSection | 18 |
| ProjectDatabasePanel | 17 |
| ExplorerEvidencePanel | 16 |
| ExportedSignalsSection | 16 |
| GraphCanvas | 16 |
| Home | 16 |
| McpCredentialsPanel | 16 |
| PluginCompositionsSection | 16 |
| PluginStoreCard | 16 |
| ProjectStructurePanel | 16 |
| DevelopersPage | 15 |
| ExplorerTable | 15 |
| GraphExplorerView | 15 |
| ObservabilityPage | 15 |
| PluginVectorSpacesSection | 15 |
| ProjectDetailPage | 15 |
| RelationshipTable | 15 |
| ReleaseTimeline | 15 |
| TokenUsageSummaryView | 15 |
| UpdateInstallPanel | 15 |
| UpdatesPage | 15 |
| ClientAgentPage | 14 |
| FileLimitsPanel | 14 |
| PluginStoreDetail | 14 |
| ChatUsageView | 13 |
| CompletenessAlert | 13 |
| ImpactReportView | 13 |
| McpAnalyticsPage | 13 |
| PluginPermissionsPanel | 13 |
| ProjectUsagePanel | 13 |
| AuthenticatorSetupView | 12 |
| ClientAgentPackagesPanel | 12 |
| ClientAgentsPage | 12 |
| DatabaseConnectionUsage | 12 |
| DependencyGraph | 12 |
| ExtensionPointCard | 12 |
| GraphExplorerPage | 12 |
| GraphWorkbench | 12 |
| PluginLicensesSection | 12 |
| SourceFolderRow | 12 |
| UsageStatisticsPanel | 12 |
| DatabaseConnectionsPage | 11 |
| EntityPage | 11 |
| GrantLevel | 11 |
| Login | 11 |
| LogsPage | 11 |
| PluginExtensionPointsSection | 11 |
| PluginInstalledDetails | 11 |
| PluginSettingsPage | 11 |
| PluginStoreGrid | 11 |
| ProjectCreatePage | 11 |
| ProjectStatisticsPage | 11 |
| RecoveryCodeList | 11 |
| ReportsPage | 11 |
| SignInMethodsSection | 11 |
| SubscriptionMatrix | 11 |
| TokenAnalyticsPage | 11 |
| TraceOptions | 11 |
| UsersPage | 11 |
| CitationLinkSettings | 10 |
| FinishedRunList | 10 |
| IndexRunResources | 10 |
| IndexingPage | 10 |
| MonitoringSettingsPage | 10 |
| PluginDetailPage | 10 |
| PluginStoreBrowse | 10 |
| Recover | 10 |
| ResetPassword | 10 |

## Not valid

| Screenshot | Variants | Status | Reason |
|---|---|---|---|
| `api-analytics/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `api-analytics/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `api-docs/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, data, capture, compose |
| `api-docs/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `audit/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `audit/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `chat-analytics/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `chat-analytics/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `client-agents/account-approve` | de.dark, de.light, en.dark, en.light | missing | not generated yet |
| `client-agents/account-code` | de.dark, de.light, en.dark, en.light | missing | not generated yet |
| `client-agents/account-page` | de.dark, de.light, en.dark, en.light | missing | not generated yet |
| `client-agents/admin-areas` | de.dark, de.light, en.dark, en.light | missing | not generated yet |
| `client-agents/admin-devices` | de.dark, de.light, en.dark, en.light | missing | not generated yet |
| `client-agents/admin-diagnostics` | de.dark, de.light, en.dark, en.light | missing | not generated yet |
| `client-agents/admin-downloads` | de.dark, de.light, el.dark, el.light, en.dark, en.light | missing | not generated yet |
| `client-agents/admin-notice` | de.dark, de.light, en.dark, en.light | outdated | changed: capture |
| `client-agents/admin-policy` | de.dark, de.light, en.dark, en.light | outdated | changed: capture |
| `client-agents/admin-policy-notifications` | de.dark, de.light, en.dark, en.light | outdated | changed: capture |
| `database-connections/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `database-connections/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `database/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `database/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `diagnostics/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `diagnostics/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `embeddings/accelerators` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/calibration` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/catalog-compatibility` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/hardware` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `embeddings/hf-check-incompatible` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/hf-check-ok` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/hf-installed` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/hf-search` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/hf-unusable` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/live-usage` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `embeddings/nvidia-vulkan` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `embeddings/vulkan-driver` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `explorer/table-tab-columns` | tr.dark | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `explorer/table-tab-definitions` | tr.dark | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `explorer/table-tab-relationships` | tr.dark | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `impact/page` | ar.dark, ar.light, de.light, el.dark, en.dark, fr.dark | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `impact/report` | ar.dark, ar.light, el.dark, en.dark, fr.dark | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `indexing/all-running` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `interface/collapsed` | all | outdated | changed: code, style |
| `interface/notifications` | all | outdated | changed: code |
| `interface/search` | all | outdated | changed: code, style |
| `interface/shell` | all | outdated | changed: code, style |
| `interface/sidenav` | all | outdated | changed: style |
| `interface/theme-switch` | el.light, it.light, pt.light | outdated | changed: code, style |
| `interface/topbar` | all | outdated | changed: code, style |
| `interface/user-menu-cloud` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: capture |
| `interface/user-menu-cloud` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `license/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, text, data, capture, compose |
| `license/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `logs/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `logs/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `logs/security` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `logs/security` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `mcp-analytics/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `mcp-analytics/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `model-performance/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `model-performance/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `monitoring-settings/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `monitoring-settings/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `my-notifications/matrix` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, data, capture, compose |
| `my-notifications/matrix` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `my-notifications/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, data, capture, compose |
| `my-notifications/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `my-usage/mcp` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `my-usage/mcp` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `my-usage/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `my-usage/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `my-usage/tokens` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `my-usage/tokens` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `notifications/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, data, capture, compose |
| `notifications/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `notifications/tab-channels` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `notifications/tab-channels` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `notifications/tab-log` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `notifications/tab-log` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `notifications/tab-templates` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, text, data, capture, compose |
| `notifications/tab-templates` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `notifications/tab-types` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, data, capture, compose |
| `notifications/tab-types` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `observability/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `observability/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `observability/tab-export` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `observability/tab-export` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `observability/tab-exported` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `observability/tab-exported` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `observability/tab-grafana` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `observability/tab-grafana` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `observability/tab-status` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `observability/tab-status` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `operations/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `operations/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `overview/page` | all | outdated | changed: code, style |
| `plugins/cloud-artifacts` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/cloud-free-licence-declaration` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/cloud-free-licence-declaration-dialog` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/cloud-pending` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/free-licence-declaration-notification` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | missing | not generated yet |
| `projects/detail` | all | outdated | changed: code, style |
| `projects/links` | all | outdated | changed: style |
| `projects/list` | all | outdated | changed: code, style |
| `projects/quality` | all | outdated | changed: style |
| `projects/savebar` | all | outdated | changed: style |
| `projects/statistics` | all | outdated | changed: code, style |
| `projects/statistics-tab-indexing` | all | outdated | changed: style |
| `projects/statistics-tab-overview` | all | outdated | changed: style |
| `projects/statistics-tab-quality` | all | outdated | changed: style |
| `projects/statistics-tab-usage` | all | outdated | changed: style |
| `projects/tab-indexing` | all | outdated | changed: style |
| `projects/tab-overview` | all | outdated | changed: style |
| `projects/tab-search` | all | outdated | changed: style |
| `projects/tab-settings` | all | outdated | changed: style |
| `projects/tab-sources` | all | outdated | changed: style |
| `projects/wizard-details` | all | outdated | changed: code, style |
| `projects/wizard-errors` | all | outdated | changed: code, style |
| `projects/wizard-indexing` | all | outdated | changed: code, style |
| `projects/wizard-review` | all | outdated | changed: code, style |
| `projects/wizard-sources` | all | outdated | changed: code, style |
| `release-notes/new-for-you` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, data, capture, compose |
| `release-notes/new-for-you` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `release-notes/page` | all | outdated | changed: code, style, data, capture, compose |
| `reports/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `reports/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `search-quality/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `search-quality/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `search/attachment` | all | outdated | changed: code, style |
| `search/document` | all | outdated | changed: code, style |
| `search/empty` | all | outdated | changed: code, style |
| `search/page` | all | outdated | changed: code, style |
| `search/reranked` | all | outdated | changed: code, style, text, data, capture, compose |
| `settings/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `settings/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `settings/tab-code-extensions` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `settings/tab-code-extensions` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `settings/tab-general` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `settings/tab-general` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `settings/tab-indexing-search` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `settings/tab-indexing-search` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `settings/tab-privacy-retention` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `settings/tab-privacy-retention` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `setup/postgres-refused` | all | outdated | changed: code, data, capture, compose |
| `support/page` | all | outdated | changed: code, style |
| `system-monitor/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `system-monitor/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `token-analytics/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `token-analytics/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/container` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, data, capture, compose |
| `updates/container` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/install` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, data, capture, compose |
| `updates/install` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/notification-turn-off` | el.dark, el.light, es.dark, es.light, it.dark, it.light, pt.dark, pt.light | missing | not generated yet |
| `updates/package` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, text, data, capture, compose |
| `updates/package` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, text, data, capture, compose |
| `updates/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/save-bar` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, data, capture, compose |
| `updates/save-bar` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/security-release` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, data, capture, compose |
| `updates/security-release` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/settings` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, text, data, capture, compose |
| `updates/settings` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/tab-available` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, data, capture, compose |
| `updates/tab-available` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/tab-current` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, text, data, capture, compose |
| `updates/tab-current` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `updates/tab-history` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style, data, capture, compose |
| `updates/tab-history` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
| `usage-statistics/page` | el.dark, el.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, style |
| `usage-statistics/page` | es.dark, es.light | failed | last generation failed: generator exited with -532462766 |
