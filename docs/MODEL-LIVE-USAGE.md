# Live usage on the model cards

The model cards show what a model does **right now**:

- *Administration → Embedding models*: every catalog card of a model that a profile uses, and the section **Live usage** on the
  *Hardware* tab (one card per embedding profile and **All running indexing**).
- *Administration → AI models*: every card of the **Loaded models** panel.
- *Indexing*: **All running indexing** above the running jobs (the same figures as on the model cards).

## What a card shows

| Row | Embedding model | Chat model |
|---|---|---|
| Activity | **Indexing** (animated orbit, motion A4) while a project that uses the profile is indexed; **Embedding** while vectors are computed outside a run (re-embedding); **Answering search queries** (breathing mark, A3) for 10 s after a search query was embedded; **Idle** (the still mark); **Profile switched off**. | **Answering chats** (A3) while an answer streams; **Loaded, idle**; **Idle** (not loaded). |
| Runs on | The GPU with its vendor's name (NVIDIA, AMD, Intel, Apple, Qualcomm) and its short name, the CPU with its threads, or *Its own server (provider)* for Ollama, OpenAI-compatible and plugin providers. *when next loaded* marks a placement that is planned but not loaded yet. | The GPU of the placement (each GPU of a placement plugin's split), the CPU, or the model's own server. |
| GPU load | Busy % (busiest engine, as Task Manager) and dedicated memory used of total, **of that GPU** - only when the model runs on a GPU. | The same, per GPU of the placement. |
| CPU (process) | The ContextIndex process (all models, indexing and requests together, like Task Manager's process row): a model has no CPU figure of its own, because every model runs inside the process. | Same. |
| Memory | `model ≈ X (estimate)`: the model's memory from its files (CPU: twice the files, the session's weights and buffers; GPU: the placement's GPU memory need) **and** `process Y (working set)`: the measured working set of the whole process. The two are never mixed: the first is an estimate, the second a measurement. | The runtime's estimate (RAM + VRAM with the parallel chats) and the process's working set. |
| Database writes | Rows per second written into the databases of the projects that index with this model, and the estimated payload per second (text and vectors; without database overhead, indexes and write-ahead log), averaged over the last 5 complete seconds; *None right now* otherwise. | - |
| Projects indexing with it | How many and which projects (links). | - |
| Progress | Their combined percent and time left (below). | - |

Every row is always rendered (with *None right now*, *No indexing right now* or why a value is missing), so nothing jumps when a run
starts or ends; numbers use tabular figures. At 390 px the rows stack in one column and the device row wraps as a whole (no horizontal
scroll, tested). Motion follows the motion library: reduced motion shows the still forms.

### Values that are not available

A missing value is said in words, never shown as 0:

| Text | When |
|---|---|
| *Not available on this system* (GPU load; tooltip: *This operating system or driver reports no GPU load here*) | macOS, a container without GPU access, a GPU without counters. |
| *Not available on this system* (tooltip: *… none of them can be told to be this one*) | The system monitor reports GPUs, but none can be identified as the model's GPU (see matching below). |
| *System monitoring is off* | `ContextIndex:Monitoring:Enabled = false`, collection switched off, or no sample in the last minute. |
| *Its hardware is not visible from here.* | The model runs on another server. |

## Combined progress and time left

All running indexing (or the runs of one model) is taken together in the units of the indexing page: every run's percent is files and
embeddings done of all files and embeddings known so far, the combined percent sums them over the runs. The time left is each run's pace so
far (work done ÷ time since it started) applied to its work left; the slowest run decides, because runs proceed side by side. It is
*not known yet* while a run has no pace (still scanning, started less than 3 s ago) and *less than a minute left* below one minute. Totals
grow while a run discovers files, so the estimate is rough at the start and settles as the run proceeds.

## Data sources per platform

Nothing new is probed: the cards read the **system monitor's latest sample** (taken every second by `ResourceMonitor`, the same sample
the System monitor page shows) and in-memory counters.

| Figure | Windows | Linux | macOS | Container |
|---|---|---|---|---|
| GPU busy % and memory | Performance counters `GPU Engine` / `GPU Adapter Memory` (any vendor, WDDM), NVML adds NVIDIA details | NVML (NVIDIA), sysfs DRM `gpu_busy_percent` / `mem_info_vram_*` (AMD, some Intel) | not reported | as Linux when the device and driver are passed in, else not reported |
| GPU identity for matching | adapter LUID (counters, DXGI, Vulkan) | NVML UUID = Vulkan `deviceUUID`; DRM PCI address = Vulkan `VK_EXT_pci_bus_info` | - | as Linux |
| Process CPU % and working set | the process's CPU time (`Environment.CpuUsage`) over the host's processor time, as Task Manager | the process's CPU time over elapsed time × logical processors; `Environment.WorkingSet` | as Linux | as Linux (inside the container's processor count) |
| Database writes | write meter in the knowledge store router (all platforms, SQLite and PostgreSQL) |||
| Activity, projects, progress | indexing progress tracker, embedding calls in flight, chat runtime counters (all platforms) |||

**Finding a model's GPU among the monitor's GPUs** (`LiveGpuMatcher`): by the Windows adapter LUID, else the NVIDIA UUID, else the PCI
address, else a name that exactly one GPU has. Never by position: two identical cards in another order would otherwise show each other's
load. The embedding provider's GPU is the DirectML adapter (DXGI LUID, matched to the chat runtime's Vulkan device for UUID and PCI
address); a chat model's GPU is its placement's Vulkan device. The model is never loaded on two GPUs by the core (placement plugins can
split a chat model; each GPU of the split is listed).

## Cost: one clock per browser tab

- **One shared snapshot per moment for everyone** (`ModelLiveUsageService`): built from memory only; the profiles, the hardware choices
  and the projects' profiles are read from the database at most every 10 s (and when a project starts indexing that is not known yet).
  Circuits asking within 750 ms get the same snapshot.
- **One clock per circuit** (`LiveUsageTicker`, scoped): every card on the page subscribes to it and re-renders only itself. It ticks
  once per second only while a card is shown, the tab is visible (Page Visibility API) and something is in use; when everything is idle it
  shows the idle state once and stops. Indexing progress, an embedding call starting, a chat runtime change and the tab becoming visible
  wake it - events, not polling. The *AI models* page keeps its own runtime refresh for the model states; the live part only adds the
  machine's figures from the same clock.
- **Counters on the hot paths**: an embedding call takes a lock and updates two counters and a timestamp; a stored document or vector
  batch adds its rows and bytes to a per-second bucket (one short lock). No timer, no allocation per call.

## GPU vendor marks: no logos

The cards show a **neutral chip icon drawn by us** (`Icons.Chip`, the same stroke icon as the rest of the UI) and the vendor's name as
plain text (NVIDIA, AMD, Intel, Apple, Qualcomm) - nominative use of the name to say whose hardware it is. Vendor logos are not used: the
brand guidelines of NVIDIA, AMD, Intel and Apple reserve their logos for partners and licensed uses, and an application that merely runs on
the hardware is not one of them. No logo files are downloaded or shipped. Unknown vendors show the chip and the GPU's name only.

## Anonymous usage statistics

Three hourly counters (classes only, no model, GPU, machine or project name; nothing while the statistics are off; part of the preview
under *Administration → Usage statistics*; no receiver change, see [USAGE-STATISTICS.md](USAGE-STATISTICS.md#hourly-counters)):

| Counter | Source |
|---|---|
| `embedding.indexing_seconds{device}` | Seconds local embedding models spent embedding for indexing, per device class (`cpu`, `gpu-<vendor>-<kind>`): the share of indexing time on a GPU vs the CPU. From the hourly sums the embedding speed recorder keeps while the statistics are on. |
| `index.concurrency_minutes{runs}` | Minutes with index runs, by the most runs side by side in the minute (`1`, `2`, `3`, `4+`). From the system monitor's minute buckets of `indexing.active_runs`. |
| `index.db_write_minutes{le}` | Minutes with database writes, by the rows per second while writing (`10`, `100`, `1000`, `10000`, `inf`). From the minute buckets of the new resource metric `indexing.db_write_rows_per_second`. |

The two minute-bucket counters need the system monitor to collect (like the API counters); without it they are absent.

## Resource history

The system monitor stores two new series (recorded only while something is written, so a bucket's average is the speed while writing):
`indexing.db_write_rows_per_second` and `indexing.db_write_bytes_per_second` (`GET /api/v1/admin/monitoring/resources/history?metric=…`).

## Implementation

| Part | Where |
|---|---|
| Write meter | `src/ContextIndex.Core/Storage/KnowledgeWriteMeter.cs`, called by `KnowledgeStoreRouter` |
| Embedding calls in flight | `src/ContextIndex.Infrastructure/Embeddings/EmbeddingActivity.cs`, marked by `MeteredEmbeddingProvider` |
| Snapshot, matching, progress | `src/ContextIndex.Infrastructure/LiveUsage/` |
| GPU identity in the samples | `GpuMetrics.Luid` / `Uuid` / `PciAddress` (`ResourceProbe.Devices.cs`, NVML) |
| Clock and components | `src/ContextIndex.Web/Components/Shared/LiveUsage/` |
| Usage counters | `src/ContextIndex.Infrastructure/UsageStatistics/IndexingLoadUsage.cs`, `EmbeddingThroughputUsage.cs` |
