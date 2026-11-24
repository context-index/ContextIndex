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
  Shift+Enter adds a line; *Stop* while an answer streams). Under the input the current model is shown as a chip with what it can do as
  icons (a filled lightbulb while it thinks - Think on, or a model that always thinks -, an outline lightbulb while Think is off, none for a
  model that cannot think; a wrench for the project tools; each with a tooltip and its words for screen readers); the picker uses the same
  icons (see [The model picker](#the-model-picker)). *Think* (see [Reasoning](#reasoning)) is
  always visible: for a model that cannot think it is shown disabled, and pressing it explains why ("This model doesn't think step by step —
  choose a model that can think") with *Use <thinking model>* (an activated model that can think), *Get a thinking model (Qwen3)* for
  administrators (to the catalog) or a hint to ask an administrator. While web search is not set up, administrators see the *Web* toggle
  disabled with *Set up web search* (to the chat settings); other users see nothing.
- **Phases** while an answer is prepared: *Looking up project data*, *Searching the indexed sources*, *Searching the web*, *Reading N sources*,
  *Waiting for the model*, *Thinking*, *Writing the answer*.
- **Options** (header): every value the conversation uses now - temperature, maximum answer length, evidence budget, passages, earlier turns
  and *Think* - with a *Default* or *Custom* label, the administrator's default and limit, *Reset to default* per value and *Reset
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

## Answers in the background

An answer does not depend on the page that asked for it. While it is written the user can start a **new chat**, **open another
conversation** and **ask there too**, or go to another page of ContextIndex: the answer continues on the server and is stored. Only *Stop*
ends it.

- **How it works:** the chat page hands the question to `ChatAnswerManager` (one per process). It runs the normal answer pipeline in its own
  DI scope - not on the page's Blazor circuit - and keeps the stream so far in memory (consecutive tokens merged into one event). A page that
  opens the conversation **attaches**: it receives what was written so far at once and then the live tokens, phases and queue positions.
  Leaving the conversation, the page or the browser ends only that subscription; a closed tab or a dead circuit does not stop the answer.
  *Stop* works from any page of the owner that shows the conversation (and through `POST …/stop`).
- **Stored as before:** the answer is stored by the pipeline when it ends (complete, stopped or failed). While it runs, the text so far is
  written to the conversation every **2 seconds** - one small update instead of one per token: per-token writes would cost an update for
  every token of every parallel answer on the management database (SQLite has a single writer), and the live stream is served from memory
  anyway. The checkpoint exists only for restarts.
- **Restart:** the question marks the conversation as "being written"; the stored answer clears the mark. When ContextIndex starts, before
  it serves any request, every conversation that is still marked gets its answer stored as **Interrupted** with the text of its last
  checkpoint and the message "The server was restarted while this answer was being written. The part written until then is kept;
  regenerate the answer to get a complete one." Nothing stays in a "generating" state, and *Regenerate* works as usual. An interrupted
  answer is hidden like any other when the owner can no longer read a project of its scope; it is never given to the model again.
- **Limits:** one answer per conversation; at most **3 answers per user at a time** (*Answers per user at a time*, 1-20, in the model
  runtime settings; beyond it: "You already have 3 answer(s) being written. Wait until one has finished or stop one, then ask again.").
  Every answer still takes a chat slot of its model or waits in the model's queue, exactly like a question asked on the page - background
  answers get no extra capacity.
- **The conversation list** shows the state of each conversation at the end of its row, with a tooltip and the same words for screen
  readers (part of the link's name; nothing by color or shape alone):
  - **Answering…** - animated dots (static with reduced motion) while the answer is prepared or written;
  - **Waiting for a free slot (position N)** - a clock while it waits in the model's queue;
  - **New answer** - an accent dot when the answer finished while the user was elsewhere and the conversation has not been opened since;
  - **Answer failed** / **Answer interrupted** (an error icon) and **Stopped** (a stop icon) for an unseen answer that failed, was
    interrupted by a restart or was stopped from another tab.

  Opening the conversation clears the mark; an answer that finishes while a page shows it counts as seen. The marks are **per user and
  per conversation on the server** (when the conversation was last opened, compared with when its last answer was stored), so they are the
  same in every tab and on every device. Conversations of earlier versions start without a mark.
- **Live, without polling:** the manager pushes the user's events (started, phase or queue position changed, finished, seen) to the user's
  open pages; one subscription per circuit. When an answer is ready in another conversation, a polite live region says "Answer ready in
  <title>" (or "Answer failed in <title>") once - never per token. *AI chat* in the navigation shows the number of conversations with an
  unseen answer ("2 new"), counted when an answer finishes or a conversation is opened.
- **Security:** a run belongs to the user who asked; only that user can find it, attach to it, stop it or receive its events. Another
  user asking in, stopping or marking someone else's conversation gets *not found*, also while its answer runs.
- **HTTP API:** `POST …/messages` streams as before and stops when the client disconnects; such answers show as *Answering…* in the list
  (`generating`) but are not resumable. `POST …/viewed` marks a conversation as seen; the list carries `generating`, `lastAnswerStatus`,
  `lastAnswerAt` and `unseen` ([API.md](API.md#ai-chat-browser-session)).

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
7. **Shared model runtime** (one per process, state per model - see [Model runtime](#model-runtime-parallel-chats-loaded-models-automatic-loading-energy-saving)):
   parallel chats per model (default 1) within a server-wide limit (default 4), a queue per model (default 8 waiting questions), several
   loaded models, automatic loading, a timeout (default 300 s) and immediate stop. "Thinking" output never reaches the answer: it is shown in its own panel when the conversation shows reasoning, otherwise hidden (see [Reasoning](#reasoning)). Catalog models use the sampling recommended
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
| `get_project_structure` | The project's sub-projects from its build manifests (solution projects, workspace packages, modules, crates) with type, framework, path and files, which sub-project depends on which (optionally focused on one: `name`), entry points, test projects, solutions/workspaces with their members, the top folders and the configured source folders. The first line answers "does it have sub-projects?". Questions such as "has Advanced Calculator sub projects?", "which projects are in the solution?", "Hat Advanced Calculator Unterprojekte?" or "what depends on AdvancedCalculator.Core?" are recognized in the nine UI languages. |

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

### Release notes

Questions about ContextIndex itself - "what's new in this version?", "what changed in 0.9.0?", "was the GPU support released?", "in which
version was Telegram added?" - are answered from the **release notes of the installed build**: the embedded `CHANGELOG.md`, the same versions
the in-app *Release notes* page shows (a release build never sees notes of later versions).

- **Recognized** deterministically in the nine UI languages ("Was ist neu in dieser Version?", "ما الجديد في هذا الإصدار؟", "Bu sürümde neler
  yeni?", "Quoi de neuf dans cette version ?", "¿Qué hay de nuevo en esta versión?", "Cosa c'è di nuovo in questa versione?", "O que há de
  novo nesta versão?", "Τι νέο υπάρχει σε αυτή την έκδοση;", and "what changed in 0.8.0" / "seit welcher Version …" with a version or a
  feature). Questions about other products ("what's new in Python 3.13?", "the latest version of Node.js") are not taken over.
- **In every mode** (general chat, *My projects*, web) and **without any project permission**: the release notes are public to every
  signed-in user and no project is read. Models that call tools are also offered `get_release_notes` (`version`, `topic`).
- **The source** (`get_release_notes`, cited as `[D#]`): the installed version and the list of versions, the installed version's
  **Highlights first** (a requested version's Highlights before them), the entries of any version that mention the question's topic
  ("gpu"), then the version's changes - shortened to the tool budget, delimited as untrusted data (`type="release-notes"`) in its own
  block. The answer is attributed as **Release notes** (origin chip, tool call "Looked up the release notes", sources sheet).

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
- **Allow once:** the same permission check, for the answer to this question only: the same question is answered with the chosen projects
  (project tools and passages), but the conversation stays as it is (still a general chat) and nothing is remembered - the next question
  about the projects asks again. The request stays in the history as *Access allowed once · Projects (3)*. Like the other choices, the
  decision is stored with the request (state `allowed-once`, the projects, the time) and written to the application log.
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
*Think* choice; until a user changes it, the administrator's default applies (*Think in new conversations*, off). While *Think* is on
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
a confirmation that questions leave the server (recorded with name and time, audited as `chat.web-search-consented`; every settings change is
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

- **Administrators:** *Monitoring → AI chat analytics* (`/monitoring/chat`): conversations, questions, prompt and answer tokens, tokens per
  second, answer time (average, p95, first token), errors and stopped answers, *Helpful* / *Not helpful*, tool calls, web searches and active
  users for 24 h to 365 days, filtered by user and model, with tokens and questions over time, tokens per model and tables per user and model;
  CSV export per day, user and model.
- **Every user:** *My usage* (`/account/usage`): the same figures for the user's own chat use (no per-user table) and the user's own **MCP
  usage** - tool calls, error rate, latency and estimated tokens per tool and per own API key or OAuth client. Only the signed-in user's data
  is loaded; administrators see all users' MCP usage under *MCP analytics* (now with token columns per user, key and client). The page
  has the time range picker of the monitoring pages (1 h to 1 year or a custom from/until range, kept in the URL; MCP calls of a year are
  read from the daily request rollups), and the CSV export follows the selected range.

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
AVX-512/AVX2/AVX/no-AVX is selected at runtime; the osx-arm64 files include llama.cpp's Metal library, but ContextIndex offloads to GPUs
only through Vulkan, so macOS runs local models on the CPU). Why this runtime:

| Criterion | LLamaSharp + llama.cpp |
|---|---|
| License | MIT (wrapper and native libraries) |
| Platforms | every platform ContextIndex is built for (CI: ubuntu x64/arm64, windows, macOS arm64, Docker) |
| Models | GGUF, the format the Qwen, Gemma, Phi and Granite releases ship in; quantized 2–4B models run on ordinary CPUs |
| In-process | no separate server, no Python; loaded lazily |
| GPU | llama.cpp's **Vulkan** backend (`LLamaSharp.Backend.Vulkan.Windows` / `.Linux` 0.30.0, MIT) for win-x64 and linux-x64: one backend for NVIDIA, AMD and Intel GPUs that needs only the GPU driver. See [GPU acceleration](#gpu-acceleration). |
| Size | CPU native files per platform: linux-x64 30 MB (four CPU variants), win-x64 19 MB, linux-arm64 7 MB, osx-arm64 6 MB; the Vulkan backend adds 52 MB (win-x64) / 55 MB (linux-x64). Only the target runtime's files are published (`dotnet publish -r <rid>`). The container image is CPU-only (`-p:ContextIndexLlamaVulkan=false`). The Linux libraries need the OpenMP runtime `libgomp1` (installed in the image). |

The LLamaSharp assembly and the native library are loaded on the first generation of an enabled chat, never at startup; the
*Local AI models* page shows whether the native runtime has been loaded, which build (Vulkan or CPU, AVX level) was selected and where
the model runs.

CUDA (`LLamaSharp.Backend.Cuda12`, 537 MB `ggml-cuda.dll`, needs the separately installed CUDA 12 runtime under NVIDIA's EULA) is not part of
the build: Vulkan is far smaller, covers every GPU vendor and was fast enough in the measurements below.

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
| Think in new conversations | off | The model thinks step by step before answering: better for hard questions, slower; only models that support thinking. Users change it per conversation. |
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
| CPU threads | 0 = automatic | half of the logical processors (physical cores); 4 when the whole model runs on the GPU. The indexing CPU budget is separate and unchanged. |
| GPU acceleration | Auto | *Auto*: a Vulkan GPU when it helps, else the CPU; *Off*: CPU only, the GPU backend is never loaded. See [GPU acceleration](#gpu-acceleration). |
| GPU | Automatic | a discrete GPU before an integrated one, then the most free memory; or one of the detected GPUs by name. |
| GPU layers | 0 = automatic | all layers that fit into the free video memory (the rest on the CPU), or at most this many. |
| Concurrent generations / queue | 4 / 8 | generations of all models together / waiting questions per model. |
| Answers per user at a time | 3 | answers one user can have running in the background (1-20; see [Answers in the background](#answers-in-the-background)). |
| Generation timeout | 300 s | |
| Model runtime and energy saving | see below | parallel chats, loaded models, memory budget, automatic loading, idle timeout, schedules, per model ([Model runtime](#model-runtime-parallel-chats-loaded-models-automatic-loading-energy-saving)). |
| Delete conversations after | 90 days | without activity; 0 keeps them until the user deletes them. Retention runs with the daily maintenance. |

The page warns when a model's estimated memory exceeds 75 % of the memory available to the process (physical memory or the container limit);
a model that does not fit at all is refused with an explanation instead of being loaded.

## Model runtime: parallel chats, loaded models, automatic loading, energy saving

Earlier versions held **one** local model and had **one** generation slot for the whole server: a second chat on another model waited in
the same queue, and when it got its turn the first model was unloaded and the second loaded (and back again for the next question). The
*Status* card showed only the model loaded last with "1 running, 1 waiting", as if both chats used it. The runtime now keeps its state
**per model**:

- **Slots.** Each model answers at most *parallel chats* questions at the same time (default 1), the server at most *concurrent generations*
  (default 4, all models together). Further questions wait in **the model's own queue** (default 8; beyond it "busy"); waiting questions
  start in arrival order across models, a model at its own limit does not block the others. Two chats on two models run at the same time.
- **Several loaded models** (default at most 2) within a **memory budget** (default 75 % of the physical memory or the container limit).
  A model reserves its estimate: the weights once, plus per parallel chat its key/value cache for the context length and its compute
  buffers (≈ 0.3 GB). With a GPU the offloaded share counts as video memory; the GPU plan reserves the caches of all parallel chats, so more
  parallel chats can mean fewer layers on the GPU (each load sees the video memory the models loaded before it take).
- **Parallel chats in llama.cpp.** The weights are loaded once; every generation creates its own context (its own cache), so parallel answers
  never share state. On the CPU the automatic threads are divided among the generations that compute on the CPU at the moment one starts,
  so parallel answers do not oversubscribe the cores.

### Loading, automatic loading and making room

- A question for a model that is not loaded **loads it automatically** (the chat shows *Loading the model …*) - per model or globally
  switchable (*Load models automatically when needed*). Without automatic loading the user reads "The model … is not loaded and automatic
  loading is off. Please contact your administrator." and gets a card with the models that can answer now (*Use …* switches the conversation
  and answers the question again).
- **No room** (the memory budget or the number of loaded models is reached): with *Unload idle models to make room* (off by default; worth
  turning on when you switch between more models than fit in memory - installs that saved their settings keep their value) the least
  recently used **idle** model is unloaded (logged as "make room
  for …"); a model that is answering or has waiting questions is never unloaded, a *Never unload* model neither, and nothing is unloaded when
  that would not help (a model larger than the whole budget). Otherwise the question ends with "There is not enough memory …" or "… models
  are loaded (the limit) and none of them is idle" and the card with the loaded models; while *make room* is off, administrators also get
  a link to turn it on (in the chat and on the model's card).
- **A load that fails** (damaged file, no memory for the native runtime, …) ends the question with "The model … could not be loaded: <reason>";
  the model shows *Load failed* with the reason, and the failure is in the application log, the audit log (`chat.model-load-failed`) and the
  model's events. The next question tries again.
- Changed settings that a load depends on (context length, GPU settings, parallel chats) do not interrupt running answers: the model shows
  *Reload pending* and is loaded again when it is next used while idle.

### Load progress

Loading a model shows a progress bar with the percentage, the phase and the remaining time - in the waiting answer (under *Loading the
model …*, which still says why it loads, e.g. *it was unloaded to save energy after 30 min idle*), on the model's card of the *Loaded models*
panel (and per instance when a placement plugin loads several), and as a percentage next to the amber dot of the model picker (its button
and the model's row). It comes from llama.cpp itself: `llama_model_params.progress_callback`, which LLamaSharp 0.30 exposes as the
`IProgress<float>` of `LLamaWeights.LoadFromFileAsync`, reports 0..1 while the tensors are read and copied to their devices.

| Phase | What happens | Share of the bar |
|---|---|---|
| *Waiting to load* (`queued`) | The placement is resolved and room is made (idle models are unloaded), or another model's load runs first (loads run one at a time). | 0 % |
| *Reading the model file* (`reading`) | llama.cpp's callback while the weights go to system memory (CPU). | 0-95 % |
| *Loading the weights onto the GPU* (`offloading`) | llama.cpp's callback of a load with GPU layers (read and copied to the GPU in one pass: llama.cpp does not report them separately). | 0-95 % |
| *Preparing the context* (`creating-context`) | The weights are in; the placement is completed (video memory measured). Each answer creates its own context (key/value cache) when it starts, so this phase is short. | 95-99 % |
| *Testing the GPU (first load only)* (`self-test`) | The [GPU self-test](#how-it-works): a short answer on the GPU, the CPU copy of the weights (llama.cpp's callback again), the same answer on the CPU. | 55-99 % (the weights 0-50 %) |
| *Ready* | The model answers. | 100 % |

- **Never a fake 100 %.** The bar stops at 99 % until the model is ready, and it never goes back (a GPU load that falls back to the CPU
  continues from the share reached).
- **Estimated when llama.cpp is silent.** Without a callback tick for 1.5 s (a backend without native progress, an endpoint, an old
  build), the share of the weights is estimated from the model's last load time, else from its file size (about 400 MB/s plus a second),
  marked *estimated*, and it stops below the end of its phase. The remaining time is the rate so far (measured) or the expected time left
  (estimated).
- **Cheap on the loading thread.** llama.cpp calls the callback for every tensor batch on its loading thread: the callback only records
  the value with a few atomic operations and never blocks; at most about eight updates a second are published, on the thread pool.
- **Cancellation.** The callback returns false once the load is cancelled (the user stopped the question, the server shuts down) and
  llama.cpp stops loading; the load ends as a cancellation (never as a failed GPU or a damaged file).
- **Where the layers go.** Once the placement is planned, the load reports the model's transformer layers and how many of them go to the
  GPU (`totalLayers`, `gpuLayers`; llama.cpp keeps the first layers on the CPU and offloads the last ones). The waiting answer then shows the
  model warm-up meter ([design system](design-system.md#motion), B7): one cell per layer, filled as the weights load, in the accent for GPU
  layers and violet and hatched for CPU layers, with *GPU · 24 layers*, *CPU · 4 layers* and the steps (*Load the layers onto the GPU*,
  *Prepare the context*, *Test the GPU*). Until the placement is known, and on the model card's one-line row, the logo progress (B8).
- **Accessible.** One element is the progress bar (`role="progressbar"`, `aria-valuenow`, an `aria-valuetext` with the same words and the
  layer counts); screen readers hear the load at 25, 50, 75 and 100 % only (a polite live region), not at every update. Reduced motion
  removes the easing; right to left in Arabic; both themes; it wraps on phones; the card's row keeps its height whether or not the
  placement is known.
- **Live.** A question waiting for the load (also a second question for the same model) receives the progress in its answer stream
  (`load-progress` events, a few a second, then `ready`); the panel follows the runtime's change events (at most four refreshes a second)
  and the picker of other chat pages its 5-second refresh. HTTP: `loadProgress` in `GET /api/v1/admin/chat/runtime` (per model and per
  instance) and in `GET /api/v1/chat/models/states` (phase, percent, estimated, elapsed and remaining seconds - counts and progress only).

**Measured** (opt-in `ChatLoadProgressRealTests`, `CONTEXTINDEX_TEST_LOAD_PROGRESS=1`; reference laptop, Qwen3 1.7B Q8_0): the native callback
fires on the GPU and on the CPU, on one native thread, with monotonic values from 0 to 1. RTX 5080 (Vulkan, all 29 layers, first load
with the self-test, 7.3 s in all): the first tick about 0.6 s after the load starts (metadata and allocation), then 313 ticks in 2.1 s
(median gap 2.4 ms, longest 0.48 s); the self-test adds 376 ticks in 3.1 s (its GPU answer, the CPU copy, the CPU answer; longest gap
0.9 s: prompt processing). CPU only (memory-mapped, 0.9 s in all): 312 ticks in 0.47 s. The bar was published 32 times in 7.3 s. A load
cancelled at its fifth tick stopped 0.1 s later (GPU) and 0.05 s later (CPU) without a further tick and without a loaded model.

### Eject, reload, set as default

- **Eject** (an administrator, per model): an idle model is unloaded at once. A model that is answering finishes its running answers first
  (*Eject when done*, the default; new questions for it wait and load it again afterwards if automatic loading allows it), or *Stop and
  eject* stops them at once with "An administrator unloaded the model … during this answer." Every eject is audited
  (`chat.model-eject-requested`, `chat.model-unloaded`) and in the model's events.
- **Reload** loads the model again (new settings, a fresh GPU plan; refused while it answers); **Load** loads a model that is not loaded.
  *Load default model* is shown only while the default model is not loaded.
- **Locking:** loading, reloading and unloading a model hold that model's own lock; counters and queues are guarded by one short lock;
  a model is never unloaded while one of its answers streams (tested with concurrent users, models, ejects and energy saving).

### Waiting for a chat slot

A question that waits because the model's parallel chats are busy shows *Waiting for a free chat slot on <model> (position N)*; the
position is updated live as the queue moves (a question ahead started or gave up) and when an administrator changes the model's parallel
chats. A model with one parallel chat adds *This model answers one chat at a time*. Administrators get **Increase parallel chats**, a link
to the exact field on *Local AI models* (the model's own value when it has one, else *Parallel chats per model*), which opens the page,
scrolls to the field and focuses it; other users read *Ask your administrator to allow more parallel chats*. When the server's limit of
generations (all models) is the reason, the parallel-chats hint is left out. The answer stream's `queued` event carries `queuePosition`,
`parallelChats`, `ownParallelChats` and `serverLimit` and is sent again whenever they change.

On the *Loaded models* panel a model card with **one** parallel chat says *Only 1 chat at a time: further requests from you or other users
wait in the queue*, with *Increase parallel chats* (the same exact field, as an in-page link) and the memory of one more parallel chat.

### Notifications

Loads, unloads (eject, forced eject, make room), failed loads, no room / out of memory, energy-saving unloads and chat model downloads are
notified as the `ai.model.*` events ([NOTIFICATIONS.md](NOTIFICATIONS.md#for-developers)): short texts without file paths, sent in the
background - a notification never delays or fails a load, an unload or an answer.

### Energy saving

- **Idle timeout** (on, 30 min): a model without a question for that long is unloaded. Per model: its **own idle time** (longer or shorter;
  it applies also while energy saving is off) or **Never unload**.
- **Schedules** (server time zone, shown in the settings and the panel): weekdays and a window, crossing midnight when it ends earlier
  (*Nightly 20:00-06:00*) or the whole day when start and end are equal (*Weekends*); several schedules. Inside an open window idle models
  are unloaded after the schedule's minimum idle time (default 5 min, so a user chatting at night does not reload the model for every
  question). A model can be excluded (*Not unloaded by schedules*).
- Checked every 30 seconds; a model that is answering or has waiting questions is skipped and unloaded on a later run once idle. Every unload
  is logged with its reason ("idle 30 min", "schedule: Nightly (20:00–06:00)") in the application log, the audit log (`chat.model-unloaded`)
  and the model's events. The panel shows the next schedule and each model's remaining idle time.
- **Hints on the panel:** while energy saving is off, *Energy saving unloads models that nobody used for a while to free memory and power;
  they load again automatically when needed* with a link to the switch; while it is on, the current rule in plain words (*On: idle models
  unload after 30 min; Nightly (20:00–06:00)*) and *Edit*. Each model card names its effective rule - *Inherits the default: …*, *Own
  timeout: unloads after 90 min idle* or *Never unloaded (own setting)* - with a link to that model's own field. The links scroll to and
  focus the field (in-page fragments, which work with `<base href="/">`; from another page the page focuses the field once it has loaded).
- **In the chat:** a question for a model that energy saving unloaded says why the model loads first: *Loading the model … it was unloaded
  to save energy after 30 min idle* (or *… (Nightly (20:00–06:00))* for a schedule); the `loading` event carries `loadReason`.

### The "Loaded models" panel and the model lists

*Local AI models → Status* shows the live panel (refreshed every 2 seconds while the tab is visible and at every state change, no page
reload): generations of all models and waiting questions, loaded models, the memory reserved within the budget, energy saving with the open
or next schedule and the server's time zone, and the machine's CPU (ContextIndex process and system) and GPU load - **totals, labelled as
such**: all models run in one process, so CPU and GPU cannot be attributed to one model. One card per model (loaded, loading, unloading,
failed, or with events in the last 24 hours): a colored state chip (*Generating · busy: 2 chat(s) · 1 waiting*, *Loaded · idle*, *Loading*,
*Unloading*, *Load failed*, *Not loaded*), the parallel chats as slots, device and layers (or *CPU*, with a warning icon whose tooltip gives
the reason; a model that does not run where it is pinned gets one banner with the reason and *Change device*), RAM (estimate) and VRAM
(measured after loading, else the estimate), the memory per parallel chat, tokens per second now (all its running answers) and of the last
answer, loaded for / idle for, when energy saving unloads it, the recent events (the latest five: loaded, loaded automatically, reloaded,
load failed, eject requested, ejected, unloaded after idle time, by a schedule or to make room, refused questions, device or placement
fallbacks) with *All events of this model* - the full list at `/admin/ai-models/events`, stored in the database (table
`ci_chat_model_events`, written in batches off the runtime's path), filtered by model, event and time range and paged; kept until *Delete
model events older than* (1 month … 2 years, **Never** by default) removes them with the daily maintenance - and *Eject* / *Stop and
eject*, *Reload* / *Load* and *Set as default*. The catalog cards and the installed models show the same chip (with *Load* / *Eject*); the
chat's model picker (below) shows the state and the free chats of every model, and the chip under the input the selected model's state
(refreshed every 5 seconds).

Each card also has a **live part** ([MODEL-LIVE-USAGE.md](MODEL-LIVE-USAGE.md)): *Answering chats* (animated) or idle, the device with the
GPU vendor's name, the load and memory of **that** GPU from the system monitor (or why it is not available on this system), the
process's CPU, and the model's memory estimate next to the process's working set.

### The model picker

The composer's model picker (`ChatModelPicker`) is a compact button - state dot, model name, capability icons, the free chats - that opens a
list of the models (a full-width sheet on phones, right to left in Arabic). Each model is one row; the default model carries a *Default*
badge, and choosing it makes the conversation follow the default (also when the administrator changes it later), shown as *Follows the
default model*. The last model chosen is remembered for new conversations, as before. Each row shows:

- **State dot** (shape and color): loaded (green, "Loaded on NVIDIA RTX 5080 · 3.3 GB" or "Loaded on the CPU"), loading or unloading (amber,
  pulsing unless reduced motion is on; a load in progress adds its percentage, "Loading… 42 %", see [Load progress](#load-progress)), not loaded (grey ring: "Not loaded — loads automatically when you send" or "… automatic loading is
  off"), failed (red: "Failed: <reason>", server paths removed for users who are not administrators), external endpoint (blue square).
- **Chat slots**: pips (busy filled) with free/total. *Free* (green): "2 of 3 chats free — answers start immediately"; *last free* (amber):
  "1 of 3 chats free"; *full* (red, clock with the queue): "All 2 chats busy — you would wait (3 in queue, position 4)"; a single-slot model
  says "1 chat at a time"; when the server's own limit of answers at a time is reached (other models), it says so with the server icon. A
  model that is not loaded "Loads first (about 2 s), then answers" (the last load time) with the chats it will have, or needs an
  administrator when automatic loading is off.
- **Capabilities**: the lightbulb (filled while it thinks, outline while Think is off) and the wrench for the project tools.
- A muted line with device and memory (or the expected memory of a model that is not loaded); models that cannot be chosen (not installed)
  are disabled with the reason.

Every icon has a tooltip; the active row spells everything out, and the same text is the row's accessible description (nothing by color or
icon alone). When the selected model is full, *Free now: <model>* switches to a model that answers at once. Keyboard: ↓/↑ on the button
open the list on the selected model; ↑/↓, Home/End, Page Up/Down move, typing a name jumps to it, Enter or Space chooses, Escape closes,
and the focus returns to the button (ARIA listbox with `aria-activedescendant`). The data is the page's refresh of
`GET /api/v1/chat/models/states` (counts only - never other users' questions or names).

### Settings

| Setting | Default | Meaning |
|---|---|---|
| Concurrent generations | 4 | All models together (1-64). |
| Waiting questions (queue) | 8 | Per model (0-256). |
| Answers per user at a time | 3 | Background answers of one user (1-20); each still takes a chat slot or waits in its model's queue. |
| Parallel chats per model | 1 | 1-16; the settings show the memory of one more parallel chat of the default model. |
| Loaded models at most | 2 | 1-16. |
| Memory budget for models | 75 % | 20-95 % of the physical memory (or the container limit). |
| Load models automatically when needed | on | Off: a model must be loaded by an administrator. |
| Unload idle models to make room | off | Least recently used idle model first; turn it on when you switch between more models than fit in memory. |
| Delete model events older than | Never | 1 month, 3 months, 6 months, 1 year, 2 years or never; run by the daily maintenance. |
| Unload idle models (energy saving) / idle time | on / 30 min | The global idle timeout and the schedules (1-10,080 min). |
| Schedules | none | Name, weekdays, from, until (HH:mm, server time zone), minimum idle time (0-1,440 min), active. At most 20. |
| Per model | defaults | One row per model with a summary of its own settings and its memory (search, *Customized* / *Loaded* / *All*, ten per page); *Edit* opens a dialog with parallel chats, load automatically (default/on/off), own idle time, never unload, not unloaded by schedules, device and placement. |

Saving checks the values (ranges, schedules, model references) and that every model the chat may use (default, activated, per project,
with its own settings) fits into the budget with its parallel chats at the configured context length ("The model … needs about 7.9 GB with
4 parallel chat(s) at a context of 8192 tokens, but the memory budget for models is 6.0 GB"); changes are audited (`chat.settings-changed`,
per runtime value) and the limits apply at once. Settings saved by earlier versions are upgraded once: *Unload after idle time* becomes the
energy saving idle time (0: energy saving off), and the old default of one generation for the whole server becomes four (one per model).
HTTP: `GET /api/v1/admin/chat/runtime` (the panel's data), `POST /api/v1/admin/chat/runtime/{load|reload|eject|unload}`, and for every
signed-in user `GET /api/v1/chat/models/states` ([API.md](API.md#ai-chat-browser-session)).

### Measured: two models and parallel chats

Opt-in test `ChatParallelRealTests` (real llama.cpp through the shared runtime, `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR`) on the reference
laptop (Ryzen AI 9 HX 370, 32 GB, RTX 5080 Laptop GPU 16 GB; other programs running): Qwen3 1.7B Q8_0 and Gemma 3 4B Q4_K_M loaded at the
same time, 2 parallel chats each, context 4,096, greedy decoding, up to 160 answer tokens, after a warm-up.

| | GPU (Vulkan, all layers) | CPU only (12 threads) |
|---|---|---|
| Memory | Qwen3 1.7B: 2.5 GB video memory (measured), Gemma 3 4B: 3.4 GB; process working set 1.2 GB with both | working set 1.9 GB with Qwen3 1.7B, 3.0 GB with both, 4.2 GB (peak 5.2 GB) during two parallel chats |
| Each model alone | Qwen3 1.7B 137 tokens/s, Gemma 3 4B 89 tokens/s | 24 / 18 tokens/s |
| Both models at once | 47 + 62 = 109 tokens/s (4.0 s for both answers) | 12 + 10 = 22 tokens/s |
| Qwen3 1.7B, two parallel chats | 67 + 88 = 155 tokens/s | 12 + 12 = 24 tokens/s |

Parallel chats and models do not answer faster in total on the CPU (the cores are shared; nobody waits in a queue any more, but each
answer is slower); on a GPU two parallel chats gave about 13 % more tokens per second in total. A parallel chat costs one more cache: 0.75 GB
(Qwen3 1.7B) and 0.5 GB (Gemma 3 4B, sliding-window layers) at 8,192 tokens. Separate contexts are not batched into one llama.cpp batch,
which would raise the GPU throughput further (see the limitations).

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
With a supported GPU the same models answer several times faster: see [GPU acceleration](#gpu-acceleration).

## GPU acceleration

Local models can run on a GPU through llama.cpp's **Vulkan** backend (LLamaSharp's `LLamaSharp.Backend.Vulkan.Windows` / `.Linux`, MIT). Vulkan
comes with every current GPU driver (NVIDIA, AMD, Intel; discrete and integrated), so nothing else has to be installed - no CUDA, no
ROCm. The CPU backend is always shipped and stays the fallback. **Auto never makes things worse than the CPU path:** whenever the GPU is
missing, too small, fails or is slower, the model runs on the CPU and the reason is shown.

### How it works

1. **Probe** (only for a model load or the *Local AI models* page of an enabled chat - never at startup and never while the chat is off):
   ContextIndex asks the driver's Vulkan loader (`vulkan-1.dll`, `libvulkan.so.1`) for its devices: name, **type** (discrete, integrated,
   virtual, software), Vulkan version, video memory and its free budget (`VK_EXT_memory_budget`). It runs on its own thread with a 10 s limit;
   a missing loader, a failing driver, a remote session or a service account without GPU access simply mean "no GPU" (logged).
2. **Choice:** the configured GPU, else automatically by Vulkan device type - discrete before integrated before others - then the most
   free memory. Names are never interpreted (no vendor or model is special-cased). Software renderers (llvmpipe, SwiftShader) and devices
   older than Vulkan 1.2 are not usable.
3. **Fit:** the layers that fit into the **free** video memory (not the total) after a reserve of 10 % (at least 512 MB) and about 384 MB of
   compute buffers, counting each layer's weights *and* its key/value cache for the configured context length (catalog figures, else the
   model's GGUF header). Everything that fits goes to the GPU, the rest stays on the CPU. An **integrated GPU** takes system memory: it is
   additionally capped by the free system memory minus 20 % of the RAM (at least 2 GB), so the operating system is never starved. A partial
   offload of less than half of the layers is not used (it is rarely faster than the CPU).
4. **Native runtime** (once per process): the Vulkan build of llama.cpp when a usable GPU exists, with only the usable GPUs visible to it
   (`GGML_VK_VISIBLE_DEVICES`); otherwise the CPU build (AVX-512/AVX2/AVX/none). If the Vulkan build cannot be loaded, LLamaSharp loads
   the CPU build. The model is loaded with an explicit device, so a laptop's iGPU never receives layers meant for its dGPU.
5. **Self-test** (first GPU load per device, driver version, application version and full/partial offload): a short greedy answer on the GPU,
   then on the CPU (the same file loaded a second time, memory-mapped). The GPU is kept unless it failed or was more than 10 % slower. The
   result is remembered in `<models>/.gpu-selftest.json`; a device that failed or was slower stays on the CPU until the driver or ContextIndex
   is updated or an administrator presses **Retry GPU**. A device whose model load failed is no longer shown to llama.cpp at all.
6. **Threads:** with the whole model on the GPU, generation uses 4 CPU threads (the CPU only feeds the GPU); with a partial offload or on the
   CPU, the physical cores. An explicit *CPU threads* setting wins. The indexing CPU budget is separate and unchanged.
7. **Failures while running:** a GPU error before the first token of an answer (e.g. no video memory for the cache) reloads the model on the
   CPU and the same answer continues there. A GPU error during an answer ends that answer with "the GPU failed during this answer ...; the
   next answer runs on the CPU", and the CPU is used until *Retry GPU*. A driver that ends the process during a GPU step leaves the marker
   `<models>/.gpu-init`: the next start uses the CPU (reason *An earlier GPU step did not finish*) instead of crashing again.

The *Local AI models* page shows in **Status** where the model runs (GPU (Vulkan) or CPU, effective or planned for the next load), the
device and its type, the layers on the GPU, the video memory used (measured: free memory before loading minus free memory while
generating), the threads, the self-test (GPU and CPU tokens per second), every detected GPU and - when the GPU is not used - the reason with
its technical detail and *Retry GPU*. Catalog cards show *GPU: all layers*, *GPU: 20 of 36 layers* or *CPU* for the current settings. Every
answer's metrics end with **GPU · RTX 5080** or **CPU** (stored with the answer; the full device name is the tooltip). Tokens-per-second
estimates of the Hugging Face search use the measured speed of the loaded model (its last answer or its GPU self-test).

### Settings

| Setting | Default | Meaning |
|---|---|---|
| GPU acceleration | Auto | *Auto*: GPU when it helps, else CPU. *Off*: CPU only; the Vulkan backend is never loaded (no driver code in the process). |
| GPU | Automatic | A discrete GPU first, then the most free memory; or a detected GPU by name. A chosen GPU that is gone (eGPU unplugged) falls back to the automatic choice with a note. |
| GPU layers | 0 = automatic | All layers that fit (with the reserve); a number forces at most that many (the administrator's decision: the fit, the minimum share and the iGPU cap do not apply; a failing load still falls back). |
| CPU threads | 0 = automatic | 4 with the whole model on the GPU, else the physical cores. |

The settings are stored with the other chat settings, validated (`gpuAcceleration` must be `auto` or `off`; the GPU name 1-200
characters) and audited (`chat.settings-changed`); *Retry GPU* is audited as `chat.gpu-retried`, model loads record the placement
(`GPU <name>, 37/37 layers` or `CPU (<reason>)`). HTTP: `POST /api/v1/admin/chat/gpu/retry`; the overview (`GET /api/v1/admin/chat/models`)
contains `acceleration` and, per catalog entry, `gpu`. Changing GPU acceleration from *Off* to *Auto* after the CPU build was loaded in the
process needs a restart (reason *restart required*); everything else applies to the next model load. Settings saved before this feature
read as *Auto*; the old *GPU layers* value 0 now means "automatic".

### Per-model device (pinning)

Every local model can have its own **Device**. The primary place is the model's **card**: a compact *Device* selector on each card of the
*Loaded models* panel and on each installed model (so it can be set before the model is loaded). The same value is the *Device* field
under *Model runtime → per model* (next to its parallel chats and energy saving); the cards and the form show the same value and follow
each other live (also when another administrator changes it; an unsaved edit in the form is kept). The global *GPU* field is the
**default for the models set to Automatic** (group *Defaults for all models: GPU acceleration*, field *Default GPU for models set to
Automatic*), never one model's GPU.

| Value | Meaning |
|---|---|
| *Automatic* (default) | The default for all models (*GPU acceleration* and *Default GPU for models set to Automatic*). The card says what that is now: *Automatic (follows the global setting: RTX 5080)*, *… CPU, GPU acceleration is off*; the form shows *Automatic (RTX 5080)* when a global GPU is set. |
| *CPU only* | The model always runs on the CPU, also when a GPU is available (the card says *CPU · Pinned to the CPU in the model's settings*). |
| a detected GPU | The model runs on that GPU; the other models keep their own device. |

- **Stable identity, never the index.** A pin stores the GPU's **stable id**: the Vulkan device UUID (`uuid:…`, from
  `VkPhysicalDeviceIDProperties`; the same across processes, driver versions and reboots), else the PCI address (`pci:0000:01:00.0`,
  `VK_EXT_pci_bus_info`), else vendor, device id and name (`name:…`, with `#2` for a second identical card). The Vulkan loader's index changes
  when drivers are updated or devices are added; a pin keeps pointing at the same card. A replaced card of the same model is a different
  device (its UUID differs) and must be chosen again.
- **Missing or unusable pinned GPU.** When the pinned GPU is not detected (an unplugged eGPU, a removed card), GPU acceleration is off, the
  device cannot run llama.cpp, failed before (until *Retry GPU*), or llama.cpp's Vulkan backend does not initialize it, the model is loaded
  with the **automatic placement** instead. The settings keep the pin (*Unplugged eGPU (not detected)*), the model card shows a warning
  (*Pinned to Radeon 890M, but it cannot be used now: …*) with a link to the field, the model's events record *Pinned device not used*, the
  log has a warning and the audit log `chat.model-device-pin-fell-back`. The pin applies again at the next load once the GPU is back.
- **Video memory per device.** Several models on one GPU share its budget: each device's free memory for the next plan is the probed free
  memory minus what the models loaded since reserve there (their planned weights, the caches of all their parallel chats and the compute
  buffers; a split counts per device by its ratio), so a second model on the same GPU gets fewer layers (or the CPU) instead of overcommitting
  it. When a model pinned to a GPU does not fit there next to idle models but would after unloading them, those are unloaded (least recently
  used first, when *make room* is on and they are not *never unload*); otherwise it is loaded with the layers that fit - a pin never refuses.
- **Validation and audit.** The value must be empty, `cpu` or `gpu:<stable id>`; the GPU's name is stored alongside for the warning. Saving
  audits the settings change (`chat.settings-changed`) and the pin itself (`chat.model-device-pinned`: old and new device). A changed pin
  is part of the model's load key: a loaded model is loaded again when it is next idle (or at once with *Reload*).
- **On the card.** The selector lists *Automatic (follows the global setting: …)*, *CPU only* and every detected GPU with its kind and
  free memory (*RTX 5080 · discrete · 15.0 GB free*); a GPU that cannot run models is listed disabled with the reason (*not usable:
  software renderer*, *not usable: needs Vulkan 1.2 or later (has 1.1.0)*), a pinned GPU that is not detected as *… (not detected)*. A
  change is saved at once with `PUT /api/v1/admin/chat/models/{ref}/device` ([API.md](API.md)): only that model's device changes, with
  the same validation and audit as the form, under the settings store's write lock (a concurrent settings save is not lost). **When it
  applies** (one behaviour, no automatic reload): a model that is not loaded uses it at its next load; a loaded, idle model shows *Reload
  now to apply* with a *Reload* button (the existing reload; without it, the model is loaded again with the new device the next time it
  is used while idle); an answering model shows *Applies after the current answers finish* - running answers are never interrupted.
- **Never silently elsewhere.** When a loaded model runs on another device than its pin (a missing or unusable GPU, a GPU that refused
  the load - for example an integrated GPU capped by the free system memory - or the CPU), its card shows the warning *Pinned to Radeon
  890M, running on RTX 5080* with the reason and a link to the selector, in addition to the pin notice above. Two models pinned to two
  GPUs therefore either run on their own GPUs or say why not.
- **Measured** (reference laptop: RTX 5080 Laptop GPU and Radeon 890M, system memory about 86 % used; each pin set through the card's
  endpoint, both models loaded side by side, `ChatPlacementRealTests`): Qwen3 1.7B Q8_0 pinned to the RTX 5080 ran there (29/29 layers,
  pinned, 157 tokens/s) while Qwen3 4B Q4_K_M pinned to *CPU only* ran on the CPU (0/37 layers, 23 tokens/s). Pinned to the Radeon 890M,
  Qwen3 4B was refused there - the integrated GPU's usable memory is capped by the free system memory - and ran on the RTX 5080 with
  the automatic placement (37/37 layers, 111 tokens/s), next to the 1.7B model; its card says so (*Pinned to Radeon 890M, running on
  RTX 5080* and the pin notice with the reason). The reason is its own code, `no-system-memory` (*Integrated GPU: too little free
  system memory …*), with the detail *AMD Radeon(TM) 890M Graphics (integrated GPU, shares the system memory): 0.0 GB usable of the free
  system memory (5.0 GB free of 31.1 GB, 6.2 GB kept for the system; 14.8 GB GPU-visible); about 0.1 GB needed for one layer.* A
  rerun with Gemma 3 4B on the RTX 5080 (35/35 layers, 114 tokens/s) and Qwen3 4B on the CPU (26 tokens/s) gave the same result.
- **Status and API.** The model card shows the device with *pinned*, a *Pinned: RTX 5080* / *Pinned: CPU* badge and the list of the
  model's **instances** (one in the core). `GET /api/v1/admin/chat/runtime` returns per model `devicePin`, `devicePinName`,
  `devicePending` (loaded with another device setting: Reload applies the new one), `loadedDevicePin`, `pinNotice`,
  `placement.deviceId`, `placement.pinned`, `placementStrategy`, `placementFallback` and `instances[]` (id, state, running, slots,
  `queueShare`, target, placement, memory, speed, events).

### Several GPUs: placement plugins

The core runs each model on **one** device (one instance). Two multi-GPU modes are left to signed, licensed **`model-placement` plugins**
([PLUGIN-SDK.md](PLUGIN-SDK.md#model-placement-plugin-api-11)); the core provides the extension points and stays the fallback:

- **Layer split (one model across several GPUs).** llama.cpp's split mode *layer* with a main GPU and per-device ratios
  (`tensor_split`); the load sees only the chosen devices. llama.cpp's **Vulkan backend supports the layer split only, not the row split.**
  Vulkan has no peer-to-peer transfers: the activations between the GPUs go through host memory, so a split is slower than one GPU that
  holds the whole model. **It is only worthwhile when a model does not fit one GPU** (and is faster than a partial offload to the CPU).
- **Replicas (the same model on several GPUs).** N instances, each with its own device (or split), slots, memory and events; each question
  goes to the least loaded instance (or the plugin's router). **It pays off with GPUs of the same class**: a slow replica answers its share
  of the questions slowly.

A model's *Placement* field (shown only when a placement plugin is active) selects a plugin's strategy; its own settings fields (typed:
text, number, yes/no, choice, a GPU, several GPUs) appear below and are validated against the plugin's schema. Loading, *Reload*, eject,
energy saving and automatic loading act on all instances of the model; notifications carry the instance id. Whenever the plugin is
missing, disabled, unlicensed, slow (5 s), throws, returns an invalid plan or a plan that cannot be loaded, the model is loaded with the
automatic placement, the card says why (*Plugin X unavailable: using automatic placement*), the event log records *Placement plugin not
used*, and the audit log has `chat.model-placement-fell-back`. A faulty plugin never stops the runtime.

### Hardware support

| Platform / GPU | What happens | How to check or force it |
|---|---|---|
| Windows x64, Linux x64 (glibc) with a discrete NVIDIA, AMD or Intel GPU and a current driver | Vulkan; the whole model on the GPU when it fits, else a partial offload of at least half of the layers | *Status* shows *GPU (Vulkan)*, the device and the layers; *GPU acceleration: Off* forces the CPU |
| Small discrete GPUs (2-4 GB) | Partial offload when at least half of the layers fit, else CPU (*Less than half of the model fits*); the self-test sends a slower GPU back to the CPU | *GPU layers* forces a number of layers |
| Integrated GPUs (Intel UHD/Iris/Arc, AMD APUs) | Only when no discrete GPU is usable (or chosen explicitly), capped by the free system memory; the self-test decides | choose it under *GPU* |
| Several GPUs, Optimus / switchable laptops, eGPUs | The discrete GPU with the most free memory; one device per model (pin each model to its own GPU); a GPU that disappears falls back to the CPU (next load or next answer), a pinned one to the automatic placement | choose a GPU under *GPU* or per model under *Device*; *Retry GPU* after re-plugging; splits and replicas: [placement plugins](#several-gpus-placement-plugins) |
| No GPU, no Vulkan driver, Vulkan older than 1.2, software renderers, VMs, remote desktop sessions, Windows Server without GPU driver, service accounts without GPU access | CPU; the reason says why (*No Vulkan driver*, *No GPU that llama.cpp can use*, *could not be initialized*) | install or update the GPU driver, then *Retry GPU* |
| Linux musl (Alpine), Linux ARM64, Windows ARM64 | CPU: LLamaSharp ships no Vulkan build for them (*no GPU backend*) | - |
| macOS | CPU (ContextIndex does not offload to Metal; Apple Silicon's CPU build is fast) | - |
| Container image (`docker/Dockerfile`) | CPU only: the image has no Vulkan loader or GPU driver and is built with `-p:ContextIndexLlamaVulkan=false` (saves 55 MB) | GPU passthrough into containers (NVIDIA Container Toolkit, `/dev/dri`) would also need `libvulkan1` and the driver's ICD in the image - not supported |

Operators can hide devices from llama.cpp with the standard `GGML_VK_VISIBLE_DEVICES` environment variable (Vulkan loader indices, comma
separated; ContextIndex then does not set its own). Release archives (`scripts/release/build-artifact.sh`) and `dotnet publish -r win-x64`
/ `-r linux-x64` include the Vulkan backend for that runtime only (52 MB / 55 MB); other runtimes and the container image do not.

### Troubleshooting

| Reason shown | Meaning and what to do |
|---|---|
| *GPU acceleration is off* | Set *GPU acceleration* to *Auto*. |
| *This platform has no GPU backend* | macOS, ARM64, musl or the container image: CPU by design. |
| *No Vulkan driver found* | `vulkan-1.dll` / `libvulkan.so.1` is missing: install or update the GPU vendor's driver (on Linux the distribution's Vulkan loader and driver package, e.g. `libvulkan1` and Mesa or the NVIDIA driver), then *Retry GPU*. `vulkaninfo --summary` shows what Vulkan sees. |
| *The Vulkan driver could not be initialized* / *did not answer in time* | Driver problem, a remote desktop session or a service account without access to the GPU. Run ContextIndex in a session with GPU access or update the driver; *Retry GPU*. |
| *No GPU that llama.cpp can use* | No GPU, only a software renderer, or a GPU older than Vulkan 1.2 (old Intel HD). CPU. |
| *Not a single layer fits* / *Less than half of the model fits* | Too little **free** video memory (other programs use it), or the context length is large: close GPU-heavy programs, choose a smaller model or context, or force *GPU layers*. |
| *The Vulkan build of llama.cpp could not be loaded* | The Vulkan native files are missing or a dependency is missing; the CPU build runs. Check that `runtimes/<rid>/native/vulkan/` exists next to the application. |
| *llama.cpp's Vulkan backend could not initialize the GPU* | ggml did not list the GPU (e.g. hidden by `GGML_VK_VISIBLE_DEVICES`). |
| *Loading the model onto the GPU failed* | Often too little video memory, or the driver could not create the device (seen on an AMD Radeon 890M: `ErrorExtensionNotPresent`). Remembered for the device; update the driver, then *Retry GPU*. |
| *The GPU was clearly slower than the CPU in the self-test* / *The GPU self-test failed* | Remembered until the driver or ContextIndex changes; *Retry GPU* tests again. |
| *The GPU failed during an answer* | Driver reset, sleep, eGPU unplugged. The CPU is used until *Retry GPU*. |
| *An earlier GPU step did not finish* | The process ended during a GPU initialization (driver crash, or the process was killed). *Retry GPU* when the cause is fixed. |
| *restart ContextIndex to use the GPU* | The CPU build was loaded in this process (GPU was off): restart. |

### Measured: CPU and GPU

Reference laptop: AMD Ryzen AI 9 HX 370 (12 cores / 24 threads, CPU build AVX-512), 32 GB RAM, **NVIDIA GeForce RTX 5080 Laptop GPU**
(16 GB, Blackwell, driver 591.84, Vulkan 1.4.325) and **AMD Radeon 890M** (integrated, driver 32.0.13062.3005, Vulkan 1.3.302). Real
backend through the opt-in test `ChatGpuRealTests` (one process per row), context 4,096 tokens, greedy decoding (temperature 0, fixed
seed), after a warm-up; "long prompt" = 1,149 prompt tokens (second run: the driver's shader cache warm), "short" = 23 prompt tokens.
Conditions: other programs were running (3.6-3.8 GB of the GPU's memory and 22-25 GB of the RAM in use by them, CPU 0-26 % busy before each
run), mains power.

| Model | Backend | Prompt processing (long) | Generation | First token: long / short prompt | Video memory used | CPU threads |
|---|---|---|---|---|---|---|
| Qwen3 1.7B Q8_0 | CPU | 262 tokens/s | 25-28 tokens/s | 4.4 s / 0.28 s | – | 12 |
| Qwen3 1.7B Q8_0 | RTX 5080 (29/29 layers) | 2,060 tokens/s | 144-156 tokens/s | 0.56 s / 0.51 s | 2.5 GB | 4 |
| Qwen3 4B Q4_K_M | CPU | 160 tokens/s | 21-23 tokens/s | 7.2 s / 0.36 s | – | 12 |
| Qwen3 4B Q4_K_M | RTX 5080 (37/37 layers) | 1,452 tokens/s | 116 tokens/s | 0.79 s / 0.57 s | 3.3 GB | 4 |
| Qwen3 8B Q4_K_M | CPU | 86 tokens/s | 12-13 tokens/s | 13.4 s / 0.59 s | – | 12 |
| Qwen3 8B Q4_K_M | RTX 5080 (37/37 layers) | 1,143 tokens/s | 61-63 tokens/s | 1.0 s / 0.61 s | 5.4 GB | 4 |
| any | Radeon 890M | – | – | – | – | – |

- **RTX 5080:** 5-6× faster generation and 7-13× faster prompt processing; the self-test measured 145 vs 24 tokens/s (Qwen3 1.7B) and kept
  the GPU. Blackwell needs nothing special with Vulkan (the shaders are compiled by the driver).
- **Radeon 890M:** llama.cpp's Vulkan backend (LLamaSharp 0.30) cannot create the device with this AMD driver
  (`vk::PhysicalDevice::createDevice: ErrorExtensionNotPresent`), for every model. The load fell back to the CPU (CPU speed as above), the
  failure was remembered and later starts did not touch the device again. With *GPU: automatic* the 890M is never chosen on this laptop
  (the RTX 5080 is discrete). In the process where the device creation failed, ggml's Vulkan backend crashed when the process exited
  (`vkDestroyFence: Invalid device`, after shutdown): that is why such a device is remembered and hidden from llama.cpp afterwards.
- **Same answers:** with greedy decoding, the long-prompt answers of Qwen3 4B and 8B were identical on CPU and GPU. The other four
  answers (both short prompts, and Qwen3 1.7B's long prompt) had the same content but different wording after a few dozen tokens. GPU and
  CPU add floating-point numbers in a different order, so a near-tie between two tokens can go either way.
- **Simulated failures on the same machine** (real native code): all Vulkan devices hidden (`GGML_VK_VISIBLE_DEVICES=99`) → CPU with
  *llama.cpp's Vulkan backend could not initialize the GPU*; the Vulkan build made unloadable (its `ggml-vulkan.dll` removed, as without
  `vulkan-1.dll`) → LLamaSharp loaded the CPU build, *The Vulkan build of llama.cpp could not be loaded*; *GPU acceleration: Off* → the CPU
  build only. Each answered normally.

The first answer after installing ContextIndex or a new driver is slower once per quantization type: the driver compiles llama.cpp's
Vulkan shaders (measured: about 13 s for the first long prompt of Qwen3 1.7B and of Qwen3 4B on the RTX 5080; the driver caches them
afterwards). Each answer creates its own context, which costs about 0.2-0.3 s more on the GPU than on the CPU (visible in the first token
of very short prompts).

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
- Parallel chats of a model run in separate llama.cpp contexts (one key/value cache each), not in one batched context: memory grows
  linearly with the parallel chats, and on the CPU parallel answers share the cores (the throughput per answer drops). CPU and GPU load are
  machine totals - all models run in one process. The memory budget works with estimates (weights, cache, buffers), not with measured
  free memory; video memory is planned from the GPU's free memory at load time.
- GPU: Vulkan on win-x64 and linux-x64 only (no Metal, no CUDA, no ARM64); one GPU per model (no split across GPUs); the native build
  (Vulkan or CPU) is chosen once per process. llama.cpp ends the process on some fatal Vulkan errors (for example a device lost inside
  the driver) instead of reporting them. ContextIndex cannot catch such an error, but it notices it at the next start and keeps the GPU
  off until *Retry GPU*. Errors that llama.cpp does report fall back to the CPU without ending the process.
- Load progress: llama.cpp reports the tensors only, in one pass - reading the file and copying to the GPU are not separate, the time
  before its first tick (metadata, buffer allocation) shows 0 %, and a memory-mapped CPU load finishes its ticks quickly while the
  operating system pages the file in later (during the first answer). The context (key/value cache) is created by each answer, not at load,
  so *Preparing the context* is short and the first answer's prompt processing comes after the 100 %. A second question for a model that
  is loading sees the same progress; other chat pages see it with their 5-second refresh.
- Multimodal inputs (images) are not supported; tools are limited to the read-only project tools.
- Background answers live in the process that runs them: a restart cannot continue one - it is stored as *Interrupted* with the text of its
  last checkpoint (up to 2 seconds of text can be lost). Answers asked through the HTTP API are not background answers (they stop when the
  client disconnects and cannot be re-attached). The browser tab's visibility is not considered: a conversation shown in a hidden tab
  counts as seen when its answer arrives. There is no "your answer is ready" notification outside the chat page and the navigation badge.
- Access requests recognize common phrasings only (see [Access requests](#access-requests)); a question about the user's projects in other
  words goes to the model, and the request is offered afterwards only when the answer says that it cannot see the projects.
- The deterministic lookup recognizes common phrasings; other questions about project data depend on the model calling a tool (Qwen-family
  models) or on the passages of the search. Counts on disk are bounded (200,000 entries, 4 s) and say so when they stop early.
- Estimated memory and tokens per second in the Hugging Face search are estimates from the parameter count and the quantization (and the
  measured speed of the loaded model, when there is one).
