# Screenshot index

<!-- Generated from screenshots.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

512 screenshots, 9162 variants (9 languages: en, de, ar (RTL), tr, fr, es, it, pt, el; themes: light, dark). Images: repository `context-index/contextindex-docs-screenshots`, branch `work`, `img/docs/{name}.{lang}.{theme}.webp`; metadata: `docs-site/src/data/screenshots.json`. Sources scanned at `de143ddb`.

| Status | Variants |
|---|---|
| valid | 4630 |
| outdated | 4252 |
| missing | 16 |
| failed | 264 |

How to read this: every screenshot has a stable id `<area>/<name>` (the site's `<Screenshot name>` and the image file stem). *Primary* are the components the capture target resolves to; *in picture* counts every component rendered in it, shared ones included. A change to any of them, to the style rules and design tokens they use, or to their strings in a language, marks exactly the affected variants outdated (`media status`, `media affected`). Details per screenshot: `media deps <id>`.

## Screenshots by area

### ai-models

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `ai-models/accelerators` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 16/18 |  |
| `ai-models/card-generating` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 81 | models | 1/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-idle` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 98 | models | 1/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-loading` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 92 | models | 1/18 | user-guide/local-ai-models.mdx |
| `ai-models/card-pinned` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 24 | 111 | models | 1/18 | developer-guide/documentation.md, user-guide/local-ai-models.mdx |
| `ai-models/catalog-activate` | detail | `/admin/ai-models?tab=installed` | AiModelsPage | 67 | 99 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/catalog-entry` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 87 | models | 1/18 | user-guide/local-ai-models.mdx |
| `ai-models/catalog-vision` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 64 | models | 1/18 | user-guide/local-ai-models.mdx |
| `ai-models/chat-defaults` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 28 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool` | detail | `/admin/ai-models#hardware` | PluginDevicePoolSection | 13 | 45 | admin | 15/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool-save-bar` | detail | `/admin/ai-models#hardware` | AiModelsPage | 67 | 7 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/device-pool-selection` | detail | `/admin/ai-models#hardware` | PluginDevicePoolSection | 13 | 54 | admin | 15/18 | user-guide/local-ai-models.mdx |
| `ai-models/endpoints` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 28 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/endpoints-private-http` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 900 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/energy-schedules` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 63 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/events` | page | `/admin/ai-models/events` | AiModelEventsPage | 79 | 176 | models | 1/18 | user-guide/local-ai-models.mdx |
| `ai-models/gpu-panel` | detail | `/admin/ai-models?tab=loaded` | GpuAccelerationStatus | 10 | 35 | models | 16/18 | troubleshooting/gpu-not-used.mdx, user-guide/local-ai-models.mdx |
| `ai-models/hf-license` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 94 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/hf-search` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 73 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/installed-licences` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 6 | models | 1/18 |  |
| `ai-models/license-dialog` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 37 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/memory-settings` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 27 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/model-editor` | detail | `/admin/ai-models?tab=loaded` | RuntimeSettingsFields | 21 | 34 | models | 16/18 | user-guide/local-ai-models.mdx |
| `ai-models/nvidia-vulkan` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 16/18 |  |
| `ai-models/offline` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 13 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/private-http-consent` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 900 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/project-models` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 24 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/remote-consent` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 18 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/search-filters` | detail | `/admin/ai-models?tab=find` | AiModelsPage | 67 | 25 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/settings-save-bar` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 7 | models | 1/18 |  |
| `ai-models/status` | page | `/admin/ai-models` | AiModelsPage | 111 | 306 | models | 1/18 | user-guide/local-ai-models.mdx |
| `ai-models/tab-find` | page | `/admin/ai-models?tab=find` | AiModelsPage | 111 | 244 | models | 1/18 |  |
| `ai-models/tab-installed` | page | `/admin/ai-models?tab=installed` | AiModelsPage | 111 | 241 | models | 1/18 |  |
| `ai-models/tab-loaded` | page | `/admin/ai-models?tab=loaded` | AiModelsPage | 111 | 302 | models | 1/18 |  |
| `ai-models/tab-settings` | page | `/admin/ai-models?tab=settings` | AiModelsPage | 111 | 423 | models | 1/18 |  |
| `ai-models/totals` | detail | `/admin/ai-models?tab=loaded` | ModelRuntimePanel | 20 | 38 | models | 1/18 | user-guide/local-ai-models.mdx |
| `ai-models/vulkan-driver` | detail | `/admin/ai-models/events?model=` | AiModelEventsPage | 26 | 100 | models | 16/18 |  |
| `ai-models/web-consent` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 15 | admin | 0/18 | user-guide/local-ai-models.mdx |
| `ai-models/web-search` | detail | `/admin/ai-models?tab=settings` | AiModelsPage | 67 | 44 | admin | 0/18 | user-guide/local-ai-models.mdx |

### api-access

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-access/create` | detail | `/account/api-keys` | ApiKeysPage | 33 | 36 | admin | 18/18 | user-guide/api-access.mdx |
| `api-access/list` | detail | `/account/api-keys` | ApiKeysPage | 33 | 46 | admin | 18/18 | user-guide/api-access.mdx |
| `api-access/page` | page | `/account/api-keys` | ApiKeysPage | 79 | 209 | admin | 2/18 | user-guide/api-access.mdx |
| `api-access/secret` | detail | `/account/api-keys` | ApiKeysPage | 33 | 9 | admin | 18/18 | user-guide/api-access.mdx |

### api-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-analytics/charts` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 40 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/custom-range` | detail | `/monitoring/api?range=1h` | SystemMonitorPage | 58 | 31 | admin | 2/18 | user-guide/api-analytics.mdx |
| `api-analytics/filters` | detail | `/monitoring/api?range=1h` | ApiAnalyticsPage | 62 | 57 | admin | 2/18 | user-guide/api-analytics.mdx |
| `api-analytics/groups` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 21 | admin | 18/18 | user-guide/api-analytics.mdx |
| `api-analytics/page` | page | `/monitoring/api?range=1h` | ApiAnalyticsPage | 110 | 252 | admin | 2/18 | user-guide/api-analytics.mdx |
| `api-analytics/totals` | detail | `/monitoring/api?range=1h` | RequestAnalyticsView | 20 | 26 | admin | 18/18 | user-guide/api-analytics.mdx |

### api-docs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `api-docs/page` | page | `/api/docs` |  | 2 | 116 | admin | 18/18 | user-guide/api-docs.mdx |

### audit

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `audit/failures` | detail | `/admin/audit` | AuditPage | 28 | 77 | admin | 18/18 | administration/security-and-audit.mdx |
| `audit/page` | page | `/admin/audit` | AuditPage | 77 | 248 | admin | 2/18 | administration/security-and-audit.mdx |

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
| `chat/warmup` | detail | `/chat` | ChatAnswer, ChatPage | 59 | 39 | models | 1/18 | user-guide/ai-chat.mdx |
| `chat/welcome` | page | `/chat` | ChatPage | 107 | 218 | workspace | 0/18 | user-guide/ai-chat.mdx |
| `chat/welcome-documentation` | page | `/chat` | ChatPage | 107 | 822 | workspace | 0/18 | user-guide/ai-chat.mdx |

### chat-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `chat-analytics/by-model` | detail | `/monitoring/chat` | ChatUsageView | 21 | 26 | admin | 18/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/by-user` | detail | `/monitoring/chat` | ChatAnalyticsPage | 30 | 29 | admin | 18/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/page` | page | `/monitoring/chat` | ChatAnalyticsPage | 109 | 218 | admin | 2/18 | user-guide/chat-analytics.mdx |
| `chat-analytics/totals` | detail | `/monitoring/chat` | ChatUsageView | 21 | 31 | admin | 18/18 | user-guide/chat-analytics.mdx |

### client-agents

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `client-agents/account-approve` | page |  | Home | 86 | 550 | admin | 2/18 | user-guide/client-agent.mdx |
| `client-agents/account-code` | detail | `/account/agent` | ClientAgentPage | 41 | 151 | admin | 18/18 | user-guide/client-agent.mdx |
| `client-agents/account-page` | page | `/account/agent` | ClientAgentPage | 84 | 511 | admin | 2/18 | user-guide/client-agent.mdx |
| `client-agents/account-usage` | detail | `/account/agent` | ClientAgentPage | 41 | 151 | admin | 18/18 | user-guide/client-agent.mdx |
| `client-agents/admin-areas` | page | `/admin/client-agents?tab=areas` | ClientAgentsPage | 94 | 674 | admin | 2/18 | administration/client-agents.mdx |
| `client-agents/admin-devices` | page | `/admin/client-agents?tab=devices` | ClientAgentsPage | 94 | 674 | admin | 2/18 | administration/client-agents.mdx |
| `client-agents/admin-diagnostics` | detail | `/admin/client-agents?tab=devices` | ClientAgentsPage | 51 | 321 | admin | 18/18 | administration/client-agents.mdx |
| `client-agents/admin-downloads` | page | `/admin/client-agents?tab=downloads` | ClientAgentsPage | 94 | 674 | admin | 2/18 | administration/client-agents.mdx |
| `client-agents/admin-notice` | page | `/admin/client-agents` | ClientAgentsPage | 94 | 674 | admin | 2/18 | administration/client-agents.mdx |
| `client-agents/admin-policy` | page | `/admin/client-agents?tab=policy` | ClientAgentsPage | 94 | 674 | admin | 2/18 | administration/client-agents.mdx |
| `client-agents/admin-policy-notifications` | detail | `/admin/client-agents?tab=policy` | ClientAgentsPage | 51 | 321 | admin | 18/18 |  |
| `client-agents/admin-usage` | page | `/admin/client-agents?tab=usage` | ClientAgentsPage | 94 | 674 | admin | 2/18 | administration/client-agents.mdx |

### dark-mode

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `dark-mode/dialog-done` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 9/9 |  |
| `dark-mode/dialog-ready` | detail | `/` | DarkModePluginDialog | 11 | 48 | admin | 9/9 |  |
| `dark-mode/overview` | page | `/` | Home | 86 | 274 | admin | 2/18 | plugins/dark-mode.mdx |
| `dark-mode/theme-switch` | detail | `/` | ThemeToggle | 69 | 2 | admin | 2/18 | plugins/dark-mode.mdx |

### database

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database/page` | page | `/admin/database` | DatabasePage | 77 | 178 | admin | 2/18 | administration/database.mdx |
| `database/postgres-selected` | detail | `/admin/database` | DatabasePage | 25 | 47 | admin | 18/18 | administration/database.mdx |
| `database/save-bar` | detail | `/admin/database` | DatabasePage | 25 | 4 | admin | 18/18 |  |

### database-connections

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `database-connections/checks` | detail | `/admin/database-connections` | ConnectorChecks | 16 | 65 | admin | 15/18 | administration/database-connections.mdx |
| `database-connections/defaults-save-bar` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 6 | admin | 15/18 |  |
| `database-connections/form` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 121 | admin | 15/18 | administration/database-connections.mdx |
| `database-connections/orphan-pending` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 306 | admin | 15/18 |  |
| `database-connections/page` | page | `/admin/database-connections` | DatabaseConnectionsPage | 87 | 330 | admin | 0/18 | administration/database-connections.mdx |
| `database-connections/project-databases` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 35 | admin | 15/18 | administration/database-connections.mdx |
| `database-connections/save-bar` | detail | `/admin/database-connections` | DatabaseConnectionsPage | 40 | 4 | admin | 15/18 |  |
| `database-connections/usage` | detail | `/admin/database-connections` | DatabaseConnectionUsage | 18 | 32 | admin | 15/18 | administration/database-connections.mdx |

### deployment

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `deployment/central-brand` | detail | `/admin/diagnostics` | SideNav | 8 | 5 | admin | 18/18 | administration/deployment-modes.mdx |
| `deployment/central-policy` | detail | `/admin/diagnostics` | DiagnosticsPage | 28 | 10 | admin | 18/18 | administration/deployment-modes.mdx |
| `deployment/central-system` | detail | `/admin/diagnostics` | DiagnosticsPage, SourcePolicyPanel | 28 | 81 | admin | 18/18 | administration/deployment-modes.mdx |

### developers

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `developers/credentials` | detail | `/developers?tab=local` | McpCredentialsPanel | 13 | 24 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/http-api` | detail | `/developers?tab=local` | DevelopersPage | 27 | 17 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/local` | detail | `/developers?tab=local` | DevelopersPage | 27 | 48 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/page` | page | `/developers` | DevelopersPage | 80 | 224 | admin | 2/18 | user-guide/integrations.mdx |
| `developers/remote` | detail | `/developers?tab=local` | DevelopersPage | 40 | 35 | admin | 18/18 | user-guide/integrations.mdx |
| `developers/tab-api` | detail | `/developers?tab=local` | DevelopersPage | 27 | 20 | admin | 18/18 |  |
| `developers/tab-cli` | detail | `/developers?tab=local` | DevelopersPage | 27 | 31 | admin | 18/18 |  |
| `developers/tab-local` | detail | `/developers?tab=local` | DevelopersPage | 27 | 76 | admin | 18/18 |  |
| `developers/tab-remote` | detail | `/developers?tab=local` | DevelopersPage | 40 | 84 | admin | 18/18 |  |

### diagnostics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `diagnostics/page` | page | `/admin/diagnostics` | DiagnosticsPage | 77 | 266 | admin | 2/18 | administration/diagnostics.mdx |

### embeddings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `embeddings/accelerators` | detail |  |  (unresolved) | 386 | 6529 | admin | 0/18 |  |
| `embeddings/calibration` | detail |  |  (unresolved) | 386 | 6529 | admin | 0/18 |  |
| `embeddings/catalog-compatibility` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 67 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/change-model` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 81 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/downloading` | detail |  | ModelsPage | 77 | 40 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hardware` | page | `/admin/models?tab=hardware` | ModelsPage | 119 | 329 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-incompatible` | detail |  | HfEmbeddingSection | 29 | 103 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-check-ok` | detail |  | HfEmbeddingSection | 29 | 100 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-installed` | detail | `/admin/models?tab=models` | HfEmbeddingSection | 29 | 71 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-search` | detail | `/admin/models?tab=models` | HfEmbeddingSection | 29 | 51 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/hf-unusable` | detail | `/admin/models?tab=models` | HfEmbeddingSection | 29 | 74 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/license` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 20 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/live-usage` | detail | `/admin/models?tab=hardware` | ModelsPage | 78 | 34 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/model-card` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 82 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/nvidia-vulkan` | detail |  |  (unresolved) | 386 | 6529 | admin | 2/18 |  |
| `embeddings/page` | page | `/admin/models` | ModelsPage | 118 | 338 | admin | 0/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profile-editor` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 53 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/profiles` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 68 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/projects` | detail | `/admin/models?tab=projects` | ProjectEmbeddingsPanel | 32 | 45 | admin | 18/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/tab-acceleration` | page | `/admin/models?tab=acceleration` | ModelsPage | 118 | 266 | admin | 0/18 |  |
| `embeddings/tab-models` | page | `/admin/models?tab=models` | ModelsPage | 118 | 338 | admin | 0/18 |  |
| `embeddings/tab-providers` | page | `/admin/models?tab=providers` | ModelsPage | 118 | 233 | admin | 2/18 |  |
| `embeddings/tab-vector-spaces` | page | `/admin/models?tab=vector-spaces` | ModelsPage | 118 | 225 | admin | 2/18 |  |
| `embeddings/use-model` | detail | `/admin/models?tab=models` | ModelsPage | 77 | 27 | admin | 2/18 | user-guide/models-and-embeddings.mdx |
| `embeddings/vulkan-driver` | detail |  |  (unresolved) | 386 | 6529 | admin | 2/18 |  |

### explorer

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `explorer/entity` | page | `/explore/entity` | EntityPage | 95 | 203 | workspace | 2/18 | user-guide/knowledge-explorer.mdx |
| `explorer/entity-tab-diagram` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 48 | 45 | workspace | 2/18 |  |
| `explorer/entity-tab-impact` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 50 | workspace | 2/18 |  |
| `explorer/entity-tab-overview` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 13 | workspace | 2/18 |  |
| `explorer/entity-tab-relationships` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 46 | workspace | 2/18 |  |
| `explorer/entity-tab-trace` | detail | `/explore/entity?tab=relationships&key=` | EntityPage | 46 | 77 | workspace | 2/18 |  |
| `explorer/hierarchy` | page | `/explore/hierarchy` | HierarchyPage | 76 | 170 | workspace | 2/18 | user-guide/knowledge-explorer.mdx |
| `explorer/page` | page | `/explore` | ExplorePage | 83 | 201 | workspace | 2/18 | user-guide/knowledge-explorer.mdx |
| `explorer/table` | page | `/explore/table` | TablePage | 86 | 176 | workspace | 2/18 | user-guide/knowledge-explorer.mdx |
| `explorer/table-tab-columns` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 22 | workspace | 2/18 |  |
| `explorer/table-tab-definitions` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 21 | workspace | 2/18 |  |
| `explorer/table-tab-relationships` | detail | `/explore/table?name=owners&tab=columns` | TablePage | 36 | 37 | workspace | 2/18 |  |

### graph

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `graph/architecture` | page | `/graph/architecture` | GraphExplorerPage | 95 | 202 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/canvas-toolbar` | detail |  | GraphCanvas | 8 | 5 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/cross-project` | page | `/graph/cross-project` | GraphExplorerPage | 95 | 204 | workspace | 2/18 |  |
| `graph/evidence` | detail |  | GraphExplorerView | 36 | 13 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/files` | page | `/graph/files` | GraphExplorerPage | 95 | 219 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/knowledge` | page | `/graph/knowledge` | GraphExplorerPage | 95 | 225 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/landing` | page | `/graph` | GraphExplorerPage | 95 | 170 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/mermaid` | detail |  | GraphExplorerView | 36 | 9 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/reset-expansions` | detail |  | GraphExplorerPage | 45 | 29 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/table` | page | `/graph/knowledge` | GraphExplorerPage | 95 | 254 | workspace | 2/18 | user-guide/graph-explorer.mdx |
| `graph/toolbar` | detail |  | GraphExplorerView | 36 | 17 | workspace | 2/18 | user-guide/graph-explorer.mdx |

### impact

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `impact/page` | page | `/impact` | ImpactPage | 91 | 215 | workspace | 2/18 | user-guide/impact-analysis.mdx |
| `impact/report` | detail | `/impact?key=` | ImpactReportView | 25 | 35 | workspace | 2/18 | user-guide/impact-analysis.mdx |

### indexing

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `indexing/all-running` | detail | `/indexing` | IndexingPage | 43 | 74 | admin | 2/18 | user-guide/indexing-jobs.mdx |
| `indexing/diagnostics` | detail | `/indexing?project=eshop` | IndexingPage | 43 | 21 | admin | 2/18 | user-guide/indexing-jobs.mdx |
| `indexing/now` | detail |  | IndexingPage | 43 | 305 | admin | 2/18 | user-guide/indexing-jobs.mdx |
| `indexing/page` | page | `/indexing` | IndexingPage | 90 | 360 | admin | 2/18 | user-guide/indexing-jobs.mdx |
| `indexing/run` | page | `/indexing/runs/…` | IndexRunPage | 83 | 316 | admin | 2/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-filters` | detail | `/indexing` | IndexingPage | 43 | 33 | admin | 2/18 | user-guide/indexing-jobs.mdx |
| `indexing/run-log` | detail | `/indexing/runs/{…}` | IndexRunPage | 34 | 34 | admin | 18/18 | user-guide/indexing-jobs.mdx |
| `indexing/runs` | detail | `/indexing` | RunsTable | 23 | 97 | admin | 18/18 | user-guide/indexing-jobs.mdx |

### interface

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `interface/build-state` | detail | `/` | UserMenu | 9 | 3 | workspace | 2/18 |  |
| `interface/collapsed` | page | `/` | Home | 86 | 254 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/dark-mode-dialog` | detail | `/` | DarkModePluginDialog | 11 | 45 | admin | 9/9 | user-guide/interface.mdx |
| `interface/dark-mode-dialog-not-approved` | detail | `/` | DarkModePluginDialog | 11 | 39 | admin | 9/9 |  |
| `interface/dark-mode-notice` | detail | `/` | ThemeNotice | 12 | 5 | admin | 9/9 | user-guide/interface.mdx |
| `interface/indexing-menu` | detail | `/` | IndexingActivityMenu | 8 | 18 | workspace | 2/18 |  |
| `interface/language` | detail | `/` | LanguageSwitch | 4 | 14 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/model-downloads-menu` | detail | `/` | ModelDownloadsMenu | 8 | 23 | workspace | 2/18 |  |
| `interface/notifications` | detail | `/` | NotificationBell | 15 | 61 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/phone` | detail | `/` | Home | 39 | 369 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/phone-menu` | detail | `/` | Home | 39 | 369 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/search` | page | `/` | Home | 86 | 299 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/shell` | page | `/` | Home | 89 | 270 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/sidenav` | detail | `/` | AppShell | 13 | 140 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/switcher` | detail | `/` | Menu | 5 | 2 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/theme-switch` | detail | `/` | ThemeToggle | 69 | 9 | admin | 1/9 | user-guide/interface.mdx |
| `interface/topbar` | detail | `/` | TopBar | 69 | 13 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/user-menu` | detail | `/` | UserMenu | 9 | 33 | workspace | 2/18 | user-guide/interface.mdx |
| `interface/user-menu-cloud` | detail | `/admin/plugins/store` | UserMenuCloudItem | 9 | 38 | admin | 18/18 | administration/contextindex-cloud.mdx |

### license

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `license/page` | page | `/license` | LicensePage | 73 | 165 | admin | 0/18 | user-guide/interface.mdx |

### logs

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `logs/delete-dialog` | detail | `/admin/logs` | LogsPage | 33 | 29 | admin | 18/18 | administration/logs.mdx |
| `logs/email-dialog` | detail | `/admin/logs` | LogsPage | 33 | 26 | admin | 18/18 | administration/logs.mdx |
| `logs/entry` | detail | `/admin/logs` | LogsPage | 33 | 49 | admin | 18/18 | administration/logs.mdx |
| `logs/filters` | detail | `/admin/logs` | LogsPage | 33 | 41 | admin | 18/18 | administration/logs.mdx |
| `logs/page` | page | `/admin/logs` | LogsPage | 82 | 187 | admin | 2/18 | administration/logs.mdx |
| `logs/security` | page | `/admin/logs` | LogsPage | 82 | 190 | admin | 2/18 | administration/logs.mdx |

### mcp-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `mcp-analytics/breakdowns` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage, RequestAnalyticsView | 30 | 46 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/filters` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 62 | 48 | admin | 2/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/page` | page | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 112 | 270 | admin | 2/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/sessions` | detail | `/monitoring/mcp?range=1h` | McpAnalyticsPage | 40 | 14 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/tools` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 20 | 17 | admin | 18/18 | user-guide/mcp-analytics.mdx |
| `mcp-analytics/totals` | detail | `/monitoring/mcp?range=1h` | RequestAnalyticsView | 20 | 29 | admin | 18/18 | user-guide/mcp-analytics.mdx |

### model-performance

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `model-performance/page` | page | `/monitoring/models` | ModelPerformancePage | 77 | 220 | admin | 2/18 | user-guide/model-performance.mdx |

### monitoring-settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `monitoring-settings/maintenance` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 66 | admin | 18/18 | administration/monitoring.mdx |
| `monitoring-settings/page` | page | `/admin/monitoring` | MonitoringSettingsPage | 78 | 297 | admin | 2/18 | administration/monitoring.mdx |
| `monitoring-settings/retention` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 71 | admin | 18/18 | administration/monitoring.mdx |
| `monitoring-settings/save-bar` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 7 | admin | 18/18 |  |
| `monitoring-settings/thresholds` | detail | `/admin/monitoring` | MonitoringSettingsPage | 27 | 42 | admin | 18/18 | administration/monitoring.mdx |

### my-notifications

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-notifications/matrix` | detail | `/account/notifications` | Section | 12 | 162 | admin | 18/18 | user-guide/my-notifications.mdx |
| `my-notifications/page` | page | `/account/notifications` | MyNotificationsPage | 79 | 323 | admin | 2/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-hours` | detail | `/account/notifications` | Section | 10 | 32 | admin | 18/18 | user-guide/my-notifications.mdx |
| `my-notifications/quiet-save-bar` | detail | `/account/notifications` | MyNotificationsPage | 30 | 7 | admin | 18/18 |  |
| `my-notifications/subscription-save-bar` | detail | `/account/notifications` | MyNotificationsPage | 30 | 7 | admin | 18/18 |  |
| `my-notifications/targets` | detail | `/account/notifications` | Section | 30 | 20 | admin | 18/18 | user-guide/my-notifications.mdx |

### my-usage

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `my-usage/mcp` | page | `/account/usage` | MyUsagePage | 112 | 218 | admin | 2/18 | user-guide/my-usage.mdx |
| `my-usage/page` | page | `/account/usage` | MyUsagePage | 112 | 214 | admin | 2/18 | user-guide/my-usage.mdx |
| `my-usage/range` | detail | `/account/usage` | MyUsagePage | 64 | 31 | admin | 2/18 | user-guide/my-usage.mdx |
| `my-usage/tokens` | page | `/account/usage` | MyUsagePage | 112 | 205 | admin | 2/18 | user-guide/my-usage.mdx |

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
| `notifications/page` | page | `/admin/notifications` | NotificationsPage | 90 | 302 | admin | 2/18 | administration/notifications.mdx |
| `notifications/rules-save-bar` | detail | `/admin/notifications?tab=channels` | NotificationsPage | 43 | 7 | admin | 18/18 |  |
| `notifications/tab-channels` | page | `/admin/notifications?tab=channels` | NotificationsPage | 90 | 312 | admin | 2/18 |  |
| `notifications/tab-log` | page | `/admin/notifications?tab=log` | NotificationsPage | 90 | 273 | admin | 2/18 |  |
| `notifications/tab-templates` | page | `/admin/notifications?tab=templates` | NotificationsPage | 90 | 305 | admin | 2/18 |  |
| `notifications/tab-types` | page | `/admin/notifications?tab=types` | NotificationsPage | 90 | 340 | admin | 2/18 |  |
| `notifications/telegram` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 27 | admin | 18/18 | administration/notifications.mdx |
| `notifications/types` | detail | `/admin/notifications?tab=types` | NotificationTypeMatrix | 6 | 174 | admin | 18/18 | administration/notifications.mdx |
| `notifications/webhook-editor` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 176 | admin | 18/18 | administration/notifications.mdx |
| `notifications/webhooks` | detail | `/admin/notifications?tab=types` | NotificationsPage | 43 | 68 | admin | 18/18 | administration/notifications.mdx |

### oauth-clients

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `oauth-clients/connection` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 13 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent` | detail | `/account/consent?client_id=vscode-mcp&redirect_uri=` | AuthLayout, MainLayout | 72 | 21 | admin | 2/18 | administration/oauth-clients.mdx |
| `oauth-clients/consent-dynamic` | detail | `/account/consent?client_id=` | AuthLayout, MainLayout | 72 | 25 | admin | 2/18 | administration/oauth-clients.mdx |
| `oauth-clients/form` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 14 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/list` | detail | `/admin/oauth-clients` | OAuthClientsPage | 25 | 6 | admin | 18/18 | administration/oauth-clients.mdx |
| `oauth-clients/page` | page | `/admin/oauth-clients` | OAuthClientsPage | 76 | 171 | admin | 2/18 | administration/oauth-clients.mdx |

### observability

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `observability/export` | detail | `/admin/observability` | ObservabilityPage | 34 | 45 | admin | 18/18 | administration/observability.mdx |
| `observability/exported` | detail | `/admin/observability` | ExportedSignalsSection | 17 | 69 | admin | 18/18 | administration/observability.mdx |
| `observability/log-store` | detail | `/admin/observability` | ObservabilityPage | 34 | 52 | admin | 18/18 | administration/observability.mdx |
| `observability/metrics` | detail | `/admin/observability` | ObservabilityPage | 34 | 95 | admin | 18/18 | administration/observability.mdx |
| `observability/page` | page | `/admin/observability` | ObservabilityPage | 84 | 224 | admin | 2/18 | administration/observability.mdx |
| `observability/save-bar` | detail | `/admin/observability?tab=export` | ObservabilityPage | 34 | 7 | admin | 18/18 |  |
| `observability/status-failing` | detail | `/admin/observability?tab=status` | ObservabilityPage | 34 | 28 | admin | 18/18 | administration/observability.mdx |
| `observability/tab-export` | page | `/admin/observability?tab=export` | ObservabilityPage | 84 | 264 | admin | 2/18 |  |
| `observability/tab-exported` | page | `/admin/observability?tab=exported` | ObservabilityPage | 84 | 245 | admin | 2/18 |  |
| `observability/tab-grafana` | page | `/admin/observability?tab=grafana` | ObservabilityPage | 84 | 158 | admin | 2/18 |  |
| `observability/tab-status` | page | `/admin/observability?tab=status` | ObservabilityPage | 84 | 227 | admin | 2/18 |  |

### operations

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `operations/health` | detail | `/operations` | OperationsDashboardPage | 31 | 70 | admin | 2/18 | user-guide/operations-dashboard.mdx |
| `operations/kpis` | detail | `/operations` | OperationsDashboardPage | 31 | 28 | admin | 2/18 | user-guide/operations-dashboard.mdx |
| `operations/page` | page | `/operations` | OperationsDashboardPage | 82 | 313 | admin | 2/18 | user-guide/operations-dashboard.mdx |

### overview

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `overview/auto-refresh` | detail | `/` | AutoRefreshControl | 7 | 7 | workspace | 2/18 |  |
| `overview/health` | detail | `/` | Home | 39 | 20 | workspace | 2/18 | user-guide/overview.mdx |
| `overview/page` | page | `/` | Home | 86 | 277 | workspace | 2/18 | user-guide/overview.mdx |
| `overview/token-kpis` | detail | `/` | Home | 39 | 369 | workspace | 2/18 |  |

### plugin-store

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugin-store/card-states` | detail |  | PluginStoreGrid | 19 | 40 | admin | 18/18 |  |

### plugin-ui

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugin-ui/admin-list` | detail | `/admin/plugins/features?point=ui-contributions` | PluginUiContributionsSection | 7 | 19 | admin | 15/18 | administration/plugin-ui.mdx |
| `plugin-ui/download` | detail | `/` | PluginContribution | 16 | 14 | admin | 15/18 | administration/plugin-ui.mdx |
| `plugin-ui/error-card` | detail | `/operations` | OperationsDashboardPage | 36 | 9 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/home-card` | detail | `/` | Home | 39 | 1 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/home-section` | detail | `/` | Home | 39 | 3 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/notification-type` | detail | `/account/notifications` | SubscriptionMatrix | 5 | 5 | admin | 15/18 | user-guide/my-notifications.mdx |
| `plugin-ui/notification-type-admin` | detail | `/admin/notifications` | NotificationTypeMatrix | 6 | 12 | admin | 15/18 | administration/notifications.mdx |
| `plugin-ui/page` | page | `/plugins/{…}/{…}` | PluginPage | 75 | 156 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/settings` | detail | `/account/profile` | ProfilePage | 51 | 14 | admin | 15/18 | administration/plugin-ui.mdx |
| `plugin-ui/theme-switch` | detail | `/admin/notifications` | ThemeToggle | 69 | 2 | admin | 0/18 | administration/plugin-ui.mdx |
| `plugin-ui/top-bar` | detail | `/` | TopBar | 69 | 13 | admin | 0/18 | administration/plugin-ui.mdx |

### plugins

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `plugins/acceleration` | detail | `/admin/ai-models#hardware` | PluginAccelerationSection | 20 | 43 | admin | 15/18 | user-guide/local-ai-models.mdx |
| `plugins/analyzers` | detail | `/admin/settings#code-extensions` | CodeExtensionRegistries | 20 | 37 | admin | 18/18 | administration/settings.mdx |
| `plugins/approval-help` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 15 | admin | 18/18 |  |
| `plugins/approval-records` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 19 | admin | 18/18 |  |
| `plugins/approval-review` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginApprovePanel | 15 | 38 | admin | 18/18 |  |
| `plugins/approve-pending` | detail | `/admin/plugins` | PluginAttentionStrip | 30 | 6 | admin | 18/18 |  |
| `plugins/approve-permissions` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginApprovePanel | 15 | 51 | admin | 18/18 | administration/plugins.mdx |
| `plugins/approve-verified` | detail | `/admin/plugins/sample-proto` | PluginApprovePanel | 15 | 38 | admin | 18/18 | administration/plugins.mdx |
| `plugins/attention` | detail | `/admin/plugins` | PluginAttentionStrip | 30 | 6 | admin | 18/18 |  |
| `plugins/catalog-locked` | detail | `/admin/plugins/settings` | PluginCatalogSection | 14 | 42 | admin | 15/18 |  |
| `plugins/catalog-save-bar` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 7 | admin | 18/18 |  |
| `plugins/catalog-source` | detail | `/admin/plugins/settings` | PluginCatalogSection | 14 | 21 | admin | 18/18 | administration/plugins.mdx |
| `plugins/cloud-artifacts` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 25 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-catalog-auto-check` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 238 | admin | 18/18 |  |
| `plugins/cloud-free-licence-declaration` | detail | `/admin/plugins/store` | FreeLicenseDeclarationPanel | 10 | 39 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-free-licence-declaration-dialog` | detail | `/admin/plugins/store` | FreeLicenseDeclarationPanel | 10 | 39 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-install-free-terms` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 238 | admin | 18/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-licensing-change` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 238 | admin | 18/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-pending` | detail | `/admin/plugins/store` | PluginCloudSection | 35 | 6 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/cloud-settings-save-bar` | detail | `/admin/plugins/store` | PluginStorePage | 56 | 7 | admin | 18/18 |  |
| `plugins/cloud-store-needs-link` | detail | `/admin/plugins/store` | PluginStorePage | 56 | 379 | admin | 2/18 |  |
| `plugins/credential-remove` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginDetailPage | 51 | 12 | admin | 18/18 | administration/plugins.mdx |
| `plugins/data` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 56 | admin | 15/18 | administration/plugin-data.mdx |
| `plugins/data-details` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 38 | admin | 15/18 | administration/plugin-data.mdx |
| `plugins/data-quota-dialog` | detail | `/admin/plugins/settings` | PluginDataSection | 27 | 27 | admin | 15/18 | administration/plugin-data.mdx |
| `plugins/detail` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 87 | admin | 18/18 |  |
| `plugins/detail-usage-sharing` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 14 | admin | 18/18 |  |
| `plugins/detail-where` | detail | `/admin/plugins/example.search-connector` | PluginDetailPage | 50 | 2 | admin | 18/18 |  |
| `plugins/extension-points-pending` | detail | `/admin/plugins/features?point=vector-search` | ExtensionPointCard | 12 | 9 | admin | 18/18 | administration/plugins.mdx |
| `plugins/features` | page | `/admin/plugins/features` | PluginFeaturesPage | 91 | 252 | admin | 2/18 | administration/plugins.mdx |
| `plugins/features-licence` | detail | `/admin/plugins/features?point=vector-search` | PluginExtensionPointsSection | 40 | 16 | admin | 18/18 |  |
| `plugins/features-no-match` | detail | `/admin/plugins/features` | PluginExtensionPointsSection | 40 | 27 | admin | 18/18 | administration/plugins.mdx |
| `plugins/features-phone` | page | `/admin/plugins/features` | PluginFeaturesPage | 91 | 91 | admin | 2/18 |  |
| `plugins/features-review` | detail | `/admin/plugins/features?point=vector-search` | PluginApprovePanel | 15 | 51 | admin | 18/18 |  |
| `plugins/features-search` | page | `/admin/plugins/features` | PluginFeaturesPage | 91 | 200 | admin | 2/18 |  |
| `plugins/features-search-phone` | page | `/admin/plugins/features` | PluginFeaturesPage | 91 | 91 | admin | 2/18 |  |
| `plugins/free-licence` | detail | `/admin/plugins/example.free?tab=licence` | PluginLicensePanel | 15 | 7 | admin | 18/18 | administration/plugins.mdx |
| `plugins/free-licence-declaration-notification` | detail | `/admin/plugins/store` | NotificationBell | 15 | 64 | admin | 2/18 | administration/contextindex-cloud.mdx |
| `plugins/host-version` | detail | `/admin/plugins` | PluginHostVersionSection | 19 | 60 | admin | 15/18 | administration/plugins.mdx |
| `plugins/incompatible-dialog` | detail | `/admin/plugins/store` | PluginIncompatibleDialog | 8 | 19 | admin | 15/18 |  |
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
| `plugins/page` | page | `/admin/plugins` | PluginsPage | 96 | 269 | admin | 2/18 |  |
| `plugins/permission-endpoint` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginPermissionsPanel | 12 | 20 | admin | 18/18 | administration/plugins.mdx |
| `plugins/permissions` | detail | `/admin/plugins/example.search-connector?tab=permissions` | PluginPermissionsPanel | 12 | 45 | admin | 18/18 | administration/plugins.mdx |
| `plugins/settings` | detail | `/admin/plugins/settings` | PluginSettingsPage | 42 | 131 | admin | 18/18 |  |
| `plugins/store` | detail |  | PluginStoreBrowse | 51 | 78 | admin | 18/18 | administration/plugin-store.mdx |
| `plugins/store-cloud-link` | detail | `/admin/plugins/store` | PluginStorePage | 56 | 6 | admin | 18/18 |  |
| `plugins/store-detail` | detail | `/admin/plugins/store` | PluginStoreDetail | 43 | 74 | admin | 18/18 | administration/plugin-store.mdx |
| `plugins/store-detail-licensing-change` | detail | `/admin/plugins/store` | PluginStoreDetail | 43 | 320 | admin | 18/18 | administration/contextindex-cloud.mdx |
| `plugins/store-detail-needs-link` | detail | `/admin/plugins/store` | PluginStoreDetail | 43 | 320 | admin | 2/18 |  |
| `plugins/store-empty` | detail | `/admin/plugins/store` | PluginStoreBrowse | 51 | 38 | admin | 18/18 | administration/plugin-store.mdx |
| `plugins/store-offline` | detail | `/admin/plugins/store` | PluginStoreBrowse | 51 | 34 | admin | 18/18 | administration/plugin-store.mdx |
| `plugins/store-test-card` | detail |  | PluginStoreCard | 12 | 29 | admin | 18/18 |  |
| `plugins/store-test-detail` | detail |  | PluginStoreDetail | 43 | 57 | admin | 18/18 |  |
| `plugins/store-untested` | detail | `/admin/plugins/store` | PluginStoreDetail | 43 | 320 | admin | 15/18 |  |
| `plugins/tabs` | detail | `/admin/plugins` | PluginTabs | 3 | 30 | admin | 18/18 |  |
| `plugins/test-index-download` | detail |  | PluginCloudSection | 35 | 11 | admin | 18/18 |  |
| `plugins/upload-free-terms` | detail | `/admin/plugins` | PluginPackageUpload | 14 | 8 | admin | 18/18 | administration/plugins.mdx |

### profile

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `profile/account` | detail | `/account/profile` | ProfilePage | 51 | 17 | admin | 18/18 | user-guide/signing-in.mdx |
| `profile/citation-links` | detail | `/account/profile` | CitationLinkSettings | 14 | 2 | admin | 18/18 | mcp/clickable-citations.md |
| `profile/password-fields` | detail | `/account/profile` | ProfilePage | 51 | 11 | admin | 18/18 |  |
| `profile/recovery-codes` | detail | `/account/profile` | ProfilePage | 51 | 16 | admin | 18/18 | user-guide/signing-in.mdx |
| `profile/rename-method` | detail | `/account/profile` | SignInMethodsSection | 36 | 8 | admin | 18/18 | user-guide/signing-in.mdx |
| `profile/security` | detail | `/account/profile` | SignInMethodsSection | 36 | 35 | admin | 18/18 | user-guide/signing-in.mdx |

### projects

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `projects/change-database` | detail | `/projects/gin?tab=settings` | ProjectDatabasePanel | 20 | 53 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/compositions` | detail | `/projects/my-blog#compositions` | PluginCompositionsSection | 26 | 14 | admin | 18/18 |  |
| `projects/database` | detail | `/projects/gin?tab=settings` | ProjectDatabasePanel | 20 | 34 | workspace | 0/18 | user-guide/projects.mdx |
| `projects/detail` | page | `/projects/fastapi` | ProjectDetailPage | 107 | 320 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/file-limits` | detail | `/projects/eshop/statistics?tab=quality` | FileLimitsPanel | 16 | 33 | workspace | 2/18 | user-guide/large-files.md |
| `projects/folder` | detail |  | FolderEditor | 18 | 65 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/links` | detail | `/projects/fastapi?tab=sources` | ProjectDetailPage | 64 | 14 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/list` | page | `/projects` | ProjectListPage | 79 | 206 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/quality` | detail | `/projects/eshop/statistics?tab=quality` | ProjectStatisticsPage | 42 | 39 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/range-custom` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 61 | 31 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/savebar` | detail | `/projects/fastapi?tab=sources` | ProjectDetailPage | 64 | 7 | workspace | 2/18 |  |
| `projects/savebar-dirty` | detail | `/projects/fastapi?tab=sources` | SettingsSaveBar | 7 | 7 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/statistics` | page | `/projects/eshop/statistics` | ProjectStatisticsPage | 91 | 299 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/statistics-tab-indexing` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 91 | workspace | 2/18 |  |
| `projects/statistics-tab-overview` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 146 | workspace | 2/18 |  |
| `projects/statistics-tab-quality` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 42 | 50 | workspace | 2/18 |  |
| `projects/statistics-tab-usage` | detail | `/projects/eshop/statistics?tab=overview` | ProjectStatisticsPage | 70 | 65 | workspace | 2/18 |  |
| `projects/structure` | detail | `/projects/eshop?tab=overview` | ProjectStructurePanel | 13 | 25 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/tab-indexing` | detail |  | ProjectDetailPage | 64 | 116 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/tab-overview` | detail |  | ProjectDetailPage | 64 | 74 | workspace | 2/18 |  |
| `projects/tab-search` | detail |  | ProjectDetailPage | 64 | 91 | workspace | 2/18 |  |
| `projects/tab-settings` | detail |  | ProjectDetailPage | 64 | 64 | workspace | 2/18 |  |
| `projects/tab-sources` | detail |  | ProjectDetailPage | 64 | 83 | workspace | 2/18 |  |
| `projects/usage` | detail | `/projects/eshop/statistics?tab=usage&range=24h` | ProjectUsagePanel | 61 | 65 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-browse` | detail | `/projects/new` | FolderBrowseButton | 9 | 23 | workspace | 2/18 |  |
| `projects/wizard-database` | page | `/projects/new` | ProjectCreatePage | 84 | 635 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-details` | page | `/projects/new` | ProjectCreatePage | 110 | 201 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-embedding` | page | `/projects/new` | ProjectCreatePage | 84 | 635 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-errors` | page | `/projects/new` | ProjectCreatePage | 110 | 213 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-filetypes` | detail | `/projects/new` | ProjectCreatePage | 34 | 22 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-folder` | detail | `/projects/new` | SourceFolderRow | 19 | 14 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-review` | page | `/projects/new` | ProjectCreatePage | 84 | 222 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-schedule` | page | `/projects/new` | ProjectCreatePage | 84 | 635 | workspace | 2/18 | user-guide/projects.mdx |
| `projects/wizard-sources` | page | `/projects/new` | ProjectCreatePage | 84 | 238 | workspace | 2/18 | user-guide/projects.mdx |

### release-notes

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `release-notes/new-for-you` | page | `/release-notes` | ReleaseNotesPage | 75 | 220 | admin | 2/18 | user-guide/release-notes.mdx |
| `release-notes/page` | page | `/release-notes` | ReleaseNotesPage | 75 | 202 | workspace | 2/18 | user-guide/release-notes.mdx |

### reports

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `reports/page` | page | `/reports` | ReportsPage | 87 | 192 | admin | 2/18 | user-guide/reports.mdx |
| `reports/tab-api-mcp` | detail | `/reports?tab=search` | ReportsPage | 33 | 19 | admin | 18/18 |  |
| `reports/tab-indexing` | detail | `/reports?tab=search` | ReportsPage | 33 | 60 | admin | 18/18 |  |
| `reports/tab-knowledge` | detail | `/reports?tab=search` | ReportsPage | 33 | 28 | admin | 18/18 |  |
| `reports/tab-search` | detail | `/reports?tab=search` | ReportsPage | 33 | 21 | admin | 18/18 |  |
| `reports/tiles` | detail | `/reports?tab=search` | ReportsPage | 33 | 6 | admin | 18/18 | user-guide/reports.mdx |

### search

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search/attachment` | page | `/documents/…` | DocumentPage | 75 | 207 | workspace | 2/18 | user-guide/attachments.md |
| `search/attachment-link` | detail | `/documents/{…}` | DocumentPage | 21 | 21 | workspace | 2/18 | user-guide/attachments.md |
| `search/document` | page | `/documents/…` | DocumentPage | 75 | 200 | workspace | 2/18 | user-guide/search.mdx |
| `search/document-load-more` | detail | `/documents/{…}` | AttachmentCard, DocumentPage | 21 | 71 | workspace | 2/18 | user-guide/search.mdx |
| `search/empty` | page | `/search` | SearchPage | 88 | 171 | workspace | 2/18 | user-guide/search.mdx |
| `search/filters` | detail |  | SearchPage | 37 | 28 | workspace | 2/18 | user-guide/search.mdx |
| `search/page` | page | `/search` | SearchPage | 88 | 209 | workspace | 2/18 | user-guide/search.mdx |
| `search/reranked` | detail |  |  (unresolved) | 386 | 6529 | workspace | 2/18 |  |
| `search/result` | detail |  | SearchResultCard | 6 | 9 | workspace | 2/18 | user-guide/search.mdx |

### search-quality

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `search-quality/kpis` | detail | `/monitoring/search` | SearchQualityPage | 33 | 18 | admin | 18/18 | user-guide/search-quality.mdx |
| `search-quality/page` | page | `/monitoring/search` | SearchQualityPage | 109 | 249 | admin | 2/18 | user-guide/search-quality.mdx |
| `search-quality/reference` | detail | `/monitoring/search` | SearchQualityPage | 33 | 43 | admin | 18/18 | user-guide/search-quality.mdx |

### settings

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `settings/attachments` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 329 | admin | 18/18 |  |
| `settings/code-extensions` | detail | `/admin/settings#code-extensions` | CodeExtensionRegistries | 20 | 82 | admin | 18/18 |  |
| `settings/embedding-scope` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 50 | admin | 18/18 | administration/indexing-performance.mdx |
| `settings/file-types` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 8 | admin | 18/18 | administration/settings.mdx |
| `settings/graph` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 8 | admin | 18/18 | administration/settings.mdx |
| `settings/indexing` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 29 | admin | 18/18 | administration/settings.mdx |
| `settings/page` | page | `/admin/settings` | SettingsPage | 91 | 201 | admin | 2/18 | administration/settings.mdx |
| `settings/privacy` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 38 | admin | 18/18 | administration/settings.mdx |
| `settings/privacy-scope` | detail | `/admin/settings?tab=general` | PrivacyScopeNotice | 7 | 17 | admin | 18/18 | administration/settings.mdx |
| `settings/resource-limits` | detail | `/admin/settings?tab=general` | ResourceLimitsPanel | 14 | 70 | admin | 15/18 | administration/resource-limits.mdx |
| `settings/save-bar` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 11 | admin | 18/18 |  |
| `settings/search` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 22 | admin | 18/18 | administration/settings.mdx |
| `settings/search-reranking` | detail | `/admin/settings?tab=general` | SearchRerankingSection | 14 | 16 | admin | 18/18 | administration/settings.mdx |
| `settings/tab-code-extensions` | page | `/admin/settings?tab=code-extensions` | SettingsPage | 91 | 222 | admin | 2/18 |  |
| `settings/tab-general` | page | `/admin/settings?tab=general` | SettingsPage | 91 | 201 | admin | 2/18 |  |
| `settings/tab-indexing-search` | page | `/admin/settings?tab=indexing-search` | SettingsPage | 91 | 286 | admin | 0/18 |  |
| `settings/tab-privacy-retention` | page | `/admin/settings?tab=privacy-retention` | SettingsPage | 91 | 184 | admin | 2/18 |  |
| `settings/token-analytics` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 16 | admin | 18/18 | administration/settings.mdx |
| `settings/validation` | detail | `/admin/settings?tab=general` | SettingsPage | 44 | 25 | admin | 18/18 | administration/settings.mdx |
| `settings/validation-summary` | detail | `/admin/settings?tab=general` | ErrorSummary | 5 | 5 | admin | 18/18 | administration/settings.mdx |

### setup

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `setup/administrator` | detail | `/account/setup?step=administrator` | SetupWizard | 31 | 39 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/administrator-error` | detail | `/account/setup?step=administrator` | SetupWizard | 30 | 245 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/central-database` | detail | `/account/setup` | SetupWizard | 28 | 10 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-createdb` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 69 | setup | 15/18 | getting-started/first-run-setup.mdx |
| `setup/checks-no-pgvector` | detail | `/account/setup?database=postgresql` | ConnectorChecks | 16 | 66 | setup | 15/18 | troubleshooting/pgvector-not-available.mdx |
| `setup/cloud` | detail | `/account/setup/cloud` | SetupCloud | 29 | 239 | admin | 18/18 |  |
| `setup/database-sqlite` | detail | `/account/setup` | SetupWizard | 28 | 9 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/email` | page | `/account/setup/email` | SetupEmail | 35 | 45 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/models` | detail | `/account/setup?step=models` | SetupWizard | 28 | 227 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/page` | page | `/account/setup` | Setup | 34 | 65 | setup | 18/18 | getting-started/first-run-setup.mdx, getting-started/quick-start.mdx |
| `setup/postgres-docker-hint` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 227 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-form` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 36 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-invalid-name` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 1 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-refused` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 98 | setup | 15/18 | getting-started/first-run-setup.mdx |
| `setup/postgres-test-failed` | detail | `/account/setup?database=postgresql` | SetupWizard | 28 | 227 | setup | 15/18 | getting-started/first-run-setup.mdx |
| `setup/recovery-codes` | page | `/account/recovery-codes?setup=1` | RecoveryCodes | 36 | 36 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/token` | detail | `/account/setup` | SetupWizard | 28 | 15 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/token-error` | detail | `/account/setup` | SetupWizard | 28 | 227 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/usage` | detail | `/account/setup?step=usage` | SetupWizard | 28 | 227 | setup | 18/18 | getting-started/first-run-setup.mdx |
| `setup/usage-statistics-preview` | page | `/account/setup/usage-statistics` | SetupUsagePreview | 17 | 26 | setup | 18/18 | getting-started/first-run-setup.mdx |

### sign-in

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in/forgot-password` | detail |  | AuthLayout, MainLayout | 88 | 22 | admin | 2/18 | user-guide/signing-in.mdx |
| `sign-in/page` | page | `/account/login` | Login | 35 | 29 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/recover` | detail |  | AuthLayout, MainLayout | 90 | 30 | admin | 2/18 | user-guide/signing-in.mdx |
| `sign-in/recovery-codes` | page | `/account/recovery-codes` | RecoveryCodes | 36 | 33 | admin | 18/18 | user-guide/signing-in.mdx |
| `sign-in/reset-password` | detail | `/account/reset-password?{…}` | AuthLayout, MainLayout | 89 | 22 | admin | 2/18 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link` | detail | `/account/sign-in-link` | AuthLayout, MainLayout | 88 | 15 | admin | 2/18 | user-guide/signing-in.mdx |
| `sign-in/sign-in-link-confirm` | detail | `/account/sign-in-link/confirm?{…}` | AuthLayout, MainLayout | 74 | 15 | admin | 2/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor` | detail |  | AuthLayout, MainLayout | 87 | 37 | admin | 2/18 | user-guide/signing-in.mdx |
| `sign-in/two-factor-setup` | page | `/account/two-factor/setup` | TwoFactorSetup | 37 | 47 | admin | 18/18 | user-guide/signing-in.mdx |

### sign-in-methods

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sign-in-methods/page` | page | `/admin/sign-in` | SignInPolicyPage | 77 | 200 | admin | 2/18 | administration/sign-in-methods.mdx |
| `sign-in-methods/save-bar` | detail | `/admin/sign-in` | SignInPolicyPage | 24 | 7 | admin | 18/18 |  |
| `sign-in-methods/sms` | detail | `/admin/sign-in` | SignInPolicyPage | 24 | 27 | admin | 18/18 | administration/sign-in-methods.mdx |

### sso

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `sso/login` | page | `/account/login` | Login | 35 | 24 | admin | 18/18 | administration/single-sign-on.mdx |

### support

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `support/page` | page | `/support` | SupportPage | 73 | 171 | workspace | 2/18 | user-guide/support.mdx |

### system-monitor

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `system-monitor/cpu` | detail | `/monitoring/system?tab=overview` | CpuPanel | 15 | 82 | admin | 15/18 | user-guide/system-monitor.mdx |
| `system-monitor/disks` | detail | `/monitoring/system?tab=overview` | DisksPanel | 22 | 67 | admin | 15/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu` | detail | `/monitoring/system?tab=overview` | GpuPanel | 20 | 70 | admin | 15/18 | user-guide/system-monitor.mdx |
| `system-monitor/gpu-wsl2` | detail | `/monitoring/system?tab=overview` | GpuPanel | 20 | 72 | admin | 15/18 |  |
| `system-monitor/memory` | detail | `/monitoring/system?tab=overview` | MemoryPanel | 15 | 45 | admin | 15/18 | user-guide/system-monitor.mdx |
| `system-monitor/network` | detail | `/monitoring/system?tab=overview` | NetworkPanel | 21 | 23 | admin | 15/18 | user-guide/system-monitor.mdx |
| `system-monitor/page` | page | `/monitoring/system` | SystemMonitorPage | 106 | 286 | admin | 0/18 | user-guide/system-monitor.mdx |
| `system-monitor/process` | detail | `/monitoring/system?tab=overview` | ProcessPanel | 12 | 63 | admin | 15/18 | user-guide/system-monitor.mdx |
| `system-monitor/sensors` | detail | `/monitoring/system?tab=overview` | SensorsPanel | 20 | 24 | admin | 15/18 | user-guide/system-monitor.mdx |
| `system-monitor/tab-disk` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 67 | admin | 0/18 |  |
| `system-monitor/tab-gpu` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 72 | admin | 0/18 |  |
| `system-monitor/tab-memory` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 45 | admin | 0/18 |  |
| `system-monitor/tab-overview` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 92 | admin | 0/18 |  |
| `system-monitor/tab-processor` | detail | `/monitoring/system?tab=overview` | SystemMonitorPage | 58 | 125 | admin | 0/18 |  |

### token-analytics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `token-analytics/by-channel` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 33 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/collection` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 23 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/delete` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 19 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/math` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 169 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/page` | page | `/monitoring/tokens` | TokenAnalyticsPage | 109 | 241 | admin | 2/18 | user-guide/token-analytics.mdx |
| `token-analytics/stored` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 16 | admin | 18/18 | user-guide/token-analytics.mdx |
| `token-analytics/totals` | detail | `/monitoring/tokens` | TokenAnalyticsPage | 32 | 20 | admin | 18/18 | user-guide/token-analytics.mdx |

### troubleshooting

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `troubleshooting/checks-auth-failed` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 58 | troubleshooting | 15/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-ready` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 65 | troubleshooting | 15/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/checks-refused` | detail | `/admin/ai-models` | ConnectorChecks | 16 | 58 | troubleshooting | 15/18 | troubleshooting/postgresql-connection.mdx |
| `troubleshooting/gpu-off` | detail | `/admin/ai-models` | GpuAccelerationStatus | 10 | 19 | troubleshooting | 15/18 | troubleshooting/gpu-not-used.mdx |
| `troubleshooting/sign-in-locked` | detail | `/account/login?error=locked` | AuthLayout, MainLayout | 89 | 28 | troubleshooting | 2/18 | troubleshooting/sign-in-problems.mdx |

### updates

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `updates/container` | detail | `/admin/updates?tab=available` | UpdatesPage | 34 | 21 | admin | 18/18 | administration/updates.mdx |
| `updates/install` | detail | `/admin/updates?tab=available` | UpdateInstallPanel | 34 | 22 | admin | 18/18 | administration/updates.mdx |
| `updates/notification-turn-off` | detail |  | NotificationBell | 15 | 64 | admin | 2/18 | administration/updates.mdx |
| `updates/package` | detail | `/admin/updates?tab=available` | UpdatesPage | 34 | 191 | admin | 18/18 | administration/updates.mdx |
| `updates/page` | page | `/admin/updates` | UpdatesPage | 83 | 203 | admin | 0/18 | administration/updates.mdx |
| `updates/save-bar` | detail | `/admin/updates?tab=current` | UpdatesPage | 34 | 7 | admin | 15/18 |  |
| `updates/security-release` | page | `/admin/updates` | UpdatesPage | 83 | 209 | admin | 2/18 | administration/updates.mdx |
| `updates/settings` | detail | `/admin/updates?tab=current` | UpdatesPage | 34 | 30 | admin | 15/18 | administration/updates.mdx |
| `updates/tab-available` | page | `/admin/updates?tab=available` | UpdatesPage | 83 | 209 | admin | 0/18 |  |
| `updates/tab-current` | page | `/admin/updates?tab=current` | UpdatesPage | 83 | 203 | admin | 0/18 |  |
| `updates/tab-history` | page | `/admin/updates?tab=history` | UpdatesPage | 83 | 166 | admin | 0/18 |  |

### usage-statistics

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `usage-statistics/feature-usage` | detail | `/admin/usage-statistics` | UsageStatisticsPage | 25 | 96 | admin | 18/18 | administration/usage-statistics.mdx |
| `usage-statistics/last-sent` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 45 | admin | 15/18 | administration/usage-statistics.mdx |
| `usage-statistics/page` | page | `/admin/usage-statistics` | UsageStatisticsPage | 77 | 245 | admin | 0/18 | administration/usage-statistics.mdx |
| `usage-statistics/plugin-meters` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 11 | admin | 18/18 |  |
| `usage-statistics/plugin-sharing` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 23 | admin | 18/18 |  |
| `usage-statistics/settings` | detail | `/admin/usage-statistics` | UsageStatisticsExplanation | 20 | 27 | admin | 15/18 | administration/usage-statistics.mdx |
| `usage-statistics/status` | detail | `/admin/usage-statistics` | UsageStatisticsPanel | 20 | 44 | admin | 15/18 | administration/usage-statistics.mdx |

### users

| Id | Kind | Route | Primary components | In picture | Keys | Step | Valid | Docs |
|---|---|---|---|---|---|---|---|---|
| `users/accounts` | detail | `/admin/users` | Section | 34 | 55 | admin | 18/18 | administration/users-and-access.mdx |
| `users/edit-user` | detail | `/admin/users` | UsersPage | 34 | 32 | admin | 18/18 | administration/users-and-access.mdx |
| `users/new-user` | detail | `/admin/users` | UsersPage | 34 | 25 | admin | 18/18 | administration/users-and-access.mdx |
| `users/page` | page | `/admin/users` | UsersPage | 81 | 229 | admin | 2/18 | administration/users-and-access.mdx |
| `users/permissions` | detail | `/admin/users` | UsersPage | 34 | 42 | admin | 18/18 | administration/users-and-access.mdx |
| `users/sign-in-methods` | detail | `/admin/users` | Section | 34 | 59 | admin | 18/18 | administration/users-and-access.mdx |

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
| AutoRefreshControl | `overview/auto-refresh` |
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
| Home | `client-agents/account-approve`, `dark-mode/overview`, `interface/collapsed`, `interface/phone`, `interface/phone-menu`, `interface/search`, `interface/shell`, `overview/health`, `overview/page`, `overview/token-kpis`, `plugin-ui/home-card`, `plugin-ui/home-section` |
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
| SetupCloud | `setup/cloud` |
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
| TokenAnalyticsPage | `token-analytics/by-channel`, `token-analytics/collection`, `token-analytics/delete`, `token-analytics/math`, `token-analytics/page`, `token-analytics/stored`, `token-analytics/totals` |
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
| App | 512 |
| Routes | 512 |
| Icon | 509 |
| Button | 493 |
| FrameSweep | 493 |
| Callout | 479 |
| Badge | 453 |
| Dialog | 435 |
| PluginTeaser | 412 |
| Section | 399 |
| TextField | 382 |
| ErrorState | 377 |
| Checkbox | 368 |
| LogoProgress | 367 |
| BrandWordmark | 365 |
| Skeleton | 364 |
| Orbit | 360 |
| StatusChip | 360 |
| BrandedPageTitle | 356 |
| PageHeader | 322 |
| CopyButton | 314 |
| Select | 309 |
| SelectOption | 309 |
| EmptyState | 308 |
| Pagination | 307 |
| Card | 295 |
| DataTable | 292 |
| SortHeader | 292 |
| CodeBlock | 275 |
| IndexScan | 247 |
| TabBar | 236 |
| TabPanel | 236 |
| Tabs | 236 |
| RadioCards | 234 |
| ProgressBar | 233 |
| Menu | 219 |
| MenuItem | 219 |
| NumberField | 200 |
| Kbd | 193 |
| ErrorSummary | 167 |
| PageTabs | 163 |
| Drawer | 161 |
| BrandMark | 157 |
| PluginSettingField | 157 |
| SettingsSaveBar | 154 |
| SegmentedControl | 146 |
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
| Disclosure | 118 |
| FilterChip | 117 |
| StatTile | 109 |
| Breathe | 106 |
| SearchField | 97 |
| RowAction | 88 |
| RowActions | 88 |
| Truncated | 69 |
| LineChart | 63 |
| NpuPluginDialog | 61 |
| RunStatusChip | 59 |
| LiveDeviceMark | 55 |
| ThinkingShimmer | 55 |
| TypingIndicator | 55 |
| PluginContent | 54 |
| PluginContribution | 54 |
| PgvectorSetupGuide | 53 |
| ModelLoadProgressBar | 52 |
| ModelStateChip | 52 |
| ModelWarmupMeter | 52 |
| PluginSlot | 52 |
| ConnectorChecks | 50 |
| HfSearchStart | 50 |
| TimeRangePicker | 48 |
| InfoHint | 47 |
| PageListSearch | 47 |
| PluginAccelerationSection | 46 |
| Stepper | 46 |
| UsageStatisticsExplanation | 46 |
| ModelResourceLimits | 45 |
| ModelResourceLimitsDialog | 45 |
| StorageBadge | 45 |
| BarList | 42 |
| PluginStatusChip | 42 |
| BarChart | 41 |
| PluginNextActionButton | 40 |
| Tooltip | 40 |
| Assemble | 38 |
| ChatLiveUsage | 38 |
| Setup | 38 |
| SetupWizard | 38 |
| UsageStatisticsSetupOption | 38 |
| EmbeddingModelPicker | 37 |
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
| ActivityList | 21 |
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
| DevelopmentMailNotice | 20 |
| PluginAttentionStrip | 20 |
| PluginInstalledList | 20 |
| SettingsPage | 20 |
| SourcePolicyPanel | 20 |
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
| AutoRefreshControl | 18 |
| EdgeTable | 18 |
| PluginStoreCard | 18 |
| PluginUiContributionsSection | 18 |
| Home | 17 |
| ProjectDatabasePanel | 17 |
| AgentUsageTiles | 16 |
| ClientAgentPage | 16 |
| ExplorerEvidencePanel | 16 |
| ExportedSignalsSection | 16 |
| GraphCanvas | 16 |
| McpCredentialsPanel | 16 |
| PluginCompositionsSection | 16 |
| PluginStoreDetail | 16 |
| ProjectStructurePanel | 16 |
| TokenUsageSummaryView | 16 |
| DevelopersPage | 15 |
| ExplorerTable | 15 |
| GraphExplorerView | 15 |
| ObservabilityPage | 15 |
| PluginVectorSpacesSection | 15 |
| ProjectDetailPage | 15 |
| RelationshipTable | 15 |
| ReleaseTimeline | 15 |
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
| TokenAnalyticsPage | 12 |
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
| `ai-models/accelerators` | pt.dark, pt.light | outdated | changed: code |
| `ai-models/card-generating` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/card-idle` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/card-loading` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/card-pinned` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/catalog-activate` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/catalog-activate` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/catalog-entry` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/catalog-vision` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/chat-defaults` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/chat-defaults` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/device-pool` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/device-pool-save-bar` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/device-pool-save-bar` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/device-pool-selection` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/endpoints` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/endpoints` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/endpoints-private-http` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/endpoints-private-http` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/energy-schedules` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/energy-schedules` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/events` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/gpu-panel` | pt.dark, pt.light | outdated | changed: code |
| `ai-models/hf-license` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/hf-license` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/hf-search` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/hf-search` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/installed-licences` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/license-dialog` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/license-dialog` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/memory-settings` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/memory-settings` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/model-editor` | pt.dark, pt.light | outdated | changed: code |
| `ai-models/nvidia-vulkan` | pt.dark, pt.light | outdated | changed: code |
| `ai-models/offline` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/offline` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/private-http-consent` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/private-http-consent` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/project-models` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/project-models` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/remote-consent` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/remote-consent` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/search-filters` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/search-filters` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/settings-save-bar` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/status` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/tab-find` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/tab-installed` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/tab-loaded` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/tab-settings` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/totals` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/vulkan-driver` | pt.dark, pt.light | outdated | changed: code |
| `ai-models/web-consent` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/web-consent` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `ai-models/web-search` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `ai-models/web-search` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `api-access/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `api-analytics/custom-range` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `api-analytics/filters` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `api-analytics/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `audit/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `chat-analytics/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `chat/answer` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `chat/answer` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `chat/attachment-plugin` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `chat/attachment-plugin` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `chat/background` | all | outdated | changed: code, capture |
| `chat/composer` | all | outdated | changed: code, capture |
| `chat/consent` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `chat/consent` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `chat/documentation` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, fr.dark, it.light, tr.dark, tr.light | outdated | changed: capture |
| `chat/documentation` | es.light, fr.light, it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `chat/header` | all | outdated | changed: code, capture |
| `chat/memory` | all | outdated | changed: code, capture |
| `chat/model-issue` | all | outdated | changed: code, capture |
| `chat/options` | all | outdated | changed: code, capture |
| `chat/page` | all | outdated | changed: code, capture |
| `chat/picker` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `chat/picker` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `chat/picker-busy` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `chat/picker-busy` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `chat/picker-vision` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `chat/picker-vision` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `chat/queued` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `chat/queued` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `chat/scope` | all | outdated | changed: code, capture |
| `chat/sidebar` | all | outdated | changed: code, capture |
| `chat/sources` | all | outdated | changed: code, capture |
| `chat/stop` | all | outdated | changed: code, capture |
| `chat/think-hint` | all | outdated | changed: code, capture |
| `chat/unseen` | all | outdated | changed: code, capture |
| `chat/warmup` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `chat/welcome` | all | outdated | changed: code, capture |
| `chat/welcome-documentation` | all | outdated | changed: code, capture |
| `client-agents/account-approve` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text |
| `client-agents/account-page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `client-agents/admin-areas` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `client-agents/admin-devices` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `client-agents/admin-downloads` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `client-agents/admin-notice` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `client-agents/admin-policy` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `client-agents/admin-usage` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `dark-mode/overview` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style |
| `dark-mode/theme-switch` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `database-connections/checks` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `database-connections/defaults-save-bar` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `database-connections/form` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `database-connections/orphan-pending` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `database-connections/page` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `database-connections/page` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `database-connections/project-databases` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `database-connections/save-bar` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `database-connections/usage` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `database/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `developers/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `diagnostics/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/accelerators` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/accelerators` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/calibration` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/calibration` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/catalog-compatibility` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/catalog-compatibility` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/downloading` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/downloading` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/hardware` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/hardware` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/license` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/live-usage` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/model-card` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/model-card` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/nvidia-vulkan` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `embeddings/page` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/page` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/profile-editor` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/profiles` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/tab-acceleration` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/tab-acceleration` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/tab-models` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/tab-models` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `embeddings/tab-providers` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/tab-vector-spaces` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/use-model` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `embeddings/vulkan-driver` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text |
| `explorer/entity` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `explorer/entity-tab-diagram` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `explorer/entity-tab-impact` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `explorer/entity-tab-overview` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `explorer/entity-tab-relationships` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `explorer/entity-tab-trace` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `explorer/hierarchy` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `explorer/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `explorer/table` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `explorer/table-tab-columns` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `explorer/table-tab-definitions` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `explorer/table-tab-relationships` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `graph/architecture` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `graph/canvas-toolbar` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `graph/cross-project` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `graph/evidence` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `graph/files` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `graph/knowledge` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `graph/landing` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `graph/mermaid` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `graph/reset-expansions` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `graph/table` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `graph/toolbar` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `impact/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `impact/report` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `indexing/all-running` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `indexing/diagnostics` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `indexing/now` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `indexing/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `indexing/run` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `indexing/run-filters` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `interface/build-state` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `interface/collapsed` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, capture |
| `interface/indexing-menu` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `interface/language` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `interface/model-downloads-menu` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `interface/notifications` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `interface/phone` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `interface/phone-menu` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `interface/search` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, capture |
| `interface/shell` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, capture |
| `interface/sidenav` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `interface/switcher` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `interface/theme-switch` | de.light, el.light, en.light, es.light, fr.light, it.light, pt.light, tr.light | outdated | changed: code |
| `interface/topbar` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `interface/user-menu` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `license/page` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `license/page` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `logs/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `logs/security` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `mcp-analytics/filters` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `mcp-analytics/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `model-performance/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `monitoring-settings/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `my-notifications/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `my-usage/mcp` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `my-usage/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `my-usage/range` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `my-usage/tokens` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `notifications/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `notifications/tab-channels` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `notifications/tab-log` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `notifications/tab-templates` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `notifications/tab-types` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `oauth-clients/consent` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `oauth-clients/consent-dynamic` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `oauth-clients/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `observability/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `observability/tab-export` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `observability/tab-exported` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `observability/tab-grafana` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `observability/tab-status` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `operations/health` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `operations/kpis` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `operations/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `overview/auto-refresh` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | missing | not generated yet |
| `overview/health` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, capture |
| `overview/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, capture |
| `overview/token-kpis` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, style, text, capture |
| `plugin-ui/admin-list` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/download` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/error-card` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `plugin-ui/error-card` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/home-card` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code, style |
| `plugin-ui/home-card` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/home-section` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code, style |
| `plugin-ui/home-section` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/notification-type` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/notification-type-admin` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/page` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `plugin-ui/page` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/settings` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/theme-switch` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `plugin-ui/theme-switch` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugin-ui/top-bar` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `plugin-ui/top-bar` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugins/acceleration` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugins/catalog-locked` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugins/cloud-artifacts` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/cloud-free-licence-declaration` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/cloud-free-licence-declaration-dialog` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/cloud-pending` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/cloud-store-needs-link` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/data` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugins/data-details` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugins/data-quota-dialog` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugins/features` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `plugins/features-phone` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `plugins/features-search` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `plugins/features-search-phone` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `plugins/free-licence-declaration-notification` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `plugins/host-version` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugins/incompatible-dialog` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `plugins/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `plugins/store-detail-needs-link` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `plugins/store-untested` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `projects/change-database` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/change-database` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `projects/database` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/database` | it.dark, pt.dark, pt.light | outdated | changed: code, capture |
| `projects/detail` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/file-limits` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/folder` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/links` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/list` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/quality` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/range-custom` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/savebar` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/savebar-dirty` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/statistics` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/statistics-tab-indexing` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/statistics-tab-overview` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/statistics-tab-quality` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/statistics-tab-usage` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/structure` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/tab-indexing` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/tab-overview` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/tab-search` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/tab-settings` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/tab-sources` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/usage` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/wizard-browse` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/wizard-database` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/wizard-details` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/wizard-embedding` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/wizard-errors` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/wizard-filetypes` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/wizard-folder` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `projects/wizard-review` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/wizard-schedule` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `projects/wizard-sources` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `release-notes/new-for-you` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `release-notes/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `reports/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `search-quality/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `search/attachment` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `search/attachment-link` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `search/document` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `search/document-load-more` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `search/empty` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `search/filters` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `search/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `search/reranked` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, text, capture |
| `search/result` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: capture |
| `settings/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `settings/resource-limits` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `settings/tab-code-extensions` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `settings/tab-general` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `settings/tab-indexing-search` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `settings/tab-indexing-search` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `settings/tab-privacy-retention` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `setup/checks-no-createdb` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `setup/checks-no-pgvector` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `setup/postgres-refused` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `setup/postgres-test-failed` | it.dark, pt.dark, pt.light | outdated | changed: code, text |
| `sign-in-methods/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `sign-in/forgot-password` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `sign-in/recover` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `sign-in/reset-password` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `sign-in/sign-in-link` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `sign-in/sign-in-link-confirm` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `sign-in/two-factor` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `support/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code, capture |
| `system-monitor/cpu` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/disks` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/gpu` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/gpu-wsl2` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/memory` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/network` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/page` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `system-monitor/page` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/process` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/sensors` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/tab-disk` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `system-monitor/tab-disk` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/tab-gpu` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `system-monitor/tab-gpu` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/tab-memory` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `system-monitor/tab-memory` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/tab-overview` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `system-monitor/tab-overview` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `system-monitor/tab-processor` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `system-monitor/tab-processor` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `token-analytics/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `troubleshooting/checks-auth-failed` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `troubleshooting/checks-ready` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `troubleshooting/checks-refused` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator wrote no image (refused capture, see its log) |
| `troubleshooting/gpu-off` | it.dark, pt.dark, pt.light | outdated | changed: code |
| `troubleshooting/sign-in-locked` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `updates/notification-turn-off` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `updates/page` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `updates/page` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `updates/save-bar` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `updates/security-release` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
| `updates/settings` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `updates/tab-available` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `updates/tab-available` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `updates/tab-current` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `updates/tab-current` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `updates/tab-history` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `updates/tab-history` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `usage-statistics/last-sent` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `usage-statistics/page` | ar.dark, ar.light, de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.light, tr.dark, tr.light | outdated | changed: code |
| `usage-statistics/page` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `usage-statistics/settings` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `usage-statistics/status` | it.dark, pt.dark, pt.light | failed | last generation failed: the generator exited with -532462766 before it took this capture |
| `users/page` | de.dark, de.light, el.dark, el.light, en.dark, en.light, es.dark, es.light, fr.dark, fr.light, it.dark, it.light, pt.dark, pt.light, tr.dark, tr.light | outdated | changed: code |
