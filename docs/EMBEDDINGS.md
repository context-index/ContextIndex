# Choosing an embedding model

Semantic and hybrid search compare *vectors* of the query and of every indexed chunk. Which model computes these vectors
decides how well ContextIndex finds paraphrases, translations and source code — and how long indexing takes. All catalog models
run **fully locally** with the built-in ONNX provider on the CPU (no Ollama, LM Studio or GPU needed). They are downloaded only
when an administrator requests it, from pinned Hugging Face revisions, and every file is verified by SHA-256.

## The catalog

| Model (catalog id) | Recommendation | Variant | Download | Vector size | Max. tokens | License |
|---|---|---|---|---|---|---|
| multilingual-e5-small (`multilingual-e5-small`) | **Fastest** (factory default) | int8 (`onnx/model_quantized.onnx`) | 135 MB | 384 | 512 | MIT |
| EmbeddingGemma 300M (`embeddinggemma-300m`) | **Best quality, also for code** | 4-bit weights (`onnx/model_q4.onnx` + `model_q4.onnx_data`) | 217 MB | 768 (512, 256, 128) | 2,048 | Gemma Terms of Use |
| Qwen3-Embedding 0.6B (`qwen3-embedding-0.6b`) | High quality, large | fp32 (`onnx/model.onnx` + `model.onnx_data`) | 2.4 GB | 1,024 (768, 512, 256, 128) | 32,768 | Apache-2.0 |
| BGE-M3 (`bge-m3`) | High quality, large | fp32 (`onnx/model.onnx` + `model.onnx_data` + `Constant_7_attr__value`) | 2.3 GB | 1,024 | 8,192 | MIT |
| Snowflake Arctic Embed L v2.0 (`snowflake-arctic-embed-l-v2.0`) | High quality, large (Apache-2.0) | int8 (`onnx/model_int8.onnx`) | 587 MB | 1,024 (256) | 8,192 | Apache-2.0 |

Sizes in parentheses are smaller Matryoshka sizes the model was trained for ("Use this model" → vector size); per the model cards they need less storage
and search faster at slightly lower quality (not measured here). Profiles created from the catalog embed up to 1,024 tokens per chunk (the default
chunks of at most 2,400 characters fit completely); multilingual-e5-small is limited to 512 tokens.

### Which model?

Based on the measurements below (Recall@10 / MRR@10 on 111 queries, passage throughput on the CPU):

* **multilingual-e5-small – Fastest (factory default).** The smallest and by far the quickest model (66 chunks/s); hybrid search finds
  the relevant document in the top 10 for 95.5 % of the queries (MRR@10 0.687). The right choice for large repositories, slow
  machines and as a start.
* **EmbeddingGemma 300M – best quality, also for code.** The highest MRR@10 of the catalog in semantic (0.795) and hybrid
  (0.761) search, also for the source-code queries, with semantic Recall@10 99.1 % (default: 91.9 %). About 4× slower than the
  default (17.1 chunks/s) but the fastest of the larger models and only 217 MB. Requires accepting the Gemma Terms of Use.
* **Snowflake Arctic Embed L v2.0 – the Apache-2.0 alternative.** Practically the same quality as EmbeddingGemma (the only model
  with semantic Recall@10 100 %; MRR@10 0.787 semantic / 0.750 hybrid) under a permissive license, at a bit more than half of
  EmbeddingGemma's speed (9.9 chunks/s, 587 MB).
* **BGE-M3** (hybrid 98.2 % / 0.741) and **Qwen3-Embedding 0.6B** (hybrid 95.5 % / 0.720) are full-precision models of 2.3–2.4 GB
  and 17–23× slower than the default on the CPU, without a quality advantage on this evaluation set. Consider them only with GPU
  acceleration or for very long inputs (8k/32k tokens). Qwen3-Embedding is offered in full precision because its int8 and 4-bit
  exports measurably damage the vectors (see below).

Switching from the default to EmbeddingGemma or Arctic Embed is the most effective quality upgrade; the first embedding of a
project takes correspondingly longer (the evaluation corpus of 14,944 chunks: about 4.5 minutes with the default, 20 minutes with
EmbeddingGemma and 28 minutes with Arctic Embed on the reference machine).

## Measured comparison

Evaluation set: the retrieval-quality gate of the test suite (`RetrievalQualityTests`): 111 queries with known relevant
documents over a corpus of 14,944 chunks (dotnet/efcore at `f1dcd5a7`: README, docs and 15 projects under `src/`, plus the
repository's examples and small German/English/French/Italian documents). 71 English queries, 14 German, 14 French and 12 Italian
(translations and cross-lingual queries); 94 queries target source code (`.cs`), 17 documentation. Every model used its catalog
preset (prompts, pooling, 1,024 input tokens; e5: 512) with the built-in ONNX provider on the CPU, measured one model at a time.

**Retrieval quality – Recall@10 / MRR@10**

| Model (variant) | Semantic, all | Hybrid, all | Semantic, code | Hybrid, code | Semantic, docs | Hybrid, docs |
|---|---|---|---|---|---|---|
| multilingual-e5-small (int8) | 91.9 % / 0.680 | 95.5 % / 0.687 | 91.5 % / 0.672 | 95.7 % / 0.698 | 94.1 % / 0.726 | 94.1 % / 0.629 |
| EmbeddingGemma 300M (4-bit) | 99.1 % / **0.795** | 98.2 % / **0.761** | 98.9 % / **0.796** | 97.9 % / **0.781** | 100 % / 0.789 | 100 % / 0.649 |
| Snowflake Arctic Embed L v2.0 (int8) | **100 %** / 0.787 | 98.2 % / 0.750 | **100 %** / 0.785 | 97.9 % / 0.771 | 100 % / **0.799** | 100 % / 0.638 |
| BGE-M3 (fp32) | 96.4 % / 0.725 | 98.2 % / 0.741 | 95.7 % / 0.714 | 97.9 % / 0.754 | 100 % / 0.784 | 100 % / **0.664** |
| Qwen3-Embedding 0.6B (fp32) | 98.2 % / 0.746 | 95.5 % / 0.720 | 97.9 % / 0.739 | 94.7 % / 0.741 | 100 % / 0.784 | 100 % / 0.603 |
| *Qwen3-Embedding 0.6B (int8, rejected)* | *91.9 % / 0.656* | *91.9 % / 0.665* | *90.4 % / 0.640* | *90.4 % / 0.677* | *100 % / 0.745* | *100 % / 0.602* |

**Per query language – Recall@10 / MRR@10, semantic and hybrid**

| Model | German (14) | English (71) | French (14) | Italian (12) |
|---|---|---|---|---|
| multilingual-e5-small | 85.7 % / 0.631 · 85.7 % / 0.476 | 93.0 % / 0.701 · 98.6 % / 0.756 | 100 % / 0.711 · 85.7 % / 0.610 | 83.3 % / 0.576 · 100 % / 0.618 |
| EmbeddingGemma 300M | 100 % / 0.750 · 92.9 % / 0.726 | 98.6 % / 0.775 · 98.6 % / 0.780 | 100 % / 0.917 · 100 % / 0.735 | 100 % / 0.819 · 100 % / 0.722 |
| Snowflake Arctic Embed L v2.0 | 100 % / 0.762 · 92.9 % / 0.657 | 100 % / 0.755 · 98.6 % / 0.770 | 100 % / 0.881 · 100 % / 0.735 | 100 % / 0.896 · 100 % / 0.764 |
| BGE-M3 | 92.9 % / 0.810 · 92.9 % / 0.687 | 95.8 % / 0.708 · 98.6 % / 0.763 | 100 % / 0.696 · 100 % / 0.726 | 100 % / 0.757 · 100 % / 0.688 |
| Qwen3-Embedding 0.6B (fp32) | 92.9 % / 0.821 · 92.9 % / 0.735 | 100 % / 0.737 · 98.6 % / 0.741 | 92.9 % / 0.701 · 78.6 % / 0.613 | 100 % / 0.764 · 100 % / 0.704 |

**Speed (CPU, measured one model at a time on an otherwise idle machine)**

Reference machine: AMD Ryzen AI 9 HX 370 (12 cores / 24 threads), 32 GB, Windows 11, 12 inference workers. Throughput: passages
per second for a fixed sample of 2,000 corpus chunks (1,138 characters on average), one model at a time. Indexing: indexing and
embedding the whole evaluation corpus (14,944 chunks).

| Model | Download | Passages/s | Relative | Indexing the corpus |
|---|---|---|---|---|
| multilingual-e5-small | 135 MB | 65.9 | 1× | 271 s |
| EmbeddingGemma 300M | 217 MB | 17.1 | 3.9× slower | 1,199 s |
| Snowflake Arctic Embed L v2.0 | 587 MB | 9.9 | 6.7× slower | 1,658 s |
| BGE-M3 | 2.3 GB | 3.8 | 17× slower | 4,130 s |
| Qwen3-Embedding 0.6B (fp32) | 2.4 GB | 2.9 | 23× slower | 4,690 s |

The "Indexing the corpus" column comes from the earlier quality runs, which shared the machine with other workloads; treat it
as an upper bound. The UI scales the passages/s by the number of processor cores of the server to estimate re-embedding times.

**Fidelity of the published ONNX exports.** Every pipeline was checked against a reference: identical token ids (Hugging Face
`tokenizers`/`transformers`) and the vectors of 24 queries and passages compared by cosine similarity. ContextIndex reproduces the
respective ONNX export (cosine ≥ 0.9995); the remaining differences come from the quantization of the published exports:

| Export | Mean / minimum cosine to the full-precision model |
|---|---|
| Qwen3-Embedding int8 (`model_int8.onnx`) vs. official PyTorch model | 0.853 / 0.607 – rejected (lost the model's quality advantage, see table) |
| Qwen3-Embedding 4-bit (`model_q4.onnx`) vs. official PyTorch model | 0.944 / 0.906 – not used |
| Qwen3-Embedding fp32 (`model.onnx`) vs. official PyTorch model | 1.0000 / 1.0000 – used |
| EmbeddingGemma 4-bit (`model_q4.onnx`) vs. its fp32 export (the official model is gated) | 0.961 / 0.946 – used (best measured quality) |
| EmbeddingGemma int8 (`model_quantized.onnx`) vs. its fp32 export | 0.991 / 0.986 – not used: 0.8 GB per concurrent inference, a third of the speed |
| Arctic Embed int8 (`model_int8.onnx`) vs. official PyTorch model | 0.976 / 0.967 – used |
| BGE-M3 fp32 (`onnx/model.onnx`) vs. official PyTorch model | 1.0000 / 0.9995 – used |

Reproduce (one model per run, nothing else CPU-heavy at the same time):

```powershell
$env:CONTEXTINDEX_TEST_MODELS_ROOT = "D:\models"           # one sub-folder per catalog id with the catalog files
$env:CONTEXTINDEX_TEST_EFCORE_DIR = "D:\src\efcore"         # checkout of dotnet/efcore at f1dcd5a7
$env:CONTEXTINDEX_TEST_EVAL_REPORT_DIR = "D:\reports"       # eval-<id>.json and throughput.txt
$env:CONTEXTINDEX_TEST_COMPARE_MODELS = "embeddinggemma-300m" # one catalog id (or a comma-separated list, measured in turn)
dotnet test --project tests/ContextIndex.IntegrationTests -c Release -- --filter-method "*.Measure_retrieval_quality_of_catalog_models"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release -- --filter-method "*.Measure_passage_throughput_of_catalog_models"
```

## Switching models

* **Administration → Embedding models → Use this model** creates (or updates) a profile with the model's preset — task prompts
  (`query: `, `task: search result | query: `, Qwen's instruction), pooling, input length and the optional smaller vector
  size — and can make it the **system default**. Single projects choose their model when they are created and on their project
  page; the **Projects** tab changes one, several or all projects (see below).
* A different model is a **new vector space**: vectors are stored per model key (`provider:model@revision`) and are never mixed.
  The affected projects must be re-embedded. The dialog shows the affected projects, the number of chunks without vectors of the
  new model and the estimated time (measured throughput, scaled to the number of CPU cores of this machine). **Re-embed now**
  queues an indexing run per project; saving a project with another profile queues one automatically (except in manual mode).
  The profile table shows the progress (embedded / total chunks, pending with estimate) and has a re-embed action.
* Until the new vectors exist, semantic search of these projects finds only the chunks that already have them; keyword search
  keeps working, and hybrid search degrades gracefully.
* **Old vectors are kept** until the daily maintenance removes vectors whose model no enabled profile uses (first run five minutes
  after start, then every 24 hours). Switching back before that needs no re-embedding.
* **After a download**, the server queues indexing runs for the projects whose profile uses the new model and still have chunks
  without vectors (**Settings → Index automatically after a model download**, default on; projects in manual mode are skipped).
* **Delete files** removes an installed model from the data directory; stored vectors stay until maintenance removes them.

Command line: `contextindex models list`, `contextindex models download <id> [--accept-license]`,
`contextindex models verify <id>`, `contextindex models delete <id>`. API: `GET /api/v1/admin/models`,
`POST /api/v1/admin/models/{id}/download[?acceptLicense=true]`, `DELETE /api/v1/admin/models/{id}`.
Air-gapped installations copy the files listed on the model card into `<data>/models/<id>/` (or use
`ContextIndex:Models:DownloadBaseUrl` with an internal mirror) and press **Verify**.

## Embedding model per project

Every project either **follows the default** (no own profile: it uses the system default profile, also after the default
changes) or uses an **own profile**. The choice offers:

* **Follow the system default** (shows "Currently: …") — preselected when a project is created; the project changes model when
  an administrator changes the system default;
* **Pin …** directly below it — the system default profile itself, assigned as the project's own profile: it stays on that model
  when the default changes later ("Pinned – does not follow future default changes"). The default model is not listed a second
  time;
* every other **embedding profile** and every **catalog model** that no profile uses yet (administrators), grouped into
  **Recommended** (installed, fastest or best quality), **Installed** and **Not installed – download first**. Choosing a catalog
  model creates its preset profile on save, exactly like **Use this model** (without making it the default). Models that are not
  installed are disabled and highlighted in the warning tone with **Download**, which opens *Administration → Embedding models*
  in a new tab (the project wizard keeps its state). The fp16 model carries a **GPU only** badge.

Each choice shows the recommendation (fastest, best quality, large), the model facts and — on the project page — how many chunks
of the project would have to be embedded and the estimated time on this machine (for a new project: the expected chunks per
second).

**Administration → Embedding models → Projects** (`/admin/models?tab=projects`, the URL keeps the search `q` and the model
filter `model`) lists every project with its model (a **Default** badge when it follows the default), the vector size, embedded /
total chunks with the pending ones and their estimate, and the last indexing. Search by project name, id or model, filter by
model, then:

* **Change model** on a row, or select rows and **Change selected**: choose the target, review the affected projects, the chunks
  to re-embed, the estimated time and the additional vector storage (32-bit floats per dimension), optionally **Re-embed now**.
* **Change all projects**: the same dialog with the choice between **All projects** and **Keep own profiles** (only projects that
  follow the default switch), followed by a **second confirmation** that requires typing `CHANGE ALL`.

Every change is audited (`project.embedding-changed` per project with the pending chunks, `project.embedding-bulk-changed` with
scope, counts and project ids). Re-embedding queues one indexing run per changed, enabled project that has chunks without vectors
of the new model; queued runs absorb repeated requests and the indexing concurrency limit applies. Old vectors are never deleted
immediately: the daily maintenance removes vectors whose model no profile uses. The HTTP API offers the same
(`/api/v1/admin/project-embeddings`, see [API.md](API.md)).

## Models from Hugging Face

Beyond the catalog, Administration → Embedding models → **Embedding models from Hugging Face** finds embedding models on Hugging Face
that the built-in provider can run, checks them on this server and installs them like catalog models. Nothing is contacted until
an administrator presses *Search* or opens a repository.

**Search.** Two requests to the public Hub API (no token needed): repositories with an ONNX export of the pipelines
`feature-extraction` and `sentence-similarity`, merged. Filters: language (by the Hub), multilingual (tagged or at least five
languages), permissive license (Apache-2.0, MIT, BSD, …), largest estimated file (parameters × bytes per weight of the precision;
models of unknown size stay in the list), precision (int8, fp32, fp16, 4-bit). Sort by downloads, likes or last update. A result shows
license, gating, languages, popularity, `sentence-transformers` files and the ONNX exports by precision; a repository without
`tokenizer.json` is marked already in the list.

**Check.** *Check compatibility* pins the repository to its current commit and reads, without downloading the weights:

| What | Where it comes from |
|---|---|
| Files, sizes, checksums | the Hub's file list at the commit: SHA-256 of LFS files, the git blob SHA-1 of small files |
| Pooling, modules (Dense, Normalize), vector size, maximum sequence length, query/passage prompts | `modules.json`, `1_Pooling/config.json`, `sentence_bert_config.json`, `config_sentence_transformers.json`; ONNX conversions without them (transformers.js, onnx-community) use their **base model's** files, and the check names that source |
| Vector size and length when no sentence-transformers file declares them | `config.json` (`hidden_size`, `max_position_embeddings`, minus the two padding positions of RoBERTa-style models), `tokenizer_config.json` |
| Tokenizer type | the beginning of `tokenizer.json` (one range request; the model section precedes the vocabulary), else the tokenizer class in `tokenizer_config.json` |
| Inputs, outputs, operator sets, external weight files | the ONNX graph: files up to 24 MB are read completely; larger ones from their first 64 KB and last 1 MB (two range requests: the graph's position is in the header, the operator sets follow the graph, the inputs and outputs follow the weights) |

The recommended file follows this CPU: an int8 export (the generic one, else one quantized for an instruction set the CPU has:
AVX-512 VNNI, AVX-512, AVX2, ARM64), then fp32, then the others. Every check says what it found and where:

| Blocks the download | Not known yet (the trial inference decides) | Warned |
|---|---|---|
| inputs other than `input_ids`, `attention_mask`, `token_type_ids`, `position_ids` (and a decoder's key/value cache); no `input_ids` | inputs, outputs or operator sets that could not be read; an old export (IR < 4) that lists its weights as inputs | an operator set newer than the verified 23 |
| no `last_hidden_state`, `token_embeddings` or `sentence_embedding` output | the tokenizer type | the tokenizer type only from `tokenizer_config.json` |
| operator domains that need ONNX Runtime extensions | the vector size | no pooling configuration: mean pooling assumed |
| a tokenizer other than Unigram, BPE or WordPiece; no `tokenizer.json` | | no maximum length: 512 tokens assumed |
| pooling other than mean, CLS or last token (max, weighted mean, mean of square roots) | | prompts guessed from the model family (E5, BGE English v1.5, Nomic, Arctic, mxbai) |
| a Dense projection after the pooling that the ONNX graph does not contain | | a Dense projection before the graph was read |
| weight files the graph names that are not next to it; a file without checksum; a gated repository without access | | Optimum O4 (fp16 GPU fusions); an int8 export for an instruction set this CPU lacks; ARM64 exports on x64 |
| download limit (`ContextIndex:Chat:MaxDownloadBytes`), free disk space, memory while embedding (weights + activations of the parallel workers) | | memory above 60 % of what is available; a license that is not standard permissive |

Facts are shown as well: normalization (ContextIndex L2-normalizes every vector; for cosine ranking this changes nothing), where the
file runs best (int8 on the CPU; fp16 and q4f16 on the GPU, DirectML on Windows), the license (a conversion that declares none shows its
base model's license as a hint; the acceptance is still required). Below the checks, the same hardware block as for catalog models
("Hardware: CPU or GPU") says where the file can run on this machine: the CPU with the memory it needs, every detected GPU with the GPU
memory it needs or why not, and where it would run with the current default.

**Download.** An incompatible file cannot be downloaded (UI and API refuse it with the reasons). A license that is not a standard
permissive one must be accepted (audited `model.hf-license-accepted`). The ONNX file, its external weights and `tokenizer.json` are
downloaded from the pinned commit with the same transport rules as other model downloads: HTTPS to the allowed download hosts
(`ContextIndex:Chat:AllowedDownloadHosts`, default Hugging Face and its CDN), public addresses only, redirects checked hop by hop, the
Hugging Face access token (stored for gated repositories under Local AI models › Access tokens) only to huggingface.co; with
`ContextIndex:Models:DownloadBaseUrl` the files come from that mirror and every hop must stay on it. Sizes and checksums are verified;
*Cancel* keeps verified and partial files and *Resume* continues with a range request. The files are installed atomically into
`<data>/models/<id>/` with `contextindex-hf.json` (repository, file, pinned commit, checksums, pooling, prompts, dimensions, license
acceptance). A **trial inference** on the CPU (one short text) must then succeed and confirms the vector size; otherwise the model is
removed again and the reason is shown.

**Like a catalog model.** Installed models are read from their manifests at every start: *Use this model*, the profile editor and the
projects' model choice offer them, *Verify* recomputes the SHA-256 of every file, *Delete files* removes them (audited
`model.hf-deleted`). The model id is `hf-<name>-<precision>-<8 hex characters of SHA-256("org/name/path@commit")>` and the profile's
revision marker is the commit, so the model key names repository, file and commit: a newer commit or another file is another model
and switching to it re-embeds like any model change. The embedding hardware treats them like catalog models: half-precision files are
made for the GPU (*Automatic* places them there), the Hardware tab and the per-profile device choice list them with the same gating
(GPU memory, build, configuration). Query and passage prefixes of profiles hold up to 256 characters (migration `EmbeddingPrefixLength`;
before, PostgreSQL stored 64, too short for the Qwen3-Embedding instruction). `contextindex models list` lists the installed models with
their repository, commit and file; they are installed through the web UI or the HTTP API.

**HTTP API** (administrators): `GET /api/v1/admin/models/huggingface/search`, `GET /api/v1/admin/models/huggingface/repository`
(details and the check of one file), `GET/POST /api/v1/admin/models/huggingface/downloads`, `DELETE
/api/v1/admin/models/huggingface/downloads/{id}` (cancel, `discard=true` deletes the partial files),
`GET /api/v1/admin/models/huggingface/installed`, `DELETE /api/v1/admin/models/huggingface/installed/{id}`.

**Checked against huggingface.co** (November 2026, this machine: x64 with AVX-512 VNNI): `sentence-transformers/all-MiniLM-L6-v2`
(`onnx/model_qint8_avx512_vnni.onnx`, WordPiece, mean, 384 dimensions, 256 tokens), `Xenova/bge-small-en-v1.5`
(`onnx/model_int8.onnx`, WordPiece, CLS pooling from the base model `BAAI/bge-small-en-v1.5`, the BGE query instruction; the repository
declares no license, so it must be accepted) and `intfloat/multilingual-e5-small` (`onnx/model_qint8_avx512_vnni.onnx`, Unigram, mean,
`query: ` / `passage: `) were compatible, downloaded, verified and passed the trial inference. `nomic-ai/nomic-embed-text-v1.5` and
`jinaai/jina-embeddings-v2-small-en` check as compatible; `EIDORA/MiniLM_L6_v2_Text` is refused (no `tokenizer.json`, the ONNX output is
`embedding`, not token states).

## Licenses

ContextIndex does not ship model weights. multilingual-e5-small and BGE-M3 are MIT-licensed, Qwen3-Embedding-0.6B and Snowflake
Arctic Embed L v2.0 are Apache-2.0. **EmbeddingGemma** is provided under the [Gemma Terms of Use](https://ai.google.dev/gemma/terms)
and the [Gemma Prohibited Use Policy](https://ai.google.dev/gemma/prohibited_use_policy): the models page shows the license and
downloads the model only after an administrator ticks the acceptance box; the CLI and the API require `--accept-license` /
`acceptLicense=true`. Every acceptance is recorded in the audit log (`model.license-accepted`).

## Hardware: CPU or GPU

Local (ONNX) models run on the CPU or on a GPU where the system allows it without extra installations:

| System | GPU embeddings |
|---|---|
| Windows 11 | DirectML (the Windows release archives), any DirectX 12 GPU; the DirectML of Windows is used |
| Windows 10 (and Windows 11 versions with a DirectML older than 1.14.0) | DirectML after installing Microsoft's DirectML redistributable from the Hardware tab (download from nuget.org, checked against the catalog's SHA-512, license shown and accepted; kept in the data directory); until then the CPU |
| macOS on Apple Silicon | CoreML (*Apple GPU / Neural Engine*), when an administrator chooses it; **not verified on real hardware yet**, any failure falls back to the CPU |
| Linux, Intel Macs, the container | the CPU only (a GPU would need CUDA, which needs extra installations and is not included) |

**Administration → Embedding models → Hardware**
sets a default for all local models (*Automatic*, *CPU* or one GPU) and, per embedding profile, its own choice; it lists the
detected GPUs with their DirectML adapter and chat (Vulkan) device (on a Mac the CoreML device), the DirectML library in use, where
each profile's model will run (with the reason when not on a GPU) and where the loaded model runs now. Options that cannot work here
are disabled with the reason; half-precision (fp16) models are never put on an integrated GPU of Windows (one batch can exceed Windows'
GPU timeout and reset the GPU), int8 models can use it with a warning; each catalog model
also shows, before its download, where it could run on this machine (CPU memory, GPU memory needed per GPU). Changes apply
without a restart. Details: [CONFIGURATION.md](CONFIGURATION.md#gpu-acceleration).

**Live usage.** The same tab (section *Live usage*) and every catalog card of a model in use show live whether a profile is indexing
(with its projects, their combined progress and time left) or answering search queries, where its model runs (the GPU with its vendor's
name, the CPU, or its own server), the load and memory of that GPU, the process's CPU and memory, and the database write speed of the
projects indexing with it; values a system cannot provide say so. Details: [MODEL-LIVE-USAGE.md](MODEL-LIVE-USAGE.md).

Measured on one laptop (Ryzen AI 9 HX 370 with 12 inference threads, RTX 5080 Laptop GPU, Radeon 890M; 774 passages of 1,000
characters from this repository's docs; other programs were running, so expect ±20 % between runs;
`OnnxAccelerationTests.Measure_cpu_and_gpu_throughput` repeats it):

| Model | CPU | RTX 5080 (DirectML) | Radeon 890M (DirectML) |
|---|---|---|---|
| multilingual-e5-small int8 | 46–57 chunks/s | 146–160 chunks/s | 12–13 chunks/s |
| multilingual-e5-small fp16 | 25–32 chunks/s | 320–470 chunks/s | GPU reset ("GPU will not respond") on full batches; therefore not allowed |

The int8 models are made for the CPU; a fast discrete GPU still runs them about 3× faster, an integrated GPU about 4× slower. The
fp16 model is the one *Automatic* puts on a discrete GPU (10–15× the CPU here; the int8 model on the DirectML build's CPU path measured within 10 % of the CPU build). A GPU that fails during embedding is not used
again for that model until its hardware choice changes; the embedding continues on the CPU.

## Expected indexing speed

Every catalog model card and the **Hardware** tab show how fast a local model is expected to embed on this machine: chunks per
second on the CPU and on each GPU, the time for a typical project (the average chunk count of this installation's indexed
projects, or an example of 10,000 chunks when none is indexed yet) and the fastest device. A GPU that cannot run the model here
(no DirectML or CoreML in the build, Linux, a DirectML older than 1.14.0, `Embeddings:Acceleration = Cpu`, too little GPU memory, an
fp16 model on an integrated GPU) shows *not available* with the
reason instead of a speed. The Hardware tab lists every local profile with the device its model is to run on, the speed expected
there, the speed measured there while indexing, and a faster device when there is one. Every number carries its confidence;
estimates are marked "≈" and are never shown as measurements:

| Confidence | Meaning |
|---|---|
| *Measured here* | Measured on this machine with this model on this device while indexing (at least 200 chunks; on the CPU with the current thread count). |
| *Estimated* | From a reference measurement of this model on the same kind of device (the catalog's CPU measurement, or the GPU measurements in the table above for the same GPU vendor and kind), scaled to this machine; or calibrated by models of the same precision measured on this device here. |
| *Rough estimate* | From the model's size and the kind of device: a model nobody measured (a Hugging Face model) or a GPU class without a reference measurement. |

**The estimate.** CPU: `reference × threads / 12 × isa`. The reference is the catalog's measured throughput (24 logical processors,
12 workers, AVX-512); *threads* are the CPU threads that embed while indexing (one per physical core, within the indexing CPU
budget of Administration → Settings); *isa* is 1 for AVX-512, 0.9 for AVX2 with VNNI, 0.7 (int8) or 0.85 (other precisions) for AVX2,
0.7 for ARM64 and 0.4 without AVX2. A model without a reference gets `65.9 × precision / (weights / 118 M)^1.2`: scaled from
multilingual-e5-small int8 (65.9 chunks/s, 118 M weights) by its weights (the exponent fits the catalog's int8 and fp32
measurements within 10–25 %) and its precision on the CPU (int8 1, 4-bit 0.8, fp16 0.55, fp32 0.38: measured ratios). Weights that
are not known come from the file size (bytes per weight of the precision), else from the dimensions.

GPU (DirectML): `400 × class × precision / work`, anchored on the fp16 model on the RTX 5080 Laptop GPU (320–470 chunks/s). *class*
is the vendor (NVIDIA 1, AMD 0.7, Intel and others 0.5) times the video memory (≥ 20 GB 1.3, ≥ 15 GB 1, ≥ 11 GB 0.8, ≥ 7 GB 0.55,
≥ 3.5 GB 0.35, less 0.2) for discrete GPUs, and 0.082 (AMD; others 0.057) for integrated ones (the Radeon 890M: 12–13 chunks/s with
int8). *precision* on the GPU is fp16 1, fp32 0.5, int8 0.38 (DirectML dequantizes int8: 146–160 chunks/s on the RTX 5080), 4-bit
0.3. *work* is the model's cost relative to multilingual-e5-small at the same precision (from its CPU reference, else from its
weights). These classes are coarse: DXGI reports no compute performance, so two GPUs with the same memory can differ a lot.

**Measurements correct the estimate.** The built-in provider reports every indexing call of at least eight texts (the texts, their
tokens, the device and the wall time; one timestamp per call, no work per text; queries are not measured). The sums are kept in
memory and stored every five minutes in the management database (`ci_settings` key `embedding-speed`, per machine under a hash of
its name, so servers that share the database keep their own); recent calls count more (beyond 20,000 chunks older sums are scaled
down) and a CPU measurement restarts when the indexing thread count changes. A model measured on a device shows the measurement;
the models measured on a device also calibrate the estimates of the other models there (geometric mean of measured / estimated,
limited to 0.25–4). The time per call includes everything an indexing run waits for while embedding, including other runs that
share the indexing CPU budget, so it is the speed indexing really reaches, not the model's peak.

**API.** `GET /api/v1/admin/embedding-speed` returns the speed of every catalog model and local profile;
`GET /api/v1/admin/embedding-speed/estimate?model=…` the speed of one model: a catalog or installed model by its id, or a model
described by `parameters`, `bytes`, `precision` and `dimensions` (a Hugging Face search result; a rough estimate). Nothing is
downloaded or contacted. The Hugging Face search shows a one-line rough estimate per result (its fastest device, from the parameter
count and the first export by precision), the check of a file and every installed Hugging Face model the full block; they use
`EmbeddingSpeedEstimate` with a model description (`EmbeddingSpeedModel.Describe`, or `EmbeddingSpeedModel.Find` for an installed model).
An installed Hugging Face model stays a rough estimate until indexing measures it here.

## Servers instead of the built-in provider

For GPU servers or models outside the catalog, create a profile with the **Ollama** provider (e.g. `bge-m3`,
`nomic-embed-text`) or an **OpenAI-compatible** server (LM Studio, llama.cpp `--embedding`, vLLM, text-embeddings-inference).
Endpoints must be on loopback unless "allow remote endpoint" is set for the profile, so that source text never leaves the
machine unintentionally. Set the query/passage prefixes the model expects (e.g. `query: ` / `passage: ` for E5 models).

## How the built-in provider handles the models

* **Tokenizers** are read from the model's `tokenizer.json`: the SentencePiece Unigram tokenizer of the XLM-RoBERTa family
  (multilingual-e5, BGE-M3, Arctic Embed), a BPE tokenizer for Gemma (SentencePiece BPE with byte fallback) and Qwen (byte-level
  BPE) and the WordPiece tokenizer of the BERT family (bge, MiniLM, gte, Nomic, Jina v2; BERT normalizer and pre-tokenizer, `##`
  continuations, `[CLS]` … `[SEP]`). All are verified against the reference implementation (Hugging Face `tokenizers`) with golden
  token ids.
* **Pooling** comes from the catalog (models from Hugging Face: from their manifest): mean pooling (E5), first token / CLS (BGE-M3, Arctic), last token (Qwen3, the appended
  end-of-text token) or the model's own `sentence_embedding` output (EmbeddingGemma, whose dense projection is part of the ONNX
  graph); vectors are L2-normalized after an optional Matryoshka truncation. Decoder exports with a key/value cache (Qwen3) get
  position ids and empty past states; weights in external data files are loaded from the model folder.
* Every catalog model reproduces the vectors of a reference pipeline (ONNX Runtime for Python with the model card's pooling)
  with a cosine similarity above 0.998 (`CatalogModelInferenceTests`).
* EmbeddingGemma uses the 4-bit export: the int8 export (`model_quantized.onnx`) dequantizes the complete 262k-token embedding
  table in every inference — about 0.8 GB of memory per concurrent text and a third of the throughput on the CPU.
