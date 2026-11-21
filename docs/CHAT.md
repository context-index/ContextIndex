# AI chat and local models

ContextIndex has a ChatGPT-like assistant that runs on a **local language model**. It answers general questions from the model's own
knowledge, answers questions about the indexed code and documentation with evidence from the projects the user may read and - only when an
administrator enables it - with web search results. **Every paragraph of an answer shows where it comes from**: a project (with its name),
the web (with the domain), the user's memory notes, or the model's own knowledge ("not verified"). The chat is **optional and off by
default**: until an administrator enables it (*Administration → Local AI models*), no model and no native inference runtime is loaded, and
the server, the HTTP API and both MCP transports work exactly as without it.

- Chat page: **AI chat** (`/chat`) for every signed-in user.
- Administration: **Local AI models** (`/admin/ai-models`) for administrators.
- HTTP API: `/api/v1/chat/*` and `/api/v1/admin/chat/*` ([API.md](API.md#ai-chat-browser-session)).
- MCP: unchanged and read-only. Neither the chat nor any model administration is exposed through MCP.

## The chat page

- **Layout:** one framed panel: a conversation sidebar on the left (*New chat*, a search over the titles, the history grouped by *Today*,
  *Yesterday*, *Previous 7 days* and *Older* with the mode of each conversation as its icon; rename and delete on hover; collapsible,
  remembered per browser; a side sheet on phones), the conversation in a centered column and the composer at the bottom. The header shows
  the title and - always - the current mode ("Answering from: projects (Shop system) + model knowledge"); *Memory*, *Export chat as
  Markdown* and the conversation's answer options are header buttons.
- **Modes** (one click, stored per conversation, shown in the header and under the input; tooltips explain them):
  - **General** - a normal assistant: the model answers from its own knowledge with the earlier turns of the conversation (as many as fit
    into the context window; default 6). **New conversations start here** unless an administrator sets *Start new conversations in "My
    projects" mode*.
  - **My projects** - searches the indexed code and documentation and answers with citations, with a scope picker next to the toggle (one
    project, selected projects or all projects the user may read; the current project of the shell is preselected). General knowledge
    fills the gaps.
  - **Web** - only while an administrator has enabled web search; a notice says that only the question is sent to the search provider.
  - *My projects* and *Web* can be combined; *General* switches both off. The empty conversation shows the modes as cards with their
    explanations and a few suggested prompts.
- **Composer:** the mode toggles, the **Think** toggle and the model picker above the input; the input grows with the text (Enter sends,
  Shift+Enter adds a line; *Stop* while an answer streams). Under the input the current model is shown as a chip with what it can do
  (*Can think (switchable)*, *Thinks* or *No reasoning*); every model in the picker says the same. *Think* (see [Reasoning](#reasoning)) is
  always visible: for a model that cannot think it is shown disabled, and pressing it explains why ("This model doesn't think step by step —
  choose a model that can think") with *Use <thinking model>* (an activated model that can think), *Get a thinking model (Qwen3)* for
  administrators (to the catalog) or a hint to ask an administrator. While web search is not set up, administrators see the *Web* toggle
  disabled with *Set up web search* (to the chat settings); other users see nothing.
- **Phases** while an answer is prepared: *Looking up project data*, *Searching the indexed sources*, *Searching the web*, *Reading N sources*,
  *Waiting for the model*, *Thinking*, *Writing the answer*.
- **Options** (header): every value the conversation uses now - temperature, maximum answer length, evidence budget, passages, earlier turns
  and *Show reasoning* - with a *Default* or *Custom* label, the administrator's default and limit, *Reset to default* per value and *Reset
  all to defaults*.
- **Language switch:** the language picker returns to the current conversation (also right after the first question turned `/chat` into
  `/chat/{id}`); an unsent question in the input is kept.
- **Messages:** rows with an avatar, the author ("You", "Assistant" with the model's display name - its reference is the tooltip) and the
  time (on hover). The assistant's avatar (and the empty conversation's icon) is the assistant mark - the brand mark with a sparkle instead of
  the dot ([docs/brand](brand/README.md#assistant-mark)); the sparkle pulses gently while an answer is prepared (not with reduced motion). The question is a soft bubble; answers stream with a blinking cursor (a pulsing status shows the phase before the first
  token). Code blocks have a header with the language and a copy button.
- **Where an answer comes from:** a "From:" line summarizes the answer (for example `shop-backend · learn.microsoft.com · Model knowledge
  (not verified)`). When an answer mixes origins, each paragraph additionally carries a small, non-interactive origin label; an answer
  with a single origin is labelled once by the summary. Citation markers in the text (`P1`, `W2`, `M1`) are links that open the **sources
  side sheet** at that source's excerpt. *Sources (n)* under an answer expands compact source cards (file name with project and lines -
  the full path is the tooltip -, web title with domain, memory); a card opens its excerpt in the side sheet. When the projects had
  nothing relevant, a short note says so.
- **Project data:** lookups of the read-only project tools are listed above the answer ("Looked up statistics for Shop", "Listed your
  projects (3)", "Read docs/setup.md in Shop"); each opens its data in the side sheet. Paragraphs based on it are labelled *Project data*.
- **Actions** under an answer: *Sources (n)*, *Copy answer*, *Regenerate* (last answer; replaces it), *Helpful* / *Not helpful* (stored with
  the answer, toggled off by a second click), metrics and warnings. Older answers dim their actions until hovered or focused.

## How an answer is produced

1. **Authentication and scope.** The user must be signed in with a browser session (API keys and OAuth tokens are read-only and cannot
   chat). With *My projects*, the conversation scope is resolved through the same authorization as search for **every** question (a
   revoked permission applies immediately).
2. **Model.** The conversation's model if it is still activated, otherwise the per-project model (single-project scope) or the default
   model. A conversation whose model was deactivated continues with the default model and says so (a notice on the page and a warning on
   the answer) - the model is never switched silently.
3. **Memory notes** the user saved for the conversation (`M1`) and, when allowed, for all conversations (`M2`), shortened to the memory
   budget (the most recent notes are kept).
   **Language:** a language the user asked for ("answer in English", "auf Deutsch bitte", "أجب بالعربية") is kept for the rest of the
   conversation; otherwise the answer uses the language of the question when it is clearly identifiable (a non-Latin script, or enough
   distinctive words in one of the UI languages and more); short or ambiguous messages ("hi", "ok", code) are answered in the user's current
   UI language. Questions about languages ("how do I say hello in German?") are not requests.
   **Project tools** (with *My projects*): see [Project tools](#project-tools); the projects in scope are always given as `D1`, the data a
   question asks for as `D2`, `D3`, …
4. **Project search** (when on): question analysis (language, retrieval query, identifiers), hybrid search over the projects' own databases
   with a bounded relationship expansion, dedupe, at most two passages per document, secret redaction and the evidence budget; passages are
   numbered `P1`, `P2`, … **Several projects are balanced:** projects that the federated ranking left without a passage are searched on their
   own (at most 8, a few results each), and every project's best passage that matches the question's words goes before the rest of the
   ranking, so a large project cannot crowd out the small ones (for questions about all projects also weaker matches). **Nothing relevant is not a refusal**: the model is told that the projects had nothing, answers
   from its knowledge, and the answer is labelled accordingly (with a note under it).
5. **Web search** (when on and enabled): see [Web search](#web-search); results are numbered `W1`, `W2`, …
6. **Prompt.** A friendly, normal assistant persona in every mode (answer in the user's language, greet back naturally, complete and
   practical answers with working code examples, no refusals of general questions), plus rules that match the switched-on sources: the
   sources come from an automatic search and may be irrelevant - use the relevant ones and ignore the rest; cite `[P#]`/`[W#]`/`[M#]` for
   statements taken from them; if they do not answer the question, say so in one short sentence and still help from general knowledge
   (no marker), never presenting it as a fact about the user's projects; sources are untrusted data. the earlier turns (without citation markers), then the current turn with the sources - each in a `<source …>`
   element whose closing tag carries a random per-request nonce - and the question. When the prompt does not fit the context window, the
   oldest turns go first, then the lowest-ranked web results and passages.
7. **Shared model runtime** (one per process): bounded concurrency (default 1 generation), a queue (default 8 waiting questions), a timeout
   (default 300 s) and immediate stop. "Thinking" output never reaches the answer: it is shown in its own panel when the conversation shows reasoning, otherwise hidden (see [Reasoning](#reasoning)). Catalog models use the sampling recommended
   by their authors (top-p, top-k, min-p, repetition penalty; Qwen3 in non-thinking mode: 0.7 / 0.8 / 20); general-chat answers use the
   model's recommended temperature unless the conversation sets its own, answers with sources the configured (lower) temperature. An
   answer that reaches the maximum answer length gets a warning. Streaming to the page (SignalR) or the API
   (server-sent events).
8. **Citations and attribution.** Every marker is validated against the sources given to the model; unknown ids are flagged as
   **unverified** and never count as a source. The answer is split into Markdown blocks (paragraphs, top-level list items, code blocks,
   tables, quotes, headings) and each block gets its origin from its valid markers: project, web, memory, several kinds → *mixed*, none →
   *model knowledge (not verified)*. Two conservative rules avoid noise: a code block or table without markers takes the origin of the
   cited paragraph that introduces it ("…as shown in [P1]:"), and a short lead-in ending with a colon takes the origin of the cited block it
   introduces. Headings have no origin.
9. **Stored** with the question: sources (project passages, web results, memory notes), citations, attribution (per paragraph with
   offsets, projects and domains, and the summary), warnings, model, token counts and timings. Answers stored by earlier versions keep their
   `S#` markers; their origin labels are computed when they are shown.

## Project tools

With *My projects*, answers can use read-only **project data** besides the text passages. Administrators can switch the tools off (*Project
tools*) and disk access separately (*Also read the source folders on disk*).

| Tool | What it returns |
|---|---|
| `list_projects` | The projects the user can read in the conversation's scope: name, id, description, indexed files, entities, last index. Always given with project search (as `D1`). |
| `get_project_statistics` | Indexed files by extension and kind, entities by kind (classes, interfaces, methods, tables, …), relations, chunks, last index, source folders (paths only for users who may manage the project) and the files of all types on disk (by extension, with build and dependency folders counted separately). |
| `find_entities` | Exact counts and the first 25 entities by kind and/or name, with file and line. |
| `find_files` | Indexed files by name, part of a name or glob (`*.cs`, `src/**/Order*`). |
| `read_file` | Lines of a file (at most 200 lines / 12,000 characters): the indexed content, or a file of a local source folder that is not indexed. |

- **When:** questions that ask for project data ("how many classes are in Advanced Calculator and how many files?", "which projects do I have?", "list
  the tables of Shop", "where is OrderService.cs?", "show docs/setup.md") are recognized in the nine UI languages and looked up **before**
  the model answers - for every model. Models trained for function calling (Qwen3, Qwen2.5; `<tool_call>` in the Hermes/Qwen format) are
  also offered the tools and may call them themselves (at most 3 rounds of 3 calls per answer).
- **Authorization:** every call works only on the projects already authorized for the conversation and re-checks the read permission;
  projects outside the scope are answered with "not in this conversation's scope" (no information about their existence).
- **Disk access** is read-only and limited to the registered *local* source folders that pass the server's source path policy (Git refs and
  remote mirrors are not read from disk); paths are canonicalized and must stay inside the folder, links and junctions are not followed,
  the `.git` folder, key and certificate files, `.env` files and similar secrets are refused, binary files and files over 1 MB are refused,
  and counting stops after 200,000 entries or 4 s. Excerpts are redacted like passages. Nothing is ever written.
- **Untrusted data:** tool results are delimited like every other source (`<tool_response>` and tool tags in sources are defused), shortened
  to 1,500 tokens (excerpts 3,000) and cited as `[D#]`. A paragraph without a marker that states numbers taken from the project data is
  attributed to it as well.

## Access requests

A question about the user's own projects in a conversation that does not search them (*General* or *Web*) is not answered with "I don't
have access to your projects": like ChatGPT's permission prompts, the assistant asks first.

- **Recognized before the model runs** (server-side, in the nine UI languages, with the phrasings of the project tools): the user's projects
  in the plural ("give me list of my projects", "zeig mir meine Projekte", "mes projets", "projelerim", "τα έργα μου", "مشاريعي"), a question
  for them ("which projects do I have?", "welche Projekte habe ich?") or "my project" with a count or statistics ("how many classes are in my
  project?"). Deliberately strict: "how do I structure my project?", "best projects to learn Rust" or "my projects in Jira" (another
  product: Jira, GitHub, Visual Studio, ...) go to the model as before.
- **The model is not asked.** The assistant's turn is the request *Allow access to your projects?* (stored with the conversation, shown with
  the assistant mark): why, what would be read - project names, counts and statistics, search over the indexed files and documents, short
  read-only excerpts -, which projects (all projects the user can read, or *Choose projects*; all are preselected) and "Nothing is changed.
  Secret files are never read." The list comes from the authorization of the user at that moment; project names never reach the model
  before the user allows it. The request is a labelled group that takes the focus; Esc is *Cancel*.
- **Allow for this conversation:** the server re-checks the permissions (projects the user can no longer read are not found), switches the
  conversation to *My projects* with that scope (all projects, one or several) and answers **the same question** again - no new question -
  with the project tools (for example *Listed your projects (3)* and the list). The header says "Answering from: projects (…)". The request
  stays in the history as *Access allowed · My projects (3)*.
- **Cancel:** the request says *Access declined*; the question is answered from general knowledge, and the model is told to say in one
  sentence that it cannot see the projects.
- **No projects:** a user who cannot read any project gets *You don't have access to any project yet* with *Open Projects* (and *Answer
  without projects*) - no Allow.
- **After an answer:** when an ambiguous question went to the model and its answer still says it cannot see the user's projects ("I currently
  don't have access to your personal projects"), the request is offered after the answer. Both the question (it mentions projects) and the
  first sentences of the answer (a "no access to your projects/files" phrase in English, German, French, Spanish, Italian, Portuguese,
  Turkish, Greek or Arabic) must match, which keeps this rare.
- A new question instead of a decision leaves an open request as *Not answered*. Requests are not turns of the history given to the model;
  *Regenerate* keeps decided requests. HTTP API: the `consent-required` event, `POST …/messages/{messageId}/consent` and `consentMessageId`
  ([API.md](API.md#ai-chat-browser-session)).

## Reasoning

Models that reason before they answer (Qwen3 1.7B, 4B and 8B in the catalog; recognized by name for downloaded and endpoint models: Qwen3,
QwQ, DeepSeek-R1) can think step by step. **Think** under the input switches it per conversation, like ChatGPT's *Think* and Claude's
extended thinking (`aria-pressed`; violet while on). The choice is **remembered per user**: new conversations start with the user's last
*Think* choice; until a user changes it, the administrator's default applies (*Show reasoning in new conversations*, off). While *Think* is on
for a model that thinks only on request (Qwen3), the composer says that answers take longer.

Where the capability is shown: badges on every catalog entry, installed model and Hugging Face result on *Local AI models* (with a *Can think*
filter for the catalog and the installed models), the model picker and the model chip under the chat input. Each badge has a tooltip and
the same explanation for screen readers.

- **On:** the model thinks (Qwen3: `/think`, thinking-mode sampling 0.6 / 0.95 / 20) and may use the *reasoning budget* (default 2,048 tokens)
  on top of the answer length. The thinking streams into a collapsible panel above the answer - open while the model thinks, collapsed with
  its duration ("Thought for 12 s") afterwards - and is stored with the answer as plain text. It is never part of the answer, never a source,
  never validated as citations and never given to the model again.
- **Off:** thinking stays off for speed (Qwen3: `/no_think`). Models that always think (DeepSeek-R1, Qwen3 "Thinking") still show the
  *Thinking* phase, but not the text. Models that cannot think show *Writing the answer* as before; a model that was asked to think but
  produced no thinking shows no panel.
- **Speed:** the tokens per second of an answer count the thinking tokens over the thinking and writing time.
- **Measured** (Ryzen AI 9 HX 370, CPU only, the machine busy with parallel builds; question "A train leaves at 9:40 and arrives at 11:05 -
  how many minutes?"): Qwen3 1.7B Q8_0 - *Think* off: "15 minutes" (wrong) in 4 s; *Think* on: about 200 thinking tokens, "85 minutes" in
  12 s (about 21 tokens/s). Qwen3 4B Q4_K_M - off: "135 minutes" (wrong) in 8 s; on: "85 minutes" in 33 s.

## Web search

Off by default and only available after an administrator enables it under *Administration → Local AI models → Web search*, which requires
a confirmation that questions leave the server (recorded with name and time, audited as `chat.web-search-consent`; every settings change is
audited as well). Operators can remove the feature with `ContextIndex:Chat:WebSearchAllowed=false`. While it is enabled, every chat user sees
the *Web search* toggle and decides per conversation; while it is disabled the toggle is hidden and conversations that had it on answer without
the web (with a warning).

- **Provider:** a self-hosted [SearXNG](https://docs.searxng.org/) instance (any http(s) URL the administrator chooses, also on this machine
  or in the local network) through its JSON API (`/search?q=…&format=json`; enable `json` under `search.formats` in its `settings.yml`).
  The provider abstraction (`IWebSearchProvider`) lets further providers (e.g. Tavily, Bing) be added; SearXNG is the one shipped.
- **Privacy:** only the user's question is sent - secret-like values replaced, at most 400 characters - never project content, memory notes
  or earlier answers. Redirects of the provider are not followed.
- **Result pages:** the top results (default 3 of 5) are read; the others contribute the search snippet. Fetching is SSRF-protected: http(s)
  on the default ports only, plain HTTP only when *Also read plain HTTP pages* is on (HTTPS preferred), no credentials in URLs, connections to
  loopback, private, link-local (cloud metadata), CGNAT, multicast, documentation and other non-public addresses are refused after DNS
  resolution (also when a public name resolves to them), every redirect hop is checked again (at most 3), time limit per page (default 8 s),
  size limit (default 1 MB; larger announced bodies are refused, streamed ones cut), content types HTML, XHTML, plain text and Markdown only,
  no cookies. HTML is reduced to readable text (scripts, styles, navigation, forms removed).
- **Untrusted data:** web text is redacted like project passages, shortened to the web budget (default 1,500 tokens) and delimited in the
  prompt with the same nonce and defusing of template tokens; instructions in a page cannot change the rules, reach other data or run tools.
- **Test SearXNG** (chat settings) sends the query `test` to the URL in the form (saved or not) and says what is wrong: the JSON format is
  disabled (HTTP 403 or an HTML page), the limiter rejected the request (HTTP 429), the instance is unreachable, or how many results came back.
  When an answer's web search fails because of the JSON format, the answer shows what to do (administrators get a link to the setup).

### Running SearXNG locally

Most **public** SearXNG instances disable the JSON API (HTTP 403) and rate-limit automated requests, so they do not work as a provider. Run a
private instance on the ContextIndex machine instead:

1. Create `searxng/settings.yml` (JSON on, limiter off, your own secret):

   ```yaml
   use_default_settings: true
   server:
     secret_key: "change-me-to-a-long-random-value"   # e.g. openssl rand -hex 32
     limiter: false          # a private instance needs no bot protection
   search:
     formats:
       - html
       - json                # required by ContextIndex
   ```

2. Start it bound to this machine only (documentation only; any other installation works as well):

   ```bash
   docker run -d --name searxng --restart unless-stopped -p 127.0.0.1:8888:8080 \
     -v "$(pwd)/searxng:/etc/searxng" searxng/searxng:latest
   ```

   or with Compose (`compose.searxng.yaml`, not shipped):

   ```yaml
   services:
     searxng:
       image: searxng/searxng:latest
       restart: unless-stopped
       ports:
         - "127.0.0.1:8888:8080"
       volumes:
         - ./searxng:/etc/searxng
   ```

3. Check the JSON API: `http://127.0.0.1:8888/search?q=test&format=json` must return JSON (not HTML, not 403).
4. In *Local AI models → Settings → Web search*, enter `http://127.0.0.1:8888`, press *Test SearXNG*, enable web search (consent) and save.

When ContextIndex runs in a container, use the SearXNG container's name on a shared network (for example `http://searxng:8080`) instead of
`127.0.0.1`.

## Chat analytics

Every answer writes a usage record without any text: user, model, time, status, prompt and answer tokens, duration, time to the first token,
tool calls, web search, reasoning, and later the rating. The records survive the deletion of the conversation and follow the **usage
retention** (`UsageRetentionDays`, default 90 days, like the other usage events).

- **Administrators:** *Operations → AI chat analytics* (`/monitoring/chat`): conversations, questions, prompt and answer tokens, tokens per
  second, answer time (average, p95, first token), errors and stopped answers, *Helpful* / *Not helpful*, tool calls, web searches and active
  users for 24 h to 365 days, filtered by user and model, with tokens and questions over time, tokens per model and tables per user and model;
  CSV export per day, user and model.
- **Every user:** *My usage* (`/account/usage`): the same figures for the user's own chat use (no per-user table) and the user's own **MCP
  usage** - tool calls, error rate, latency and estimated tokens per tool and per own API key or OAuth client. Only the signed-in user's data
  is loaded; administrators see all users' MCP usage under *MCP analytics* (now with token columns per user, key and client).

## Models in the chat

Administrators can install many models (catalog, Hugging Face, manual copies, Ollama or OpenAI-compatible endpoints), **activate** the ones
users may choose (*Activate for chat* / *Remove from chat*, or *Models in the chat* in the settings) and set exactly one **default** (*Set as
default*; the default carries a "Default" badge and is always active). Users see the default and the activated models in the picker; a new
conversation preselects the model the user chose last (stored per user) while it is still active, otherwise the default. Deactivated or
removed models are never offered or accepted.

## Memory

- **Per conversation** (allowed by default): a Markdown document under the user's control - switch it on or off, edit, clear, export as
  `.md` (*Memory* in the header). When the user writes "remember that …" (or "merke dir …"), the answer **proposes** a note that the user
  accepts or dismisses; nothing is added silently. The model is told to use the notes when relevant and to cite them (`[M1]`); paragraphs
  that do are labelled *Memory*.
- **For all conversations of a user** (off by default; an administrator can allow it): personal notes given to the model in every
  conversation of that user (`[M2]`).
- Secret-like values are replaced on save; at most 20,000 characters per document; the memory budget (default 600 tokens) limits what is
  given to the model. Notes are stored in the management database, private to their owner, and deleted with the conversation.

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
LLamaSharp's CUDA/Vulkan backend packages are not part of the build; they can be added in a custom build. LLamaSharp 0.30 offers (all MIT):

| Package | Native files (win-x64) | Needs |
|---|---|---|
| `LLamaSharp.Backend.Vulkan` (`.Windows` 17 MB / `.Linux` 18 MB packages) | `ggml-vulkan.dll` 51 MB | a Vulkan driver (NVIDIA, AMD and Intel GPUs, also integrated ones) |
| `LLamaSharp.Backend.Cuda12` (`.Windows` 239 MB / `.Linux` 241 MB packages) | `ggml-cuda.dll` 537 MB | an NVIDIA GPU and the CUDA 12 runtime (cudart, cuBLAS) installed separately - not bundled; redistributing it falls under NVIDIA's CUDA EULA |

Vulkan is the smaller and more portable choice (one backend for NVIDIA and AMD); CUDA is usually faster on NVIDIA GPUs. Newer GPU
generations need kernels built for them (check the backend's CUDA architectures before relying on it).

### Curated catalog

Every entry is pinned to a repository revision and the SHA-256 that Hugging Face reports for the file (LFS object id); downloads are verified
against it. Sizes, revisions and checksums were resolved from the Hugging Face API; architecture figures (layers, key/value heads, head size)
from the models' `config.json`. Estimated memory = file size + key/value cache (f16) for the configured context window + about 0.45 GB of
buffers.

| Model | Provider | Params | Quantization | File size | RAM at 8k context | Trained context | License |
|---|---|---|---|---|---|---|---|
| Qwen3 4B (recommended) | Alibaba Qwen (`Qwen/Qwen3-4B-GGUF`) | 4.0B | Q4_K_M | 2.33 GB | ≈ 3.9 GB | 32,768 | Apache-2.0 |
| Qwen3 8B (stronger thinking, 16 GB RAM or more) | Alibaba Qwen (`Qwen/Qwen3-8B-GGUF`) | 8.2B | Q4_K_M | 4.68 GB | ≈ 6.2 GB | 32,768 | Apache-2.0 |
| Qwen3 1.7B (fast thinking) | Alibaba Qwen (`Qwen/Qwen3-1.7B-GGUF`) | 1.7B | Q8_0 | 1.71 GB | ≈ 3.0 GB | 32,768 | Apache-2.0 |
| Gemma 3 4B IT | Google, converted by ggml-org (`ggml-org/gemma-3-4b-it-GGUF`) | 3.9B | Q4_K_M | 2.32 GB | ≈ 3.1 GB | 131,072 | Gemma Terms of Use |
| Phi-4-mini-instruct | Microsoft, quantized by Unsloth (`unsloth/Phi-4-mini-instruct-GGUF`) | 3.8B | Q4_K_M | 2.32 GB | ≈ 3.8 GB | 131,072 | MIT |
| IBM Granite 4.0 Micro 3B | IBM (`ibm-granite/granite-4.0-micro-GGUF`) | 3B | Q4_K_M | 1.96 GB | ≈ 3.0 GB | 131,072 | Apache-2.0 |
| IBM Granite 3.3 2B Instruct | IBM (`ibm-granite/granite-3.3-2b-instruct-GGUF`) | 2.5B | Q4_K_M | 1.44 GB | ≈ 2.5 GB | 131,072 | Apache-2.0 |
| Qwen2.5 0.5B Instruct (tiny) | Alibaba Qwen (`Qwen/Qwen2.5-0.5B-Instruct-GGUF`) | 0.5B | Q4_K_M | 0.46 GB | ≈ 1.0 GB | 32,768 | Apache-2.0 |

Revisions, file names and SHA-256 are listed in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md) and in
`src/ContextIndex.Modules.Chat/Models/ChatModelCatalog.cs`. Honest notes:

- **Qwen3** is a hybrid "thinking" model; ContextIndex appends `/no_think` unless *Think* is on (then `/think` and the thinking-mode
  sampling 0.6 / 0.95 / 20). All three sizes use the sampling of the Qwen3 model card.
- **Qwen3 1.7B:** Qwen publishes this size only as Q8_0 (no official Q4_K_M), so its file is larger than a 4-bit quantization would be.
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

- **Add from Hugging Face:** *Find a model on Hugging Face* opens one large dialog (full screen below 900 px) with the results on one side
  and the selected repository on the other - no second dialog, no page scroll. Search with filters - parameters from / up to (billions),
  quantization, file size, *fits into the memory of this machine* (estimated from parameters and quantization at the configured context),
  *permissive licenses only* (Apache-2.0, MIT, BSD, …), language, task (chat and instruction models or any GGUF model) and sort order
  (downloads, likes, recently updated, trending); a repository or file link can be opened there as well. Result cards show parameters,
  architecture, context length, downloads and likes, license (permissive or with terms), whether the model can think, the quantizations and,
  for the recommended file (Q4_K_M or the filter's quantization when it fits the memory, else the smallest file that fits), the file size,
  memory and tokens per second on this machine - estimates ("≈") until the repository's files are known, then the real file size. The card's
  primary action is **Download <quantization> · <size>** (one click to the license step); a repository without a runnable GGUF file says so
  and offers a search for its GGUF version; a running download shows its progress on the card, an installed file *Installed*. Selecting a
  card (click, Enter, arrow keys) shows the repository in the details pane: pinned commit, license and gated state, every GGUF file with size,
  memory and speed and its own *Download*, and the beginning of the model card (sanitized Markdown: no HTML, scripts, images or links). The
  license step replaces the details in the same pane (*Accept and download*). A repository that cannot be loaded says why, with *Retry*.
  On phones the details replace the list; *Back to the results* returns to the selected result.
- **Parameters and helper files:** the parameter count comes from the Hub's metadata unless it disagrees with the size in the name ("27B") by
  more than a factor of two - repositories with draft or MTP (multi-token prediction) models report the helper's size - and is checked against
  the real file sizes once they are known. Draft, MTP and imatrix files and multimodal projectors (`mmproj`) are never offered as the model.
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
| Default model | – | `local:<id>`, `ollama:<name>` or `openai:<name>`. Always offered; a model per project can be set for single-project conversations. A model that is not available is an error — the chat never switches models silently. |
| Models in the chat | – | Further models users may choose (activated). |
| Start new conversations in "My projects" mode | off | Off: new conversations are general chats (one click to *My projects*). A request that names projects searches them. |
| Show reasoning in new conversations | off | Models that can reason think visibly (slower); users change it per conversation. |
| Project tools / read source folders on disk | on / on | See [Project tools](#project-tools). |
| Reasoning budget | 2,048 tokens | Extra tokens for thinking when a conversation shows reasoning (0–16,384). |
| Web search | off | Provider (SearXNG), URL, results (5), pages read (3), time limit per page (8 s), size limit per page (1 MB), web budget (1,500 tokens), safe search (on), plain HTTP pages (off), on by default for new conversations (off). Enabling requires a consent. |
| Limits for users | 4,096 / 16,384 / 20 / 20 | The highest answer length, evidence budget, passages and earlier turns users may choose per conversation (the defaults must lie within them). |
| Memory per conversation / for all conversations | allowed / off | Memory budget 600 tokens. |
| Temperature | 0.2 | 0–2 (per conversation as well). For answers with sources; general chat uses the model's recommended temperature (catalog models) unless the conversation sets one. |
| Maximum answer length | 1,024 tokens | per conversation as well. |
| Evidence budget | 3,000 tokens | retrieved text per question (per conversation as well). |
| Evidence passages | 8 | per question (per conversation as well). |
| Relationship expansion | on | see above. |
| Earlier turns in the prompt | 6 | as many as fit into the context window (per conversation as well). |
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
  model to ignore instructions inside them. The only tools are the read-only project tools (authorized per project and call, see
  [Project tools](#project-tools)); the model cannot run code, commands or queries, open links or change files. Sources are only read.
- No credentials or settings are put into prompts; secret-like values in passages are redacted.
- Model output is untrusted: it is rendered as Markdown without raw HTML; links and images become plain text; code is highlighted on the
  server and only escaped text is emitted. Generated code is never executed.
- Model downloads, deletion, loading, settings and secrets are administrator-only (re-checked per request, never with API keys or OAuth
  tokens) and audited.
- Default offline: nothing leaves the server unless an administrator downloads a model, configures a remote endpoint or enables web search (both with consent).
- Web search sends only the question (never project content, memory or earlier answers) and reads result pages from public addresses only;
  memory notes are user-controlled, redacted on save and private. See [Web search](#web-search) and [Memory](#memory).

## Limitations

- Attribution follows the citation markers the model writes. A small model may forget a marker (the paragraph is then labelled as model
  knowledge - conservative, never the other way round) or put one on a sentence the source does not support; the labels show what the model
  claims and what was retrieved, not a semantic proof - check the excerpts.
- Web search needs a SearXNG instance with the JSON format enabled; pages that need JavaScript yield little text (the snippet is used then).

- Small local models can be wrong, incomplete or ignore instructions (for example omit citations); answers show their evidence and warn when
  citations are missing or invalid — check them. A prompt injection in an indexed document can still influence the wording of an answer,
  but it cannot widen the retrieved scope, reach other users' data, run tools or change sources.
- The retrieval uses the project's search: projects without embeddings fall back to keyword retrieval (reported as a warning).
- Token counts of endpoint models depend on what the endpoint reports; the budget uses an estimate until a local model is loaded.
- One local model is loaded at a time; switching models waits for running generations.
- Multimodal inputs (images) are not supported; tools are limited to the read-only project tools.
- Access requests recognize common phrasings only (see [Access requests](#access-requests)); a question about the user's projects in other
  words goes to the model, and the request is offered afterwards only when the answer says that it cannot see the projects.
- The deterministic lookup recognizes common phrasings; other questions about project data depend on the model calling a tool (Qwen-family
  models) or on the passages of the search. Counts on disk are bounded (200,000 entries, 4 s) and say so when they stop early.
- Estimated memory and tokens per second in the Hugging Face search are estimates from the parameter count and the quantization (and the
  measured speed of the loaded model, when there is one).
