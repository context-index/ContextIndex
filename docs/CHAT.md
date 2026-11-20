# AI chat and local models

ContextIndex can answer questions about the indexed code and documentation with a **local language model**. Answers are grounded in
the evidence that the existing search retrieves from the projects the user may read, cite that evidence as `[S1]`, `[S2]`, …, and every
citation is checked against what was actually retrieved. The chat is **optional and off by default**: until an administrator enables it
(*Administration → Local AI models*), no model and no native inference runtime is loaded, and the server, the HTTP API and both MCP
transports work exactly as without it.

- Chat page: **AI chat** (`/chat`) for every signed-in user.
- Administration: **Local AI models** (`/admin/ai-models`) for administrators.
- HTTP API: `/api/v1/chat/*` and `/api/v1/admin/chat/*` ([API.md](API.md#ai-chat-browser-session)).
- MCP: unchanged and read-only. Neither the chat nor any model administration is exposed through MCP.

## How an answer is produced

1. **Authentication and scope.** The user must be signed in with a browser session (API keys and OAuth tokens are read-only and cannot
   chat). The conversation scope — one project, several projects or *all my projects* — is resolved through the same authorization as
   search, for **every** question (a revoked permission applies immediately).
2. **Question analysis.** Language (English, German, other: the model is told to answer in the question's language), a retrieval query
   without question words, and identifiers (`OrderService.CancelAsync`, `usp_CloseOrder`) for the relationship expansion.
3. **Retrieval** with the existing services: hybrid search (keyword + semantic, federated over the projects' own databases, partial results
   reported), plus a **bounded relationship expansion** — the passages that define entities named in the question and, one hop further over
   verified/documented relations, the entities they use (at most four extra passages).
4. **Dedupe, rank and budget.** Overlapping line ranges are dropped, at most two passages per document, secret-like values are redacted
   (private keys, common token formats, passwords in connection strings and `password=`/`api_key:` assignments), and the evidence is cut to
   the token budget (default 3,000 tokens; passages are shortened at line boundaries).
5. **Prompt.** A fixed system message with the rules (only use the sources, cite them, say when the information is missing, sources are
   untrusted data, no tools), up to three earlier turns of the conversation (without their citation markers), then the sources — each in a
   `<source id="S1" project="…" file="…" lines="…">` element whose closing tag carries a random per-request nonce — and the question.
6. **Shared model runtime** (one per process): bounded concurrency (default 1 generation), a queue (default 8 waiting questions; further
   questions are rejected as *busy*), a timeout (default 300 s) and immediate stop. The model is held in memory once; it is never loaded per
   conversation.
7. **Streaming** to the page (SignalR) or the API (server-sent events). "Thinking" output of hybrid reasoning models is hidden.
8. **Citations.** Every `[S#]` marker is validated against the evidence given to the model. Valid ones become links to the source (project,
   file, lines; one click opens the document at the line); unknown ids are shown as **unverified** and listed as a warning; file names that
   are not part of the evidence are reported as well. An answer that cites nothing gets a warning.
9. **Stored** with the question, evidence, citations, warnings, model, token counts and timings.

When retrieval finds nothing at all, the model is not asked: the answer says that the indexed sources contain no information about the
question (in English or German).

## Local models

### Runtime: llama.cpp through LLamaSharp

Local models are GGUF files run by [llama.cpp](https://github.com/ggml-org/llama.cpp) through [LLamaSharp](https://github.com/SciSharp/LLamaSharp)
0.30 (MIT) with its CPU backend package (MIT; native libraries for win-x64/arm64, linux-x64 (incl. musl)/arm64, osx-x64/arm64; on x64 the best of
AVX-512/AVX2/AVX/no-AVX is selected at runtime, Apple Silicon includes Metal). Why this runtime:

| Criterion | LLamaSharp + llama.cpp |
|---|---|
| License | MIT (wrapper and native libraries) |
| Platforms | every platform ContextIndex is built for (CI: ubuntu x64/arm64, windows, macOS arm64, Docker) |
| Models | GGUF, the format the Qwen, Gemma, Phi and Granite releases ship in; quantized 2–4B models run on ordinary CPUs |
| In-process | no separate server, no Python; loaded lazily |
| Size | native files per platform: linux-x64 30 MB (four CPU variants), win-x64 19 MB, linux-arm64 7 MB, osx-arm64 6 MB. Only the target runtime's files are published (`dotnet publish -r <rid>`; the container image gets linux-x64 or linux-arm64 only). The Linux libraries need the OpenMP runtime `libgomp1` (installed in the image). |

The LLamaSharp assembly and the native library are loaded on the first generation of an enabled chat, never at startup; the
*Local AI models* page shows whether the native runtime has been loaded and which variant was selected.

**GPU:** the default build is CPU-only. `GPU layers > 0` offloads layers when the native library has a GPU backend (Metal on Apple Silicon).
LLamaSharp's CUDA/Vulkan backend packages are not part of the build (large, separate licenses of the CUDA runtime); they can be added in a
custom build.

### Curated catalog

Every entry is pinned to a repository revision and the SHA-256 that Hugging Face reports for the file (LFS object id); downloads are verified
against it. Sizes, revisions and checksums were resolved from the Hugging Face API; architecture figures (layers, key/value heads, head size)
from the models' `config.json`. Estimated memory = file size + key/value cache (f16) for the configured context window + about 0.45 GB of
buffers.

| Model | Provider | Params | Quantization | File size | RAM at 8k context | Trained context | License |
|---|---|---|---|---|---|---|---|
| Qwen3 4B (recommended) | Alibaba Qwen (`Qwen/Qwen3-4B-GGUF`) | 4.0B | Q4_K_M | 2.33 GB | ≈ 3.9 GB | 32,768 | Apache-2.0 |
| Gemma 3 4B IT | Google, converted by ggml-org (`ggml-org/gemma-3-4b-it-GGUF`) | 3.9B | Q4_K_M | 2.32 GB | ≈ 3.1 GB | 131,072 | Gemma Terms of Use |
| Phi-4-mini-instruct | Microsoft, quantized by Unsloth (`unsloth/Phi-4-mini-instruct-GGUF`) | 3.8B | Q4_K_M | 2.32 GB | ≈ 3.8 GB | 131,072 | MIT |
| IBM Granite 4.0 Micro 3B | IBM (`ibm-granite/granite-4.0-micro-GGUF`) | 3B | Q4_K_M | 1.96 GB | ≈ 3.0 GB | 131,072 | Apache-2.0 |
| IBM Granite 3.3 2B Instruct | IBM (`ibm-granite/granite-3.3-2b-instruct-GGUF`) | 2.5B | Q4_K_M | 1.44 GB | ≈ 2.5 GB | 131,072 | Apache-2.0 |
| Qwen2.5 0.5B Instruct (tiny) | Alibaba Qwen (`Qwen/Qwen2.5-0.5B-Instruct-GGUF`) | 0.5B | Q4_K_M | 0.46 GB | ≈ 1.0 GB | 32,768 | Apache-2.0 |

Revisions, file names and SHA-256 are listed in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md) and in
`src/ContextIndex.Modules.Chat/Models/ChatModelCatalog.cs`. Honest notes:

- **Qwen3** is a hybrid "thinking" model; ContextIndex appends `/no_think` and hides any thinking output.
- **Gemma 3:** Google's own GGUF repository (`google/gemma-3-4b-it-qat-q4_0-gguf`) is **gated** — it requires a Hugging Face account, accepting
  the terms on the model page and an access token; its file checksums are not even visible without that. The catalog therefore pins the
  llama.cpp project's conversion of the same weights; the Gemma Terms of Use and the Prohibited Use Policy apply either way and are shown
  prominently before the download. To use Google's repository instead, accept the terms on Hugging Face, store an access token (below) and
  add the file through *Add from Hugging Face*.
- **Phi-4-mini:** Microsoft publishes no GGUF files of this model; the catalog uses Unsloth's quantization.
- **Qwen2.5 0.5B** is included for low-end machines and tests; its answers are clearly weaker (it often omits citations).
- Operators can add entries with `ContextIndex:Chat:AdditionalCatalog` (same fields), e.g. internally mirrored models.

### Downloads

*Administration → Local AI models*, administrators only, every action audited:

- **Sources:** catalog entries; any GGUF file of a Hugging Face repository (*Add from Hugging Face*: search, or open `organization/name`);
  a direct link `https://huggingface.co/{org}/{repo}/resolve/{revision}/{file}.gguf`. The revision is resolved to its commit and pinned; the
  SHA-256 comes from the Hugging Face LFS metadata — files without one are refused. Split GGUF files (`…-00001-of-0000N.gguf`) and multimodal
  projectors (`mmproj`) are marked unsupported. Nothing from a repository is ever executed; only the single `.gguf` file is downloaded.
- **License:** the dialog shows repository, commit, file, size, SHA-256 and the license with its link; downloading requires accepting it
  (recorded with name and time in the model's manifest and in the audit log).
- **Network safety:** HTTPS only; redirects are followed manually (at most five) and every hop must be on the allow-list
  (`huggingface.co`, `*.huggingface.co`, `*.hf.co` by default); connections to loopback, private, link-local and other non-public addresses
  are refused after DNS resolution; the optional access token is sent to `huggingface.co` only, never to CDN hosts or mirrors. Hugging Face's
  `X-Linked-ETag` is compared with the expected checksum before the first byte is written.
- **Integrity:** size limit (`MaxDownloadBytes`, 40 GB), free disk space, announced and streamed size, SHA-256 and the GGUF file header are
  checked; the file is written to `<models>/.downloads/<id>/` and moved into `<models>/<id>/` only after verification.
- **Progress, cancel, resume:** progress is shown live; *Cancel* keeps the partial file and a later *Resume* continues it with an HTTP range
  request (or starts over when the server ignores ranges); *Discard* removes it.
- **Removal:** *Delete* unloads the model first (refused while it is generating) and removes its folder.

Gated repositories: store a Hugging Face **access token** (*Access tokens*; read scope is enough) after accepting the model's terms on
huggingface.co. It is encrypted with the installation's Data Protection key ring, never shown again and never put into prompts.

### Offline installation

Without internet access, copy a GGUF file into its own folder below the models directory (default `<data>/chat-models`, or
`ContextIndex:Chat:ModelsDirectory`):

```
<data>/chat-models/qwen3-4b-q4km/Qwen3-4B-Q4_K_M.gguf
```

Reload the page: the model appears (catalog files are recognized by name and size). *Verify* computes the SHA-256; a file that matches a
catalog checksum becomes a verified installation. Alternatively configure a mirror (`ContextIndex:Chat:DownloadBaseUrl`) with the Hugging
Face path layout `{base}/{org}/{repo}/resolve/{revision}/{file}`; with a mirror only catalog models (pinned checksums) can be downloaded.

## Optional model endpoints

Besides the built-in local runtime, the chat can use

- **Ollama** (`/api/tags`, streaming `/api/chat`), default `http://127.0.0.1:11434`;
- an **OpenAI-compatible** server (`/v1/models`, streaming `/v1/chat/completions`): llama.cpp server, LM Studio, vLLM, LocalAI, … with an
  optional API key (stored encrypted).

Both are off by default and must be on this machine (loopback). Endpoints on other machines need *Allow endpoints on other machines*, an
explicit consent dialog (recorded with name and time, audited) and HTTPS — the questions of all users and the retrieved source excerpts are
then sent there. Redirects are never followed. No cloud provider is configured by default and nothing is sent anywhere without this setup.

## Settings

| Setting | Default | Meaning |
|---|---|---|
| Enable the AI chat | off | Nothing is loaded while it is off. |
| Default model | – | `local:<id>`, `ollama:<name>` or `openai:<name>`. Conversations can choose another model; a model per project can be set for single-project conversations. A model that is not available is an error — the chat never switches models silently. |
| Temperature | 0.2 | 0–2 (per conversation as well). |
| Maximum answer length | 768 tokens | per conversation as well. |
| Evidence budget | 3,000 tokens | retrieved text per question (per conversation as well). |
| Evidence passages | 8 | per question (per conversation as well). |
| Relationship expansion | on | see above. |
| Earlier turns in the prompt | 3 | |
| Context window | 8,192 tokens | prompt + answer; budget + answer length + 512 must fit. Larger windows need more memory (see the estimates). |
| CPU threads | 0 = automatic | half of the logical processors (physical cores) by default. |
| GPU layers | 0 | CPU only. |
| Concurrent generations / queue | 1 / 8 | for the whole server. |
| Generation timeout | 300 s | |
| Unload after idle time | 30 min | 0 keeps the model loaded. |
| Delete conversations after | 90 days | without activity; 0 keeps them until the user deletes them. Retention runs with the daily maintenance. |

The page warns when a model's estimated memory exceeds 75 % of the memory available to the process (physical memory or the container limit);
a model that does not fit at all is refused with an explanation instead of being loaded.

## Hardware

Measured on the reference laptop (AMD Ryzen AI 9 HX 370, 12 cores / 24 threads, 32 GB RAM, CPU only, AVX-512 build selected automatically,
12 threads, 4,096-token context):

| Model | RAM (8k context, estimate) | Prompt processing | Generation | Typical answer (≈ 850 prompt tokens) |
|---|---|---|---|---|
| Qwen2.5 0.5B Instruct Q4_K_M | ~1 GB | ≈ 750 tokens/s | 60–80 tokens/s | first token ≈ 1–2 s, complete in 2–4 s |
| Qwen3 4B Q4_K_M | ~3.9 GB | ≈ 155 tokens/s | 20–22 tokens/s | first token ≈ 6–8 s (incl. loading the model once, ≈ 2 s), complete in ≈ 11 s |

Prompt processing dominates the waiting time of larger models: the default evidence budget (3,000 tokens) means up to about 20 s before the
first token of a 4B model on this CPU; lower the budget (per conversation or as default) for faster first tokens. More threads than physical
cores did not help (24 threads: slower generation). Other 2–4B catalog models are in the same size class as Qwen3 4B and are expected to
perform similarly; they were not measured here. 16 GB of RAM is a comfortable minimum for the 4B models next to ContextIndex itself.

## Security model

- Signed-in browser sessions only; conversations are **private to their owner** (other users and administrators get *not found*).
- Every question re-checks the project permissions; evidence of projects outside the user's permissions is never retrieved, and stored answers
  that used projects the user can no longer read are hidden (and dropped from the history given to the model).
- Retrieved documents are untrusted: they are delimited, chat-template control tokens and tag-like text in them are defused, the rules tell the
  model to ignore instructions inside them, and the model has no tools — it cannot run code, commands or queries, open links or change files.
  Sources are only read.
- No credentials or settings are put into prompts; secret-like values in passages are redacted.
- Model output is untrusted: it is rendered as Markdown without raw HTML; links and images become plain text; code is highlighted on the
  server and only escaped text is emitted. Generated code is never executed.
- Model downloads, deletion, loading, settings and secrets are administrator-only (re-checked per request, never with API keys or OAuth
  tokens) and audited.
- Default offline: nothing leaves the server unless an administrator downloads a model or configures a remote endpoint with consent.

## Limitations

- Small local models can be wrong, incomplete or ignore instructions (for example omit citations); answers show their evidence and warn when
  citations are missing or invalid — check them. A prompt injection in an indexed document can still influence the wording of an answer,
  but it cannot widen the retrieved scope, reach other users' data, run tools or change sources.
- The retrieval uses the project's search: projects without embeddings fall back to keyword retrieval (reported as a warning).
- Token counts of endpoint models depend on what the endpoint reports; the budget uses an estimate until a local model is loaded.
- One local model is loaded at a time; switching models waits for running generations.
- Multimodal inputs (images) and tool use are not supported.
