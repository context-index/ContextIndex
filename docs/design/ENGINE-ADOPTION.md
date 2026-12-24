<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# Engine adoption plan: ContextIndex on the published `ContextIndex.Engine.*` packages

Maintainers' note (2026-12-21). This is not a page of the documentation site. Status: **plan only**. No product code, project file or lock file
references the packages yet, and no slice below has started.

Basis, all read on 2026-12-21:

- this repository at `main` `8bb223639` (`src/ContextIndex.*`, `tests/`, `Directory.Packages.props`);
- the engine repository `context-index/ContextIndex-Engine` at tag `v0.1.0-preview.1` (= `main` `52f584b`): `README.md`, `docs/PACKAGES.md`,
  `docs/LIMITS.md`, `docs/CROSS-PLATFORM.md`, `docs/PLATFORMS.md`, `docs/DESIGN-DECISIONS.md`, `docs/API-COMPATIBILITY.md`, `docs/PROVENANCE.md`,
  `docs/SYNC.md`, the `PublicAPI.*.txt` files of the 16 packages and a few source files named below;
- nuget.org lists `0.1.0-preview.1` as the only version of `ContextIndex.Engine`, `.Store.Sqlite` and `.Analyzers.Pdf` (checked on the
  flat-container index).

Every "the engine has" below is a reading of the engine's documentation and public API files, not a run. Every line count is `wc -l` of the
named `.cs` files. Nothing was built or tested for this plan.

## 0. The short version

The engine is not ContextIndex in package form. It was made from parts of ContextIndex (`docs/PROVENANCE.md` of the engine lists the copied
areas: chunking, text decoding, file selection, web search, real paths, right-to-left PDF text, model catalog data, tokenizers, PostgreSQL
keyword search) plus new code with a different API. ContextIndex keeps a knowledge model the engine does not have (entities, relations,
numbered sections, certainty, cross-project links, Git revision per document, plugin analyzers that return facts). Therefore:

- **Adopt now (leaf slices, no stored format changes):** the PDF reader, the Office reader, web search, the embedding-model installer.
  They bring hardening the product lacks (for example, PDF files are read in a helper process with limits, while the product opens them
  in-process with PdfPig: `src/ContextIndex.Analyzers/Attachments/PdfAttachmentAnalyzer.cs:38`).
- **Adopt later, behind owner decisions:** the index store, the pipeline and the scheduler (they change data of existing installations and
  need G1-G6 below). Chat and the embedding runtime stay product code until the engine covers G7-G9.
- **Do not adopt:** `Analyzers.Code` (the product's code analyzers return facts, the engine's return headings only), `Hosting`, `Starter`.

## 1. Map: what the engine provides and the ContextIndex code that does it today

Line counts are the sum of the named files. "Fit" is how much of the product code the package can replace without losing behaviour.

| Area | ContextIndex today (project / folder, main classes, lines) | Engine package and types | Fit |
|---|---|---|---|
| PDF | `ContextIndex.Analyzers/Attachments`: `PdfAttachmentAnalyzer` (119, PdfPig 0.1.16 in-process, line 38), `RightToLeftText` (258) | `Analyzers.Pdf`: `PdfAnalyzers.Create(PdfAnalyzerOptions)`, `PdfHelper.RunIfRequested(args)`; limits `MaxPdfBytes`, `MaxPages`, `MaxReadTime`, `MaxMemoryBytes`, `MaxHelpers` | **Good.** Right-to-left code is the product's own (engine `PROVENANCE.md`, product commit `ee443aac5`) |
| Word, PowerPoint, Excel | `ContextIndex.Analyzers/Attachments`: `OfficeAttachmentAnalyzers` (352), `OfficeContainer` (74), `AttachmentTextBuilder` (172), `AttachmentAnalyzerBase` (112); DocumentFormat.OpenXml 3.5.1 | `Analyzers.Documents`: `DocumentAnalyzers.Create(DocumentAnalyzerOptions)` (streaming XML, decision 6 of `DESIGN-DECISIONS.md`) | **Good** for text. Footnotes are indexed, comments are not (engine decision 14); image attachments (`ImageAttachmentAnalyzer`, 115) stay |
| HTML, Markdown | `ContextIndex.Analyzers/Html` (8 files, 1,648: `HtmlAnalyzer`, `HtmlDiagramExtractor`, `GraphvizSvgExtractor`), `Markdown` (6 files, 1,496: `MarkdownAnalyzer`, `DocumentationTables`, `MarkdownFrontMatter`, `MarkdownLinkResolver`) | `Analyzers.Documents` (HTML and Markdown to text with headings) | **Poor.** The product extracts diagrams, tables, links and front matter as facts (G1) |
| Code | `ContextIndex.Analyzers`: `CSharp` (13 files, 3,025), `Code` with TreeSitter (28 files, 7,420: `CallResolver`, `TreeSitterCallGraphAnalyzer`, `CodeKnowledgeBuilder`), `Sql` (3,200), `Dart` (3,436), `Mermaid` (2,603), `Manifests` (2,042); project total 26,753 | `Analyzers.Code`: `CodeAnalyzers` (declarations as headings only, decision C1) | **None.** Only its hardening ideas are worth porting (nesting checks, parser time and memory limits, heredoc limit in `LIMITS.md`) |
| Text decoding, chunking | `ContextIndex.Modules.Indexing/Pipeline`: `TextDecoder` (150), `DocumentBuilder` (210), `LargeFiles/StreamingTextChunker` (183), `LineClassifiers` (271), `ChunkSpool` (78), `LargeFileIndexer` (250); `ContextIndex.Plugins.Sdk/Text`: `ChunkBuilder` (127), `LineIndex` (65); `ContextIndex.Core/Text`: `KeywordText` (49), `EmbeddingText` (37), `Json/JsonStructureChunker` (451) | `Engine`: `TextDecoder`, `TextChunker`, `StreamingTextChunker`, `KeywordText` (public); `Abstractions`: `EmbeddingText` | **Partial.** Engine versions are adapted (overlong lines split, optional title and headings): output differs, so chunk hashes and vectors change (G6). JSON has no structure-aware chunker in the engine. `ChunkBuilder` is plugin API and stays |
| File selection | `ContextIndex.Modules.Indexing/FileSelection/FileFilter` (75), `ContextIndex.Core/Text`: `IgnoreMatcher` (184), `SensitiveFiles` (68), `SourceLanguages` (206); `ContextIndex.Core/Indexing`: `AttachmentFormats` (114), `FileSizeLimits` (110) | `Engine`: `ScanPolicy`, `FileKinds` (public); `IgnoreMatcher`, `SensitiveFiles`, `SourceLanguages` are **internal** | **Partial** (G15). The client agent shares this logic (`FileSelectionParityTests`) and is published trimmed (`ContextIndex.Agent.csproj:52-53`), which the engine does not support |
| Embeddings | `ContextIndex.Infrastructure/Embeddings` (47 files, 15,711: `OnnxEmbeddingProvider` 1,803 + `.Calibration` 221, `EmbeddingHardwareServices` 1,726, `EmbeddingVectorSpace` 1,059, `EmbeddingHardware` 740, tokenizers `BpeTokenizer`/`UnigramTokenizer`/`WordPieceTokenizer` 1,041, `OnnxTelemetry` 73, `DirectMlRedistributableService` 562, `WebGpuRuntime` + `WebGpuE5Graph` 316, `HuggingFace/` 2,483); `Npu` (6 files, 1,618); `ContextIndex.Modules.Indexing/Embedding/EmbeddingIndexer` (1,726); `ContextIndex.Modules.Indexing/Engine` (409) | `Embeddings.Onnx`: `OnnxEmbeddingProvider`, `ExecutionProviders` (CPU, `DirectMl()`, `Cuda()`), `IExecutionProviderModule`, `FolderModelSource`, `JsonSpeedSampleStore`, `JsonHardwareProfileStore`; `Engine`: `CollectionEmbedder`, `VectorSpaceGuard`, `StoreProbeVectors` | **Partial.** Tokenizers, pooling and the telemetry switch were copied from here. Device pools, NPU, WebGPU, the DirectML download, calibration, arbitrary Hugging Face models and HTTP providers have no engine counterpart (G7) |
| Model catalog and installer | `ContextIndex.Infrastructure/Embeddings`: `ModelCatalog` (373), `ModelDownloadService` (288); `ContextIndex.Infrastructure/Chat`: `HuggingFaceClient` (566), `ChatModelDownloadService` (706), `ChatModelStore` (146); `ContextIndex.Modules.Chat/Models`: `ChatModelCatalog` (319), `InstalledChatModels` (96) | `Models`: `ModelInstaller` (staging, SHA-256, resume, lock per model, licence acceptance), `ModelCatalog.BuiltIn` (embedding models only), `HuggingFaceClient` | **Good for embedding models**, none for GGUF chat models (engine `PACKAGES.md`, "Planned": `Models (rest)`) |
| Chat, llama.cpp | `ContextIndex.Infrastructure.LlamaCpp` (10 files, 2,793: `LlamaCppChatBackend` 1,365, `LlamaSession` 395, `VulkanGpuProbe` 369, `GpuInitGuard` 136, `GgufHeader` 110); `ContextIndex.Modules.Chat`: `Runtime` (11 files, 4,581: `ChatModelRuntime` 2,041, `GpuAcceleration` 612, `ModelLoadProgress` 381, `ModelPlacement` 374), `Rag` (8 files, 1,853: `PromptBuilder` 602), `Tools` (6 files, 1,714), `ChatService` (1,597); `ContextIndex.Infrastructure/Chat/EndpointChatBackends` (355, Ollama and OpenAI-compatible) | `Chat`: `ChatOrchestrator`, `IChatModel`, `ChatToolRegistry`, `IToolApproval`, `IToolResultFilter`, `IToolAudit`, `IConversationStore`; `Chat.LlamaCpp`: `LlamaCppChatModel` (LLamaSharp exactly 0.30.0, like the product) | **Low** (G8, G9) |
| Hybrid search | `ContextIndex.Modules.Knowledge/Search/SearchService` (562: reciprocal-rank fusion `RrfK = 60` line 42, `Fuse` line 318, entity boost line 121, test-file prior line 123, low-confidence flag line 148); `ContextIndex.Infrastructure.Sqlite/SqliteVectorIndex` (666: int8 in memory, float32 re-rank, lines 18-37); `ContextIndex.Infrastructure/Storage`: `KnowledgeStoreRouter` (870, federated reads), `KnowledgeStorePool` (401); `ContextIndex.Infrastructure/Search/SearchWarmupService` (203) | `Engine`: `HybridSearcher` (fused by rank), `InMemoryVectorIndex` (int8 ranking, float32 re-rank), `VectorIndexTrimmer`, `StoreSet` / `SearchStoresAsync` | **Same family.** The product's ranking layers and federation stay (G10) |
| Index stores | `ContextIndex.Infrastructure.Sqlite`: `SqliteKnowledgeStore*` (5 files, 2,220), `SqliteKnowledgeSchema` (193), `SqliteKnowledgeSchemaManager` (146); `ContextIndex.Infrastructure.PostgreSql`: `PostgresKnowledgeStore*` (4 files, 2,382), `PostgresFullText` (179), `PostgresKnowledgeSchema` (221), `PostgresKnowledgeSchemaManager` (99); contract `ContextIndex.Core/Storage/IKnowledgeStore.cs` (279) and `KnowledgeModels.cs` (472); provisioning, routing, jobs in `ContextIndex.Infrastructure/Storage` (23 files, 5,517). The `Migrations` folders (about 125,000 lines each) are the management database and are not touched | `Store.Sqlite`: `SqliteIndexStore`, `SqliteRunJournal`; `Store.PostgreSql`: `PostgreSqlIndexStore`, `PostgreSqlRunJournal`, `PostgreSqlWriteLease`; `Abstractions`: `IndexStoreBase`, `DelegatingIndexStore`; `Testing`: store contract tests | **Different data model** (section 3; G1-G6) |
| Indexing runs | `ContextIndex.Modules.Indexing/Pipeline/IndexingPipeline` (1,407), `FileStage` (209), `RunState` (364), `StageMeter` (477); `ContextIndex.Core/Indexing`: `IndexRun` (582), `IndexingCpuBudget` (630) | `Engine`: `IndexPipeline`, `IndexRunner`, `SourceSynchronizer`, `IRunJournal`, `StageMeasured` events | **Partial** (the product pipeline also runs fact analyzers, corpus analyzers, linking: `Linking/KnowledgeLinker` 449, `EntityResolver` 248) |
| Scheduling, watchers | `ContextIndex.Modules.Indexing/Coordination` (11 files, 1,937): `IndexingCoordinator` (858: durable queue, interval scheduler line 584, debounced watchers lines 111 and 764, polled folders line 700), `IndexingAdmissionGate` (107), `IndexingLanes` (68), `ProjectIndexLease` (52) | `Scheduling`: `RunScheduler`, `CollectionSchedule`, `IRunConsent`, `IScheduleStore`, `FileSystemChangeWatcher`; `Abstractions`: `IWriteLease` | **Partial** (G11) |
| Web search | `ContextIndex.Infrastructure/Chat/Web`: `SearxngSearchProvider` (70), `WebPageFetcher` (216); `ContextIndex.Modules.Chat/Web/WebSearchService` (242); `ContextIndex.Core/Security/NetworkAddresses` (191); `ContextIndex.Infrastructure/Updates/OutboundHttp` (43) | `WebSearch`: `SearxngSearchProvider`, `WebPageFetcher`, `WebSearchService`, options `InternalTargets` (`InternalWebTarget`), `AllowHttp`, `WebOperationMeasured` | **Good.** The engine's address rules are stricter (engine `PROVENANCE.md`) |
| Hosting | own ASP.NET Core host: `ContextIndex.Web/Program.cs`, `ContextIndex.Infrastructure/DependencyInjection.cs` (570), `Hosting/ServiceDefinition.cs` (469) | `Hosting`: `AddContextIndexEngine`, `EngineHost` | **Not needed** |
| Signed editions | none | `Store.Sqlite`: `SealAsync`, `EditionVerifier` | Not needed now |

Dependency versions already agree: Microsoft.Data.Sqlite 11.0.1, Dapper 2.1.100, Npgsql 11.0.0, AngleSharp 1.11.1, Microsoft.CodeAnalysis.CSharp
5.12.0, TreeSitter.DotNet 1.3.0, PdfPig 0.1.16, LLamaSharp 0.30.0 (product `Directory.Packages.props` lines 27-83; engine `Directory.Packages.props`).
The engine needs `Microsoft.ML.OnnxRuntime.Managed` 1.24.4 or newer; the product ships ONNX Runtime 1.32.0 (CPU) and DirectML 1.24.4 (lines
14, 66, 74). Both target `net11.0`; engine `Abstractions` also targets `net10.0`, like the plugin SDK (`ContextIndexPluginTargetFrameworks`).

## 2. Gaps

Severity: **blocker** (a slice cannot start), **high** (a slice loses behaviour without it), **medium**, **low**. "Engine" = request an
engine change; "Product" = keep or adapt in ContextIndex.

| # | Gap | Severity | Proposed decision |
|---|---|---|---|
| G1 | **Knowledge facts.** The product stores entities, relations (with certainty and line), numbered sections and cross-project resolutions per document (`IKnowledgeStore.cs:97-99, 170-179`; tables `kn_sections`, `kn_entities`, `kn_relations` in `SqliteKnowledgeSchema.cs:126-184`). Engine `AnalyzedDocument` has only `Text`, `Title`, `Headings`, `Pages`; its graph is one `GraphData` per collection, replaced as a whole (`IndexStoreBase.ReplaceGraphAsync`), without per-document facts, lines, certainty or queries | blocker for the store slice | **Product:** facts stay in the product's tables beside an engine store. Engine change only if the owner wants one store |
| G2 | **Plugin API.** Public plugin contracts: `IContentAnalyzer`, `ICorpusAnalyzer`, `IIncrementalCorpusAnalyzer`, `IFragmentAnalyzer` (`Plugins.Sdk/Plugins/Analyzers.cs:60-143`), `IBinaryContentAnalyzer`, `ISourceConnector` (`SourceConnectors.cs:58`), `IEmbeddingProvider` (`Embeddings.cs:40`), the indexing-engine extension point contract 2 (`IndexingEngine.cs`, device pools), `ChunkBuilder`. They differ from the engine's contracts of the same names | blocker for replacing contracts | **Product:** the plugin API does not change in any slice; engine types are wrapped inside the host |
| G3 | **Existing index files.** The engine never migrates an index (`API-COMPATIBILITY.md`: on-disk layout is not API; `PACKAGES.md`, "Rebuilding a collection"). `SqliteIndexStore` drops and recreates its own tables when `PRAGMA user_version` is below 2 (`SqliteSchema.ResetIfOlderAsync`); product knowledge files do not set `user_version` (they keep `kn_meta.schema_version`, now 5: `ProjectStorageProvisioner.cs:484-492`) | blocker for the store slice | **Product:** engine indexes are new files or schemas next to the old ones, built side by side (section 3) |
| G4 | **Shared layout.** Projects without a dedicated database keep their knowledge in the management database (`StorageLayout.Shared`, `ProjectStorage.cs`). The engine has one index per file or schema | high | **Product:** move such projects to a dedicated database first with the existing transfer (`IKnowledgeTransfer`, `ContextIndex.Infrastructure/Storage/StorageJobService`) |
| G5 | **PostgreSQL layout.** Product: one database per project, `kn_*` tables, pgvector through the `Pgvector` package, keyword `search_vector` (schema step 2), vector index maintenance (`IVectorIndexMaintenance`). Engine: one schema per index with versioned table names, vectors as `real[]`, exact search by default, HNSW optional up to 2,000 dimensions (engine decisions 19-25) | medium | **Product:** an engine schema inside each project database; confirm with a live pgvector run |
| G6 | **Vector identity.** Product vectors are keyed by `(model_key, text_hash)` and shared by equal texts (`kn_embeddings`, `IKnowledgeStore.cs:93`); engine vectors by `(chunk_id, model)`, and its `EmbeddingText` and chunker are adapted versions, so no stored vector can be reused | high | **Engine (optional):** an import of vectors for equal `VectorSpace` and equal text. Otherwise **product:** re-embed in the background while the old index answers |
| G7 | **Embedding runtime.** Device pools over GPUs, NPU and CPU with plugin schedulers (`IndexingEngineApi.Version = 2`), NPU (`Npu/`), WebGPU, DirectML download, calibration, speed estimates, arbitrary Hugging Face models, HTTP providers, vector repair. Engine: CPU, DirectML, CUDA, `IExecutionProviderModule`, `DeviceUse.First/All`, probe vectors | high | **Product:** keep the runtime; give the engine an `IEmbeddingProvider` adapter over it |
| G8 | **Chat model runtime.** Shared residency of chat and embedding models, placement plugins, acceleration packs and Vulkan probes, GPU self-test, load progress, vision (`Models/ModelVision.cs`), Ollama and OpenAI-compatible endpoints. **Only partly closed (checked 2026-12-24):** the engine has a native-library setup the host can keep, device ids and load progress; it has no shared residency, no layer split over GPUs, no free-memory probe, no self-test and no start guard | high | **Product:** keep all of it; the engine loads and runs text models below it (slice 9) |
| G9 | **Chat orchestration.** Product prompt rules, reply language (`Rag/ReplyLanguage*.cs`), memory notes, answer attribution, background answers with recovery (`Background/ChatAnswerManager`), read-only tools without a per-call approval. Engine `ChatOrchestrator` asks `IToolApproval` for every call and cites `P1`/`D1` | medium | **Product:** keep `ChatService`; later adopt only the untrusted-text neutralisation if it proves better (`PromptNeutralizeTests`) |
| G10 | **Search ranking and federation.** Entity boosts, test-file prior, grouping, low-confidence flag, branch filter, reranker plugins (`SearchRerankerTests`), federated reads with access scope and partial failures (`PartialFailureCollector`), warm-up. Engine `StoreSet` merges keyword hits by rank, vector hits by score | medium | **Product:** keep `SearchService` on top of engine keyword and vector results; measure parity |
| G11 | **Scheduling semantics.** Durable queue in the management database, interval and watch modes per project, polling for network drives, admission by CPU and memory (`IndexingAdmissionGate`, `IndexingCpuBudget`), lanes, pause and resume with audit | medium | **Product:** keep the coordinator; `RunScheduler` only if the store slice is done and it removes code |
| G12 | **Audit.** Index runs write audit events (`Coordination/IndexRunAudit.cs:21-78`: queued, cancelled, paused, resumed, scheduler fallback, device pool, device failed, finished). Engine events go to `IEngineEventSink` and carry no content | medium | **Product:** an event-sink adapter maps engine events to audit entries; every new state-changing action (rebuild, confirm, revert) gets its own audit event |
| G13 | **Usage statistics.** Meters `search.*`, `index.*`, `embedding.*`, `chat.*` (`UsageStatistics/UsageMetrics.cs:55-84`) and `usage-report.schema.json`. Engine: `StageMeasured`, `ChatTurnMeasured`, `WebOperationMeasured`, `ModelInstallFinished` | low | **Product:** adapter; meter names and report schema stay |
| G14 | **Document metadata and filters.** Git branch, commit and "uncommitted" per document (`IKnowledgeStore.cs:52`), path, size, source name, kind groups, branch filters in search. Engine documents have key, kind, hashes, title, language and a free `attributes` text | medium | **Engine:** filters by attribute or key prefix in `SearchQuery`; until then the product filters after the search |
| G15 | **Internal helpers.** `IgnoreMatcher`, `SensitiveFiles`, `SourceLanguages`, the ONNX telemetry switch and the web address rules are internal in the engine, so the product keeps its copies and the double maintenance of engine `docs/SYNC.md` goes on | low | **Engine:** make them public, or accept the copies |
| G16 | **PDF helper and entry points.** The PDF helper is the application started again; a self-contained app calls `PdfHelper.RunIfRequested(args)` first. The product has four entry points (`src/ContextIndex.Web`, `Cli`, `Agent`, `AppHost`, each `Program.cs`) | medium (slice 1) | **Product:** call it at the top of `Web` and `Cli` `Main`; `Agent` references no analyzer project (`ContextIndex.Agent*.csproj`) and stays without the package |
| G17 | **Preview status.** All public API of the tag is in `PublicAPI.Unshipped.txt`; every `PublicAPI.Shipped.txt` is empty. The index format may change between previews and is rebuilt, never migrated (engine `README.md`) | medium | **Product:** pin the exact version; adopt stored-format slices only after the owner accepts rebuilds per preview |
| G18 | **Licence and notices.** The packages are under the ContextIndex Engine Source Available License 1.0; this repository is CISAL 1.1 | low | **Product:** add the engine licence to `LICENSES/`, the REUSE data and `THIRD-PARTY-NOTICES.md` in slice 0 |

## 3. Data and upgrade safety

**What existing installations have.**

- The management database (EF Core, SQLite or PostgreSQL, `ContextIndex.Infrastructure.Sqlite/Migrations`,
  `ContextIndex.Infrastructure.PostgreSql/Migrations`): projects, sources, index runs, settings (`ci_settings`), audit. No slice changes it
  except to record which store a project uses.
- Knowledge databases: one SQLite file per project, or one PostgreSQL database per project, or the shared tables of the management database
  (G4). Schema `kn_documents`, `kn_chunks` (+ FTS5 `kn_chunks_fts` with triggers), `kn_embeddings`, `kn_sections`, `kn_entities`,
  `kn_relations`, `kn_meta`; version 5. Upgrades run under a lock file after a verified `VACUUM INTO` backup
  (`SqliteKnowledgeSchemaManager.cs:14-24`, `KnowledgeSchemaStep.RequiresBackup`). Document content is stored (`GetDocumentContentAsync`).
- Model folders: `<ModelsDirectory>/<SafeDirectoryName(id)>` (`ModelDownloadService.cs:69,103`). The engine installer expects
  `<root>/<model id>/` with `.engine-staging`, `.engine-downloads`, `.replaced`, `.locks` and `model.json`, and `OpenAsync` removes what an interrupted
  installation left. Both share one folder (slice 5, `EngineModelInstallerTests`, engine `0.1.0-preview.3`): every catalog id is the same folder name in
  both layouts, a model without `model.json` (installed by the previous installer or copied by hand) is adopted without a download, other models,
  Hugging Face models and their paused downloads (`.hf-downloads`) are not touched, and a model that was just being replaced when the process ended
  is put back at the next start. The engine calls a model without `model.json` `Corrupt`, so the product keeps its own check of the files
  (`ModelDownloadService.GetState`) and never shows the engine's state.
- Stored settings that name models, devices and stores (embedding model per project, chat settings, encrypted chat secrets in `ci_settings`,
  `ChatStores.cs:229-271`). Engine slices read them through the product; the engine stores no settings.

**How the engine's stores relate.** They have their own schema (`SqliteSchema.cs` of the engine: `documents`, `chunks`, `chunks_fts`,
`embeddings`, `graph_nodes`, `graph_edges`, `meta`, ...; PostgreSQL: one schema per index with versioned table names). There is no
reader for `kn_*` and no migration. An engine store must therefore **never be opened on a product knowledge file**: it would treat the
file as "no schema yet" (no `user_version`) and add its tables beside `kn_*`. The store slice uses new files (for example
`<project>.engine.db` next to the project file) and a new schema inside each PostgreSQL project database.

**What a migration has to do (store slice, per project).**

1. Back up with the existing mechanisms (`VACUUM INTO` for SQLite, operator-confirmed backup for PostgreSQL, `InstallationBackup`).
2. Build the engine index side by side with `IndexBuilder` from an `ISourceConnector` that reads the stored document content of `kn_documents`.
   This needs no access to the sources, so projects of client agents and removed network drives work too; a later normal run picks up
   changes.
3. Compute all vectors again (G6). Searches keep using the old tables meanwhile.
4. Keep the facts (G1) in `kn_sections`, `kn_entities`, `kn_relations`.
5. Validate: same document count and keys, every chunk with a vector, a fixed sample of queries within an agreed ranking tolerance.
6. Switch the project with one recorded value (a `kn_meta` key or the project storage assignment), with an audit event.
7. Keep the old `kn_chunks`, `kn_chunks_fts` and `kn_embeddings` until an administrator confirms; removal is an explicit, audited action
   offered no earlier than one release later.

**Rollback.** Before step 6: delete the new file or schema. After step 6: switch the value back; the old tables are untouched, so search
works at once, and only documents changed since the switch are read again by the next run. Leaf slices 1-5 store nothing new: their
switch is a setting, and changing the reader changes the analyzer version, so the affected documents (all PDF files, all Office files) are
read again once in each direction.

## 4. Order of work

One slice = one `maintainer/engine-<slice>` branch and pull request, buildable alone, with its screenshot pull request of the same name when
the UI changes, and a core-i5 run. "Before" means the named tests pass on `main` before the branch starts; "after" means they pass unchanged
plus the new tests. No baseline numbers were taken for this plan.

| Slice | Change | Tests before and after | Parity and benchmark checks | UI texts, docs, screenshots |
|---|---|---|---|---|
| 0 | Central `PackageVersion` entries pinned to `[0.1.0-preview.1]`, engine licence in `LICENSES/`, REUSE and `THIRD-PARTY-NOTICES.md` (G18). No code uses the packages | full build, `tools/release` licence checks | restore on Windows and Linux CI | none |
| 1 | **PDF reader.** An adapter `EnginePdfAnalyzer` (product `IBinaryContentAnalyzer` calling `PdfAnalyzers.Create`); `PdfHelper.RunIfRequested` at the top of the Web and CLI `Main` (G16); a setting keeps `PdfAttachmentAnalyzer` switchable for one release | `PdfRightToLeftTests`, `AttachmentAnalyzerTests`, `AttachmentIndexingTests`, `AttachmentApiTests`, `ChatAttachmentTests`; new: a deeply nested PDF is refused, not a crash; helper start in a published self-contained build | text of every PDF built by `tests/Shared/AttachmentFixtures.cs` equal or explained; `AttachmentBenchmarkTests` time per PDF (one helper process per document) | yes: refusal reasons (`DocumentTooLarge`, `DocumentTooComplex`, `DocumentEncrypted`, `DocumentTimeout`, `DocumentDamaged`, `DocumentReaderCrashed`) shown in indexing results and chat attachments, in all 9 languages; limits on the docs page about indexing limits in 9 languages; screenshots only if a page shows a new reason |
| 2 | **Office reader** the same way (`DocumentAnalyzers.Create`); removes DocumentFormat.OpenXml when chat attachments also switch | `AttachmentAnalyzerTests`, `AttachmentIndexingTests`, `ChatAttachmentTests`, `AttachmentUiTests` | text diff over the Office files of `tests/Shared/AttachmentFixtures.cs`; footnotes added, comments dropped: documented | reasons reused from slice 1; docs note on footnotes and comments in 9 languages |
| 3 | **Web search.** Engine `SearxngSearchProvider`, `WebPageFetcher`, `WebSearchService` behind the product's interfaces; the configured SearXNG host becomes an `InternalWebTarget` when it is not public; `WebOperationMeasured` feeds the meters (G13) | `ChatWebSearchTests`, `PrivateNetworkHttpTests`, `OutboundConnectionTests`, `OutboundTelemetryTests` | same results against a recorded SearXNG answer | yes if error texts change (timeouts, refused addresses): 9 languages |
| 4 | **Text decoding** (`TextDecoder`) only where the output is byte-identical; chunker and `KeywordText` wait for slice 7, because they change chunk hashes and keyword text (G6). **Done (2026-12-23, engine `0.1.0-preview.2`):** the indexing pipeline and `LargeFileIndexer` use the engine decoder, the product copy is removed. No difference was found, so there is no switch and no document is read again; `TextDecoderEquivalenceTests` compares every engine version with the previous decoder (`PreviousTextDecoder`, tests only). The engine does not register the legacy code pages for the process, so `AddIndexingModule` does (web pages and plugins look them up by name) | `TextDecoderTests`, `LargeFileChunkingTests`, `LargeFileIndexingTests`, `ArabicKeywordSearchTests`, `KeywordSearchParityTests`, `FederatedKeywordRankingTests` | equal chunks and hashes on the fixtures, else stop the slice | none |
| 5 | **Embedding-model installer.** `ModelInstaller` and `HuggingFaceClient` for catalog embedding models in the product folder, after a test proves the shared-folder behaviour (section 3); Hugging Face embedding models (`HfEmbedding*`) stay | `EmbeddingModelManagementTests`, `CatalogTokenizerTests`, `CatalogModelInferenceTests`, `HfEmbeddingDownloadTests`, `ProjectEmbeddingTests` | resume after a cut connection, interrupted install, licence acceptance | yes: model states `Corrupt`, `NeedsLicenceAcceptance`, `Incompatible` if shown; AI models page screenshots (GPU group, PC1 only) |
| 6 | **ONNX provider core** in steps (G7): the parts of the engine below its provider, one after the other, inside the product's runtime. **First step done (2026-12-23, engine `0.1.0-preview.4`):** tokenizers, pooling and the CPU session. **Second step done (2026-12-24, engine `0.1.0-preview.5`):** the DirectML sessions. **Third step done (2026-12-24, engine `0.1.0-preview.5`):** the comparison of the CPU with a GPU. **Device check done (2026-12-24, engine `0.1.0-preview.6`):** the probe texts. **Device pool and scheduler done (2026-12-24, engine `0.1.0-preview.6`):** the embedding stage runs on the engine's dispatcher; see "Slice 6" below | `OnnxEmbeddingEquivalenceTests`, `TokenizerAndPoolingTests`, `WordPieceTokenizerTests`, `EmbeddingVectorConsistencyTests`, `OnnxTelemetryTests`, `OnnxResidencyTests`, `EmbeddingIdleUnloadTests`, `EmbeddingDevicePoolTests`, `EngineCalibrationTests`, `EngineDeviceCheckTests`, `EngineDispatcherTests` | cosine of old and new vectors at least 0.9999 on the catalog models, else a re-embedding is required | none expected |
| 7 | **Store** (after Q3, Q4): an engine-backed store for chunks, keyword index and vectors per project, facts in `kn_*`, migration and rollback of section 3; new CLI and API operations for rebuild, confirm and revert | `SqliteKnowledgeStoreTests`, `PostgresKnowledgeStoreTests` (live pgvector), `KnowledgeSchemaUpgradeTests`, `StreamedDocumentStorageTests`, `PipelineStorageTests`, `SearchFusionTests`, `GraphAndSearchServiceTests`, `SqliteSearchCacheTests`; engine `Testing` contract tests against the product's decorated store; `CliParityTests`, `ParityGuardTests`, `ScopedApiTests` | `SearchQualityMeasurementTests`, `FirstSearchMeasurementTests`, `SearchPerformanceTests`, `tools/benchmarks`; disk use while both versions exist | yes: rebuild state on the project and storage pages, CLI and API reference texts, upgrade and database docs, all in 9 languages; screenshots of storage and indexing pages |
| 8 | **Pipeline and scheduler** (optional, after 7): `IndexPipeline` for the text part, the product keeps fact analyzers and linking; `RunScheduler` only if it removes code (G11). **Run lifecycle done (2026-12-24, engine `0.1.0-preview.6`):** `IndexRunner`. `IndexPipeline` needs engine changes, `RunScheduler` is not taken; see "Slice 8" below | `IndexingCoordinatorTests`, `ParallelPipelineTests`, `EnginePipelineTests`, `EmbeddingProgressTests`, `WatchProblemNotificationTests`, `TreeSitterIndexingTests` | indexing time on the benchmark corpus | progress texts if they change |
| 9 | **Chat model runtime:** `LlamaCppChatModel` below the product runtime. **Done for text on one device (2026-12-24, engine `0.1.0-preview.6`)**; the chat itself (G9) stays; see "Slice 9" below | `ChatPipelineTests`, `ChatAssistantPipelineTests`, `ChatRuntimeTests`, `ModelRuntimeTests`, `LlamaCppMultiModelTests`, `LlamaCppPlacementTests`, `PromptNeutralizeTests`, `ChatDownloadTests` | answer time and tokens per second on PC1 | possible |

Slices 1, 2, 3 and 5 are independent of each other and can run in parallel. Every slice runs the translation and style tests with
`CONTEXTINDEX_STRICT_TRANSLATIONS=1` (`LocalizationTests`, `TranslationCatalogTests`, `ApiDocsLocalizationTests`) when it adds a text, adds an
audit event for every new state-changing action (G12) and keeps the usage meters (G13).

**Slice 2, result (2026-12-23, engine `0.1.0-preview.2`).** `EngineWordAnalyzer`, `EnginePowerPointAnalyzer` and `EngineExcelAnalyzer`
(`Attachments/EngineOfficeAnalyzers.cs`) read by default; `SystemSettings.AttachmentOfficeEngineReader` keeps the previous readers for one
release; chat uploads always use the engine. Differences on the fixtures (`EngineOfficeAnalyzerTests`): footnotes, content controls and nested
tables are added; comments were never indexed; slide table rows are one line; the `Notes: ` label, slides without text, chart sheets, author and
subject are gone; more than 8 million characters or 2 million cells are refused. DocumentFormat.OpenXml goes together with the previous readers
(the test fixtures keep using it).

**Engine `0.1.0-preview.3` (2026-12-23).** Slices 1 to 5 use it together. No signature the product calls changed. One behaviour did: the installer
keeps its working files in `.engine-staging` and `.engine-downloads` (before: `.staging`, `.downloads`) and asks before it deletes files it did not
record. The product confirms for files without a record (an older or damaged version of the model from an earlier installer, which an
installation has always replaced) and refuses for a version that another application installed (`EngineModelInstaller.InstallAsync`).

**Slice 6, first step (2026-12-23, engine `0.1.0-preview.4`).** The product keeps its `OnnxEmbeddingProvider` (placement, device pools, guard,
calibration, budgets) and takes from the engine what computes the same vectors:

| Part | Engine | Product code kept for one release |
|---|---|---|
| Tokenizers | `EmbeddingTokenizer.Load`, for every device and the NPU preparation | `UnigramTokenizer`, `BpeTokenizer`, `WordPieceTokenizer` |
| Pooling, normalisation | `VectorPooling`, for every device; the same arithmetic, so there is no switch | none (a copy in `EngineInferenceTests`) |
| CPU session | `OnnxEmbeddingSession` on `ExecutionProviders.Cpu` (`LocalEmbeddingSession`), one text per inference | `CreatePreviousCpuSession` |

`ContextIndex:Embeddings:EngineInference=false` brings the previous code back. `EngineInferenceTests` compares both bit by bit on generated models
and on the catalog models. The engine session needs the pooling and the vector size before the load, so models copied by hand that no catalog
knows, and models with an unusual output name or another vector size than declared, still use the previous session. The pooled
vector comes back unnormalised, because the probe texts of the device check keep the full size while a profile may ask for a shorter one.

Measured on Windows (2026-12-23): all seven catalog models, 11 comparisons with the shortened sizes, 0 vectors differ in any bit, and the token
ids are the same. The CPU speed is the same within the variation of the measurement.

**Slice 6, second step (2026-12-24, engine `0.1.0-preview.5`).** All engine packages move to preview.5 together. No signature the product calls
changed.

| Part | Engine | Product code kept for one release |
|---|---|---|
| DirectML sessions | `OnnxEmbeddingSession` on `ExecutionProviders.DirectMl` (`LocalEmbeddingSession.OpenDirectMl`); the graph of `OnnxGraphAdapter` goes in as an `IModelGraphSource` | the built-in path of `TryLoadGpu` |
| Refused devices | `EmbeddingException` with its code or the ONNX Runtime error, shown with the texts the product always had | the same texts |
| Comparison of the device check | `VectorPooling.CosineSimilarity`; the same arithmetic, so there is no switch | none |

`ContextIndex:Embeddings:EngineGpuInference=false` brings the previous GPU sessions back. Acceleration packs, WebGPU, CoreML and NPUs keep sessions
of the product. `EngineGpuInferenceTests` compares both on every GPU of the machine. The engine sets one thread for operators that run on the CPU;
the product keeps ONNX Runtime's default there, as before.

Measured on Windows (2026-12-24, RTX 5060 Laptop GPU): all seven catalog models, 11 comparisons with the shortened sizes, and the default model on a
Radeon 880M: 0 vectors differ in any bit, and the speed is the same within the variation of the measurement.

**Tokens.** Preview.5 gives some tokenizer files other ids than preview.4: the ids the models were trained with. Vectors stored before would not fit
the new ones, without any error. The product therefore asks for the previous ids (`EmbeddingTokenizerIds.Preview4`), and for the byte-level BPE files
whose ids changed without a switch it uses its own `BpeTokenizer` (`EmbeddingTokenizer.KeepsPreviousIds`). No catalog model is affected, only some
models from Hugging Face. Moving them to the new ids needs their passages embedded again. `BpeTokenizer` can only be removed after that.

**Slice 6, third step (2026-12-24, engine `0.1.0-preview.5`).** The comparison of the CPU with a GPU (automatic device choice) runs through
`EmbeddingCalibrator.CompareAsync` (`EngineCalibration`); `ContextIndex:Embeddings:EngineCalibration=false` brings
`EmbeddingCalibration.Measure` back for one release. When a comparison starts, the change of the device and the stored records
(`.calibration` in the model folder, same key) stay in the product, so a record of either code serves the other one.

| Rule | Engine by default | Product, before and after |
|---|---|---|
| Winner | 3 rounds, 5 % lead, one round may disagree above 1.2 | the same decision (`EngineCalibrationTests`) |
| Length of a round | the texts again until 500 ms are over | the texts once: `MinRoundTime` is zero |
| Time limit of 90 s | includes the two warm-up rounds | begins after them: the product stops the engine's run itself |
| At the time limit | the complete rounds count | no result, another attempt a minute later |
| A device that fails | is left out, the other one goes on, only the type of the error is known | ends the comparison, and the error goes to the log |

Measured on Windows (2026-12-24, RTX 5060 Laptop GPU), one comparison each: multilingual-e5-small fp16 is faster on the GPU with both (previous CPU 18.3
and GPU 109.6 texts/s, engine 19.7 and 151.4), int8 is faster on the CPU with both (55.6 and 10.1, engine 53.0 and 9.4). Each code used the record that
the other one had stored.

**Slice 6, NPU preparation (2026-12-24, engine `0.1.0-preview.5`).** `OnnxModelPreparation` and `NpuModelPreparationService` do the same work in a
process of its own: compile a model for each shape, compare its vectors with the CPU's, measure the share of the NPU. Read and compared; the
product keeps its own preparation, because the results cannot take each other's place:

| Part | Engine | Product | The same? |
|---|---|---|---|
| Cosine | `VectorPooling.CosineSimilarity` | `NpuPreparationWorker.Cosine` | **Yes, taken** (no switch: the same arithmetic). The engine answers NaN for values that are not finite; the product turns it into 0, so that such an NPU is refused |
| Limits | share 0.5, cosine 0.99, 60 minutes | the same; the time is a setting | Yes, a test compares them |
| Shapes | `EmbeddingInputShapes.For`: 8, 4 or 2 texts | `NpuShapes.For`: as many texts as fit into 1024 tokens | Only up to 128, from 205 to 256 and from 342 to 512 tokens |
| Options of the provider | one set for all shapes, and the name of one option that takes a folder | the acceleration pack describes every shape: cache key, folder inside a JSON option, session entries, file it writes | No |
| Compiled files | a folder with checksums, known only to the engine's sessions | the cache of the provider under the pack's key, which the product's sessions load | No: every prepared model would have to be compiled again |
| Graph | compiled by ONNX Runtime into an `EPContext` file, unless the provider has a folder option | compiled when the session opens, as the pack says | No |
| Probe texts | the engine's own | `EmbeddingConsistency.ProbeTexts` with the prefix of the model, as in the device check | No |
| Reason of a failure | a code (`crash`, `time`, `answer`) | the exit code and the last lines of the compiler, shown to administrators and audited; `worker.log` | No |
| End of the application | the helper ends too, with everything it started | the worker goes on until it is done | No, the engine is better |

**Engine `0.1.0-preview.6` (2026-12-24).** The last steps of slice 6 and slices 7 to 9 use it; all engine packages are pinned to it together. They were
developed and measured on an engine build of the same day, shortly before the release. The changelog of the release names no changed signature.

**Slice 6, device check (2026-12-24, engine `0.1.0-preview.6`).** The probe texts are embedded by
`OnnxEmbeddingSession.CheckDevice` (`EngineDeviceCheck`) on every engine session, and two probes are compared by
`EmbeddingProbeRecord.CompareWith`. `ContextIndex:Embeddings:EngineDeviceCheck=false` brings the previous measurement back for one release. All seven engine
packages move together, because each of them needs the `Abstractions` of its own build.

| Part | Engine | Product, before and after |
|---|---|---|
| Vector of a text alone | `Current` of the check, not normalized, because the sessions are opened that way | the product normalizes it: the same bits, so stored probes stay valid |
| CPU | computes the texts of one check one after the other, on one thread | one check for each text, up to 8 at the same time, as before |
| Alone against batched | cosine of the vectors before the normalization, only texts that shared a batch | the same batches; the lowest cosine can differ in the last decimals |
| A vector that cannot be used | no record of the device | the previous code measures and compares, so the decision stays the same |
| Lowest and mean cosine of two probes | `CompareWith` | the same numbers, the lowest one at most 1 |
| Thresholds, policies, stored probes, machine | not part of the engine | `EmbeddingVectorGuard`, unchanged |
| `ProbeIdentity` | native version of ONNX Runtime, DirectML version, instruction set, driver read by the engine | **not taken**: other values than the stored ones, so every device would be measured again; it also has no machine |

Sessions of the product (acceleration packs, WebGPU, CoreML, NPUs) are measured by the product, as they are not engine sessions.

Measured on Windows (2026-12-24), previous and engine measurement on the same loaded sessions: all seven catalog models on the CPU and on an RTX 5060
Laptop GPU, and the default model on a Radeon 880M. 0 of 16 probe vectors differ in any bit on any of the 15 combinations, the lowest cosine alone
against batched is the same to nine decimals except one last digit on the Radeon, and the time is the same within the variation of the measurement.

**Slice 6, device pool and scheduler (2026-12-24, engine `0.1.0-preview.6`: `EmbeddingDispatcher.ChangePlan`, `DeviceRetryDelay`,
`IEmbeddingScheduler.Repeat`).** Every embedding stage gives its batches to the devices with the engine's `EmbeddingDispatcher`
(`EmbeddingIndexer.EngineDispatch.cs`), also a stage on one device. `ContextIndex:Embeddings:EngineDispatcher=false` brings the previous dispatcher
back for one release. The product still opens the pools (`IEmbeddingDevicePoolSource`), reads the texts and stores the vectors, and the plugin API
does not change: a plugin scheduler is wrapped in an `IEmbeddingScheduler`.

| Rule | How it runs on the engine |
|---|---|
| A pool joins a running stage, with its own batch size | `ChangePlan` with the devices of the pool |
| The model's own placement takes over when every device of the pool failed | its executors stay in the pool without being in the plan: the engine keeps them in reserve |
| A failed batch is tried once more on the same device | `DeviceRetryDelay`; a device that is lost or pauses leaves at once |
| Choice without a scheduler: least loaded, then fastest | the product's rule, as `EmbeddingRoute.To` |
| A batch is held for a faster device, at most 2 seconds | `EmbeddingRoute.Hold`, the same limit |
| Which of the last batches is worth a repeat | the product's rule in `IEmbeddingScheduler.Repeat` |
| The last device pauses | the engine ends the run behind the finished batches; the stage is paused, not failed |
| The stage is cancelled | the devices end their calls; what is computed is stored, as before |

What differs from the previous dispatcher:

- A request that exceeds its time limit (`TaskCanceledException` while nobody cancelled) counts as a failure: a second try, then the device leaves.
  Before, it was taken for a cancelled stage: the texts of the batch stayed without a vector and the stage reported success.
- A batch can hold texts of two prepared batches when one of them was not full, and a batch that is not full waits up to 100 ms for more texts.
- Batches have at most 1,000 texts (before 1,024). A device with smaller batches does not repeat a larger one.
- An attempt that another device overtook is not reported to `IEmbeddingBatchObserver` any more.
- An empty vector fails the stage, like a wrong number of vectors.

`EmbeddingDevicePoolTests` and `EngineDispatcherTests` run on both dispatchers. Measured on Windows (2026-12-24, 24 logical processors, devices of the
tests, 6,000 texts, three rounds, other tests at the same time): on one device that computes nothing, so that only the distribution counts, 14,400 to
44,800 texts/s before and 21,200 to 55,000 with the engine; on a pool of three devices with different speeds 1,740 to 2,630 and 2,170 to 2,920. The
difference is within the variation of the measurement. Not measured with real models and GPUs.

Not taken yet, and why:

- **Speed estimates** (`EmbeddingSpeedEstimator`): the engine's estimator knows a model only by its precision and size. The product starts from the
  measured reference speed of each catalog model (`CatalogModel.ReferenceChunksPerSecond`), which the engine cannot be given; its own comment says that
  its size formula misses a measured model by up to a quarter. The product also shows an estimate beside a measurement, says when a reference for the
  same kind of device exists, and leaves the model itself out of the correction by other models.
- **NPU preparation:** see the table above. It needs provider options and session entries per shape (with the folder of the shape), the application's
  probe texts, the output of the compiler for the message, and a way to load the result with the sessions of the application.
- **File check at every load:** `FolderModelSource` reads all files again (up to 2.4 GB) before a load; the product checks at the installation.

**Slice 7, store (2026-12-24, engine `0.1.0-preview.6`, off by default).** `ContextIndex:Storage:EngineIndex=true` lets an administrator
give a project a search index of the engine (`SqliteIndexStore`, `PostgreSqlIndexStore`) for chunks, keyword text and vectors.

- **The index is a copy.** The `kn_*` tables stay the source of truth and are written as before, also after the switch; facts are only there. A
  search uses the index only while it has exactly the version of the tables (`KnowledgeIndexHead.Version`). Before that, and after any error, the
  tables answer the same search. So the way back needs no reindexing, and a damaged index costs speed, never results.
- **Rebuild** (`EngineIndexSync`): from `kn_chunks` and `kn_embeddings`, with the same chunks, text hashes and vectors. Steps 2 and 3 of section 3
  (chunk again, compute vectors again) are not needed. The keyword text is split and folded with the product's tokenizer
  (`KeywordTokenizer`, the rules of FTS5), so both sides index the same words.
- **Place:** SQLite `<project file>.engine-<build>.db` beside the project file; PostgreSQL schema `engine_<build>` in the project database. Every
  rebuild has a new build id, so an index in use is never overwritten. Backups leave these files out.
- **Checks** (`EngineIndexValidation`) after the rebuild and again before the switch: documents, chunks, vectors, the identity of every document,
  and 20 sample searches each by words and by vectors with at least 90 % of the same first ten results.
- **Switch and way back:** one value in `kn_meta` (`engine.index`), both audited. An interrupted or failed rebuild deletes only its own build.
- **After the switch** the server copies the changes after each indexing run (`EngineIndexes.CatchUpAsync`). Replaced vectors (vector repair) make
  the index copy everything again.
- **Not wrapped in `ValueProtectingIndexStore`:** the product stores the knowledge tables unencrypted, and protected text cannot be searched by
  prefix, which the product's keyword search needs.
- **Needs engine `0.1.0-preview.6`:** `KeywordQuery.PrefixTerms` is not in `0.1.0-preview.5`.

Not done yet: a section on the *Database* page, removal of the project's own keyword and vector tables (one release later at the earliest), and
filters by path or branch in the engine (such searches use the tables).

**Slice 8, run lifecycle (2026-12-24, engine `0.1.0-preview.6`).** The work of a run goes through the engine's `IndexRunner`
(`IndexingPipeline.EngineRun.cs`). `ContextIndex:Indexing:EnginePipeline=false` brings the previous code back for one release. The stages, the
facts, the linking and the plugin API do not change.

| Part | Engine | Replaces |
|---|---|---|
| How a run ended | `IndexRunner.RunAsync`: completed, failed or cancelled, whatever the work throws | the `try`/`catch` around the stages |
| Time of reading, analysis and storing | `IndexRunContext.Measure` with `EngineStage.Parse`, `Chunk` and `Write`; `RunState` adds it to the times before a pause | the three counters in `RunState` |
| Journal | `InMemoryRunJournal`, as long as the run: the record of a run stays its row in `ci_index_runs` | none |

`IndexPipeline` is not taken. It writes passages to an engine store, and these parts of a product run have no place in it:

| Product | Engine | Needed from the engine |
|---|---|---|
| Up to 8 parse workers, results stored in file order (`ParallelFileStage`) | reads one document at a time | parallel reading with commits in the order of the listing |
| One write per document with sections, entities, relations, Git revision, size and file time | `IndexDocument` with passages, attributes and fact sets | a payload of the application that goes to the store with the document |
| A renamed file keeps its document (same content under a new path) | delete and insert | detection of renames by content hash |
| Fingerprint per file (analyzers, attachments, large files) | `SyncOptions.FingerprintOf` is internal; public is one fingerprint per source | a public fingerprint per document |
| Folders without change tokens are compared by size and file time | only tokens; without them every document is read | a rule of the application for "unchanged" |
| The writer stores its batch while the next file is still being analyzed; a batch that fails is stored document by document | full batches; a store error ends the run | both |

Not taken either, and why:

- **`StageMeter`:** `IndexRunMonitor` has no scan, corpus, linking and vector index stages, no speed, time left, steps or bar per worker, which the
  pages, the CLI and the observers of plugins show.
- **`DocumentChangeDetector`:** the rule after reading is one comparison of two texts in the product; the rule before reading knows no file times.
- **`FileWriteLease`:** it locks another file than `ProjectIndexLease`. A CLI of an older version on the same data folder would not see it.
- **`RunScheduler`** (G11): it would not remove the coordinator, only its watchers and timers, and needs an adapter for every other row.

| Product (`IndexingCoordinator`) | `RunScheduler` |
|---|---|
| Every request is a stored run with an id, visible, cancelled, paused and audited before it starts | one waiting reason per collection, without an id of the run |
| Pause stops one run; resuming continues the same run with its counts | pause holds back the collection; it continues as a new run |
| A failed run stays failed until the next request, change or interval | tried again by itself after 30 seconds to an hour |
| The schedule plugin can defer every run, with a reason in the row of the run | `IRunConsent` is not asked for requested runs |
| The lane of a project is looked up when its run starts | the lane is part of the schedule |
| Folders without notifications: files are compared every minute, a run starts only after a change | a run at every rescan interval |

**Slice 9, chat model runtime (2026-12-24, engine `0.1.0-preview.6`).** `EngineLlamaModel` runs a local model with the engine's
`LlamaCppChatModel` behind the product's `ILlamaModel`. `LlamaCppChatBackend`, `ChatModelRuntime`, the plugin API and `ChatService` are unchanged.
`ContextIndex:Chat:EngineLlamaCppRuntime=false` always uses the previous runtime (`LlamaSession`).

| Point of G8 | Engine | Decision |
|---|---|---|
| Shared residency of chat and embedding models | none; every model manages itself | product (`ChatModelRuntime`, `IGpuMemoryNeighbor`) |
| Placement plugins | one device per model, never a split | product; a split model uses `LlamaSession` |
| Acceleration packs, Vulkan probe | `ConfigureNativeLibrary = false` leaves the native library to the host; no free memory, no Vulkan version | product; the engine is given the id of the chosen device |
| GPU self-test, start guard, remembered failures | none | product; both runtimes are measured through the same code |
| Load progress | `LoadProgress`, in steps of a percent | engine, passed on to the product's meter |
| Vision | `ProjectorPath`, without a limit for the tokens of an image | product, `LlamaSession` |
| Ollama, OpenAI-compatible | `Chat.OpenAICompatible` generates only: no model list, no detection of vision, own HTTP client | product (`EndpointChatBackends`) |

`EngineLlamaModel.TryLoadAsync` leaves these models to `LlamaSession`: split across GPUs; with an image projector; with a control token among the
marks of the prompt rules (`<tools>` in Granite 4: the engine changes control tokens in messages to ordinary text, and the model then no longer
calls the tool); without a chat template llama.cpp knows (the product falls back to ChatML); a context longer than the model was trained for; and
a device the engine lists differently from ggml. The reasoning, which the engine separates, is put back between `<think>` marks for
`ModelOutputSplitter`.

Measured on Windows (2026-12-24, RTX 5060 Laptop GPU, Vulkan; temperature 0, six prompts each with history, reasoning and tools): Qwen2.5 0.5B (also on
the CPU), Qwen3 1.7B and SmolVLM 256M give the same text, reasoning, calls and token counts. The first token comes after 156 to 244 ms instead of 746
to 1,183 ms (Qwen3 1.7B), because the engine makes the context as large as the answer needs. The engine reads the vocabulary first: 0.5 to 0.8 s
more per load and 29 to 47 MB.

Before `LlamaSession` can go, the engine needs: a prompt the host has rendered, or marks that stay as they are; a split over several GPUs; a limit
for the tokens of an image; and a fallback without a chat template.

## 5. Risks and open owner questions

**Risks.**

1. **Preview churn** (G17): a new preview can change the API or require a rebuild of every engine index. Mitigation: exact pin, bump only in a
   dedicated pull request, stored-format slices last.
2. **Data loss at the store switch** (G3, G6): mitigated by side-by-side build, validation before the switch and old tables kept.
3. **Plugin breakage** (G2): no slice changes the plugin API; the plugin tests run in every slice.
4. **Quality regressions no test catches:** Arabic PDF text, Office text (footnotes, comments), search ranking. Mitigation: fixture diffs and
   the search quality measurement in slices 1, 2 and 7.
5. **Throughput:** one PDF helper process per document (`MaxHelpers` 2) on large PDF folders; to be measured in slice 1.
   Measured in slice 1 (2026-12-22, engine `0.1.0-preview.2`, `AttachmentBenchmarkTests`, 200 PDF files of 5 pages, Release, 20 logical
   processors): one helper per file 136-138 ms per file, 100 files per helper (`MaxDocumentsPerHelper`, now used for folder indexing) 9-10 ms
   per file, the previous in-process reader 19-29 ms per file. Chat uploads keep one helper per file.
6. **Native crashes stay in-process:** TreeSitter, SQLite, ONNX Runtime and llama.cpp run inside the host (engine `LIMITS.md`). Only PDF gains
   isolation.
7. **Double maintenance** (engine `docs/SYNC.md`): until a slice lands, fixes to copied areas must be ported both ways.

**Questions.**

1. Scope now? (a) leaf slices 0-5 only, store and pipeline after the engine's index format is stable; (b) all slices in order; (c) leaf
   slices plus chat. **Recommended: (a).**
2. Are the slices features (held on their branches until a release is picked) or fixes (normal flow)? (a) all features; (b) slices 0-3 as
   fixes (crash isolation and hardening), slice 5 onwards as features; (c) all fixes. **Recommended: (b).**
3. Existing indexes at the store slice? (a) side-by-side rebuild from the stored content, switch and rollback (section 3); (b) rebuild from the
   sources at first start, search limited until done; (c) ask the engine for a migration importer. **Recommended: (a).**
4. Knowledge facts (G1)? (a) keep them in the product tables beside the engine store; (b) ask the engine for per-document facts; (c) leave
   facts out of engine-backed projects. **Recommended: (a).**
5. Plugin API (G2)? (a) unchanged, engine types wrapped inside the host; (b) plugin API 2.0 on engine contracts with a deprecation period.
   **Recommended: (a).**
6. Version policy (G17)? (a) exact pin, one bump pull request per preview; (b) a floating preview range. **Recommended: (a).**
7. Embedding runtime (G7)? (a) keep the product runtime, adapter only; (b) request the features from the engine and migrate later.
   **Recommended: (a).**
8. PDF and Office reader default after slices 1 and 2? (a) engine reader on, old reader switchable for one release, then removed; (b) opt-in
   first. **Recommended: (a).**
9. Engine requests (G6 vector import, G8 native-library locator and GGUF catalog, G14 filters, G15 public helpers): (a) open engine issues
   now; (b) after slice 1. **Recommended: (a).**
