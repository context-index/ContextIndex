# Anonymous usage statistics

ContextIndex can send **anonymous usage statistics**: counts of how it is used and classes of the installation, so the maintainers can
see which features and platforms matter. Administrators see **exactly** what is sent before it is sent (*Administration → Usage
statistics*, *Next report (preview)*: the real JSON of the next report) and can turn it off at any time. This page lists everything a
report can contain.

- **Where:** *Administration → Usage statistics* (`/admin/usage-statistics`); chosen in the first-run setup (*Share anonymous usage
  statistics* and *Include feature usage*, both pre-selected). An installation that never made a choice counts as on.
- **Receiver:** release builds send to the built-in receiver (`UsageStatisticsDefaults.Endpoint`; `ContextIndex:UsageStatistics:Endpoint` overrides it; an empty
  value turns sending off; builds from source never use the built-in receiver).
- **When:** once a day (the first send 5 to 30 minutes after the start), retried with back-off; nothing is sent while the server is offline,
  everything waits locally until the next successful report.
- **API:** `GET /api/v1/admin/usage-statistics`, `GET …/preview`, `PUT …/enabled`, `PUT …/feature-usage`, `POST …/send`, `DELETE …/data`
  (administrators, interactive session, CSRF header; every change is audited).

## Two switches

| Switch | Default | Effect |
|---|---|---|
| *Collect and send anonymous usage statistics* | on | Off stops collecting and sending at once and deletes the feature usage counts. Stored hourly counts stay until *Delete local statistics*. |
| *Include feature usage* | on (while statistics are on) | Off keeps the basic statistics (schema 1) and deletes the feature usage counts at once (stored and in memory); nothing is counted until it is turned on again. |

## What is never sent

No personal data, no file contents, no project or file names, no paths, no search queries or prompts, no answers, no user names or e-mail
addresses, no model file names of custom models. **No click tracking:** no click positions, no session recordings, no times of single
actions, no page addresses with ids (pages are counted as their route templates such as `/projects/{id}`). The receiver derives the country
and continent from the connection and does not store the IP address.

## The report

One JSON document per report, signed with the installation's secret (`X-ContextIndex-Signature: v1=…`, HMAC-SHA-256). The JSON schema is
`src/ContextIndex.Infrastructure/UsageStatistics/usage-report.schema.json`.

| Part | Content |
|---|---|
| `schema` | `1` without feature usage, `2` with the `features` section. |
| `batchId`, `createdAt` | A random report id (a report sent again after a lost answer keeps it) and when the report was built (UTC). |
| `installationId` | A random id issued by the receiver at the first send (`null` before). |
| `installation` | Version, channel, operating system, architecture, container, deployment mode (`local`/`central`), management database (`sqlite`/`postgresql`), CPU core class, memory class, GPUs as vendor/kind/memory class (never the model name), users per UI language. |
| `state` | Number of projects, projects per knowledge database, files/chunks/entities/relations as classes (`0`, `1-9`, … `10m+`), projects per embedding model (catalog ids, `huggingface`, `custom`, `none`), installed chat and embedding models (catalog ids, `custom`; `huggingface` once when embedding models from Hugging Face are installed), installed local chat models per placement setting (`chatModelPlacements`: `automatic`, `pinned-gpu`, `pinned-cpu`, `plugin`, counts only), the local (ONNX) embedding profiles in use per hardware choice (`embeddingDeviceChoices`: `default-auto`, `default-cpu`, `default-gpu`, `own-auto`, `own-cpu`, `own-gpu`), per device class they run on (`embeddingDevices`: `cpu` or `gpu-<vendor>-<kind>` with vendor `nvidia`, `amd`, `intel`, `other` and kind `discrete`, `integrated`, `other`) and, for those that wanted a GPU but do not run on it, per reason (`embeddingFallbacks`: `unsupported-os`, `no-directml`, `no-device`, `device-missing`, `load-failed`, `device-lost`, `gpu-memory`); counts only, every class listed, no profile, model or GPU name or id; number of approved plugins, whether request analytics are on. |
| `buckets` | Hourly counters of closed hours (searches by channel and mode, API requests by route group and status class, MCP tool calls, index runs, embedded chunks and tokens per embedding model, measured embedding throughput classes, chat answers and tokens per catalog model, model loads; see [Hourly counters](#hourly-counters)), hash-chained (`sequence`, `hour`, `previousHash`, `hash`). |
| `chain` | The client's own check of the stored chain. |
| `features` | Schema 2 only: the feature usage of a period, see below. |

### Hourly counters (`buckets[].counters`)

A counter key is `metric{dimension=value,…}` (dimensions sorted by name); names and values are lowercase ASCII from built-in lists
(`src/ContextIndex.Infrastructure/UsageStatistics/UsageMetrics.cs`), zero counts are omitted. Model dimensions are catalog ids; anything
else is only its kind, never a model name: chat models `local-custom`, `ollama`, `openai-compatible`, `other`; embedding models
`huggingface` (a model installed from Hugging Face: never its repository, which can be private), `custom` (also Ollama, OpenAI-compatible
and plugin providers) or `none`. Index runs count in the hour they finished.

| Metric | Dimensions | Counts |
|---|---|---|
| `api.requests` | `group`, `status` | HTTP API requests by route group and status class |
| `mcp.tool_calls`, `mcp.tool_errors` | `tool`, `transport` | MCP tool calls and failed ones |
| `mcp.http_requests` | `status` | HTTP requests to the MCP endpoint |
| `search.requests`, `search.failures` | `channel`, `mode` | Searches and failed searches |
| `search.latency` | `le`, `mode` | Search latency histogram (ms: 50, 100, 250, 500, 1000, 2500, inf) |
| `index.runs` | `trigger` | Finished index runs |
| `index.runs_failed`, `index.duration_ms`, `index.files_processed`, `index.chunks_written` | none | Failed runs, summed run time, files added/changed/renamed/deleted, chunks written |
| `embedding.chunks_embedded` | `model` | Chunks embedded by the runs |
| `embedding.tokens_embedded` | `model` | Tokens sent to the embedding model for those chunks (below) |
| `embedding.throughput` | `device`, `le`, `model`, `precision` | Measured indexing throughput of local embedding models (below) |
| `chat.answers` | `model`, `status` | Chat answers |
| `chat.conversations`, `chat.tokens_generated`, `chat.prompt_tokens` | `model` | New conversations, generated and prompt tokens |
| `chat.tokens_per_second` | `le`, `model` | Generation speed histogram (5, 10, 20, 40, 80, inf) |
| `chat.tools` | `kind` | Tool calls, web searches and answers that searched projects |
| `ai.model_loads` | `device`, `model` | Local chat model loads by device class |
| `ai.model_load_placements` | `choice`, `outcome`, `size` | Local chat model loads by placement (below) |
| `ai.model_load_no_single_gpu_fit` | `fit`, `gpus`, `outcome`, `size` | Loads whose model did not fit the chosen GPU, so layers went to the CPU |
| `ai.model_load_fits_combined_gpus` | `gpus`, `memory`, `outcome`, `size` | Those of them that no single GPU but the GPUs together would have held |
| `ai.model_load_failures`, `ai.model_downloads` | `model` | Failed loads and installed chat models |
| `embedding.model_downloads` | `source` | Installed embedding models by source: `catalog` (the built-in catalog) or `huggingface` (searched and installed from Hugging Face; from the audited installations, no model or repository name) |
| `embedding.indexing_seconds` | `device` | Seconds local embedding models spent embedding for indexing, per device class (`cpu`, `gpu-<vendor>-<kind>` as `embeddingDevices`): the share of indexing time on a GPU vs the CPU (below) |
| `index.concurrency_minutes` | `runs` | Minutes with index runs, by the most runs side by side in the minute: `1`, `2`, `3`, `4+` (below) |
| `index.db_write_minutes` | `le` | Minutes with writes into the knowledge databases, by the rows per second while writing: `10`, `100`, `1000`, `10000`, `inf` (below) |

**Indexing load** (`embedding.indexing_seconds`, `index.concurrency_minutes`, `index.db_write_minutes`; the live model cards,
[MODEL-LIVE-USAGE.md](MODEL-LIVE-USAGE.md)): how indexing loads an installation, as classes. The seconds per device class come from the
same hourly sums as the throughput (kept only while the statistics are on; every hour counts, also one with few chunks). The minutes come
from the system monitor's minute buckets that are stored anyway (`indexing.active_runs`: the most runs of the minute over all instances;
`indexing.db_write_rows_per_second`: recorded only while something is written, summed over instances) - absent while the system monitor
does not collect, like the API counters. No project, model, GPU, machine or instance name. Receivers accept the new counters without an
update.

**Embedding throughput** (`embedding.throughput`): the local (ONNX) provider measures its indexing calls for the expected indexing speed
([EMBEDDINGS.md](EMBEDDINGS.md#expected-indexing-speed)); while the statistics are on, it also keeps per hour, model, device class and
precision the chunks and the time, already as classes. Each hour with at least 64 chunks of one combination counts once in its class:
`le` chunks per second (2, 5, 10, 20, 50, 100, 200, 500, inf), `device` `cpu` or `gpu-<vendor>-<kind>` (as `embeddingDevices`),
`model` a catalog id, `huggingface` or `custom`, `precision` `int8`, `q4`, `fp16` or `fp32`. No model, repository, GPU or machine name
or id. They show which hardware embeds how fast in practice, so the defaults (*Automatic*) and the estimates can follow real
installations. While the statistics are off, nothing is kept for them (the local measurement for the expected speed still is).

**Embedding tokens** are the tokens of the inputs the model actually received (prefixes such as `passage: ` included), counted where they
are known anyway, so counting costs nothing:

| Provider | Source of the count |
|---|---|
| Local ONNX models (`onnx`) | Exact: the length of the token ids after truncation to the profile's *maximum input tokens*, special tokens included (padding of GPU batches is not counted). The ids are the ones computed for the inference; nothing is tokenized twice. |
| Ollama | `prompt_eval_count` of the `/api/embed` answer. |
| OpenAI-compatible servers | `usage.prompt_tokens` of the `/v1/embeddings` answer, else `usage.total_tokens`. |
| Servers without a (positive) usage field, plugin providers | Estimated like the chunks' stored token estimate: about four characters per token of every input as sent. The server may truncate further, so the estimate can be higher than what it processed. |

Each run stores its count (`ci_index_runs.TokensEmbedded`); runs recorded before the update count 0 and add no counter. Receivers accept
the new counter without an update: they check the key grammar and value ranges, not a list of metric names.

**Model placement.** Every successful load of a local chat model stores its placement as classes with the load event
(`ci_chat_model_events`: `LoadOutcome`, `LoadChoice`, `LoadNeededBytes`, `LoadGpuFit`, `LoadUsableGpus`, migration
`ModelLoadPlacementClasses`); the hourly buckets count only the classes, without the model (the other `ai.*` counters keep their model
dimension), without device names or ids:

| Dimension | Values |
|---|---|
| `choice` | What the administrator chose for the model: `automatic`, `pinned-gpu`, `pinned-cpu` (CPU only), `plugin` (a placement plugin's strategy). |
| `outcome` | Where the load ended up: `gpu-full` (all layers on one GPU), `gpu-partial` (some layers on one GPU, the rest on the CPU because the model did not fit its free memory), `gpu-partial-limited` (the administrator limited the GPU layers), `cpu-no-fit` (on the CPU because not enough layers fit a GPU), `cpu` (on the CPU for another reason: pinned, GPU acceleration off, no usable GPU, a failed GPU), `gpu-split` (layers split across GPUs by a plugin), `multi-instance` (replicas of a plugin). |
| `size` | The memory the whole model needs as the placement estimates it (all layers with the key/value caches of its parallel chats, without compute buffers), on the scale of the GPU memory classes and extended above 48 GB: `0-1gb`, `2-3gb`, `4-7gb`, `8-15gb`, `16-23gb`, `24-47gb`, `48-95gb`, `96gb+`, `unknown`. |
| `gpus` | GPUs the placement could use at the load (probed, supported, not blocked): `0`, `1`, `2`, `3`, `4+`. |
| `fit` | Where a model that did not fit the chosen GPU would have fitted, on a machine with two or more usable GPUs: `single` (another GPU alone had room, e.g. the model was pinned to a smaller one), `free` (only the free memory of all usable GPUs together), `total` (only their total memory: other models or programs use the rest), `none` (not even all GPUs together); `unknown` with fewer than two usable GPUs or an unknown size. |
| `memory` | `free` or `total` as in `fit`: only these loads count in `ai.model_load_fits_combined_gpus` (the demand for a split across GPUs). |

Room on a GPU is computed like the automatic placement does: its free (or total) memory minus the reserve (10 %, at least 512 MB) and the
compute buffers. The free memory is the one the placement was planned with (the GPU probe minus what loaded models reserve). Loads recorded
before the update have no classes and count only in `ai.model_loads`.

### Feature usage (`features`, schema 2)

Aggregated counts of a period, from cheap in-memory counters (a dictionary update per use, no database write per use). Every process (web
host, stdio MCP server, CLI command) stores its counts in the management database every five minutes and when it stops (table
`ci_feature_usage`, one row per key, atomic additions). The first new report of a send takes them; a report that is sent again after a lost
answer carries exactly the same section; once the receiver acknowledged it, the counts are gone and a new period starts. Memory is bounded
(only allow-listed keys, at most 1,024 keys, each count capped at 1,000,000,000).

| Field | Content |
|---|---|
| `from`, `to` | Start and end of the counting period (UTC, seconds). |
| `counts` | `category:name` → number of uses in the period (keys in ordinal order, zero counts omitted). |
| `settings.sso` | Sign-in through an external identity provider (OIDC) is on (`true`/`false`). |
| `settings.notificationChannels` | Kinds of configured notification channels: `email`, `telegram`, `webhook-generic`, `webhook-teams`, `webhook-slack`, `webhook-discord`. |
| `settings.projects`, `settings.users`, `settings.plugins` | Numbers of projects, user accounts and approved plugins as ranges: `0`, `1`, `2-5`, `6-20`, `21-100`, `101-500`, `501+` (exact small numbers could single out an installation). |

Deployment mode, database provider and UI languages are already in `installation`, search by mode, index runs by trigger and chat answers
per model also in the hourly buckets; the feature section counts them independently of the request analytics.

#### Every key that can be sent

The allow-list is `src/ContextIndex.Core/Usage/feature-usage-keys.json` (the receiver keeps a verbatim copy and drops counts of keys it does
not know). Nothing else is ever counted. Tests check that every page route, MCP tool, API route group and CLI command of the build is on it.

| Category | Counted when | Names |
|---|---|---|
| `page:` | A page is opened (interactive navigation or a server-rendered page; the prerendering of an interactive page is not counted twice; a query string or fragment change is not a new page). | `/`, `/account/api-keys`, `/account/consent`, `/account/denied`, `/account/login`, `/account/notifications`, `/account/profile`, `/account/setup`, `/account/setup/usage-statistics`, `/account/usage`, `/admin/ai-models`, `/admin/ai-models/events`, `/admin/audit`, `/admin/database`, `/admin/database-connections`, `/admin/diagnostics`, `/admin/logs`, `/admin/models`, `/admin/monitoring`, `/admin/notifications`, `/admin/oauth-clients`, `/admin/observability`, `/admin/plugins`, `/admin/settings`, `/admin/updates`, `/admin/usage-statistics`, `/admin/users`, `/chat`, `/chat/{conversationid}`, `/developers`, `/documents/{id}`, `/error`, `/error/{statuscode}`, `/explore`, `/explore/entity`, `/explore/hierarchy`, `/explore/table`, `/graph`, `/graph/{view}`, `/impact`, `/indexing`, `/indexing/runs/{runid}`, `/monitoring/api`, `/monitoring/chat`, `/monitoring/mcp`, `/monitoring/models`, `/monitoring/search`, `/monitoring/system`, `/operations`, `/projects`, `/projects/new`, `/projects/{id}`, `/projects/{id}/statistics`, `/release-notes`, `/reports`, `/search`, `/support`, `/ui-kit` |
| `feature:` | A feature is used from the web UI, the HTTP API or the CLI (MCP clients are counted per tool instead). | `search.hybrid`, `search.keyword`, `search.semantic`, `search.none` (search by the mode actually used), `quick-search` (Ctrl+K), `document.open`, `knowledge-explorer.entity`, `knowledge-explorer.dependencies`, `knowledge-explorer.table`, `impact-analysis`, `graph-explorer.files`, `graph-explorer.architecture`, `graph-explorer.knowledge`, `graph-explorer.cross-project`, `huggingface.embedding-search` (a search for embedding models on Hugging Face; never the query), `chat.local` (an answer of a model run by ContextIndex), `chat.remote` (Ollama or an OpenAI-compatible endpoint; never the model name), `report.html`, `report.pdf` (PDF export), `index.manual`, `index.schedule`, `index.watch`, `index.startup`, `index.api`, `index.cli`, `index.configuration-change`, `index.storage-migration` (finished index runs by trigger) |
| `mcp:` | A built-in MCP tool is called (stdio and HTTP). | `analyze_impact`, `find_entities`, `get_architecture_map`, `get_cross_project_map`, `get_document`, `get_document_hierarchy`, `get_entity_relationships`, `get_file_dependencies`, `get_impact_diagram`, `get_indexing_status`, `get_project_information`, `get_project_structure`, `get_table_details`, `search_knowledge`, `trace_dependencies` |
| `api:` | A successful (2xx/3xx) HTTP API call, by the route group of the matched endpoint's template (never the URL). | `account`, `admin`, `chat`, `document`, `documents`, `entities`, `graph`, `health`, `hierarchy`, `indexing`, `manage`, `monitoring`, `projects`, `reports`, `search`, `tables` |
| `cli:` | A CLI command that opens the database runs (the name only, never its arguments; `version` and `service` are not counted). | `backup`, `index`, `info`, `mcp`, `migrate`, `models`, `plugins`, `projects`, `reset-password`, `reset-sign-in-methods`, `search`, `setup-admin`, `unlock` |
| `error:` | The web UI shows an error, by kind (never the message). | `validation`, `not-found`, `access-denied`, `ambiguous`, `rejected` (another refusal by ContextIndex), `unexpected` |
| `theme:` | An interactive session starts, by its theme. | `dark`, `light` |
| `language:` | An interactive session starts, by its UI language. | `ar`, `de`, `el`, `en`, `es`, `fr`, `it`, `pt`, `tr` |

#### Example

```json
{
  "schema": 2,
  "batchId": "6f1c2a4e-8b0d-4c4e-9a51-2f7d3c1b9e10",
  "installationId": "0b7e6a52-3c1d-4f0e-8a2b-9d4c5e6f7a81",
  "createdAt": "2026-11-23T14:05:12Z",
  "installation": { "productVersion": "0.9.0", "channel": "stable", "os": "windows", "architecture": "x64", "container": false,
    "deploymentMode": "local", "managementDatabase": "sqlite", "cpuCores": "8-15", "memory": "32-63gb",
    "gpus": [{ "vendor": "nvidia", "kind": "discrete", "memory": "8-15gb" }], "uiLanguages": { "de": 1 } },
  "state": { "projects": 3, "projectsByDatabase": { "postgresql": 0, "shared": 0, "sqlite": 3 }, "files": "1k-9k", "chunks": "10k-99k",
    "entities": "10k-99k", "relations": "10k-99k", "embeddingModels": { "multilingual-e5-small": 3 }, "installedChatModels": ["qwen3-4b-q4km"],
    "installedEmbeddingModels": ["multilingual-e5-small"],
    "chatModelPlacements": { "automatic": 1, "pinned-cpu": 0, "pinned-gpu": 0, "plugin": 0 },
    "embeddingDeviceChoices": { "default-auto": 1, "default-cpu": 0, "default-gpu": 0, "own-auto": 0, "own-cpu": 0, "own-gpu": 1 },
    "embeddingDevices": { "cpu": 1, "gpu-amd-discrete": 0, "gpu-amd-integrated": 0, "gpu-amd-other": 0, "gpu-intel-discrete": 0, "gpu-intel-integrated": 0,
      "gpu-intel-other": 0, "gpu-nvidia-discrete": 1, "gpu-nvidia-integrated": 0, "gpu-nvidia-other": 0, "gpu-other-discrete": 0, "gpu-other-integrated": 0,
      "gpu-other-other": 0 },
    "embeddingFallbacks": { "device-lost": 0, "device-missing": 0, "gpu-memory": 0, "load-failed": 0, "no-device": 0, "no-directml": 0, "unsupported-os": 0 },
    "approvedPlugins": 0, "requestAnalytics": true },
  "buckets": [{ "sequence": 41, "hour": "2026-11-23T08:00:00Z", "previousHash": "…", "hash": "…",
    "counters": { "ai.model_load_fits_combined_gpus{gpus=2,memory=free,outcome=gpu-partial,size=16-23gb}": 1,
      "ai.model_load_no_single_gpu_fit{fit=free,gpus=2,outcome=gpu-partial,size=16-23gb}": 1,
      "ai.model_load_placements{choice=automatic,outcome=gpu-partial,size=16-23gb}": 1, "ai.model_loads{device=vulkan-nvidia,model=local-custom}": 1,
      "embedding.chunks_embedded{model=multilingual-e5-small}": 120,
      "embedding.throughput{device=cpu,le=100,model=multilingual-e5-small,precision=int8}": 1,
      "embedding.tokens_embedded{model=multilingual-e5-small}": 31744, "search.requests{channel=ui,mode=hybrid}": 4 } }],
  "chain": { "verified": true },
  "features": {
    "from": "2026-11-22T14:03:40Z",
    "to": "2026-11-23T14:05:12Z",
    "counts": {
      "api:search": 12,
      "cli:index": 1,
      "error:validation": 1,
      "feature:chat.local": 5,
      "feature:impact-analysis": 2,
      "feature:index.watch": 9,
      "feature:report.pdf": 1,
      "feature:search.hybrid": 17,
      "language:de": 3,
      "mcp:search_knowledge": 40,
      "page:/": 3,
      "page:/projects/{id}": 7,
      "page:/search": 6,
      "theme:dark": 3
    },
    "settings": { "sso": false, "notificationChannels": ["email", "webhook-teams"], "projects": "2-5", "users": "1", "plugins": "0" }
  }
}
```

## Protocol and compatibility

- **Schema 2 = schema 1 + `features`.** Everything else (fields, the hourly hash chain, the signature, the registration request with
  `"schema": 1`) is unchanged.
- **Older receivers:** a receiver that knows only schema 1 refuses schema 2 (`400 invalid-schema`). ContextIndex then sends the same report
  (same batch id, same hourly buckets) again as schema 1, drops the feature counts of that period and sends schema 1 for 7 days before it
  tries schema 2 again. The administration page says so (*The receiver does not accept feature usage yet …*).
- **Older apps** keep sending schema 1; the receiver accepts both.
- **New counters and optional fields within a schema:** receivers check the counter key grammar and value ranges, not a list of metric
  names, so new counters (such as the model placement or embedding throughput counters) are stored without a receiver update. A new optional field of a section
  (such as `state.chatModelPlacements` or the `state.embedding*` hardware counts) is accepted by every receiver; one that does not know it yet ignores it and stores the rest.

## Audit

Every change is in the audit log (target `usage-statistics`, details start with the channel `ui`, `api`, `setup` or `system`):
`usage-statistics.enabled` / `.disabled` and `.feature-usage-enabled` / `.feature-usage-disabled` (old → new value, discarded feature
counts), `.sent` / `.send-failed` (every send that reached the receiver, by the administrator for *Send now*, else by `system`; per report the
batch id, buckets, schema and the feature counts that were reset), `.registered` / `.registration-failed`, `.deleted` (*Delete local
statistics*, with the discarded feature counts) and `.pruned` (sent hours removed after the retention).

## Integrity, honestly

Stored hours are hash-chained with a local MAC and every report is signed, so changes to the stored statistics are detected. A client whose
source code is public cannot be made fully tamper-proof; the receiver's checks (signature per installation, idempotent batch ids, chain
continuity, plausibility and size limits, the strict feature allow-list) are the real protection.
