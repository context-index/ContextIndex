# Screenshot index

<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

508 screenshots, 9090 variants (9 languages: en, de, ar (RTL), tr, fr, es, it, pt, el; themes: light, dark). Images: repository `context-index/contextindex-docs-screenshots`, branch `work`, `img/docs/{name}.{lang}.{theme}.webp`; metadata: `docs-site/src/data/screenshots.json`. Sources scanned at `014afcf0`.

| Status | Variants |
|---|---|
| valid | 0 |
| outdated | 8982 |
| missing | 108 |
| failed | 0 |

How to read this: every screenshot has a stable id `<area>/<name>` (the site's `<Screenshot name>` and the image file stem). *Primary* are the components the capture target resolves to; *in picture* counts every component rendered in it, shared ones included. A change to any of them, to the style rules and design tokens they use, or to their strings in a language, marks exactly the affected variants outdated (`media status`, `media affected`). Details per screenshot: `media deps <id>`.

## Screenshots by area

### ai-models

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `ai-models/accelerators` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 0/18 |  |
| `ai-models/card-generating` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 81 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-idle` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 98 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-loading` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 92 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-pinned` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 111 | models | 0/18 | developer-guide/documentation.md, user-guide/local-ai-models.mdx |
| `ai-models/catalog-activate` | detail | `/admin/ai-models?tab=installed` | AiModelsPage | 67 | 99 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/catalog-entry` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 87 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/catalog-vision` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 64 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/chat-defaults` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 28 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool` | detail | `/admin/ai-models#hardware` | PluginDevicePoolSection | 13 | 45 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool-save-bar` | detail | `/admin/ai-models#hardware` | AiModelsPage | 67 | 7 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool-selection` | detail | `/admin/ai-models#hardware` | PluginDevicePoolSection | 13 | 54 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/endpoints` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 28 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/endpoints-private-http` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 900 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/energy-schedules` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 63 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/events` | page | `/admin/ai-models/events` | AiModelEventsPage | 79 | 176 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/gpu-panel` | detail | `/admin/ai-models?tab=loaded` | GpuAccelerationStatus | 10 | 35 | models | 0/18 | troubleshooting/gpu-not-used.mdx, user-guide/local-ai-models.mdx |
| `ai-models/hf-license` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 94 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/hf-search` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 73 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/installed-licences` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 6 | models | 0/18 |  |
| `ai-models/license-dialog` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 37 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/memory-settings` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 27 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/model-editor` | detail | `/admin/ai-models?tab=loaded` | RuntimeSettingsFields | 21 | 34 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/nvidia-vulkan` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 0/18 |  |
| `ai-models/offline` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 13 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/private-http-consent` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 900 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/project-models` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 24 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/remote-consent` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 18 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/search-filters` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 25 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/settings-save-bar` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 7 | models | 0/18 |  |
| `ai-models/status` | page | `/admin/ai-models` | AiModelsPage | 111 | 306 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/tab-find` | page | `/admin/ai-models?tab=find` | AiModelsPage | 111 | 244 | models | 0/18 |  |
| `ai-models/tab-installed` | page | `/admin/ai-models?tab=installed` | AiModelsPage | 111 | 241 | models | 0/18 |  |
| `ai-models/tab-loaded` | page | `/admin/ai-models?tab=loaded` | AiModelsPage | 111 | 302 | models | 0/18 |  |
| `ai-models/tab-settings` | page | `/admin/ai-models?tab=settings` | AiModelsPage | 111 | 423 | models | 0/18 |  |
| `ai-models/totals` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 20 | 38 | models | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/vulkan-driver` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 0/18 |  |
| `ai-models/web-consent` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 15 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/web-search` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 44 | admin | 0/18 | user-guide/local-ai-models.mdx |

### api-access

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-access/create` | detail | `/account/api-keys` | ApiKeysPage | 33 | 36 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/list` | detail | `/account/api-keys` | ApiKeysPage | 33 | 46 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/page` | page | `/account/api-keys` | ApiKeysPage | 79 | 209 | admin | 0/18 | user-guide/api-access.mdx |
| `api-access/secret` | detail | `/account/api-keys` | ApiKeysPage | 33 | 9 | admin | 0/18 | user-guide/api-access.mdx |

### api-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-analytics/charts` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 40 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/custom-range` | detail | `/monitoring/api?range=1h` | SystemMonitorPage | 58 | 31 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/filters` | detail | `/monitoring/api?range=1h` | ApiAnalyticsPage | 62 | 57 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/groups` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 21 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/page` | page | `/monitoring/api?range=1h` | ApiAnalyticsPage | 110 | 252 | admin | 0/18 | user-guide/api-analytics.mdx |
| `api-analytics/totals` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 26 | admin | 0/18 | user-guide/api-analytics.mdx |

### api-docs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-docs/page` | page | `/api/docs` |  | 2 | 116 | admin | 0/18 | user-guide/api-docs.mdx |

### audit

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `audit/failures` | detail | `/admin/audit` | AuditPage | 28 | 77 | admin | 0/18 | administration/security-and-audit.mdx |
| `audit/page` | page | `/admin/audit` | AuditPage | 77 | 248 | admin | 0/18 | administration/security-and-audit.mdx |

### chat

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat/answer` | detail | `/chat/{…}` | ChatAnswer | 28 | 25 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/attachment-plugin` | detail | `/chat/{…}` | ChatAttachmentBar | 8 | 21 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/background` | detail | `/chat` | ChatPage | 59 | 10 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/composer` | detail | `/chat/{…}` | ChatPage | 59 | 50 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/consent` | detail | `/chat/{…}` | ChatConsentCard | 15 | 18 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/documentation` | detail | `/chat/{…}` | ChatAnswer | 22 | 113 | workspace | 0/18 |  |
| `chat/header` | detail | `/chat/{…}` | ChatPage | 59 | 3 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/memory` | detail | `/chat/{…}` | ChatPage | 59 | 37 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/model-issue` | detail | `/chat/{…}` | ChatPage | 59 | 53 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/options` | detail | `/chat/{…}` | ChatPage | 59 | 29 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/page` | page | `/chat` | ChatPage | 107 | 213 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker` | detail | `/chat/{…}` | ChatModelPicker | 10 | 16 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker-busy` | detail | `/chat` | ChatModelPicker | 10 | 14 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/picker-vision` | detail | `/chat/{…}` | ChatModelPicker | 10 | 71 | workspace | 0/18 |  |
| `chat/queued` | detail | `/chat/{…}` | ChatAnswer | 29 | 14 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/scope` | detail | `/chat/{…}` | ChatPage | 59 | 22 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/sidebar` | detail | `/chat/{…}` | ChatPage | 59 | 7 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/sources` | detail | `/chat/{…}` | ChatPage | 59 | 34 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/stop` | detail | `/chat/{…}` | ChatPage | 59 | 41 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/think-hint` | detail | `/chat/{…}` | ChatPage | 59 | 51 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/unseen` | detail | `/chat` | ChatPage | 59 | 8 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/warmup` | detail | `/chat` | ChatAnswer, ChatPage | 59 | 39 | models | 0/18 | user-guide/ai-chat.mdx |
| `chat/welcome` | page | `/chat` | ChatPage | 107 | 218 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/welcome-documentation` | page | `/chat` | ChatPage | 107 | 822 | workspace | 0/18 | user-guide/ai-chat.mdx |

### chat-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat-analytics/by-model` | detail | `/monitoring/chat` | ChatUsageView | 21 | 26 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/by-user` | detail | `/monitoring/chat` | ChatAnalyticsPage | 30 | 29 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/page` | page | `/monitoring/chat` | ChatAnalyticsPage | 109 | 218 | admin | 0/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/totals` | detail | `/monitoring/chat` | ChatUsageView | 21 | 31 | admin | 0/18 | user-guide/chat-analytics.mdx |

### client-agents

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `client-agents/account-approve` | page |  | Home | 83 | 542 | admin | 0/18 | user-guide/client-agent.mdx |
| `client-agents/account-code` | detail | `/account/agent` | ClientAgentPage | 41 | 151 | admin | 0/18 | user-guide/client-agent.mdx |
| `client-agents/account-page` | page | `/account/agent` | ClientAgentPage | 84 | 511 | admin | 0/18 | user-guide/client-agent.mdx |
| `client-agents/account-usage` | detail | `/account/agent` | ClientAgentPage | 41 | 151 | admin | 0/18 | user-guide/client-agent.mdx |
| `client-agents/admin-areas` | page | `/admin/client-agents?tab=areas` | ClientAgentsPage | 94 | 674 | admin | 0/18 | administration/client-agents.mdx |
| `client-agents/admin-devices` | page | `/admin/client-agents?tab=devices` | ClientAgentsPage | 94 | 674 | admin | 0/18 | administration/client-agents.mdx |
| `client-agents/admin-diagnostics` | detail | `/admin/client-agents?tab=devices` | ClientAgentsPage | 51 | 321 | admin | 0/18 | administration/client-agents.mdx |
| `client-agents/admin-downloads` | page | `/admin/client-agents?tab=downloads` | ClientAgentsPage | 94 | 674 | admin | 0/18 | administration/client-agents.mdx |
| `client-agents/admin-notice` | page | `/admin/client-agents` | ClientAgentsPage | 94 | 674 | admin | 0/18 | administration/client-agents.mdx |
| `client-agents/admin-policy` | page | `/admin/client-agents?tab=policy` | ClientAgentsPage | 94 | 674 | admin | 0/18 | administration/client-agents.mdx |
| `client-agents/admin-policy-notifications` | detail | `/admin/client-agents?tab=policy` | ClientAgentsPage | 51 | 321 | admin | 0/18 |  |
| `client-agents/admin-usage` | page | `/admin/client-agents?tab=usage` | ClientAgentsPage | 94 | 674 | admin | 0/18 | administration/client-agents.mdx |

### dark-mode

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `dark-mode/dialog-done` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 0/9 |  |
| `dark-mode/dialog-ready` | detail | `/` | DarkModePluginDialog | 11 | 48 | admin | 0/9 |  |
| `dark-mode/overview` | page | `/` | Home | 83 | 274 | admin | 0/18 | plugins/dark-mode.mdx |
| `dark-mode/theme-switch` | detail | `/` | ThemeToggle | 69 | 2 | admin | 0/18 | plugins/dark-mode.mdx |

### database

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database/page` | page | `/admin/database` | DatabasePage | 77 | 178 | admin | 0/18 | administration/database.mdx |
| `database/postgres-selected` | detail | `/admin/database` | DatabasePage | 25 | 47 | admin | 0/18 | administration/database.mdx |
| `database/save-bar` | detail | `/admin/database` | DatabasePage | 25 | 4 | admin | 0/18 |  |

### database-connections

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database-connections/checks` | detail | `/admin/database-connections` | ConnectorChecks | 16 | 65 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/defaults-save-bar` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 6 | admin | 0/18 |  |
| `database-connections/form` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 121 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/orphan-pending` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 306 | admin | 0/18 |  |
| `database-connections/page` | page | `/admin/database-connections` | DatabaseConnectionsPage | 87 | 330 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/project-databases` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 35 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/save-bar` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 4 | admin | 0/18 |  |
| `database-connections/usage` | detail | `/admin/database-connections` | DatabaseConnectionUsage | 18 | 32 | admin | 0/18 | administration/database-connections.mdx |

### deployment

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `deployment/central-brand` | detail | `/admin/diagnostics` | SideNav | 8 | 5 | admin | 0/18 | administration/deployment-modes.mdx |
| `deployment/central-policy` | detail | `/admin/diagnostics` | DiagnosticsPage | 28 | 10 | admin | 0/18 | administration/deployment-modes.mdx |
| `deployment/central-system` | detail | `/admin/diagnostics` | DiagnosticsPage, SourcePolicyPanel | 28 | 81 | admin | 0/18 | administration/deployment-modes.mdx |

### developers

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `developers/credentials` | detail | `/developers?tab=local` | McpCredentialsPanel | 13 | 24 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/http-api` | detail | `/developers?tab=local` | DevelopersPage | 27 | 17 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/local` | detail | `/developers?tab=local` | DevelopersPage | 27 | 48 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/page` | page | `/developers` | DevelopersPage | 80 | 224 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/remote` | detail | `/developers?tab=local` | DevelopersPage | 40 | 35 | admin | 0/18 | user-guide/integrations.mdx |
| `developers/tab-api` | detail | `/developers?tab=local` | DevelopersPage | 27 | 20 | admin | 0/18 |  |
| `developers/tab-cli` | detail | `/developers?tab=local` | DevelopersPage | 27 | 31 | admin | 0/18 |  |
| `developers/tab-local` | detail | `/developers?tab=local` | DevelopersPage | 27 | 76 | admin | 0/18 |  |
| `developers/tab-remote` | detail | `/developers?tab=local` | DevelopersPage | 40 | 84 | admin | 0/18 |  |

### diagnostics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `diagnostics/page` | page | `/admin/diagnostics` | DiagnosticsPage | 77 | 266 | admin | 0/18 | administration/diagnostics.mdx |

### embeddings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `embeddings/accelerators` | detail |  |  (unresolved) | 384 | 6512 | admin | 0/18 |  |
| `embeddings/calibration` | detail |  |  (unresolved) | 384 | 6512 | admin | 0/18 |  |
| `embeddings/catalog-compatibility` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 67 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/change-model` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 81 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/downloading` | detail |  | ModelsPage | 77 | 40 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hardware` | page | `/admin/models?tab=hardware` | ModelsPage | 119 | 329 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-incompatible` | detail |  | HfEmbeddingSection | 29 | 103 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-ok` | detail |  | HfEmbeddingSection | 29 | 100 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-installed` | detail | `/admin/models?tab=models` | HfEmbeddingSection | 29 | 71 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-search` | detail | `/admin/models?tab=models` | HfEmbeddingSection | 29 | 51 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-unusable` | detail | `/admin/models?tab=models` | HfEmbeddingSection | 29 | 74 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/license` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 20 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/live-usage` | detail | `/admin/models?tab=hardware` | ModelsPage | 78 | 34 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/model-card` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 82 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/nvidia-vulkan` | detail |  |  (unresolved) | 384 | 6512 | admin | 0/18 |  |
| `embeddings/page` | page | `/admin/models` | ModelsPage | 118 | 338 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profile-editor` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 53 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profiles` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 68 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/projects` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 45 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/tab-acceleration` | page | `/admin/models?tab=acceleration` | ModelsPage | 118 | 266 | admin | 0/18 |  |
| `embeddings/tab-models` | page | `/admin/models?tab=models` | ModelsPage | 118 | 338 | admin | 0/18 |  |
| `embeddings/tab-providers` | page | `/admin/models?tab=providers` | ModelsPage | 118 | 233 | admin | 0/18 |  |
| `embeddings/tab-vector-spaces` | page | `/admin/models?tab=vector-spaces` | ModelsPage | 118 | 225 | admin | 0/18 |  |
| `embeddings/use-model` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 27 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/vulkan-driver` | detail |  |  (unresolved) | 384 | 6512 | admin | 0/18 |  |

### explorer

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `explorer/entity` | page | `/explore/entity` | EntityPage | 95 | 203 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/entity-tab-diagram` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 48 | 45 | workspace | 0/18 |  |
| `explorer/entity-tab-impact` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 50 | workspace | 0/18 |  |
| `explorer/entity-tab-overview` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 13 | workspace | 0/18 |  |
| `explorer/entity-tab-relationships` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 46 | workspace | 0/18 |  |
| `explorer/entity-tab-trace` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 77 | workspace | 0/18 |  |
| `explorer/hierarchy` | page | `/explore/hierarchy` | HierarchyPage | 76 | 170 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/page` | page | `/explore` | ExplorePage | 83 | 201 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/table` | page | `/explore/table` | TablePage | 86 | 176 | workspace | 0/18 | user-guide/knowledge-explorer.mdx |
| `explorer/table-tab-columns` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 22 | workspace | 0/18 |  |
| `explorer/table-tab-definitions` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 21 | workspace | 0/18 |  |
| `explorer/table-tab-relationships` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 37 | workspace | 0/18 |  |

### graph

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `graph/architecture` | page | `/graph/architecture` | GraphExplorerPage | 95 | 202 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/canvas-toolbar` | detail |  | GraphCanvas | 8 | 5 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/cross-project` | page | `/graph/cross-project` | GraphExplorerPage | 95 | 204 | workspace | 0/18 |  |
| `graph/evidence` | detail |  | GraphExplorerView | 36 | 13 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/files` | page | `/graph/files` | GraphExplorerPage | 95 | 219 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/knowledge` | page | `/graph/knowledge` | GraphExplorerPage | 95 | 225 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/landing` | page | `/graph` | GraphExplorerPage | 95 | 170 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/mermaid` | detail |  | GraphExplorerView | 36 | 9 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/reset-expansions` | detail |  | GraphExplorerPage | 45 | 29 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/table` | page | `/graph/knowledge` | GraphExplorerPage | 95 | 254 | workspace | 0/18 | user-guide/graph-explorer.mdx |
| `graph/toolbar` | detail |  | GraphExplorerView | 36 | 17 | workspace | 0/18 | user-guide/graph-explorer.mdx |

### impact

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `impact/page` | page | `/impact` | ImpactPage | 91 | 215 | workspace | 0/18 | user-guide/impact-analysis.mdx |
| `impact/report` | detail | `/impact?key=` | ImpactReportView | 25 | 35 | workspace | 0/18 | user-guide/impact-analysis.mdx |

### indexing

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `indexing/all-running` | detail | `/indexing` | IndexingPage | 43 | 74 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/diagnostics` | detail | `/indexing?project=eshop` | IndexingPage | 43 | 21 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/now` | detail |  | IndexingPage | 43 | 305 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/page` | page | `/indexing` | IndexingPage | 90 | 360 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run` | page | `/indexing/runs/…` | IndexRunPage | 83 | 316 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-filters` | detail | `/indexing` | IndexingPage | 43 | 33 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-log` | detail | `/indexing/runs/{…}` | IndexRunPage | 34 | 34 | admin | 0/18 | user-guide/indexing-jobs.mdx |
| `indexing/runs` | detail | `/indexing` | RunsTable | 23 | 97 | admin | 0/18 | user-guide/indexing-jobs.mdx |

### interface

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `interface/build-state` | detail | `/` | UserMenu | 9 | 3 | workspace | 0/18 |  |
| `interface/collapsed` | page | `/` | Home | 83 | 254 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/dark-mode-dialog` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 0/9 | user-guide/interface.mdx |
| `interface/dark-mode-dialog-not-approved` | detail | `/` | DarkModePluginDialog | 11 | 39 | admin | 0/9 |  |
| `interface/dark-mode-notice` | detail | `/` | ThemeNotice | 12 | 5 | admin | 0/9 | user-guide/interface.mdx |
| `interface/indexing-menu` | detail | `/` | IndexingActivityMenu | 8 | 18 | workspace | 0/18 |  |
| `interface/language` | detail | `/` | LanguageSwitch | 4 | 14 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/model-downloads-menu` | detail | `/` | ModelDownloadsMenu | 8 | 23 | workspace | 0/18 |  |
| `interface/notifications` | detail | `/` | NotificationBell | 15 | 61 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/phone` | detail | `/` | Home | 35 | 361 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/phone-menu` | detail | `/` | Home | 35 | 361 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/search` | page | `/` | Home | 83 | 299 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/shell` | page | `/` | Home | 86 | 270 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/sidenav` | detail | `/` | AppShell | 13 | 140 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/switcher` | detail | `/` | Menu | 5 | 2 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/theme-switch` | detail | `/` | ThemeToggle | 69 | 9 | admin | 0/9 | user-guide/interface.mdx |
| `interface/topbar` | detail | `/` | TopBar | 69 | 13 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/user-menu` | detail | `/` | UserMenu | 9 | 33 | workspace | 0/18 | user-guide/interface.mdx |
| `interface/user-menu-cloud` | detail | `/admin/plugins/store` | UserMenuCloudItem | 9 | 38 | admin | 0/18 | administration/contextindex-cloud.mdx |

### license

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `license/page` | page | `/license` | LicensePage | 73 | 165 | admin | 0/18 | user-guide/interface.mdx |

### logs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `logs/delete-dialog` | detail | `/admin/logs` | LogsPage | 33 | 29 | admin | 0/18 | administration/logs.mdx |
| `logs/email-dialog` | detail | `/admin/logs` | LogsPage | 33 | 26 | admin | 0/18 | administration/logs.mdx |
| `logs/entry` | detail | `/admin/logs` | LogsPage | 33 | 49 | admin | 0/18 | administration/logs.mdx |
| `logs/filters` | detail | `/admin/logs` | LogsPage | 33 | 41 | admin | 0/18 | administration/logs.mdx |
| `logs/page` | page | `/admin/logs` | LogsPage | 82 | 187 | admin | 0/18 | administration/logs.mdx |
| `logs/security` | page | `/admin/logs` | LogsPage | 82 | 190 | admin | 0/18 | administration/logs.mdx |

### mcp-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `mcp-analytics/breakdowns` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage, RequestAnalyticsView | 30 | 46 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/filters` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 62 | 48 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/page` | page | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 112 | 270 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/sessions` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 40 | 14 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/tools` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 20 | 17 | admin | 0/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/totals` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 20 | 29 | admin | 0/18 | user-guide/mcp-analytics.mdx |

### model-performance

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `model-performance/page` | page | `/monitoring/models` | ModelPerformancePage | 77 | 220 | admin | 0/18 | user-guide/model-performance.mdx |

### monitoring-settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `monitoring-settings/maintenance` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 66 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/page` | page | `/admin/monitoring` | MonitoringSettingsPage | 78 | 297 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/retention` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 71 | admin | 0/18 | administration/monitoring.mdx |
| `monitoring-settings/save-bar` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 7 | admin | 0/18 |  |
| `monitoring-settings/thresholds` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 42 | admin | 0/18 | administration/monitoring.mdx |

### my-notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-notifications/matrix` | detail | `/account/notifications` | Section | 12 | 162 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/page` | page | `/account/notifications` | MyNotificationsPage | 79 | 323 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-hours` | detail | `/account/notifications` | Section | 10 | 32 | admin | 0/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-save-bar` | detail | `/account/notifications` | MyNotificationsPage | 30 | 7 | admin | 0/18 |  |
| `my-notifications/subscription-save-bar` | detail | `/account/notifications` | MyNotificationsPage | 30 | 7 | admin | 0/18 |  |
| `my-notifications/targets` | detail | `/account/notifications` | Section | 30 | 20 | admin | 0/18 | user-guide/my-notifications.mdx |

### my-usage

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-usage/mcp` | page | `/account/usage` | MyUsagePage | 112 | 218 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/page` | page | `/account/usage` | MyUsagePage | 112 | 214 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/range` | detail | `/account/usage` | MyUsagePage | 64 | 31 | admin | 0/18 | user-guide/my-usage.mdx |
| `my-usage/tokens` | page | `/account/usage` | MyUsagePage | 112 | 205 | admin | 0/18 | user-guide/my-usage.mdx |

### notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `notifications/channel-rules` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 43 | admin | 0/18 | administration/notifications.mdx |
| `notifications/channel-save-bar` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 7 | admin | 0/18 |  |
| `notifications/delivery` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 24 | admin | 0/18 | administration/notifications.mdx |
| `notifications/email` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 47 | admin | 0/18 | administration/notifications.mdx |
| `notifications/email-layout` | detail |  |  | 2 | 21 | admin | 0/18 | administration/notifications.mdx |
| `notifications/log` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 122 | admin | 0/18 | administration/notifications.mdx |
| `notifications/mail-capture` | detail | `/admin/notifications` | DevelopmentMailNotice | 5 | 2 | admin | 0/18 | administration/notifications.mdx |
| `notifications/page` | page | `/admin/notifications` | NotificationsPage | 90 | 302 | admin | 0/18 | administration/notifications.mdx |
| `notifications/rules-save-bar` | detail | `/admin/notifications?tab=channels` | NotificationsPage | 43 | 7 | admin | 0/18 |  |
| `notifications/tab-channels` | page | `/admin/notifications?tab=channels` | NotificationsPage | 90 | 312 | admin | 0/18 |  |
| `notifications/tab-log` | page | `/admin/notifications?tab=log` | NotificationsPage | 90 | 273 | admin | 0/18 |  |
| `notifications/tab-templates` | page | `/admin/notifications?tab=templates` | NotificationsPage | 90 | 305 | admin | 0/18 |  |
| `notifications/tab-types` | page | `/admin/notifications?tab=types` | NotificationsPage | 90 | 340 | admin | 0/18 |  |
| `notifications/telegram` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 27 | admin | 0/18 | administration/notifications.mdx |
| `notifications/types` | detail | `/admin/notifications?tab=types` | NotificationTypeMatrix | 6 | 174 | admin | 0/18 | administration/notifications.mdx |
| `notifications/webhook-editor` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 176 | admin | 0/18 | administration/notifications.mdx |
| `notifications/webhooks` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 68 | admin | 0/18 | administration/notifications.mdx |

### oauth-clients

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `oauth-clients/connection` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 13 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent` | detail | `/account/consent?client_id=vscode-mcp&redirect_uri=` | AuthLayout, MainLayout | 72 | 21 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent-dynamic` | detail | `/account/consent?client_id=` | AuthLayout, MainLayout | 72 | 25 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/form` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 14 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/list` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 6 | admin | 0/18 | administration/oauth-clients.mdx |
| `oauth-clients/page` | page | `/admin/oauth-clients` | OAuthClientsPage | 76 | 171 | admin | 0/18 | administration/oauth-clients.mdx |

### observability

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `observability/export` | detail | `/admin/observability` | ObservabilityPage | 34 | 45 | admin | 0/18 | administration/observability.mdx |
| `observability/exported` | detail | `/admin/observability` | ExportedSignalsSection | 17 | 69 | admin | 0/18 | administration/observability.mdx |
| `observability/log-store` | detail | `/admin/observability` | ObservabilityPage | 34 | 52 | admin | 0/18 | administration/observability.mdx |
| `observability/metrics` | detail | `/admin/observability` | ObservabilityPage | 34 | 95 | admin | 0/18 | administration/observability.mdx |
| `observability/page` | page | `/admin/observability` | ObservabilityPage | 84 | 224 | admin | 0/18 | administration/observability.mdx |
| `observability/save-bar` | detail | `/admin/observability?tab=export` | ObservabilityPage | 34 | 7 | admin | 0/18 |  |
| `observability/status-failing` | detail | `/admin/observability?tab=status` | ObservabilityPage | 34 | 28 | admin | 0/18 | administration/observability.mdx |
| `observability/tab-export` | page | `/admin/observability?tab=export` | ObservabilityPage | 84 | 264 | admin | 0/18 |  |
| `observability/tab-exported` | page | `/admin/observability?tab=exported` | ObservabilityPage | 84 | 245 | admin | 0/18 |  |
| `observability/tab-grafana` | page | `/admin/observability?tab=grafana` | ObservabilityPage | 84 | 158 | admin | 0/18 |  |
| `observability/tab-status` | page | `/admin/observability?tab=status` | ObservabilityPage | 84 | 227 | admin | 0/18 |  |

### operations

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `operations/health` | detail | `/operations` | OperationsDashboardPage | 31 | 70 | admin | 0/18 | user-guide/operations-dashboard.mdx |
| `operations/kpis` | detail | `/operations` | OperationsDashboardPage | 31 | 28 | admin | 0/18 | user-guide/operations-dashboard.mdx |
| `operations/page` | page | `/operations` | OperationsDashboardPage | 82 | 313 | admin | 0/18 | user-guide/operations-dashboard.mdx |

### overview

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `overview/health` | detail | `/` | Home | 35 | 20 | workspace | 0/18 | user-guide/overview.mdx |
| `overview/page` | page | `/` | Home | 83 | 277 | workspace | 0/18 | user-guide/overview.mdx |

### plugin-store

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugin-store/card-states` | detail |  | PluginStoreGrid | 19 | 40 | admin | 0/18 |  |

### plugin-ui

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugin-ui/admin-list` | detail | `/admin/plugins/features?point=ui-contributions` | PluginUiContributionsSection | 7 | 19 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/download` | detail | `/` | PluginContribution | 16 | 14 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/error-card` | detail | `/operations` | OperationsDashboardPage | 36 | 9 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/home-card` | detail | `/` | Home | 35 | 1 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/home-section` | detail | `/` | Home | 35 | 3 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/notification-type` | detail | `/account/notifications` | SubscriptionMatrix | 5 | 5 | admin | 0/18 | user-guide/my-notifications.mdx |
| `plugin-ui/notification-type-admin` | detail | `/admin/notifications` | NotificationTypeMatrix | 6 | 12 | admin | 0/18 | administration/notifications.mdx |
| `plugin-ui/page` | page | `/plugins/{…}/{…}` | PluginPage | 75 | 156 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/settings` | detail | `/account/profile` | ProfilePage | 51 | 14 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/theme-switch` | detail | `/admin/notifications` | ThemeToggle | 69 | 2 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/top-bar` | detail | `/` | TopBar | 69 | 13 | admin | 0/18 | administration/plugin-ui.mdx |

### plugins

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugins/acceleration` | detail | `/admin/ai-models#hardware` | PluginAccelerationSection | 20 | 43 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `plugins/analyzers` | detail | `/admin/settings#code-extensions` | CodeExtensionRegistries | 20 | 37 | admin | 0/18 | administration/settings.mdx |
| `plugins/approval-help` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 15 | admin | 0/18 |  |
| `plugins/approval-records` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 19 | admin | 0/18 |  |
| `plugins/approval-review` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginApprovePanel | 15 | 38 | admin | 0/18 |  |
| `plugins/approve-pending` | detail | `/admin/plugins` | PluginAttentionStrip | 30 | 6 | admin | 0/18 |  |
| `plugins/approve-permissions` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginApprovePanel | 15 | 51 | admin | 0/18 | administration/plugins.mdx |
| `plugins/approve-verified` | detail | `/admin/plugins/sample-proto` | PluginApprovePanel | 15 | 38 | admin | 0/18 | administration/plugins.mdx |
| `plugins/attention` | detail | `/admin/plugins` | PluginAttentionStrip | 30 | 6 | admin | 0/18 |  |
| `plugins/catalog-locked` | detail | `/admin/plugins/settings` | PluginCatalogSection | 14 | 42 | admin | 0/18 |  |
| `plugins/catalog-save-bar` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 7 | admin | 0/18 |  |
| `plugins/catalog-source` | detail | `/admin/plugins/settings` | PluginCatalogSection | 14 | 21 | admin | 0/18 | administration/plugins.mdx |
| `plugins/cloud-artifacts` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 25 | admin | 0/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-catalog-auto-check` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 238 | admin | 0/18 |  |
| `plugins/cloud-free-licence-declaration` | detail | `/admin/plugins/store` | FreeLicenseDeclarationPanel | 10 | 39 | admin | 0/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-free-licence-declaration-dialog` | detail | `/admin/plugins/store` | FreeLicenseDeclarationPanel | 10 | 39 | admin | 0/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-install-free-terms` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 238 | admin | 0/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-licensing-change` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 238 | admin | 0/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-pending` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 6 | admin | 0/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-settings-save-bar` | detail | `/admin/plugins/store` | PluginStorePage | 56 | 7 | admin | 0/18 |  |
| `plugins/cloud-store-needs-link` | detail | `/admin/plugins/store` | PluginStorePage | 56 | 379 | admin | 0/18 |  |
| `plugins/credential-remove` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginDetailPage | 51 | 12 | admin | 0/18 | administration/plugins.mdx |
| `plugins/data` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 56 | admin | 0/18 | administration/plugin-data.mdx |
| `plugins/data-details` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 38 | admin | 0/18 | administration/plugin-data.mdx |
| `plugins/data-quota-dialog` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 27 | admin | 0/18 | administration/plugin-data.mdx |
| `plugins/detail` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 87 | admin | 0/18 |  |
| `plugins/detail-usage-sharing` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 14 | admin | 0/18 |  |
| `plugins/detail-where` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 2 | admin | 0/18 |  |
| `plugins/extension-points-pending` | detail | `/admin/plugins/features?point=vector-search` | ExtensionPointCard | 12 | 9 | admin | 0/18 | administration/plugins.mdx |
| `plugins/features` | page | `/admin/plugins/features` | PluginFeaturesPage | 91 | 252 | admin | 0/18 | administration/plugins.mdx |
| `plugins/features-licence` | detail | `/admin/plugins/features?point=vector-search` | PluginExtensionPointsSection | 40 | 16 | admin | 0/18 |  |
| `plugins/features-no-match` | detail | `/admin/plugins/features` | PluginExtensionPointsSection | 40 | 27 | admin | 0/18 | administration/plugins.mdx |
| `plugins/features-phone` | page | `/admin/plugins/features` | PluginFeaturesPage | 91 | 91 | admin | 0/18 |  |
| `plugins/features-review` | detail | `/admin/plugins/features?point=vector-search` | PluginApprovePanel | 15 | 51 | admin | 0/18 |  |
| `plugins/features-search` | page | `/admin/plugins/features` | PluginFeaturesPage | 91 | 200 | admin | 0/18 |  |
| `plugins/features-search-phone` | page | `/admin/plugins/features` | PluginFeaturesPage | 91 | 91 | admin | 0/18 |  |
| `plugins/free-licence` | detail | `/admin/plugins/example.free?tab=licence` | PluginLicensePanel | 15 | 7 | admin | 0/18 | administration/plugins.mdx |
| `plugins/free-licence-declaration-notification` | detail | `/admin/plugins/store` | NotificationBell | 15 | 64 | admin | 0/18 | administration/contextindex-cloud.mdx |
| `plugins/host-version` | detail | `/admin/plugins` | PluginHostVersionSection | 19 | 60 | admin | 0/18 | administration/plugins.mdx |
| `plugins/incompatible-dialog` | detail | `/admin/plugins/store` | PluginIncompatibleDialog | 8 | 19 | admin | 0/18 |  |
| `plugins/install` | detail | `/admin/plugins` | PluginsPage | 52 | 215 | admin | 0/18 | administration/plugins.mdx |
| `plugins/installed-built-in` | detail | `/admin/plugins` | PluginInstalledList | 30 | 92 | admin | 0/18 | administration/plugins.mdx |
| `plugins/installed-details` | detail | `/admin/plugins/example.search-connector?tab=technical` | PluginInstalledDetails | 19 | 21 | admin | 0/18 | administration/plugins.mdx |
| `plugins/installed-list` | detail | `/admin/plugins` | PluginInstalledList | 30 | 87 | admin | 0/18 | administration/plugins.mdx |
| `plugins/installed-menu` | detail | `/admin/plugins` | PluginInstalledList | 30 | 9 | admin | 0/18 | administration/plugins.mdx |
| `plugins/installed-test-detail` | detail | `/admin/plugins/sample-proto` | PluginDetailPage | 50 | 92 | admin | 0/18 |  |
| `plugins/installed-test-package` | detail | `/admin/plugins` | PluginInstalledList | 30 | 21 | admin | 0/18 |  |
| `plugins/languages` | detail | `/admin/settings#supported-languages` | CodeExtensionRegistries | 20 | 49 | admin | 0/18 | administration/settings.mdx |
| `plugins/license-settings-account` | detail | `/admin/plugins/settings` | PluginLicensesSection | 27 | 26 | admin | 0/18 | administration/plugins.mdx |
| `plugins/license-settings-save-bar` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 7 | admin | 0/18 |  |
| `plugins/loading` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 17 | admin | 0/18 | administration/plugins.mdx |
| `plugins/overview` | detail | `/admin/plugins` | PluginsPage | 52 | 88 | admin | 0/18 | administration/plugins.mdx |
| `plugins/page` | page | `/admin/plugins` | PluginsPage | 96 | 269 | admin | 0/18 |  |
| `plugins/permission-endpoint` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginPermissionsPanel | 12 | 20 | admin | 0/18 | administration/plugins.mdx |
| `plugins/permissions` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginPermissionsPanel | 12 | 45 | admin | 0/18 | administration/plugins.mdx |
| `plugins/settings` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 131 | admin | 0/18 |  |
| `plugins/store` | detail |  | PluginStoreBrowse | 51 | 78 | admin | 0/18 | administration/plugin-store.mdx |
| `plugins/store-cloud-link` | detail | `/admin/plugins/store` | PluginStorePage | 56 | 6 | admin | 0/18 |  |
| `plugins/store-detail` | detail | `/admin/plugins/store` | PluginStoreDetail | 43 | 74 | admin | 0/18 | administration/plugin-store.mdx |
| `plugins/store-detail-licensing-change` | detail | `/admin/plugins/store` | PluginStoreDetail | 43 | 320 | admin | 0/18 | administration/contextindex-cloud.mdx |
| `plugins/store-detail-needs-link` | detail | `/admin/plugins/store` | PluginStoreDetail | 43 | 320 | admin | 0/18 |  |
| `plugins/store-empty` | detail | `/admin/plugins/store` | PluginStoreBrowse | 51 | 38 | admin | 0/18 | administration/plugin-store.mdx |
| `plugins/store-offline` | detail | `/admin/plugins/store` | PluginStoreBrowse | 51 | 34 | admin | 0/18 | administration/plugin-store.mdx |
| `plugins/store-test-card` | detail |  | PluginStoreCard | 12 | 29 | admin | 0/18 |  |
| `plugins/store-test-detail` | detail |  | PluginStoreDetail | 43 | 57 | admin | 0/18 |  |
| `plugins/store-untested` | detail | `/admin/plugins/store` | PluginStoreDetail | 43 | 320 | admin | 0/18 |  |
| `plugins/tabs` | detail | `/admin/plugins` | PluginTabs | 3 | 30 | admin | 0/18 |  |
| `plugins/test-index-download` | detail |  | PluginCloudSection | 35 | 11 | admin | 0/18 |  |
| `plugins/upload-free-terms` | detail | `/admin/plugins` | PluginPackageUpload | 14 | 8 | admin | 0/18 | administration/plugins.mdx |

### profile

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `profile/account` | detail | `/account/profile` | ProfilePage | 51 | 17 | admin | 0/18 | user-guide/signing-in.mdx |
| `profile/citation-links` | detail | `/account/profile` | CitationLinkSettings | 14 | 2 | admin | 0/18 | mcp/clickable-citations.md |
| `profile/password-fields` | detail | `/account/profile` | ProfilePage | 51 | 11 | admin | 0/18 |  |
| `profile/recovery-codes` | detail | `/account/profile` | ProfilePage | 51 | 16 | admin | 0/18 | user-guide/signing-in.mdx |
| `profile/rename-method` | detail | `/account/profile` | SignInMethodsSection | 36 | 8 | admin | 0/18 | user-guide/signing-in.mdx |
| `profile/security` | detail | `/account/profile` | SignInMethodsSection | 36 | 35 | admin | 0/18 | user-guide/signing-in.mdx |

### projects

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `projects/change-database` | detail | `/projects/gin?tab=settings` | ProjectDatabasePanel | 20 | 53 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/compositions` | detail | `/projects/my-blog#compositions` | PluginCompositionsSection | 26 | 14 | admin | 0/18 |  |
| `projects/database` | detail | `/projects/gin?tab=settings` | ProjectDatabasePanel | 20 | 34 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/detail` | page | `/projects/fastapi` | ProjectDetailPage | 107 | 320 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/file-limits` | detail | `/projects/eshop/statistics?tab=quality` | FileLimitsPanel | 16 | 33 | workspace | 0/18 | user-guide/large-files.md |
| `projects/folder` | detail |  | FolderEditor | 18 | 65 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/links` | detail | `/projects/fastapi?tab=sources` | ProjectDetailPage | 64 | 14 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/list` | page | `/projects` | ProjectListPage | 79 | 206 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/quality` | detail | `/projects/eshop/statistics?tab=quality` | ProjectStatisticsPage | 42 | 39 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/range-custom` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 61 | 31 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/savebar` | detail | `/projects/fastapi?tab=sources` | ProjectDetailPage | 64 | 7 | workspace | 0/18 |  |
| `projects/savebar-dirty` | detail | `/projects/fastapi?tab=sources` | SettingsSaveBar | 7 | 7 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/statistics` | page | `/projects/eshop/statistics` | ProjectStatisticsPage | 91 | 299 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/statistics-tab-indexing` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 91 | workspace | 0/18 |  |
| `projects/statistics-tab-overview` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 146 | workspace | 0/18 |  |
| `projects/statistics-tab-quality` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 50 | workspace | 0/18 |  |
| `projects/statistics-tab-usage` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 70 | 65 | workspace | 0/18 |  |
| `projects/structure` | detail | `/projects/eshop?tab=overview` | ProjectStructurePanel | 13 | 25 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/tab-indexing` | detail |  | ProjectDetailPage | 64 | 116 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/tab-overview` | detail |  | ProjectDetailPage | 64 | 74 | workspace | 0/18 |  |
| `projects/tab-search` | detail |  | ProjectDetailPage | 64 | 91 | workspace | 0/18 |  |
| `projects/tab-settings` | detail |  | ProjectDetailPage | 64 | 64 | workspace | 0/18 |  |
| `projects/tab-sources` | detail |  | ProjectDetailPage | 64 | 83 | workspace | 0/18 |  |
| `projects/usage` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 61 | 65 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-browse` | detail | `/projects/new` | FolderBrowseButton | 9 | 23 | workspace | 0/18 |  |
| `projects/wizard-database` | page | `/projects/new` | ProjectCreatePage | 84 | 635 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-details` | page | `/projects/new` | ProjectCreatePage | 110 | 201 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-embedding` | page | `/projects/new` | ProjectCreatePage | 84 | 635 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-errors` | page | `/projects/new` | ProjectCreatePage | 110 | 213 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-filetypes` | detail | `/projects/new` | ProjectCreatePage | 34 | 22 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-folder` | detail | `/projects/new` | SourceFolderRow | 19 | 14 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-review` | page | `/projects/new` | ProjectCreatePage | 84 | 222 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-schedule` | page | `/projects/new` | ProjectCreatePage | 84 | 635 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/wizard-sources` | page | `/projects/new` | ProjectCreatePage | 84 | 238 | workspace | 0/18 | user-guide/projects.mdx |

### release-notes

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `release-notes/new-for-you` | page | `/release-notes` | ReleaseNotesPage | 75 | 220 | admin | 0/18 | user-guide/release-notes.mdx |
| `release-notes/page` | page | `/release-notes` | ReleaseNotesPage | 75 | 202 | workspace | 0/18 | user-guide/release-notes.mdx |

### reports

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `reports/page` | page | `/reports` | ReportsPage | 87 | 192 | admin | 0/18 | user-guide/reports.mdx |
| `reports/tab-api-mcp` | detail | `/reports?tab=search` | ReportsPage | 33 | 19 | admin | 0/18 |  |
| `reports/tab-indexing` | detail | `/reports?tab=search` | ReportsPage | 33 | 60 | admin | 0/18 |  |
| `reports/tab-knowledge` | detail | `/reports?tab=search` | ReportsPage | 33 | 28 | admin | 0/18 |  |
| `reports/tab-search` | detail | `/reports?tab=search` | ReportsPage | 33 | 21 | admin | 0/18 |  |
| `reports/tiles` | detail | `/reports?tab=search` | ReportsPage | 33 | 6 | admin | 0/18 | user-guide/reports.mdx |

### search

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search/attachment` | page | `/documents/…` | DocumentPage | 75 | 207 | workspace | 0/18 | user-guide/attachments.md |
| `search/attachment-link` | detail | `/documents/{…}` | DocumentPage | 21 | 21 | workspace | 0/18 | user-guide/attachments.md |
| `search/document` | page | `/documents/…` | DocumentPage | 75 | 200 | workspace | 0/18 | user-guide/search.mdx |
| `search/document-load-more` | detail | `/documents/{…}` | AttachmentCard, DocumentPage | 21 | 71 | workspace | 0/18 | user-guide/search.mdx |
| `search/empty` | page | `/search` | SearchPage | 88 | 171 | workspace | 0/18 | user-guide/search.mdx |
| `search/filters` | detail |  | SearchPage | 37 | 28 | workspace | 0/18 | user-guide/search.mdx |
| `search/page` | page | `/search` | SearchPage | 88 | 209 | workspace | 0/18 | user-guide/search.mdx |
| `search/reranked` | detail |  |  (unresolved) | 384 | 6512 | workspace | 0/18 |  |
| `search/result` | detail |  | SearchResultCard | 6 | 9 | workspace | 0/18 | user-guide/search.mdx |

### search-quality

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search-quality/kpis` | detail | `/monitoring/search` | SearchQualityPage | 33 | 18 | admin | 0/18 | user-guide/search-quality.mdx |
| `search-quality/page` | page | `/monitoring/search` | SearchQualityPage | 109 | 249 | admin | 0/18 | user-guide/search-quality.mdx |
| `search-quality/reference` | detail | `/monitoring/search` | SearchQualityPage | 33 | 43 | admin | 0/18 | user-guide/search-quality.mdx |

### settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `settings/attachments` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 329 | admin | 0/18 |  |
| `settings/code-extensions` | detail | `/admin/settings#code-extensions` | CodeExtensionRegistries | 20 | 82 | admin | 0/18 |  |
| `settings/embedding-scope` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 50 | admin | 0/18 | administration/indexing-performance.mdx |
| `settings/file-types` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 8 | admin | 0/18 | administration/settings.mdx |
| `settings/graph` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 8 | admin | 0/18 | administration/settings.mdx |
| `settings/indexing` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 29 | admin | 0/18 | administration/settings.mdx |
| `settings/page` | page | `/admin/settings` | SettingsPage | 91 | 201 | admin | 0/18 | administration/settings.mdx |
| `settings/privacy` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 38 | admin | 0/18 | administration/settings.mdx |
| `settings/privacy-scope` | detail | `/admin/settings?tab=general` | PrivacyScopeNotice | 7 | 17 | admin | 0/18 | administration/settings.mdx |
| `settings/resource-limits` | detail | `/admin/settings?tab=general` | ResourceLimitsPanel | 14 | 70 | admin | 0/18 | administration/resource-limits.mdx |
| `settings/save-bar` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 11 | admin | 0/18 |  |
| `settings/search` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 22 | admin | 0/18 | administration/settings.mdx |
| `settings/search-reranking` | detail | `/admin/settings?tab=general` | SearchRerankingSection | 14 | 16 | admin | 0/18 | administration/settings.mdx |
| `settings/tab-code-extensions` | page | `/admin/settings?tab=code-extensions` | SettingsPage | 91 | 222 | admin | 0/18 |  |
| `settings/tab-general` | page | `/admin/settings?tab=general` | SettingsPage | 91 | 201 | admin | 0/18 |  |
| `settings/tab-indexing-search` | page | `/admin/settings?tab=indexing-search` | SettingsPage | 91 | 286 | admin | 0/18 |  |
| `settings/tab-privacy-retention` | page | `/admin/settings?tab=privacy-retention` | SettingsPage | 91 | 184 | admin | 0/18 |  |
| `settings/token-analytics` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 16 | admin | 0/18 | administration/settings.mdx |
| `settings/validation` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 25 | admin | 0/18 | administration/settings.mdx |
| `settings/validation-summary` | detail | `/admin/settings?tab=general` | ErrorSummary | 5 | 5 | admin | 0/18 | administration/settings.mdx |

### setup

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `setup/administrator` | detail | `/account/setup?step=administrator` | SetupWizard | 31 | 39 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-error` | detail | `/account/setup?step=administrator` | SetupWizard | 30 | 245 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/central-database` | detail | `/account/setup` | SetupWizard | 28 | 10 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-createdb` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 69 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-pgvector` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 66 | setup | 0/18 | troubleshooting/pgvector-not-available.mdx |
| `setup/database-sqlite` | detail | `/account/setup` | SetupWizard | 28 | 9 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/email` | page | `/account/setup/email` | SetupEmail | 35 | 45 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/models` | detail | `/account/setup?step=models` | SetupWizard | 28 | 227 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/page` | page | `/account/setup` | Setup | 34 | 65 | setup | 0/18 | getting-started/first-run-setup.mdx, getting-started/quick-start.mdx |
| `setup/postgres-docker-hint` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 227 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-form` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 36 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-invalid-name` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 1 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-refused` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 98 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-test-failed` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 227 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/recovery-codes` | page | `/account/recovery-codes?setup=1` | RecoveryCodes | 36 | 36 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/token` | detail | `/account/setup` | SetupWizard | 28 | 15 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/token-error` | detail | `/account/setup` | SetupWizard | 28 | 227 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/usage` | detail | `/account/setup?step=usage` | SetupWizard | 28 | 227 | setup | 0/18 | getting-started/first-run-setup.mdx |
| `setup/usage-statistics-preview` | page | `/account/setup/usage-statistics` | SetupUsagePreview | 17 | 26 | setup | 0/18 | getting-started/first-run-setup.mdx |

### sign-in

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in/forgot-password` | detail |  | AuthLayout, MainLayout | 88 | 22 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/page` | page | `/account/login` | Login | 35 | 29 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/recover` | detail |  | AuthLayout, MainLayout | 90 | 30 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/recovery-codes` | page | `/account/recovery-codes` | RecoveryCodes | 36 | 33 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/reset-password` | detail | `/account/reset-password?{…}` | AuthLayout, MainLayout | 89 | 22 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link` | detail | `/account/sign-in-link` | AuthLayout, MainLayout | 88 | 15 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link-confirm` | detail | `/account/sign-in-link/confirm?{…}` | AuthLayout, MainLayout | 74 | 15 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor` | detail |  | AuthLayout, MainLayout | 87 | 37 | admin | 0/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor-setup` | page | `/account/two-factor/setup` | TwoFactorSetup | 37 | 47 | admin | 0/18 | user-guide/signing-in.mdx |

### sign-in-methods

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in-methods/page` | page | `/admin/sign-in` | SignInPolicyPage | 77 | 200 | admin | 0/18 | administration/sign-in-methods.mdx |
| `sign-in-methods/save-bar` | detail | `/admin/sign-in` | SignInPolicyPage | 24 | 7 | admin | 0/18 |  |
| `sign-in-methods/sms` | detail | `/admin/sign-in` | SignInPolicyPage | 24 | 27 | admin | 0/18 | administration/sign-in-methods.mdx |

### sso

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sso/login` | page | `/account/login` | Login | 35 | 24 | admin | 0/18 | administration/single-sign-on.mdx |

### support

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `support/page` | page | `/support` | SupportPage | 73 | 171 | workspace | 0/18 | user-guide/support.mdx |

### system-monitor

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `system-monitor/cpu` | detail | `/monitoring/system?tab=overview` | CpuPanel | 15 | 82 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/disks` | detail | `/monitoring/system?tab=overview` | DisksPanel | 22 | 67 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu` | detail | `/monitoring/system?tab=overview` | GpuPanel | 20 | 70 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu-wsl2` | detail | `/monitoring/system?tab=overview` | GpuPanel | 20 | 72 | admin | 0/18 |  |
| `system-monitor/memory` | detail | `/monitoring/system?tab=overview` | MemoryPanel | 15 | 45 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/network` | detail | `/monitoring/system?tab=overview` | NetworkPanel | 21 | 23 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/page` | page | `/monitoring/system` | SystemMonitorPage | 106 | 286 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/process` | detail | `/monitoring/system?tab=overview` | ProcessPanel | 12 | 63 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/sensors` | detail | `/monitoring/system?tab=overview` | SensorsPanel | 20 | 24 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/tab-disk` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 67 | admin | 0/18 |  |
| `system-monitor/tab-gpu` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 72 | admin | 0/18 |  |
| `system-monitor/tab-memory` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 45 | admin | 0/18 |  |
| `system-monitor/tab-overview` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 92 | admin | 0/18 |  |
| `system-monitor/tab-processor` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 125 | admin | 0/18 |  |

### token-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `token-analytics/by-channel` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 33 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/collection` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 23 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/delete` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 19 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/page` | page | `/monitoring/tokens` | TokenAnalyticsPage | 109 | 241 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/stored` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 16 | admin | 0/18 | user-guide/token-analytics.mdx |
| `token-analytics/totals` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 20 | admin | 0/18 | user-guide/token-analytics.mdx |

### troubleshooting

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `troubleshooting/checks-auth-failed` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 58 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-ready` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 65 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-refused` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 58 | troubleshooting | 0/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/gpu-off` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 19 | troubleshooting | 0/18 | troubleshooting/gpu-not-used.mdx |
| `troubleshooting/sign-in-locked` | detail | `/account/login?error=locked` | AuthLayout, MainLayout | 89 | 28 | troubleshooting | 0/18 | troubleshooting/sign-in-problems.mdx |

### updates

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `updates/container` | detail | `/admin/updates?tab=available` | UpdatesPage | 34 | 21 | admin | 0/18 | administration/updates.mdx |
| `updates/install` | detail | `/admin/updates?tab=available` | UpdateInstallPanel | 34 | 22 | admin | 0/18 | administration/updates.mdx |
| `updates/notification-turn-off` | detail |  | NotificationBell | 15 | 64 | admin | 0/18 | administration/updates.mdx |
| `updates/package` | detail | `/admin/updates?tab=available` | UpdatesPage | 34 | 191 | admin | 0/18 | administration/updates.mdx |
| `updates/page` | page | `/admin/updates` | UpdatesPage | 83 | 203 | admin | 0/18 | administration/updates.mdx |
| `updates/save-bar` | detail | `/admin/updates?tab=current` | UpdatesPage | 34 | 7 | admin | 0/18 |  |
| `updates/security-release` | page | `/admin/updates` | UpdatesPage | 83 | 209 | admin | 0/18 | administration/updates.mdx |
| `updates/settings` | detail | `/admin/updates?tab=current` | UpdatesPage | 34 | 30 | admin | 0/18 | administration/updates.mdx |
| `updates/tab-available` | page | `/admin/updates?tab=available` | UpdatesPage | 83 | 209 | admin | 0/18 |  |
| `updates/tab-current` | page | `/admin/updates?tab=current` | UpdatesPage | 83 | 203 | admin | 0/18 |  |
| `updates/tab-history` | page | `/admin/updates?tab=history` | UpdatesPage | 83 | 166 | admin | 0/18 |  |

### usage-statistics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `usage-statistics/feature-usage` | detail | `/admin/usage-statistics` | UsageStatisticsPage | 25 | 96 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/last-sent` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 45 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/page` | page | `/admin/usage-statistics` | UsageStatisticsPage | 77 | 245 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/plugin-meters` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 11 | admin | 0/18 |  |
| `usage-statistics/plugin-sharing` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 23 | admin | 0/18 |  |
| `usage-statistics/settings` | detail | `/admin/usage-statistics` | UsageStatisticsExplanation | 20 | 27 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/status` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 44 | admin | 0/18 | administration/usage-statistics.mdx |

### users

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `users/accounts` | detail | `/admin/users` | Section | 34 | 55 | admin | 0/18 | administration/users-and-access.mdx |
| `users/edit-user` | detail | `/admin/users` | UsersPage | 34 | 32 | admin | 0/18 | administration/users-and-access.mdx |
| `users/new-user` | detail | `/admin/users` | UsersPage | 34 | 25 | admin | 0/18 | administration/users-and-access.mdx |
| `users/page` | page | `/admin/users` | UsersPage | 81 | 229 | admin | 0/18 | administration/users-and-access.mdx |
| `users/permissions` | detail | `/admin/users` | UsersPage | 34 | 42 | admin | 0/18 | administration/users-and-access.mdx |
| `users/sign-in-methods` | detail | `/admin/users` | Section | 34 | 59 | admin | 0/18 | administration/users-and-access.mdx |

## Screenshots by component

Components that a screenshot shows as its subject (primary), with the screenshots.

| Component | Screenshots |
|---|---|
| AiModelEventsPage | `ai-models/accelerators`, `ai-models/events`, `ai-models/nvidia-vulkan`, `ai-models/vulkan-driver` |
| AiModelsPage | `ai-models/catalog-activate`, `ai-models/catalog-entry`, `ai-models/catalog-vision`, `ai-models/chat-defaults`, `ai-models/device-pool-save-bar`, `ai-models/endpoints`, `ai-models/endpoints-private-http`, `ai-models/energy-schedules`, `ai-models/hf-license`, `ai-models/hf-search`, `ai-models/installed-licences`, `ai-models/license-dialog`, `ai-models/memory-settings`, `ai-models/offline`, `ai-models/private-http-consent`, `ai-models/project-models`, `ai-models/remote-consent`, `ai-models/search-filters`, `ai-models/settings-save-bar`, `ai-models/status`, `ai-models/tab-find`, `ai-models/tab-installed`, `ai-models/tab-loaded`, `ai-models/tab-settings`, `ai-models/web-consent`, `ai-models/web-search` |
| ApiAnalyticsPage | `api-analytics/filters`, `api-analytics/page` |
| ApiKeysPage | `api-access/create`, `api-access/list`, `api-access/page`, `api-access/secret` |
| AppShell | `interface/sidenav` |
| AttachmentCard | `search/document-load-more` |
| AuditPage | `audit/failures`, `audit/page` |
| AuthLayout | `oauth-clients/consent`, `oauth-clients/consent-dynamic`, `sign-in/forgot-password`, `sign-in/recover`, `sign-in/reset-password`, `sign-in/sign-in-link`, `sign-in/sign-in-link-confirm`, `sign-in/two-factor`, `troubleshooting/sign-in-locked` |
| ChatAnalyticsPage | `chat-analytics/by-user`, `chat-analytics/page` |
| ChatAnswer | `chat/answer`, `chat/documentation`, `chat/queued`, `chat/warmup` |
| ChatAttachmentBar | `chat/attachment-plugin` |
| ChatConsentCard | `chat/consent` |
| ChatModelPicker | `chat/picker`, `chat/picker-busy`, `chat/picker-vision` |
| ChatPage | `chat/background`, `chat/composer`, `chat/header`, `chat/memory`, `chat/model-issue`, `chat/options`, `chat/page`, `chat/scope`, `chat/sidebar`, `chat/sources`, `chat/stop`, `chat/think-hint`, `chat/unseen`, `chat/warmup`, `chat/welcome`, `chat/welcome-documentation` |
| ChatUsageView | `chat-analytics/by-model`, `chat-analytics/totals` |
| CitationLinkSettings | `profile/citation-links` |
| ClientAgentPage | `client-agents/account-code`, `client-agents/account-page`, `client-agents/account-usage` |
| ClientAgentsPage | `client-agents/admin-areas`, `client-agents/admin-devices`, `client-agents/admin-diagnostics`, `client-agents/admin-downloads`, `client-agents/admin-notice`, `client-agents/admin-policy`, `client-agents/admin-policy-notifications`, `client-agents/admin-usage` |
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
| FolderBrowseButton | `projects/wizard-browse` |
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
| IndexingActivityMenu | `interface/indexing-menu` |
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
| ModelDownloadsMenu | `interface/model-downloads-menu` |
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
| PluginCloudSection | `plugins/cloud-artifacts`, `plugins/cloud-catalog-auto-check`, `plugins/cloud-install-free-terms`, `plugins/cloud-licensing-change`, `plugins/cloud-pending`, `plugins/test-index-download` |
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
| PluginStoreDetail | `plugins/store-detail`, `plugins/store-detail-licensing-change`, `plugins/store-detail-needs-link`, `plugins/store-test-detail`, `plugins/store-untested` |
| PluginStoreGrid | `plugin-store/card-states` |
| PluginStorePage | `plugins/cloud-settings-save-bar`, `plugins/cloud-store-needs-link`, `plugins/store-cloud-link` |
| PluginTabs | `plugins/tabs` |
| PluginUiContributionsSection | `plugin-ui/admin-list` |
| PluginsPage | `plugins/install`, `plugins/overview`, `plugins/page` |
| PrivacyScopeNotice | `settings/privacy-scope` |
| ProcessPanel | `system-monitor/process` |
| ProfilePage | `plugin-ui/settings`, `profile/account`, `profile/password-fields`, `profile/recovery-codes` |
| ProjectCreatePage | `projects/wizard-database`, `projects/wizard-details`, `projects/wizard-embedding`, `projects/wizard-errors`, `projects/wizard-filetypes`, `projects/wizard-review`, `projects/wizard-schedule`, `projects/wizard-sources` |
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
| SettingsPage | `settings/attachments`, `settings/embedding-scope`, `settings/file-types`, `settings/graph`, `settings/indexing`, `settings/page`, `settings/privacy`, `settings/save-bar`, `settings/search`, `settings/tab-code-extensions`, `settings/tab-general`, `settings/tab-indexing-search`, `settings/tab-privacy-retention`, `settings/token-analytics`, `settings/validation` |
| SettingsSaveBar | `projects/savebar-dirty` |
| Setup | `setup/page` |
| SetupEmail | `setup/email` |
| SetupUsagePreview | `setup/usage-statistics-preview` |
| SetupWizard | `setup/administrator`, `setup/administrator-error`, `setup/central-database`, `setup/database-sqlite`, `setup/models`, `setup/postgres-docker-hint`, `setup/postgres-form`, `setup/postgres-invalid-name`, `setup/postgres-refused`, `setup/postgres-test-failed`, `setup/token`, `setup/token-error`, `setup/usage` |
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
| App | 508 |
| Routes | 508 |
| Icon | 505 |
| Button | 490 |
| FrameSweep | 490 |
| Callout | 476 |
| Badge | 451 |
| Dialog | 433 |
| PluginTeaser | 410 |
| Section | 397 |
| TextField | 380 |
| ErrorState | 375 |
| LogoProgress | 365 |
| BrandWordmark | 362 |
| Skeleton | 362 |
| Checkbox | 360 |
| Orbit | 358 |
| StatusChip | 358 |
| BrandedPageTitle | 353 |
| PageHeader | 320 |
| CopyButton | 312 |
| EmptyState | 307 |
| Pagination | 305 |
| Select | 295 |
| SelectOption | 295 |
| Card | 293 |
| DataTable | 290 |
| SortHeader | 290 |
| CodeBlock | 273 |
| IndexScan | 247 |
| TabBar | 235 |
| TabPanel | 235 |
| Tabs | 235 |
| ProgressBar | 233 |
| RadioCards | 233 |
| Menu | 218 |
| MenuItem | 218 |
| NumberField | 200 |
| Kbd | 192 |
| ErrorSummary | 166 |
| PageTabs | 163 |
| Drawer | 161 |
| BrandMark | 157 |
| PluginSettingField | 157 |
| SettingsSaveBar | 154 |
| SegmentedControl | 145 |
| LanguageSwitch | 143 |
| Avatar | 142 |
| TopBarSettingsDialog | 142 |
| MadeInSwitzerland | 140 |
| PluginLifecycleSteps | 140 |
| DarkModePluginDialog | 135 |
| PluginOfferDialog | 135 |
| NotificationBell | 133 |
| UserMenu | 133 |
| UserMenuCloudItem | 133 |
| ActivityMenu | 132 |
| SideNav | 132 |
| SideNavSection | 132 |
| AppShell | 131 |
| ConfirmHost | 131 |
| IndexingActivityMenu | 131 |
| InstanceCard | 131 |
| ModelDownloadsMenu | 131 |
| ProjectSwitcher | 131 |
| ThemeNotice | 131 |
| Breadcrumbs | 130 |
| FeatureUsageTracker | 130 |
| GlobalSearch | 130 |
| HelpLink | 130 |
| Highlight | 130 |
| MainLayout | 130 |
| PluginNavSection | 130 |
| PluginTopBarItems | 130 |
| ReconnectModal | 130 |
| RedirectToLogin | 130 |
| ShellBreadcrumbs | 130 |
| ShellSidebar | 130 |
| ShellTopBar | 130 |
| SystemIndicator | 130 |
| ThemeToggle | 130 |
| ToastHost | 130 |
| TopBar | 130 |
| WhatsNewNotice | 130 |
| FilterChip | 117 |
| Disclosure | 116 |
| StatTile | 107 |
| Breathe | 106 |
| SearchField | 96 |
| RowAction | 88 |
| RowActions | 88 |
| Truncated | 69 |
| LineChart | 62 |
| NpuPluginDialog | 61 |
| RunStatusChip | 59 |
| LiveDeviceMark | 55 |
| ThinkingShimmer | 55 |
| TypingIndicator | 55 |
| PluginContent | 53 |
| PluginContribution | 53 |
| ModelLoadProgressBar | 52 |
| ModelStateChip | 52 |
| ModelWarmupMeter | 52 |
| PgvectorSetupGuide | 52 |
| PluginSlot | 51 |
| HfSearchStart | 50 |
| ConnectorChecks | 49 |
| InfoHint | 47 |
| PageListSearch | 47 |
| TimeRangePicker | 47 |
| PluginAccelerationSection | 46 |
| ModelResourceLimits | 45 |
| ModelResourceLimitsDialog | 45 |
| Stepper | 45 |
| StorageBadge | 45 |
| UsageStatisticsExplanation | 45 |
| BarList | 42 |
| PluginStatusChip | 42 |
| BarChart | 40 |
| PluginNextActionButton | 40 |
| Tooltip | 40 |
| ChatLiveUsage | 38 |
| Assemble | 37 |
| EmbeddingModelPicker | 37 |
| Setup | 37 |
| SetupWizard | 37 |
| UsageStatisticsSetupOption | 37 |
| ModelRuntimePanel | 36 |
| ModelDeviceSelect | 35 |
| CertaintyBadge | 34 |
| PluginApprovePanel | 34 |
| GpuAccelerationStatus | 33 |
| PluginDevicePoolSection | 33 |
| ModelRuntimeEditor | 32 |
| RuntimeSettingsFields | 32 |
| AiModelsPage | 31 |
| AttachmentCard | 31 |
| DownloadRow | 31 |
| GpuSettingsFields | 31 |
| HfDetailsPane | 31 |
| HfHitCard | 31 |
| ModelCapabilityBadges | 31 |
| MeterRow | 30 |
| RequestAnalyticsView | 30 |
| Sparkline | 30 |
| FreeLicenseDeclarationFields | 28 |
| GpuDeviceCard | 28 |
| GpuKindBadge | 28 |
| GpuPanel | 28 |
| IndexProgressView | 28 |
| LocationLink | 28 |
| ResolutionBadge | 28 |
| SourceRef | 28 |
| StackedBar | 28 |
| CoreGrid | 27 |
| CpuPanel | 27 |
| DisksPanel | 27 |
| FreePluginTermsNotice | 27 |
| MemoryPanel | 27 |
| NetworkPanel | 27 |
| PluginTabs | 27 |
| ProcessPanel | 27 |
| SensorsPanel | 27 |
| ContainerPanel | 26 |
| FreeLicenseDeclarationGate | 26 |
| SystemMonitorPage | 26 |
| TopBarSettingsButton | 26 |
| AssistantMark | 25 |
| PluginLicensePanel | 25 |
| PluginLicenseSeats | 25 |
| PluginSettingsSection | 25 |
| PluginUsageSharingSwitch | 25 |
| AttachmentList | 24 |
| AuraBorder | 24 |
| ChatAnswer | 24 |
| ChatConsentCard | 24 |
| ChatModelPicker | 24 |
| Consent | 24 |
| EmbeddingSpeedBlock | 24 |
| EmbeddingSpeedEstimate | 24 |
| FolderBrowseButton | 24 |
| FreeLicenseDeclarationPanel | 24 |
| HfEmbeddingChecks | 24 |
| HfEmbeddingHitCard | 24 |
| HfEmbeddingSection | 24 |
| IndexingServerUse | 24 |
| LiveIndexingOverall | 24 |
| ModelCapabilityIcons | 24 |
| ModelHardwareCompatibility | 24 |
| ModelSupportLink | 24 |
| PluginSettingsSlot | 24 |
| QrCode | 24 |
| SourcesFlyIn | 24 |
| SparkMorph | 24 |
| StreamCaret | 24 |
| AmbiguousCandidates | 23 |
| AuthLayout | 23 |
| BrandLogo | 23 |
| CodeExtensionRegistries | 23 |
| Constellation | 23 |
| EmbeddingLiveUsage | 23 |
| FolderEditor | 23 |
| PathInput | 23 |
| PluginIncompatibleDialog | 23 |
| StaticThemeToggle | 23 |
| TestOutcome | 23 |
| ChatAttachmentBar | 22 |
| ChatQueueHint | 22 |
| EvidencePanel | 22 |
| PluginCloudSection | 22 |
| PluginCompatibilityStateBadge | 22 |
| PluginStoreLinkHint | 22 |
| ChatConversationState | 21 |
| ChatMemoryEditor | 21 |
| ChatModelChip | 21 |
| ChatModelIssue | 21 |
| ChatOptionRow | 21 |
| ChatPage | 21 |
| ChatSources | 21 |
| ChatThinkHint | 21 |
| ChatThinkToggle | 21 |
| NotificationTypeMatrix | 21 |
| PrivacyScopeNotice | 21 |
| ProjectEmbeddingsPanel | 21 |
| ResourceLimitsPanel | 21 |
| RunsTable | 21 |
| SearchRerankingSection | 21 |
| TokenBudgetMeter | 21 |
| ActivityList | 20 |
| DevelopmentMailNotice | 20 |
| PluginAttentionStrip | 20 |
| PluginInstalledList | 20 |
| SettingsPage | 20 |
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
| PluginCatalogSection | 19 |
| PluginDataSection | 19 |
| SourcePolicyPanel | 19 |
| EdgeTable | 18 |
| PluginStoreCard | 18 |
| PluginUiContributionsSection | 18 |
| ProjectDatabasePanel | 17 |
| AgentUsageTiles | 16 |
| ClientAgentPage | 16 |
| ExplorerEvidencePanel | 16 |
| ExportedSignalsSection | 16 |
| GraphCanvas | 16 |
| Home | 16 |
| McpCredentialsPanel | 16 |
| PluginCompositionsSection | 16 |
| PluginStoreDetail | 16 |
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
| UpgradeDocsLink | 15 |
| FileLimitsPanel | 14 |
| SourceFolderRow | 14 |
| ChatUsageView | 13 |
| ClientAgentPackagesPanel | 13 |
| ClientAgentUsagePanel | 13 |
| ClientAgentsPage | 13 |
| CompletenessAlert | 13 |
| ImpactReportView | 13 |
| McpAnalyticsPage | 13 |
| PluginPermissionsPanel | 13 |
| ProjectCreatePage | 13 |
| ProjectUsagePanel | 13 |
| AuthenticatorSetupView | 12 |
| DatabaseConnectionUsage | 12 |
| DependencyGraph | 12 |
| ExtensionPointCard | 12 |
| GraphExplorerPage | 12 |
| GraphWorkbench | 12 |
| PluginLicensesSection | 12 |
| PluginStoreGrid | 12 |
| UsageStatisticsPanel | 12 |
| DatabaseConnectionsPage | 11 |
| EntityPage | 11 |
| GrantLevel | 11 |
| Login | 11 |
| LogsPage | 11 |
| PluginExtensionPointsSection | 11 |
| PluginInstalledDetails | 11 |
| PluginSettingsPage | 11 |
| PluginStoreBrowse | 11 |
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
| Recover | 10 |
| ResetPassword | 10 |

## Not valid

| Screenshot | Variants | Status | Reason |
|---|---|---|---|
| `ai-models/accelerators` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/accelerators` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/card-generating` | all | outdated | changed: code, capture |
| `ai-models/card-idle` | all | outdated | changed: code, capture |
| `ai-models/card-loading` | all | outdated | changed: code, capture |
| `ai-models/card-pinned` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/card-pinned` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/catalog-activate` | all | outdated | changed: code |
| `ai-models/catalog-entry` | all | outdated | changed: code, capture |
| `ai-models/catalog-vision` | all | outdated | changed: code, capture |
| `ai-models/chat-defaults` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `ai-models/chat-defaults` | tr.dark, tr.light | outdated | changed: code, text |
| `ai-models/device-pool` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `ai-models/device-pool` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `ai-models/device-pool-save-bar` | all | outdated | changed: code |
| `ai-models/device-pool-selection` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `ai-models/device-pool-selection` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `ai-models/endpoints` | all | outdated | changed: code |
| `ai-models/endpoints-private-http` | all | outdated | changed: code, text |
| `ai-models/energy-schedules` | all | outdated | changed: code |
| `ai-models/events` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/events` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/gpu-panel` | all | outdated | changed: code, capture |
| `ai-models/hf-license` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `ai-models/hf-license` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `ai-models/hf-search` | all | outdated | changed: code |
| `ai-models/installed-licences` | all | outdated | changed: code, capture |
| `ai-models/license-dialog` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `ai-models/license-dialog` | el.dark, el.light, es.dark, es.light, tr.dark, tr.light | outdated | changed: code, text |
| `ai-models/memory-settings` | all | outdated | changed: code |
| `ai-models/model-editor` | all | outdated | changed: code, capture |
| `ai-models/nvidia-vulkan` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/nvidia-vulkan` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/offline` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `ai-models/offline` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `ai-models/private-http-consent` | all | outdated | changed: code, text |
| `ai-models/project-models` | all | outdated | changed: code |
| `ai-models/remote-consent` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `ai-models/remote-consent` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `ai-models/search-filters` | all | outdated | changed: code |
| `ai-models/settings-save-bar` | all | outdated | changed: code, capture |
| `ai-models/status` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/status` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/tab-find` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/tab-find` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/tab-installed` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/tab-installed` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/tab-loaded` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/tab-loaded` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/tab-settings` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/tab-settings` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/totals` | all | outdated | changed: code, capture |
| `ai-models/vulkan-driver` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `ai-models/vulkan-driver` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `ai-models/web-consent` | all | outdated | changed: code |
| `ai-models/web-search` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `ai-models/web-search` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `api-access/create` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `api-access/create` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `api-access/list` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `api-access/list` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `api-access/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `api-access/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `api-access/secret` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `api-access/secret` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `api-analytics/charts` | all | outdated | changed: code |
| `api-analytics/custom-range` | all | outdated | changed: code |
| `api-analytics/filters` | all | outdated | changed: code |
| `api-analytics/groups` | all | outdated | changed: code |
| `api-analytics/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `api-analytics/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `api-analytics/totals` | all | outdated | changed: code |
| `api-docs/page` | all | outdated | changed: code |
| `audit/failures` | all | outdated | changed: code |
| `audit/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `audit/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `chat-analytics/by-model` | all | outdated | changed: code |
| `chat-analytics/by-user` | all | outdated | changed: code |
| `chat-analytics/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `chat-analytics/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `chat-analytics/totals` | all | outdated | changed: code |
| `chat/answer` | all | outdated | changed: code, capture |
| `chat/attachment-plugin` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/attachment-plugin` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/background` | all | outdated | changed: code, capture |
| `chat/composer` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/composer` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/consent` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/consent` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/documentation` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/documentation` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/header` | all | outdated | changed: code, capture |
| `chat/memory` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/memory` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/model-issue` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/model-issue` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/options` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/options` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/picker` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, fr.dark, fr.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/picker` | el.dark, el.light, es.dark, es.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/picker-busy` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, fr.dark, fr.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/picker-busy` | el.dark, el.light, es.dark, es.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/picker-vision` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/picker-vision` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/queued` | all | outdated | changed: code, capture |
| `chat/scope` | all | outdated | changed: code, capture |
| `chat/sidebar` | all | outdated | changed: code, capture |
| `chat/sources` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/sources` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/stop` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/stop` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/think-hint` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/think-hint` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/unseen` | all | outdated | changed: code, capture |
| `chat/warmup` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `chat/warmup` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `chat/welcome` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/welcome` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `chat/welcome-documentation` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `chat/welcome-documentation` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `client-agents/account-approve` | all | outdated | changed: code, text |
| `client-agents/account-code` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/account-code` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/account-page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/account-page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/account-usage` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/account-usage` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/admin-areas` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/admin-areas` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/admin-devices` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/admin-devices` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/admin-diagnostics` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/admin-diagnostics` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/admin-downloads` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/admin-downloads` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/admin-notice` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/admin-notice` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/admin-policy` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/admin-policy` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/admin-policy-notifications` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/admin-policy-notifications` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `client-agents/admin-usage` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `client-agents/admin-usage` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `dark-mode/dialog-done` | ar.light, de.light, en.light, it.light | outdated | changed: code |
| `dark-mode/dialog-done` | el.light, es.light, fr.light, pt.light, tr.light | outdated | changed: code, text |
| `dark-mode/dialog-ready` | ar.light, de.light, en.light, it.light | outdated | changed: code |
| `dark-mode/dialog-ready` | el.light, es.light, fr.light, pt.light, tr.light | outdated | changed: code, text |
| `dark-mode/overview` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `dark-mode/overview` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `dark-mode/theme-switch` | all | outdated | changed: code |
| `database-connections/checks` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `database-connections/checks` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `database-connections/defaults-save-bar` | all | outdated | changed: code |
| `database-connections/form` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `database-connections/form` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `database-connections/orphan-pending` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `database-connections/orphan-pending` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `database-connections/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `database-connections/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `database-connections/project-databases` | all | outdated | changed: code |
| `database-connections/save-bar` | all | outdated | changed: code |
| `database-connections/usage` | all | outdated | changed: code |
| `database/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `database/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `database/postgres-selected` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `database/postgres-selected` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `database/save-bar` | all | outdated | changed: code |
| `deployment/central-brand` | all | outdated | changed: code |
| `deployment/central-policy` | all | outdated | changed: code |
| `deployment/central-system` | all | outdated | changed: code |
| `developers/credentials` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `developers/credentials` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `developers/http-api` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `developers/http-api` | el.dark, el.light, tr.dark, tr.light | outdated | changed: code, text |
| `developers/local` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `developers/local` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `developers/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `developers/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `developers/remote` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `developers/remote` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `developers/tab-api` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `developers/tab-api` | el.dark, el.light, tr.dark, tr.light | outdated | changed: code, text |
| `developers/tab-cli` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `developers/tab-cli` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `developers/tab-local` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `developers/tab-local` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `developers/tab-remote` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `developers/tab-remote` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `diagnostics/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `diagnostics/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/accelerators` | all | outdated | changed: code, style, text |
| `embeddings/calibration` | all | outdated | changed: code, style, text |
| `embeddings/catalog-compatibility` | all | outdated | changed: code |
| `embeddings/change-model` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/change-model` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/downloading` | all | outdated | changed: code |
| `embeddings/hardware` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/hardware` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/hf-check-incompatible` | all | outdated | changed: code |
| `embeddings/hf-check-ok` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/hf-check-ok` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/hf-installed` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/hf-installed` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/hf-search` | all | outdated | changed: code |
| `embeddings/hf-unusable` | all | outdated | changed: code |
| `embeddings/license` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/license` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/live-usage` | all | outdated | changed: code |
| `embeddings/model-card` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/model-card` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/nvidia-vulkan` | all | outdated | changed: code, style, text |
| `embeddings/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/profile-editor` | all | outdated | changed: code |
| `embeddings/profiles` | all | outdated | changed: code |
| `embeddings/projects` | all | outdated | changed: code |
| `embeddings/tab-acceleration` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/tab-acceleration` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/tab-models` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/tab-models` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/tab-providers` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/tab-providers` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/tab-vector-spaces` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/tab-vector-spaces` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/use-model` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `embeddings/use-model` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/vulkan-driver` | all | outdated | changed: code, style, text |
| `explorer/entity` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `explorer/entity` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `explorer/entity-tab-diagram` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `explorer/entity-tab-diagram` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `explorer/entity-tab-impact` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `explorer/entity-tab-impact` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `explorer/entity-tab-overview` | all | outdated | changed: code, capture |
| `explorer/entity-tab-relationships` | all | outdated | changed: code, capture |
| `explorer/entity-tab-trace` | all | outdated | changed: code, capture |
| `explorer/hierarchy` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `explorer/hierarchy` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `explorer/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `explorer/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `explorer/table` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `explorer/table` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `explorer/table-tab-columns` | all | outdated | changed: code, capture |
| `explorer/table-tab-definitions` | all | outdated | changed: code, capture |
| `explorer/table-tab-relationships` | all | outdated | changed: code, capture |
| `graph/architecture` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `graph/architecture` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `graph/canvas-toolbar` | all | outdated | changed: code, capture |
| `graph/cross-project` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `graph/cross-project` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `graph/evidence` | all | outdated | changed: code, capture |
| `graph/files` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `graph/files` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `graph/knowledge` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `graph/knowledge` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `graph/landing` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `graph/landing` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `graph/mermaid` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `graph/mermaid` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `graph/reset-expansions` | all | outdated | changed: code, capture |
| `graph/table` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `graph/table` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `graph/toolbar` | all | outdated | changed: code, capture |
| `impact/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `impact/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `impact/report` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `impact/report` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `indexing/all-running` | all | outdated | changed: code |
| `indexing/diagnostics` | all | outdated | changed: code |
| `indexing/now` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `indexing/now` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `indexing/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `indexing/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `indexing/run` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `indexing/run` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `indexing/run-filters` | all | outdated | changed: code |
| `indexing/run-log` | all | outdated | changed: code |
| `indexing/runs` | all | outdated | changed: code |
| `interface/build-state` | all | outdated | changed: code, capture |
| `interface/collapsed` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `interface/collapsed` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/dark-mode-dialog` | ar.light, de.light, en.light, es.light, fr.light, it.light, pt.light | outdated | changed: code |
| `interface/dark-mode-dialog` | el.light, tr.light | outdated | changed: code, text |
| `interface/dark-mode-dialog-not-approved` | ar.light, de.light, en.light, it.light | outdated | changed: code |
| `interface/dark-mode-dialog-not-approved` | el.light, es.light, fr.light, pt.light, tr.light | outdated | changed: code, text |
| `interface/dark-mode-notice` | ar.light, de.light, el.light, en.light, es.light, fr.light, it.light, pt.light, tr.light | outdated | changed: code |
| `interface/indexing-menu` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `interface/indexing-menu` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/language` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `interface/language` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/model-downloads-menu` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `interface/model-downloads-menu` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/notifications` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `interface/notifications` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/phone` | all | outdated | changed: code, text, capture |
| `interface/phone-menu` | all | outdated | changed: code, text, capture |
| `interface/search` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `interface/search` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/shell` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `interface/shell` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/sidenav` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code, capture |
| `interface/sidenav` | tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/switcher` | all | outdated | changed: code, capture |
| `interface/theme-switch` | ar.light, de.light, el.light, en.light, es.light, fr.light, it.light, pt.light, tr.light | outdated | changed: code |
| `interface/topbar` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `interface/topbar` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `interface/user-menu` | all | outdated | changed: code, capture |
| `interface/user-menu-cloud` | all | outdated | changed: code |
| `license/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `license/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `logs/delete-dialog` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `logs/delete-dialog` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `logs/email-dialog` | all | outdated | changed: code |
| `logs/entry` | all | outdated | changed: code |
| `logs/filters` | all | outdated | changed: code |
| `logs/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `logs/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `logs/security` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `logs/security` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `mcp-analytics/breakdowns` | all | outdated | changed: code |
| `mcp-analytics/filters` | all | outdated | changed: code |
| `mcp-analytics/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `mcp-analytics/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `mcp-analytics/sessions` | all | outdated | changed: code |
| `mcp-analytics/tools` | all | outdated | changed: code |
| `mcp-analytics/totals` | all | outdated | changed: code |
| `model-performance/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `model-performance/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `monitoring-settings/maintenance` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `monitoring-settings/maintenance` | es.dark, es.light, tr.dark, tr.light | outdated | changed: code, text |
| `monitoring-settings/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `monitoring-settings/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `monitoring-settings/retention` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `monitoring-settings/retention` | tr.dark, tr.light | outdated | changed: code, text |
| `monitoring-settings/save-bar` | all | outdated | changed: code |
| `monitoring-settings/thresholds` | all | outdated | changed: code |
| `my-notifications/matrix` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `my-notifications/matrix` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `my-notifications/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `my-notifications/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `my-notifications/quiet-hours` | all | outdated | changed: code |
| `my-notifications/quiet-save-bar` | all | outdated | changed: code |
| `my-notifications/subscription-save-bar` | all | outdated | changed: code |
| `my-notifications/targets` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `my-notifications/targets` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `my-usage/mcp` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `my-usage/mcp` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `my-usage/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `my-usage/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `my-usage/range` | all | outdated | changed: code |
| `my-usage/tokens` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `my-usage/tokens` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/channel-rules` | all | outdated | changed: code |
| `notifications/channel-save-bar` | all | outdated | changed: code |
| `notifications/delivery` | all | outdated | changed: code |
| `notifications/email` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/email` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/email-layout` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/email-layout` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/log` | all | outdated | changed: code |
| `notifications/mail-capture` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, it.dark, it.light | outdated | changed: code |
| `notifications/mail-capture` | el.dark, el.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/rules-save-bar` | all | outdated | changed: code |
| `notifications/tab-channels` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/tab-channels` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/tab-log` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/tab-log` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/tab-templates` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/tab-templates` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/tab-types` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/tab-types` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/telegram` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/telegram` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/types` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/types` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/webhook-editor` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `notifications/webhook-editor` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `notifications/webhooks` | all | outdated | changed: code |
| `oauth-clients/connection` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `oauth-clients/connection` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `oauth-clients/consent` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `oauth-clients/consent` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `oauth-clients/consent-dynamic` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `oauth-clients/consent-dynamic` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `oauth-clients/form` | all | outdated | changed: code |
| `oauth-clients/list` | all | outdated | changed: code |
| `oauth-clients/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `oauth-clients/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `observability/export` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `observability/export` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `observability/exported` | all | outdated | changed: code |
| `observability/log-store` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `observability/log-store` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `observability/metrics` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `observability/metrics` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `observability/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `observability/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `observability/save-bar` | all | outdated | changed: code |
| `observability/status-failing` | all | outdated | changed: code |
| `observability/tab-export` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `observability/tab-export` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `observability/tab-exported` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `observability/tab-exported` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `observability/tab-grafana` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `observability/tab-grafana` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `observability/tab-status` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `observability/tab-status` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `operations/health` | all | outdated | changed: code |
| `operations/kpis` | all | outdated | changed: code |
| `operations/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `operations/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `overview/health` | all | outdated | changed: code, capture |
| `overview/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `overview/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `plugin-store/card-states` | all | outdated | changed: code |
| `plugin-ui/admin-list` | all | outdated | changed: code |
| `plugin-ui/download` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, it.dark, it.light | outdated | changed: code |
| `plugin-ui/download` | el.dark, el.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugin-ui/error-card` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `plugin-ui/error-card` | el.dark, el.light | outdated | changed: code, text |
| `plugin-ui/home-card` | all | outdated | changed: code |
| `plugin-ui/home-section` | all | outdated | changed: code |
| `plugin-ui/notification-type` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugin-ui/notification-type` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugin-ui/notification-type-admin` | all | outdated | changed: code |
| `plugin-ui/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugin-ui/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugin-ui/settings` | all | outdated | changed: code |
| `plugin-ui/theme-switch` | all | outdated | changed: code |
| `plugin-ui/top-bar` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugin-ui/top-bar` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/acceleration` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/acceleration` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/analyzers` | all | outdated | changed: code |
| `plugins/approval-help` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/approval-help` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/approval-records` | all | outdated | changed: code |
| `plugins/approval-review` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/approval-review` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/approve-pending` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `plugins/approve-pending` | fr.dark, fr.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/approve-permissions` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/approve-permissions` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/approve-verified` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/approve-verified` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/attention` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `plugins/attention` | fr.dark, fr.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/catalog-locked` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/catalog-locked` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/catalog-save-bar` | all | outdated | changed: code |
| `plugins/catalog-source` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/catalog-source` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/cloud-artifacts` | all | outdated | changed: code, capture |
| `plugins/cloud-catalog-auto-check` | all | outdated | changed: code, text |
| `plugins/cloud-free-licence-declaration` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `plugins/cloud-free-licence-declaration` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `plugins/cloud-free-licence-declaration-dialog` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `plugins/cloud-free-licence-declaration-dialog` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `plugins/cloud-install-free-terms` | all | outdated | changed: code, text |
| `plugins/cloud-licensing-change` | all | outdated | changed: code, text |
| `plugins/cloud-pending` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `plugins/cloud-pending` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `plugins/cloud-settings-save-bar` | all | outdated | changed: code |
| `plugins/cloud-store-needs-link` | all | missing | not generated yet |
| `plugins/credential-remove` | all | outdated | changed: code |
| `plugins/data` | all | outdated | changed: code |
| `plugins/data-details` | all | outdated | changed: code |
| `plugins/data-quota-dialog` | all | outdated | changed: code |
| `plugins/detail` | all | outdated | changed: code |
| `plugins/detail-usage-sharing` | all | outdated | changed: code |
| `plugins/detail-where` | all | outdated | changed: code |
| `plugins/extension-points-pending` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/extension-points-pending` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/features` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/features` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/features-licence` | all | outdated | changed: code |
| `plugins/features-no-match` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/features-no-match` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/features-phone` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/features-phone` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/features-review` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/features-review` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/features-search` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/features-search` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/features-search-phone` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/features-search-phone` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/free-licence` | all | outdated | changed: code |
| `plugins/free-licence-declaration-notification` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `plugins/free-licence-declaration-notification` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `plugins/host-version` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/host-version` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/incompatible-dialog` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/incompatible-dialog` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/install` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/install` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/installed-built-in` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `plugins/installed-built-in` | fr.dark, fr.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/installed-details` | all | outdated | changed: code |
| `plugins/installed-list` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `plugins/installed-list` | fr.dark, fr.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/installed-menu` | all | outdated | changed: code |
| `plugins/installed-test-detail` | all | outdated | changed: code |
| `plugins/installed-test-package` | all | outdated | changed: code |
| `plugins/languages` | all | outdated | changed: code |
| `plugins/license-settings-account` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/license-settings-account` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/license-settings-save-bar` | all | outdated | changed: code |
| `plugins/loading` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/loading` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/overview` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `plugins/overview` | fr.dark, fr.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/permission-endpoint` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/permission-endpoint` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/permissions` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, it.dark, it.light | outdated | changed: code |
| `plugins/permissions` | el.dark, el.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/settings` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/settings` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/store` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/store` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/store-cloud-link` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/store-cloud-link` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/store-detail` | all | outdated | changed: code |
| `plugins/store-detail-licensing-change` | all | outdated | changed: code, text |
| `plugins/store-detail-needs-link` | all | missing | not generated yet |
| `plugins/store-empty` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/store-empty` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/store-offline` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/store-offline` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `plugins/store-test-card` | all | outdated | changed: code |
| `plugins/store-test-detail` | all | outdated | changed: code |
| `plugins/store-untested` | all | outdated | changed: code, text |
| `plugins/tabs` | all | outdated | changed: code |
| `plugins/test-index-download` | all | outdated | changed: code |
| `plugins/upload-free-terms` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `plugins/upload-free-terms` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `profile/account` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `profile/account` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `profile/citation-links` | all | outdated | changed: code |
| `profile/password-fields` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `profile/password-fields` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `profile/recovery-codes` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `profile/recovery-codes` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `profile/rename-method` | all | outdated | changed: code |
| `profile/security` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `profile/security` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `projects/change-database` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/change-database` | el.dark, el.light, pt.dark, pt.light | outdated | changed: code, text, capture |
| `projects/compositions` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `projects/compositions` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `projects/database` | all | outdated | changed: code, capture |
| `projects/detail` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/detail` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/file-limits` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/file-limits` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/folder` | all | outdated | changed: code, capture |
| `projects/links` | all | outdated | changed: code, capture |
| `projects/list` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/list` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/quality` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/quality` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/range-custom` | all | outdated | changed: code, capture |
| `projects/savebar` | all | outdated | changed: code, capture |
| `projects/savebar-dirty` | all | outdated | changed: code, capture |
| `projects/statistics` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/statistics` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/statistics-tab-indexing` | all | outdated | changed: code, capture |
| `projects/statistics-tab-overview` | all | outdated | changed: code, capture |
| `projects/statistics-tab-quality` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/statistics-tab-quality` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/statistics-tab-usage` | all | outdated | changed: code, capture |
| `projects/structure` | all | outdated | changed: code, capture |
| `projects/tab-indexing` | all | outdated | changed: code, capture |
| `projects/tab-overview` | all | outdated | changed: code, capture |
| `projects/tab-search` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/tab-search` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/tab-settings` | all | outdated | changed: code, capture |
| `projects/tab-sources` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, fr.dark, fr.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/tab-sources` | es.dark, es.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/usage` | all | outdated | changed: code, capture |
| `projects/wizard-browse` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `projects/wizard-browse` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `projects/wizard-database` | all | missing | not generated yet |
| `projects/wizard-details` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, style, capture |
| `projects/wizard-details` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `projects/wizard-embedding` | all | missing | not generated yet |
| `projects/wizard-errors` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, style, capture |
| `projects/wizard-errors` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `projects/wizard-filetypes` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, style, capture |
| `projects/wizard-filetypes` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `projects/wizard-folder` | all | outdated | changed: code, capture |
| `projects/wizard-review` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, style, capture |
| `projects/wizard-review` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `projects/wizard-schedule` | all | missing | not generated yet |
| `projects/wizard-sources` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, style, capture |
| `projects/wizard-sources` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `release-notes/new-for-you` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `release-notes/new-for-you` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `release-notes/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `release-notes/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `reports/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `reports/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `reports/tab-api-mcp` | all | outdated | changed: code |
| `reports/tab-indexing` | all | outdated | changed: code |
| `reports/tab-knowledge` | all | outdated | changed: code |
| `reports/tab-search` | all | outdated | changed: code |
| `reports/tiles` | all | outdated | changed: code |
| `search-quality/kpis` | all | outdated | changed: code |
| `search-quality/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `search-quality/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `search-quality/reference` | all | outdated | changed: code |
| `search/attachment` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `search/attachment` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `search/attachment-link` | all | outdated | changed: code, capture |
| `search/document` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `search/document` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `search/document-load-more` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `search/document-load-more` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `search/empty` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `search/empty` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `search/filters` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `search/filters` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `search/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `search/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `search/reranked` | all | outdated | changed: code, style, text, capture |
| `search/result` | all | outdated | changed: code, capture |
| `settings/attachments` | all | missing | not generated yet |
| `settings/code-extensions` | all | outdated | changed: code |
| `settings/embedding-scope` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/embedding-scope` | el.dark, el.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/file-types` | all | outdated | changed: code, capture |
| `settings/graph` | all | outdated | changed: code, capture |
| `settings/indexing` | all | outdated | changed: code, capture |
| `settings/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/privacy` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/privacy` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/privacy-scope` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/privacy-scope` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/resource-limits` | all | outdated | changed: code, capture |
| `settings/save-bar` | all | outdated | changed: code, capture |
| `settings/search` | all | outdated | changed: code, capture |
| `settings/search-reranking` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/search-reranking` | el.dark, el.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/tab-code-extensions` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/tab-code-extensions` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/tab-general` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/tab-general` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/tab-indexing-search` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/tab-indexing-search` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/tab-privacy-retention` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/tab-privacy-retention` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/token-analytics` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `settings/token-analytics` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `settings/validation` | all | outdated | changed: code, capture |
| `settings/validation-summary` | all | outdated | changed: code, capture |
| `setup/administrator` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/administrator` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/administrator-error` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/administrator-error` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/central-database` | all | outdated | changed: code, capture |
| `setup/checks-no-createdb` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/checks-no-createdb` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/checks-no-pgvector` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/checks-no-pgvector` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/database-sqlite` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/database-sqlite` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/email` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/email` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/models` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/models` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/postgres-docker-hint` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/postgres-docker-hint` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/postgres-form` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/postgres-form` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/postgres-invalid-name` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/postgres-invalid-name` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/postgres-refused` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/postgres-refused` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/postgres-test-failed` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/postgres-test-failed` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/recovery-codes` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/recovery-codes` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/token` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/token` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/token-error` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/token-error` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/usage` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `setup/usage` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `setup/usage-statistics-preview` | all | outdated | changed: code, capture |
| `sign-in-methods/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in-methods/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in-methods/save-bar` | all | outdated | changed: code |
| `sign-in-methods/sms` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in-methods/sms` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/forgot-password` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/forgot-password` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/recover` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/recover` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/recovery-codes` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/recovery-codes` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/reset-password` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/reset-password` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/sign-in-link` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/sign-in-link` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/sign-in-link-confirm` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/sign-in-link-confirm` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/two-factor` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/two-factor` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sign-in/two-factor-setup` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sign-in/two-factor-setup` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `sso/login` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `sso/login` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `support/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `support/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `system-monitor/cpu` | all | outdated | changed: code |
| `system-monitor/disks` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `system-monitor/disks` | tr.dark, tr.light | outdated | changed: code, text |
| `system-monitor/gpu` | all | outdated | changed: code |
| `system-monitor/gpu-wsl2` | all | outdated | changed: code |
| `system-monitor/memory` | all | outdated | changed: code |
| `system-monitor/network` | all | outdated | changed: code |
| `system-monitor/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `system-monitor/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `system-monitor/process` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `system-monitor/process` | tr.dark, tr.light | outdated | changed: code, text |
| `system-monitor/sensors` | all | outdated | changed: code |
| `system-monitor/tab-disk` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `system-monitor/tab-disk` | tr.dark, tr.light | outdated | changed: code, text |
| `system-monitor/tab-gpu` | all | outdated | changed: code |
| `system-monitor/tab-memory` | all | outdated | changed: code |
| `system-monitor/tab-overview` | all | outdated | changed: code |
| `system-monitor/tab-processor` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light | outdated | changed: code |
| `system-monitor/tab-processor` | tr.dark, tr.light | outdated | changed: code, text |
| `token-analytics/by-channel` | all | outdated | changed: code |
| `token-analytics/collection` | all | outdated | changed: code |
| `token-analytics/delete` | all | outdated | changed: code |
| `token-analytics/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `token-analytics/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `token-analytics/stored` | all | outdated | changed: code |
| `token-analytics/totals` | all | outdated | changed: code |
| `troubleshooting/checks-auth-failed` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `troubleshooting/checks-auth-failed` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `troubleshooting/checks-ready` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `troubleshooting/checks-ready` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `troubleshooting/checks-refused` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `troubleshooting/checks-refused` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `troubleshooting/gpu-off` | all | outdated | changed: code |
| `troubleshooting/sign-in-locked` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `troubleshooting/sign-in-locked` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `updates/container` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code, capture |
| `updates/container` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `updates/install` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `updates/install` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `updates/notification-turn-off` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `updates/notification-turn-off` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `updates/package` | all | outdated | changed: code, text, capture |
| `updates/page` | all | outdated | changed: code, text |
| `updates/save-bar` | all | outdated | changed: code |
| `updates/security-release` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `updates/security-release` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `updates/settings` | all | outdated | changed: code, text |
| `updates/tab-available` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `updates/tab-available` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `updates/tab-current` | all | outdated | changed: code, text |
| `updates/tab-history` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `updates/tab-history` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `usage-statistics/feature-usage` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `usage-statistics/feature-usage` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `usage-statistics/last-sent` | all | outdated | changed: code |
| `usage-statistics/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `usage-statistics/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `usage-statistics/plugin-meters` | all | outdated | changed: code |
| `usage-statistics/plugin-sharing` | all | outdated | changed: code |
| `usage-statistics/settings` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `usage-statistics/settings` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `usage-statistics/status` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `usage-statistics/status` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `users/accounts` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `users/accounts` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `users/edit-user` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `users/edit-user` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `users/new-user` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `users/new-user` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `users/page` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `users/page` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `users/permissions` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `users/permissions` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `users/sign-in-methods` | ar.dark, ar.light, de.dark, de.light, en.dark, en.light, it.dark, it.light | outdated | changed: code |
| `users/sign-in-methods` | el.dark, el.light, es.dark, es.light, fr.dark, fr.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
