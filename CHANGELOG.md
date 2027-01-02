<!-- Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026-2027 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# Changelog

All notable changes to ContextIndex are documented in this file. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html) ([docs/VERSIONING.md](docs/VERSIONING.md)).

The release workflow publishes the section of a version as its release notes; a release without a section here fails. A version may
start with `### Highlights`: a few plain-language bullets for end users, shown first on the in-app *Release notes* page and in the GitHub
release ([docs/RELEASING.md](docs/RELEASING.md#release-notes-and-highlights)).

## [Unreleased]

## [0.9.1-beta.2] - 2027-01-02

### Fixed

- **The server tray icon still did not appear right after installing or upgrading the Windows service, only at the next sign-in:**
  the Scheduled Task that shows it is registered for the Users group rather than one specific signed-in user, and Windows Task
  Scheduler refuses to start such a task on demand (`schtasks /Run`) - only its own sign-in trigger can resolve which user to run it
  as. The install now starts the icon directly in whichever session is at the computer's console right now, instead of relying on
  that `/Run` call, which silently failed every time. The scheduled task itself is unaffected and still shows the icon at every
  future sign-in regardless.

## [0.9.1-beta.1] - 2027-01-02

### Fixed

- **Installing the Windows service could leave the server tray icon unregistered:** real-time antivirus scanning a file the install had
  just created under `%ProgramData%` could briefly hold it, so `schtasks` reading it right away sometimes failed with "the process
  cannot access the file because it is being used by another process." The install now retries that read a few times with a short,
  growing delay before giving up.

## [0.9.0-beta.11] - 2027-01-01

### Fixed

- **The server tray icon now also appears when ContextIndex runs as a Windows service:** `contextindex service install` registers a
  Scheduled Task that starts `contextindex tray` in every interactive session (it has no desktop of its own to start one beside the web
  host the way an interactive run does); the icon polls the service over HTTP, exactly like the interactive tray already did, so it
  shows the same running/not-reachable status, URL(s) and menu. `contextindex service uninstall` removes the task again and stops any
  running icon. A user who both runs the service and starts the web host by hand still gets only one icon (the tray's own per-OS-user
  lock already covered this).

## [0.9.0-beta.10] - 2026-12-31

### Added

- **API keys can be rotated, not just revoked:** the API keys page, HTTP API (`POST /api/v1/account/api-keys/{id}/rotate`) and CLI
  (`api-keys rotate`) now offer a one-step revoke-and-replace: the old key stops working immediately and a new key with the same
  name, projects, scopes and expiry takes its place, with its secret shown once. Owner only (never an administrator rotating
  another user's key, who would otherwise silently receive a live credential); a caller authenticated with an API key may rotate
  only the exact key that authenticated it.
- **The server now has its own tray icon:** `contextindex tray` shows the ContextIndex server's status (running or not reachable), its
  URL(s), "Open the dashboard", "Open logs" (the Administration → Logs page) and, when a newer release is available, "Update available:
  v…" (opens Administration → Updates) in the Windows notification area, started automatically beside the web host whenever it runs
  with a desktop (never as a Windows service). Its icon is deliberately distinct from the client agent's own tray icon
  (`contextindex-agent tray`), so a user running both can tell them apart at a glance.

### Fixed

- **The embedding models catalog no longer buries new models below a wall of downloaded ones:** a not-yet-downloaded model is now
  always shown, and already-downloaded models collapse to a short list with a "Load more" button.

## [0.9.0-beta.9] - 2026-12-30

### Added

- **The account dashboard lists each server's client devices:** under ContextIndex Cloud, a linked server now reports the devices
  connected to it (name, OS, last seen, connection status only), shown first; renaming or revoking a device is sent back to the
  server and applied through its existing device management, with the same audit trail. A new business-account role can manage
  devices without the full owner permissions.

### Fixed

- **`contextindex mcp` no longer lingers as an orphan process:** the stdio MCP server already exited when its stdin pipe closed, but the
  stdin stream it reads is now wrapped so every read is timestamped; if no byte is read for 2 hours (the parent is gone but, for some
  reason outside this process's control, never actually closed the pipe) the process now stops itself instead of running forever.
- **Arabic and other right-to-left text of a PDF exported by a word processor (for example Word) can be searched again:** such a file
  often places every word where it is read but draws the letters of a right-to-left word backwards; the PDF analyzer no longer mistakes
  this for a line printed to PDF whole (which is backwards from its first glyph to its last) and move every word to the wrong place while
  fixing the letters of each. PDF analyzer 1.2.0: indexed PDF files are analyzed again on the next run. This fix is in the previous
  in-process PDF reader only; the default reader of ContextIndex Engine does not yet have it (tracked separately).

## [0.9.0-beta.8] - 2026-12-25

### Changed

- **Usage statistics send exact index totals:** `state.files`, `state.chunks`, `state.entities` and `state.relations` of the anonymous
  usage statistics are now the exact numbers instead of ranges such as `10k-99k` (`unknown` when unavailable, as before). This applies to
  every installation that has usage statistics on; the preview shows the values before they are sent.
- **Informal address in every language:** the dashboard, the tray menu of the client agent, the e-mails and other notifications, the API and
  command line reference and the documentation now address you informally in French (tu), Spanish (tú), Portuguese (tu), Greek (εσύ) and
  Turkish (sen), as they already did in German and Italian. Arabic stays Modern Standard Arabic.
- **Web search of the chat uses ContextIndex Engine:** SearXNG is asked and result pages are read by the engine, which checks addresses more
  strictly (cloud metadata services outside the link-local range, reserved IPv6 ranges) and uses no proxy. If SearXNG can only be reached
  through a proxy, switch off *Web search with ContextIndex Engine* in the AI model settings: the previous web search stays available for
  this release. New metrics: `contextindex.chat.web.duration` and `contextindex.chat.web.received`.
- **Word, PowerPoint and Excel attachments are read by ContextIndex Engine:** footnotes, content controls and tables inside tables are now
  indexed; the author and subject of a file are no longer recorded. Files with more than 8 million characters or 2 million cells are
  refused instead of indexed in part. Indexed Office files are read again once. The setting `attachmentOfficeEngineReader` (*Settings >
  Attachments*) brings the previous readers back for this release.
- **Embedding models are installed by ContextIndex Engine:** an interrupted download of a catalog model continues where it stopped, and
  only the damaged files of a model are downloaded again. Installed models stay as they are. The configuration key
  `ContextIndex:Models:EngineInstaller=false` brings the previous installer back for this release.
- **Local embedding models use ContextIndex Engine on the CPU:** it splits the texts into tokens and computes the vectors. They are the same
  as before, so nothing is embedded again. Cancelling the load of a model now also stops a load on the CPU that is already running. The
  configuration key `ContextIndex:Embeddings:EngineInference=false` brings the previous code back for this release.
- **Local embedding models use ContextIndex Engine on GPUs with DirectML too:** the vectors stay valid and nothing is embedded again. A GPU
  that cannot run a model is reported with the same reason as before. Acceleration plugins, WebGPU, CoreML and NPUs compute as before. The
  configuration key `ContextIndex:Embeddings:EngineGpuInference=false` brings the previous GPU sessions back for this release.
- **ContextIndex Engine measures which device is faster for a local embedding model:** the automatic choice between the CPU and the GPU
  follows the same rules as before, and stored measurements stay valid. The configuration key
  `ContextIndex:Embeddings:EngineCalibration=false` brings the previous measurement back for this release.
- **ContextIndex Engine checks whether two devices give the same vectors:** it embeds and compares the probe texts of the device check, on the CPU and
  on GPUs with DirectML. Stored probes, thresholds and fallback policies stay as they are. The configuration key
  `ContextIndex:Embeddings:EngineDeviceCheck=false` brings the previous measurement back for this release.
- **ContextIndex Engine gives the texts of an indexing run to the devices that compute the embeddings**, also to several devices at once with a
  plugin for device pools. Plugins, batch settings, pauses and the figures per device work as before. A request to an embedding server that
  exceeds its time limit is now tried again and then reported as a failure; before, its texts could stay without a vector unnoticed. The
  configuration key `ContextIndex:Embeddings:EngineDispatcher=false` brings the previous distribution back for this release.
- **ContextIndex Engine runs the work of an indexing run:** it decides how a run ended and measures its stages. The index, the analyzers, plugins,
  pauses and the progress are the same as before. The configuration key `ContextIndex:Indexing:EnginePipeline=false` brings the previous code back
  for this release.
- **ContextIndex Engine runs the local chat models** for text on the CPU or on one GPU: the answers are the same as before, and with a GPU the
  first words appear sooner. Devices, plugins, the self-test of the GPU and the model settings work as before. Models that read images, that are
  split across several GPUs or whose format the engine cannot run in the same way use the previous runtime by themselves. The configuration key
  `ContextIndex:Chat:EngineLlamaCppRuntime=false` brings the previous runtime back for this release.
- **Search index of ContextIndex Engine (in testing, off by default):** with `ContextIndex:Storage:EngineIndex=true`, an administrator can build
  a second search index for a project from its stored content, without reading files or computing vectors again. It is compared with the
  project's own tables before searches use it, and one command switches back. The project's own tables stay as they are. Commands:
  `contextindex projects storage engine-index show`, `rebuild`, `confirm` and `revert`; the HTTP API has the same operations.

### Fixed

- **Grafana dashboard shows the first chat answer:** *Tokens per second by model*, *Tokens in and out by model*, *p95 time to first token*,
  *Retrieved passages per answer* and *p95 model load time* stayed empty or at zero for the first answer after a start. They now show it,
  also right after a restart. Import `deploy/grafana/contextindex-dashboard.json` again to get the change.
- **Plugin store looked empty on a new installation:** while the first download of the signed catalog was still running, the store said
  that nothing was there (the plugin catalog is off) and offered to set it up. It now shows that it is loading and lists the plugins when
  the download ends; if the ContextIndex Cloud cannot be reached, the first visit says so and offers Retry. A failed first download is
  also tried again when the store is opened a minute or more later, instead of only after an hour.
- **Arrow keys on page tabs right after opening a page:** on a slow connection or a busy server the page heading or the
  linked section could take the focus from a tab you were already on, and the next arrow key, Home or End did nothing. The tab now keeps the focus.
- **Watch mode indexed projects although nothing had changed:** builds, Git commands, a mere listing of the folder (also by the indexing
  itself) and files saved again with the same content each started an indexing run that found nothing, constantly with many watched
  projects. Notifications of excluded folders, of Git's own files and of files that are not indexed are now ignored, and a run is only
  queued when the files differ from the index; otherwise there is no run, history row, audit entry or usage count. Real changes are
  indexed as before.
- **Update check for beta installations:** an installation running a prerelease (for example 0.9.0-beta.6) on the default channel
  *Stable* said it was up to date and sent no notification although a newer beta was published. It is now also offered newer
  prereleases until a newer final release is published; the updates page, the notifications (in-app, e-mail, Telegram, webhooks) and the
  installation from the application follow the same rule. Stored settings need no change.
- **Indexing throughput on the Overview stayed empty:** the chart showed the last 24 indexing runs of any kind. With automatic indexing
  every project adds a run every 30 minutes, mostly without a change, so the runs that had indexed changed files disappeared after a few
  hours and an empty grid was left. The chart (also *Indexing activity* on the Operations dashboard) now shows the last 24 runs that
  changed files, a small run next to a large one stays visible, and a run that ends right after the page was opened appears without a
  reload. *Recent activity* no longer runs empty while many runs are queued.

### Security

- **Stricter address checks for outgoing connections:** update checks, model downloads, web pages and webhooks no longer connect to the
  metadata services of cloud providers outside the link-local range (for example 168.63.129.16), nor to reserved IPv6 ranges.
- **Hidden chat control tokens:** a project file, web page, attachment or note could hide a control token of the chat model from the
  filter with an invisible character inside it (for example `<|im_end|>` with a control character after the `<`). Invisible characters
  are now removed first, more tokens are recognized, and earlier questions and answers and the model's own tool calls are filtered too.
  The joiners and direction marks of Arabic, Persian and Hebrew text stay.

## [0.9.0-beta.7] - 2026-12-17

### Highlights

- **Help with ContextIndex:** questions about ContextIndex and its dashboard are answered from its own documentation, which every
  release includes, with links to the pages; a chat mode of its own answers from the documentation only. Coding agents search the
  same pages with the MCP tool `search_documentation`.
- **Images in the chat:** the chat takes images and files through the new chat attachments plugin point, and local chat models can
  read images: the model catalog has Qwen3-VL 2B and Qwen3-VL 8B.
- **One start file for Docker with PostgreSQL:** each release has `contextindex-<version>-docker.zip`; one start file creates the
  passwords, starts ContextIndex with PostgreSQL and opens it in the browser. Every new project then gets its own PostgreSQL database.
- **An easier first start:** the first-run setup recommends and downloads an embedding model and a chat model that fit the server,
  the chat is on by default, and the top bar shows running model downloads and indexing runs.
- **Client agent:** it keeps working offline and catches up when the network returns, uploads only what differs from a company Git
  repository, sets up the company MCP server in Claude Code, VS Code and Cursor, shows its status in a tray icon, and administrators
  see usage reports per user and per team.
- **Arabic text in PDF files can be searched:** right-to-left text (Arabic, Hebrew, Persian, Urdu) of a PDF is indexed in reading
  order. **After the update, each project's next indexing run reads its PDF files again**; projects without automatic runs need one run
  started by hand.
- **Documentation per release:** the documentation site keeps one version per minor release (`docs.contextindex.ch/docs/0.9/…`), the
  latest release at the usual address and the work in progress as *Next*; a version menu below the top bar switches between them. The Help
  icon of the application opens the page of the version you are running.

### Added

- **Chat with the documentation:** every release includes ContextIndex's own documentation as a ready search source. A question about
  ContextIndex or its dashboard is answered from it first, with links to the pages, in the nine UI languages (English where a page is
  missing); when the documentation does not cover it, the assistant says so. Nothing has to be added or indexed, and no embedding model
  or network is needed. Questions about your own code are never answered from it.
- **Help with ContextIndex:** a chat mode of its own, offered as a card on a new conversation (with example questions) and as a button under
  the question. Every question is answered from the documentation only: no project search, no web search, no access request. Also over the
  REST API (`documentationOnly`) and the command line (`--documentation-only`).
- **MCP tool `search_documentation`:** coding agents search the same pages; the server instructions tell them to use it first for
  questions about ContextIndex.
- **Images and files in the chat (plugin point):** the composer has **Add image** and **Add file**, and takes pasted and dropped
  files. A plugin of the new extension point `chat-attachments` (plugin API 1.10) decides what is accepted and what the model receives;
  without one the buttons name the plugin that is needed. Attachments are stored per conversation on the server, checked by content,
  limited in size and number, audited, and deleted with their conversation.
  Also over the API (`/api/v1/chat/conversations/{id}/attachments`) and the CLI (`chat attachments list|add|remove`).
- Local chat models read attached images: the catalog has Qwen3-VL 2B and Qwen3-VL 8B (Apache-2.0), downloaded and verified with their
  image projector.
- **One start file for Docker with PostgreSQL:** each release has `contextindex-<version>-docker.zip`. `start-contextindex.ps1` (Windows)
  or `start-contextindex.sh` (Linux, macOS) generates the database passwords into `.env`, starts ContextIndex of that version with
  PostgreSQL, waits until it answers and opens it in the browser. Running it again keeps the passwords and the data.
  On such a new installation every new project gets its own PostgreSQL database with no step under Administration: the first start
  saves the bundled server as the database connection (runtime role without CREATEDB) and makes it the default for new projects
  (audited). A later start never overwrites an administrator's choice; installations made without the start file are unchanged.
- **Your folders in Docker without editing a file:** at the first start the start file asks which folder holds your projects (a Windows
  folder dialog; on Linux and macOS a question in the terminal; skippable) and mounts it read-only, through a generated
  `compose.host-folders.yaml`; running it again offers to add another folder (default no, never asked without a console). A whole drive,
  system folders and the folder with `.env` are refused, the whole user folder only after a confirmation. The data volumes are kept.
- **Browse button for folder paths:** next to every folder field (adding a project, a project's sources) a server-side folder browser lists
  the folders the source policy lets an administrator choose, folder names only. In Docker it shows the paths of your computer, and a pasted
  Windows path is translated to its container path; a folder that is not shared says to run the start file again. API
  `GET /api/v1/admin/source-policy/folders`, CLI `contextindex source-policy folders` (administrators; read-only API keys are refused).
- **Watch mode on folders mounted from Windows:** they deliver no file change notifications, so projects in watch mode check their files
  every minute and index when something changed.
- **NVIDIA GPU in Docker:** the start file uses the GPU when an NVIDIA card works in Docker (a test container decides; otherwise, or when
  that start fails, the CPU), with `compose.release.gpu.yaml` and the same data and model volumes. Each release publishes the image
  `<version>-gpu-nvidia` (`linux/amd64`) with the same vulnerability scan, SBOM, provenance and signature as the main image.
- **Default models in the first-run setup:** a new step chooses the embedding model for new projects and the default chat model, each
  with a recommendation preselected from the server's memory, processor threads, graphics card and free disk space. The downloads start
  after the administrator is created and run in the background; a server without internet access still finishes the setup.
- **The version is shown on every page of the first-run setup.**
- **Model downloads in the top bar** (administrators): the running and recently ended chat and embedding model downloads with their
  progress, next to the notifications, with links to the model pages.
- **Indexing runs in the top bar:** a badge counts the runs that are indexing now in the projects you can read; the list (at most 100)
  shows project, stage and progress and links to each run.
- **Client agent usage reports:** administrators see, per user and per team (identity-provider group), the devices, projects, folders,
  files and storage and the syncs, uploads, index runs and indexing time of the last 7, 30 or 90 days, on *Client agents* > *Usage*;
  each user sees their own numbers on their *Client agents* page. Also `contextindex agents usage show [--all] [--days]` and
  `GET /api/v1/admin/client-agents/usage` / `GET /api/v1/account/agent/usage`. Numbers only: no names of folders or files, no paths, no
  content. Finished sync sessions older than the usage retention are now deleted (the last 7 days are kept for the diagnostics).
- **Client agent tray icon:** `contextindex-agent tray` (started by `run --background` on a desktop) shows the status of the agent in the
  Windows notification area, the macOS menu bar or a Linux panel, with connect, pause, resume, open the dashboard and hide, in the nine
  UI languages. No third-party UI library; servers without a desktop are unchanged (`CONTEXTINDEX_AGENT_TRAY=0` switches it off).
  Linux needs GTK 3 with `libayatana-appindicator3`; the packages add an XDG autostart entry.
- **Git-aware sync for the client agent:** a folder that is a Git working copy of a repository the server also indexes as a company
  project (a remote-mirror folder) uploads only what differs from it. The agent names the commits its working copy is based on (commit
  ids only), and the server takes every unchanged file from its own copy of the repository, but only from a project the owner can read,
  only for paths that project indexes, and only when the content's hash is the one the agent reported. CRLF checkouts match too.
- **Client agent sets up AI tools:** `contextindex-agent tools setup` adds the company server's MCP entry to Claude Code, VS Code and
  Cursor of the OS user, `tools list` shows it and `tools remove` takes it out again. Opt-in, with a dry run; other servers stay, the
  previous file is backed up, and no password, device token or API key is written (OAuth sign-in, or a reference to your own read-only
  API key).
- **Client agent storage quota per group:** the policy takes quotas for identity-provider groups (dashboard, the policy API and
  `agents policy set --group-quota-mb developers=20480`), next to the default and each user's own quota. A user's own quota comes first,
  then the largest quota of their groups, then the default. The personal areas, the diagnostics, the API and `agents areas list` show
  the effective quota and where it comes from. Lowering a quota below what is used blocks new uploads and deletes nothing.
- **Plain HTTP to chat model servers in the private network:** a new administrator setting, *Allow plain HTTP in the private network*
  (`allowPrivateNetworkHttp`, off by default), lets Ollama and OpenAI-compatible endpoints on other machines use `http://` when every
  address their name resolves to is private (RFC 1918 or IPv6 unique local `fc00::/7`; never link-local/cloud metadata, `0.0.0.0`,
  multicast, carrier-grade NAT or public addresses). It needs endpoints on other machines to be allowed and its own consent in a
  warning dialog (`privateNetworkHttpConsent=true` over the API, `chat settings set --consent-private-network-http` in the CLI), audited
  as `chat.private-network-http-consented` and `chat.settings-changed` (old -> new). Every connection resolves the name again, checks
  every address and connects to the checked address itself (no DNS rebinding), never through a proxy and never following a redirect,
  so neither the text nor the API key reach a public address unencrypted. Saving refuses a name that resolves outside the private
  network.
- **Versioned documentation:** the documentation site uses Docusaurus' versioning: `/docs/…` is the latest release, `/docs/<minor>/…`
  an older one and `/docs/next/…` the pages of `main`. The release step `npm run docs-version -- cut <release>` in `docs-site/` creates the
  version of a release or, for a later release of the same minor, updates it (pages, translations, sidebars, screenshots); it is
  rehearsed by `npm test` on a throwaway site and described in the developer guide (*Contributing and releases → Cutting the documentation
  version*, *Documentation and screenshots → Versions*). No version is cut yet.
- **Screenshots published once per content:** the site serves every screenshot as `img/docs/<hash>.webp`, shared by all languages and
  versions, so a new version costs only the images that changed; `npm run fetch-version-screenshots` brings the images of a version that
  no longer exist among the current ones from the tag `docs-screenshots-<version>`. The build prints where the bytes are and fails above
  `DOCS_MAX_SITE_MB` (950), the margin below the 1 GB of GitHub Pages; `DOCS_ONLY_VERSIONS` builds fewer versions.
- **`ContextIndex:Documentation:Version`:** the documentation version the Help links open; empty (default) is the version of the running
  build (`0.9` for any 0.9 release, `next` for a development build), `latest` the unprefixed address of the latest release.

### Changed

- **The chat is on by default.** An installation where an administrator saved chat settings keeps the stored value; one that never saved
  them now has the chat on. Without a downloaded chat model the chat page says what to do next, and no model or native runtime is loaded.
- **Sidebar sections open and close.** Only the first section and the one of the current page start open, plugin pages included; the
  browser remembers what you open and close. The collapsed icon-only sidebar shows every entry.
- **The plugin store checks the signed catalog by itself:** when the store opens (at most once an hour) and once a day in the
  background, also right after an update to another version. A server without internet access skips the check quietly and keeps the
  last verified catalog. Administrators can switch this off in the ContextIndex Cloud section (also `catalogAutoCheck` in
  `PUT /api/v1/admin/cloud/settings` and `contextindex cloud settings --catalog-auto-check on|off`); **Check the catalog** still works.
- **Client agent offline queue:** while the server cannot be reached or is busy, `contextindex-agent run` records the changed files
  locally (paths and hashes, no content) and `status` shows them as queued with the time since when the server has not answered; such a
  folder is *waiting*, not in error. A network change (for example a VPN connecting) ends the wait at once, and the first attempt after
  an outage fetches the server's current rules before anything is uploaded, so exclusions or a stricter secret scan set meanwhile apply
  to the queued changes.
- On wide screens the page content is centred instead of staying at the side.
- **Help links include the version:** the Help icon, the setup page, the release notes page and the other links into the documentation open
  the page of the version you run (`docs/0.9/user-guide/…`) instead of the latest release.

### Fixed

- **Right-to-left text in PDF files** (for example printed to PDF by a browser) was indexed as the PDF draws it: words and letters
  reversed and Arabic as presentation forms, so no query found it. Such lines are now put into logical order glyph by glyph (ligatures
  included), presentation forms become ordinary letters and no space is left before an offset vowel mark; lines without right-to-left
  text are unchanged. The PDF analyzer's version is now 1.1.0, which has indexed PDF files analyzed again.
- A model download that just finished or failed can be started again at once; before, a retry in that moment was refused
  with "already running".
- The setup wizard's PostgreSQL password field shows that a password is stored, instead of looking empty after a failed test.
- The link to ContextIndex Cloud could be lost when the page, the link check and the background worker saved the connection state at
  the same time.

### Security

- On Windows the Vulkan loader is loaded from System32 only; before, a machine without Vulkan could load a `vulkan-1.dll` from
  the default search path.
- The chat also defuses Llama 2, Mistral and DeepSeek control tokens that project files or web pages contain.
- **Running indexing runs are listed only for readable projects:** the *Indexing* page could show the running runs of projects a user
  may not read, and the Overview, the navigation badge and the system monitor counted or listed them; the live model usage (cards and
  `GET /api/v1/admin/live-usage`) named them, also other users' personal projects to administrators.

## [0.9.0-beta.6] - 2026-12-12

### Highlights

- **Licensing settings per plugin:** the plugin store takes each plugin's licensing settings from the signed catalog: whether a free
  Personal licence is offered, how long a free licence runs before it is renewed, and, for a plugin with a basic and an advanced level,
  which level the installed licence grants.
- **Free-licence declaration:** before ContextIndex requests a free licence, an administrator states once who uses it (a private
  person, privately or for a project, or a company or organisation). The statement is asked again only when the licence terms change,
  and it changes nothing the free licences allow.
- **Contributor agreement 1.1:** contributions are accepted under the Contributor Copyright Assignment Agreement 1.1, which names
  CISAL 1.1; authors who accepted 1.0 accept 1.1 once.
- **Arabic keyword search ignores diacritics:** a word is found whether the text or the query carries tashkeel or tatweel. **After the
  update, every project's next indexing run parses and chunks every file again once** (roughly a full indexing run without the
  embedding step; stored embeddings are kept). Projects without automatic runs need one run started by hand; until then, older text
  with Arabic diacritics stays unfindable by keyword.
- **Chat conversations:** they are kept until their user deletes them (automatic deletion only when an administrator sets a period),
  and deleting a user account deletes that user's conversations.
- **ONNX Runtime telemetry off:** ContextIndex switches off the usage data the official ONNX Runtime builds collect for Microsoft
  (on Windows with the default DirectML build only partly: its start-up event is still written).

### Added

- **Free-licence declaration:** before ContextIndex requests a free licence, an administrator states who uses it: a private person (for
  private purposes or for a project: work, a client or a business) or a company or organisation. It is asked once per installation and
  again when the licence terms change, on every path: the store's install dialogs (every free plugin) and the free Personal licence ask
  it, and so does the plugin upload when the server held the free licence back (then it requests the licence); the CLI asks the
  two questions on the terminal before `cloud free-license`, `cloud free-plugin-license` and the install of a free plugin (or takes
  `--use person-private|person-project|organisation`; without a terminal and without `--use` it stops with exit code 2 and sends
  nothing); the HTTP API refuses a free licence request without `use` while none is stored for the current licence terms (400, field
  `use`); `plugins install --use` also works without `--server`. No new free licence is requested without a statement for the current
  licence terms (installs report `freeLicense: statement-required`, also in the items of `plugins host-version-update`); renewals of
  existing licences go on with the stored statement. The ContextIndex Cloud page shows
  it and lets you change it (audited `cloud.free-license-declaration.changed`, old → new). It is sent with every free licence request,
  renewals included, and the ContextIndex Cloud records it with the licence and the licence-terms version. It changes nothing the free
  licences allow. Free licences requested by 0.9.0-beta.5 or older are renewed as before and recorded as "not stated" until the
  statement is made; their administrators get the notification `plugin.free_license_statement` once per licence-terms version (also when
  the statement was made for older licence terms), with a link to the statement. HTTP API `GET`/`PUT /api/v1/admin/cloud/free-license-declaration` (and `use` in the bodies of
  `POST .../free-plugin-licenses/{pluginId}` and `POST .../store/{pluginId}/free-license`), CLI `cloud free-license-declaration`,
  `cloud free-license-declare --use` and `--use` on the free licence and plugin install commands.

### Changed

- **Contributor agreement: CCA 1.1.** The Contributor Copyright Assignment Agreement 1.1 of 12 December 2026 (`CONTRIBUTOR_ASSIGNMENT.md`)
  names CISAL 1.1 as the related project license; no other wording changed. The CCA check asks for the 1.1 acceptance sentence (new
  SHA-256) and stores the records in a new signatures folder (`signatures/cca-1.1`); authors who accepted 1.0 accept 1.1 once. The 1.0
  text is kept byte for byte in `docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`, and `RepositoryHygieneTests` checks that it still has the
  hash its acceptance records name. Documentation: [Contributing](docs-site/docs/developer-guide/contributing.md#the-cca-check).
- **Chat conversations are kept until their user deletes them.** The daily maintenance deleted conversations without activity after
  90 days by default; now nothing is deleted automatically unless an administrator chooses a period in *AI models → Settings*
  (*Delete inactive conversations after*: Never, the default, or 1 month to 2 years; `retentionDays` in the API and the CLI, 0 = never).
  The chat page shows the retention note only while such a period is set. Settings saved with 0.9.0-beta.5 or earlier stored the old
  default of 90 days with every save: the upgrade turns that 90 into Never (any other value stays, and a period chosen after the upgrade,
  90 days included, is kept). Turning the deletion on, or shortening it, needs a second confirmation (a dialog;
  `confirmConversationCleanup=true` in the API, a question or `--yes` in `chat settings set`), and every run that deleted conversations is
  audited (`chat.conversations-expired`, with the number only).
- **Plugin licensing settings from the signed catalog:** the plugin store reads each plugin's licensing settings from the signed
  catalog (`licensingModel`) instead of assuming one model for every plugin. A plugin without a free Personal licence no longer shows
  the free-licence offer, the free licence's renewal period can differ per plugin, and a plugin with a basic and an advanced level
  shows which level the installed licence grants. Catalogs without these settings keep the previous behaviour.
- **Deleting a user account deletes the user's chat conversations.** Until now they stayed in the database without anyone who could
  open them. Every account deletion (dashboard, `DELETE /api/v1/admin/users/{user}`, `users delete`) now deletes the user's conversations
  with their messages, evidence, citations and memory notes, and the user's own chat memory; running answers are stopped first. The
  delete confirmation names how many conversations there are (`GET /api/v1/admin/chat/users/{user}` returns the number; the CLI asks
  with it), and the audit log records `chat.account-conversations-deleted` with the number only. Disabling an account deletes nothing.
- **Licensing notices for plugins:** ContextIndex can show licensing notices for installed plugins from the ContextIndex Cloud
  (notification type `plugin.licensing_change`, in-app by default).
- **Free Personal licences are no longer renewed over a trial or a bought licence:** the automatic renewal of a free Personal
  licence now skips (and forgets) it when a usable trial or paid licence of the plugin was installed since, like the free-plugin
  licence already did.

### Fixed

- **ONNX Runtime telemetry:** the official ONNX Runtime builds that run the local embedding models collect usage data for Microsoft by
  default. ContextIndex now switches it off before ONNX Runtime starts on Linux and macOS (`ORT_DISABLE_TELEMETRY=1`) and in Windows
  builds with the CPU runtime (ONNX Runtime's internal `ORT_RUNNING_UNIT_TESTS` switch). **The default Windows build (DirectML,
  ONNX Runtime 1.24.4) is only partly covered:** it has no such switch, so its start-up event is still written to Windows event tracing
  (runtime version, CPU, memory); later events are switched off. No elevated event trace has been recorded.
- **Keyword search in Arabic:** a word is found whether the text or the query carries its diacritics (tashkeel: harakat, tanween,
  shadda, sukun, the superscript alef) and tatweel, on SQLite and PostgreSQL: `كتب`, `كَتَبَ` and `كتـــب` find each other. The
  full-text tokenizer split a word with marks into single letters, so it was found neither with nor without them. A hamza or madda
  written as a separate mark is joined to its letter (`ا` + `ٔ` = `أ`). Letter forms stay distinct (`أ` `إ` `آ` `ا`, `ى` `ي`, `ة` `ه`),
  and text in other scripts is indexed as before. Result excerpts start at the matching line also when only one side carries marks.
  Existing indexes are brought up to date by their next indexing run, which analyzes every file again once (the analyzer fingerprint
  changed); stored embeddings are kept, as the embedded text is unchanged.
- **Licence text, editorial:** CISAL 1.1 Section 2.9 writes "Section" with a capital letter like the rest of the licence, and the
  sanctions source links under it open SECO's English pages (sanctions overview, search for sanctioned persons and entities) instead
  of German ones; the list of ordinances in force exists only in German, French and Italian and keeps its German link, now marked
  "(in German)". No term changes; the version stays 1.1.
- **Usage statistics, feature usage:** opening the last sent report and selecting a sent report on the usage statistics page are counted
  again (`feature:usage-statistics.last-sent.view`, `feature:usage-statistics.sent-report.select`); a merge had dropped both keys from
  the allow-list, so their counts were discarded. The allow-list is now version 2, and tests pin it and the receiver's list (version,
  number of keys, SHA-256) and check every feature key the code counts.
- **MCP documentation follows the server:** the tool reference lists all 21 built-in tools (also `get_build_state`,
  `list_ui_contributions`, `list_plugin_data`, `export_plugin_data`) instead of a fixed count of 16 or 17, and describes the
  `cite_sources` prompt, the resource template of cited passages and the citations in tool results, which the pages said did not exist.
  The OAuth and API key texts (OAuth clients page, Integrations page, CLI and HTTP API reference) no longer call every token or key
  read-only: the `mcp:write` scope lets plugin MCP tools change data.
- **Accessibility, WCAG 2.2 AA:** the accessibility statement now targets WCAG 2.2 level AA (it includes the WCAG 2.1 AA of eCH-0059);
  the automated audit also runs the WCAG 2.2 rules (axe tag `wcag22aa`) and the six new criteria were checked. Fixed for 2.5.8 Target
  Size: the version and license links in the sidebar, location and entity links in narrow tables and the explanation button (i) are 24 pixels
  apart or high; for 2.5.7 Dragging Movements: the zoom buttons of the graph explorer bring the selected node to the middle, so moving
  the view needs no dragging.
- **Documentation menu on phones:** the menu no longer shows Docusaurus' own theme toggle next to the logo. It changed the theme
  without the choice shared with the other contextindex.ch sites; the theme menu of the top bar is the only theme control again.

## [0.9.0-beta.5] - 2026-12-12

### Highlights

- **Install the client agent like any other app:** installers for Windows (`.msi`), macOS (`.pkg`) and Linux (`.deb`, `.rpm`) set up
  the client agent and start it in the background at every sign-in, so synced folders stay current without a terminal window.
- **Central rollout:** IT installs the agent on many computers with the Windows Installer package through Intune, Group Policy or
  Configuration Manager, or on Macs with an MDM profile, and presets the server address and the settings (locked, if wanted).
- **Connect a computer in the browser:** employees approve a new computer on the team server's web page with their usual sign-in
  (single sign-on, passkey, two-step verification) instead of typing a code. Administrators can also offer the agent downloads from the
  team server itself, checked against the release's signed checksums.
- **Personal areas under control:** administrators see each employee's personal area (sizes and counts only, never names or content),
  set a quota, suspend, resume or delete it, and are notified about computers that stopped syncing or areas that are almost full.
  Disabling a user account suspends the area; deleting the account deletes it after a retention period.
- **Windows on ARM and Intel Macs:** the client agent runs natively on Windows on ARM (archive and installer) and on Intel Macs
  (archive and `.pkg`). The server also runs on Windows on ARM (archive and installer); its local AI chat uses the CPU there.
- **Licence CISAL 1.1:** ContextIndex is released under the ContextIndex Source Available License (CISAL) 1.1, which adds eligibility
  (no use by persons and entities subject to Swiss sanctions or by residents of countries under Swiss sanctions measures) and prohibited
  purposes (weapons, harmful or prohibited substances, pornographic or sexual content, unlawful purposes); identifier `LicenseRef-CISAL-1.1`.

### Added

- **Client agent packages for macOS and Linux:** release assets `contextindex-agent-<version>-osx-arm64.pkg`,
  `contextindex-agent-<version>-linux-x64.deb`/`-linux-arm64.deb` and `.rpm` install the agent for every user and start it in the
  background in each user's session: on macOS a LaunchAgent in `/Library/LaunchAgents` (loaded at once for the signed-in users), an
  uninstall script and a settings file `contextindex-agent.json` next to the package that becomes the machine configuration (an
  `enrollmentCode` in it connects the computer for the user at the screen and is never stored); on Linux the systemd user unit
  `contextindex-agent.service`, enabled for every user (`systemctl --global`; an administrator's disable survives upgrades), and the
  conffile `/etc/contextindex-agent/agent.json`. No package step touches a user's data. The macOS agent enforces MDM managed preferences of
  the domain `com.contextindex.agent` (sample profile `contrib/mdm/com.contextindex.agent.mobileconfig`). The packages are not signed with
  a paid certificate (the macOS executable is signed ad hoc). New workflows install, upgrade, enroll against a real server and uninstall
  them on macOS, in Debian 12 and Ubuntu 24.04 containers and in Fedora and AlmaLinux 9 containers. Documentation:
  [Client agent packages for macOS and Linux](docs-site/docs/installation/client-agent-macos-linux.md).
- **Windows on ARM and Intel Macs:** release assets for Windows ARM64 (`win-arm64`: server and CLI archive, MSI, client agent
  archive and client agent MSI) and for the client agent on Intel Macs (`osx-x64`: archive and `.pkg`; no server or CLI, because ONNX Runtime no longer
  ships for Intel Macs). On Windows ARM64, indexing, search, MCP and embeddings (DirectML or CPU) work; the local AI chat runs on the
  CPU only. The client agent also ships as the .NET tool package `ContextIndex.Agent` (a release asset, like `ContextIndex.Cli`).
  The *Client agent* page offers the new downloads. Documentation:
  [System requirements](docs-site/docs/getting-started/system-requirements.md#windows-arm64-and-intel-macs).
- **Client agent in the background:** `contextindex-agent autostart install|uninstall|status [--all-users] [--start]` starts the agent
  at every sign-in of the OS user (or of every user): a scheduled task without a window on Windows, a LaunchAgent on macOS, a systemd
  user unit on Linux (templates in `contrib/windows-agent`, `contrib/launchd-agent`, `contrib/systemd-agent`). The background agent
  (`run --background`) logs only, waits for an enrollment, survives a refused device, and runs once per OS user; `logout` stops it
  first. The handshake reports the background start once (usage key `agent.autostart.installed`).
- **Windows installer for the client agent:** release assets `contextindex-agent-<version>-win-x64.msi` and `-win-arm64.msi` (unsigned,
  listed in `SHA256SUMS.txt`; both share one upgrade code, so only one agent is installed), per user by default without administrator rights, per machine with `ALLUSERS=1`. Properties `SERVER_URL`,
  `ENROLL_CODE` (never written to the installer log; enrolls on the next start when the server is not reachable yet), `DEVICE_NAME` and
  `AUTOSTART`; a `contextindex-agent.json` next to the package is imported (`"locked": true` locks the machine configuration). The
  uninstall removes the background start and signs the device out. The package registers the link type `contextindex-agent:`
  (`enroll --link contextindex-agent://connect?server=…&code=…`, which shows the server and asks before it connects). The agent reads Group Policy and Intune settings from
  `HKLM\SOFTWARE\Policies\ContextIndex\Agent` (administrative template in `contrib/policies`, nine languages) before every other source.
  Documentation: [Roll out the client agent](docs-site/docs/installation/client-agent-rollout.mdx); a new workflow
  (`installer-agent-msi.yml`) installs, enrolls against a real server, upgrades and uninstalls the package on Windows x64 and on
  Windows 11 on ARM.
- **Connect the client agent in the browser:** `contextindex-agent enroll <server>` without a code (the default at a terminal; `--browser`
  explicitly, `--no-open` only prints the address) shows a short code and opens the new page *Approve a computer*
  (`/account/agent/connect`): the user signs in as usual (single sign-on, passkeys, two-step verification), compares the code and
  approves or denies; the agent's next poll receives its device token once. Modelled on the OAuth device authorization grant: codes are
  stored as hashes, expire with the policy's code lifetime, can be decided once, polling too early answers `slow-down`, starting is rate
  limited per address, and the policy, the user's permission and the device limit are checked at the approval and the delivery
  (`POST /api/agent/v1/connect`, `/connect/poll`; `GET`/`POST /api/v1/account/agent/connect/{userCode}[/approve|/deny]`). Audited as
  `agent.connect-approved` and `agent.connect-denied`; counted as `agent.enroll.browser`, `agent.connect.approved`, `agent.connect.denied`.
- **Client agent downloads from the server:** administrators fetch the agent installers and archives of the server's version from the
  release or import them (offline sites) in the new tab *Administration → Client agents → Downloads* or with
  `contextindex agents packages list|fetch|import|remove`. Every file is checked against `SHA256SUMS.txt` and, when the release publishes
  `SHA256SUMS.txt.sig`, against the owner's signature with the release public key built into the server (pinned fingerprint); a list
  that does not verify, a mismatching file or another version is refused. *Client agent* then offers the packages from the server
  (installer first, SHA-256 with copy button, signature state) and a settings file `contextindex-agent.json` with the server address
  and, only on request, an installer code. Audited as `agent.packages-fetch-started`, `agent.packages-fetched`,
  `agent.packages-imported`, `agent.packages-removed` and `agent.package-downloaded` (read); counted per package type, settings file,
  fetch and import.
- **Personal area administration, offboarding, notifications and diagnostics (client agent):** a *Personal areas* tab
  (`/admin/client-agents?tab=areas`) lists every user's area with metadata only (projects, folders, devices, storage, quota, status)
  and lets administrators set an own quota, suspend, resume and delete an area; `contextindex agents areas list|show|suspend|resume|delete|quota`
  and `/api/v1/admin/client-agents/areas` do the same. Offboarding follows the account: disabling a user suspends the area at once,
  enabling resumes it, deleting schedules its deletion after the policy's retention (30 days; the daily maintenance deletes it, 0: at
  once). Groups of the policy are evaluated against the groups of the user's browser session, recorded at enrollment and refreshed at
  every sign-in. New notification types: device not seen (policy: 14 days), personal area almost full (policy: 90 %) and full, sync
  failed (owner only), revoked device still calling and token reused. Per device and per user diagnostics list the problems, the
  device, the sync sessions of 7 days and the folders (`contextindex agents diagnostics device|user`). Audited as `agent.area-*`,
  counted as `agent.area.*`, `agent.diagnostics.viewed` and `agent.notification.*`. The maintenance now also revokes devices inactive
  for the policy's days. Documentation: [Client agents](docs-site/docs/administration/client-agents.mdx#personal-areas).

### Changed

- **Licence: CISAL 1.1.** ContextIndex is now released under the ContextIndex Source Available License (CISAL) 1.1 of 12 December 2026
  (`LICENSE.md`, identifier `LicenseRef-CISAL-1.1` in file headers, package and image metadata; it replaces
  `LicenseRef-ContextIndex-SAL-1.0`). The new sections 2.6–2.9 add eligibility (persons and entities subject to Swiss sanctions, residents
  of countries under Swiss sanctions measures) and prohibited purposes (weapons, weapon systems and munitions; harmful or prohibited
  substances incl. narcotics; pornographic or sexual content; unlawful purposes). Releases before 0.9.0-beta.5 remain under CISAL 1.0.
- **Client agent enrollment:** `contextindex-agent enroll <server>` without a code now starts the browser approval at an interactive
  terminal; with redirected input (scripts) and no `--browser`, the code is still read from standard input, and `--code`,
  `CONTEXTINDEX_AGENT_ENROLL_CODE`, `--installer` and `--link` work as before.
- **Client agent maintenance:** the daily maintenance also revokes client agent devices not seen for the policy's inactivity period,
  tells the owners of devices not seen for the policy's warning period, and deletes the personal areas of deleted users once the
  offboarding retention has ended (each audited).

## [0.9.0-beta.4] - 2026-12-10

### Highlights

- **A free client agent for employees:** employees can keep folders from their own computer in sync with private *personal projects*
  on the team server and find them in search, the AI chat and MCP. Only the employee can read them; administrators see sizes and
  counts, never names or content. It is off until an administrator turns it on under *Administration → Client agents*; employees then
  download it for Windows, macOS or Linux from the *Client agent* page.
- **Update notifications are on by default:** a new installation checks once a day whether a new version is out and tells the
  administrators. To stop the notifications, click *Turn off update notifications* in the notification itself, or turn them off under
  *Administration → Updates*. Upgraded installations keep their current setting.
- **Release notes for every version:** <https://docs.contextindex.ch/docs/release-notes> lists what changed in every version, newest
  first; the *Release notes* page in the application links to it (*All release notes*).

### Added

- **Client agent `contextindex-agent`:** one self-contained, trimmed executable per platform (release assets
  `contextindex-agent-<version>-<rid>.zip`/`.tar.gz` for win-x64, osx-arm64, linux-x64 and linux-arm64, listed in `SHA256SUMS.txt`
  with an SBOM each). Commands: `enroll` with a one-time code, `add`/`remove` folders, `sync` once or `run` in the foreground
  (watching, debounced, periodic rescan, heartbeat, offline queueing; exit code 4 when the device is revoked), `status`, `list`,
  `pause`/`resume`, `logout` and `configure` (machine and user configuration, `CONTEXTINDEX_AGENT_*`, system proxy, extra root
  certificate). It uploads only the files the server would index, skips and reports files with secret-like values, cloud placeholders
  and locked files, never uploads unchanged content twice, resumes large uploads, keeps only hashes locally and stores its device token
  with DPAPI on Windows and in an owner-only file elsewhere; HTTPS only (plain HTTP on loopback). Documentation:
  [Install the client agent](docs-site/docs/installation/client-agent.md) and the [command reference](docs-site/docs/cli/agent.mdx).
- **Enrollment codes and devices (Central mode):** a signed-in user creates a one-time enrollment code in the browser (hashed, single
  use, bound to the user, 15 minutes; installer codes 7 days; the help desk creates one on the server with
  `contextindex agents codes create --user`), and the agent exchanges it for a `cid_` device token. Device tokens are stored as prefix and
  SHA-256, checked on every request (a revocation or a disabled owner takes effect with the next request), accepted only on the agent
  protocol `/api/agent/v1` (never for search, MCP or the HTTP API), rotated every 7 days with a 24-hour grace period; a reused
  superseded token revokes the device. At most 5 devices per user; devices not seen for 90 days are revoked; deleting a user revokes the
  user's devices. Users list, rename and revoke their devices, administrators every user's (metadata only); CLI
  `contextindex agents codes create|revoke` and `agents devices list|rename|revoke`. Rate limits `agent-enroll` (per address and per
  code) and `agent` (per device). The owner is notified of a new device (`agent.device_enrolled`).
- **Content store and sync protocol:** a per-user, content-addressed store (`ContextIndex:ClientAgents:StorageDirectory`,
  Brotli-compressed, one area per user named by a keyed hash of the user id) and the sync protocol: sessions with full manifests or
  deltas (renames and deletes included), the missing content in pages, packs, resumable uploads, commit into a new manifest generation,
  one device per folder with an explicit takeover, quotas and limits (5 GB per user, 50 MB per file by default) with clear refusals,
  backpressure (`429`/`503` with `Retry-After`, `507` below `MinimumFreeSpaceMb`) and no cross-user hash lookup. The nightly
  maintenance expires idle sessions, removes old generations and unused content, and marks folders whose content went missing for a full
  resync. See [Client agent sync protocol](docs-site/docs/developer-guide/client-agent-protocol.md).
- **Personal projects:** each synced folder becomes a folder of a personal project (random id `u-` and ten characters, its own SQLite
  knowledge database, also on PostgreSQL installations), or of an existing one of the same owner. A commit queues an index run with the
  trigger `client-sync` in a separate personal lane (one run at a time, 50 % CPU, 60 seconds debounce by default), so company projects
  never wait; the `client-sync` connector reindexes only changed, renamed and deleted files. Removing a folder in the agent keeps the
  server copy unless the user deletes it too.
- **Privacy boundary for personal projects:** a personal project is read only by its owner, on every path: dashboard, search, project
  endpoints, MCP tools, the CLI, chat, exports, reports, notifications, logs, diagnostics, admin pages, audit details and statistics.
  Grants to all projects (`*`) and the Administrator role do not include it; the check is made once, where the access scope is
  resolved. Ids that start with `u-` are reserved. Administrators see metadata only (owner, counts, bytes, state, run status); audit
  entries, log entries and deliveries about a personal project keep its id but not its name or file names. Its folders, links and storage
  are managed by the client agent only.
- **Client agent pages and policy:** *Client agent* (`/account/agent`) offers the agent archive for the browser's operating system,
  creates the enrollment code (shown once, with the enroll command and its expiry in the browser's time zone), lists the user's devices,
  synced folders and storage. *Administration → Client agents* (`/admin/client-agents`) shows the overview of the personal areas
  (metadata only), every device with revoke, and the policy (who may use it, quotas, limits, code and token lifetimes, personal indexing,
  updates) with save, discard and field errors; also `GET`/`PUT /api/v1/admin/client-agents/policy` and
  `contextindex agents policy show|set`. While the feature is off, administrators get one in-app notice (`agent.available`) and a
  dismissible callout on the page.
- **Audit and usage statistics:** the new audit channel `agent` and the actions `agent.policy-changed`, `agent.notice-raised`,
  `agent.notice-dismissed`, `agent.code-created`, `agent.code-revoked`, `agent.enrollment-failed`, `agent.device-enrolled`,
  `agent.device-renamed`, `agent.device-revoked`, `agent.token-rotated`, `agent.token-reuse-detected`, `agent.sync-started`,
  `agent.sync-committed`, `agent.sync-rejected`, `agent.sync-aborted`, `agent.source-added`, `agent.source-removed`,
  `agent.source-taken-over` and `agent.blobs-collected` (per sync session with totals, never paths). Usage statistics count the policy
  state, codes, enrollments, refusals, revocations, syncs, folders, the pages and the operating-system family of enrolled devices.
- **Release and CI:** the release pipeline builds and checks the agent archive of each platform (`scripts/release/build-agent-artifact.sh`)
  and requires it in the release (`check-checksums.py`); a new CI job runs the released agent executable against a real server on
  Windows, Linux (x64 and ARM64) and macOS: enroll, add a folder, sync, search, change sync, watch mode and revocation (exit code 4),
  plus a locked file and a long path on Windows, case variants on Linux and a Unicode NFD file name.

### Changed

- **Shared foundations for the client agent (internal):** the file selection (`FileSelectionRules`), the folder walk
  (`SourceTreeWalker`) and the secret patterns (`SecretPatterns`) moved into `ContextIndex.Core`, next to the agent's protocol types and
  path rules (`ClientPath`), so the client agent selects exactly the files the server indexes. Indexing behaves as before (parity
  tests).
- **Plugin API 1.9:** the index run trigger `ClientSync` and the Git mode `ClientSync` are new (set by the server only; the CLI and
  the project forms do not offer the Git mode).
- **Updates:** the update check is on by default on new installations (one request per day to the GitHub Releases API, without
  project, user or installation data; stable channel). Installations upgraded from an earlier version keep the check off unless an
  administrator turned it on; a saved setting is never changed. The update notification offers *Turn off update notifications*
  directly (audited), and the e-mail, Telegram and webhook messages say how to turn them off and on again (Administration → Updates).
- **All release notes in one place:** the documentation site has a *Release notes* page with every version (highlights first, then
  every section), newest first, generated from this changelog at every build of the site: <https://docs.contextindex.ch/docs/release-notes>.
  Each version has a stable anchor (e.g. `#0-9-0-beta-3`) and links to its GitHub release. The in-app *Release notes* page links to it
  (*All release notes*, in the user's language), the documentation footer has a *What's new* link, and every GitHub release names it.
- **Documentation top bar:** the documentation site's top bar has the website's *Download* item and GitHub button (nine languages); on
  narrow screens the navigation moves to its own row so the language menu, GitHub and the theme menu stay on screen.
- **Release page:** every GitHub release shows collapsed pull and run examples for Linux, macOS, Windows, Docker and Podman, and the
  examples of the installation guides use 0.9.0-beta.3.

### Fixed

- **Arabic documentation:** inline code, paths and code blocks stay left-to-right (the right-to-left style sheet had mirrored
  them, e.g. `/account/setup` showed as `account/setup/`).
- **Indexing progress of a paused run:** a run that was paused or stopped now keeps the count of every stored vector (it could show
  fewer than were stored), and the progress updates no longer stop silently after an error.

### Security

- **Device tokens in secret redaction:** the chat's and the log's secret redaction also recognise the client agent's `cid_` device
  tokens.

## [0.9.0-beta.3] - 2026-12-10

### Highlights

- **First-run setup, one step at a time:** the setup page now walks you through the setup token, the database, usage statistics and
  the administrator account step by step. What you typed is kept when something goes wrong, and every error shows at the top of the
  step and next to the field, right where you are looking.
- **Docker and PostgreSQL made clearer:** when ContextIndex runs in a container, the setup warns you that `localhost` means the
  container itself and tells you which host to enter instead (the Compose service name or `host.docker.internal`).
- **The documentation has a new home:** <https://docs.contextindex.ch>. Old links redirect, and the documentation follows the light,
  dark or system theme you choose.

### Changed

- **First-run setup in steps:** `/account/setup` shows one step at a time (setup token, database, usage statistics, administrator)
  with a compact step indicator; the long explanations moved under *More help*, which links to the matching section of the
  documentation. Every form posts without reloading the page. The token is checked in its own step (`POST /account/setup/token/verify`,
  audited as the new action `setup.token-accepted`); the usage statistics choice is kept by `POST /account/setup/usage` until the
  administrator is created.
- **Values kept while setting up:** the values entered in the setup are kept on the server per browser for 30 minutes (the cookie holds
  only a random id) and removed when the setup is done. The PostgreSQL password is kept only encrypted and never sent back to the
  browser (leave the field empty to reuse it); the administrator password is never kept.
- **Errors where you look:** a refused step shows a summary at the top that links to each field (and receives the focus), the fields
  show their own messages, and a PostgreSQL test shows its result (success or every failed check with its reason) right below the
  test buttons.
- **Docker and PostgreSQL host notes:** the PostgreSQL form of the setup explains which host to enter for each installation (same
  Compose project: the service name, e.g. `postgres`; PostgreSQL on the host machine: `host.docker.internal`, on Linux with
  `--add-host=host.docker.internal:host-gateway`; installed directly: `localhost`). In a container, `localhost` or a loopback address
  shows a warning while you type and after a test, and opens the notes.
- **Documentation at <https://docs.contextindex.ch>:** the documentation site moved to its own domain (the former
  `context-index.github.io/ContextIndex/` addresses redirect), and `ContextIndex:Documentation:BaseUrl` now defaults to
  `https://docs.contextindex.ch/`, so the documentation links of the application go there directly.
- **Documentation theme menu:** the documentation site has the same *Light / Dark / System* theme menu as the other contextindex.ch
  sites and keeps the choice in sync with them; `/docs/` opens *Getting started*.
- **Docker quick start:** the Docker installation guide starts with a quick start for the published image
  `ghcr.io/context-index/contextindex` (one `docker run`, the setup token from `docker logs`), uses the real image name throughout, and
  its troubleshooting table explains a connection test that fails with `localhost` inside the container (nine languages).

### Fixed

- **Setup input lost on errors:** a refused setup form (wrong token, a failed PostgreSQL test, passwords that differ) reloaded the page
  and emptied the fields. The values now stay, also after reloading the page (passwords excepted, see above).
- **Setup errors out of sight:** on the long setup page the result of a failed database test was out of view, so a setup in Docker
  seemed to fail without a reason. The result and every error now show in the current step, which scrolls to them and moves the focus
  there for screen readers.

## [0.9.0-beta.2] - 2026-12-10

### Highlights

- **First-run setup works again in every time zone:** the setup page showed when the setup token expires in the time zone of the
  server, so with a server in a container (UTC) the time looked an hour or more off and a valid token seemed expired. The page now shows
  the time in your own time zone, and the console says how many minutes the token is valid.
- **Security update:** .NET 11.0.1 with its security fixes, in the downloads and in the container image. Please update.

### Fixed

- **Setup token expiry in the reader's time zone:** the setup page renders the expiry as a time the browser shows in its own time zone
  (without JavaScript: the server's time with the zone spelled out, e.g. `09:30 UTC+00:00`). The console banner says
  `Valid for: 30 minutes (until … UTC+hh:mm)` and `contextindex setup-token` says how many minutes are left, with the zone. Checking
  the token always compared UTC instants and is unchanged.

### Security

- **.NET 11.0.1:** the container image is built on the 11.0.1 SDK and ASP.NET Core runtime images (the runtime security release of
  2026-12-08), and the application packages move to 11.0.1: `Microsoft.AspNetCore.Identity.EntityFrameworkCore` and
  `Microsoft.Extensions.Identity.Core` (GHSA-47j5-f64q-w7xc) and the transitive `Microsoft.Bcl.Cryptography` (GHSA-jhxf-6qff-p2jg).

### Added

- **`contextindex service install|uninstall|status` on macOS:** as root (`sudo`) the web host becomes a launchd daemon
  (`/Library/LaunchDaemons/local.contextindex.plist`) that starts with the computer and runs as the hidden system user `_contextindex`,
  with the data directory `/Library/Application Support/ContextIndex` and the log `/Library/Logs/ContextIndex/contextindex.log`.
  `--web`, `--data`, `--name`, `--user` and `--no-start` work as on Linux; `uninstall` keeps the user, the data and the log; `status`
  returns 0 (running), 3 (installed, not running) or 4 (not installed). `contrib/launchd/local.contextindex.plist` is now this daemon.

## [0.9.0-beta.1] - 2026-12-08

### Highlights

- **The first public beta, with plugins built in:** ContextIndex runs on your own computer or server, and your code and documents stay
  there. Plugins are on from the start: open *Administration → Plugins*, press *Install*, link a ContextIndex account with a code
  sent by e-mail, and the free *Dark Mode* or the free NVIDIA, AMD or Intel acceleration plugin works, with its free licence obtained
  automatically. Only plugins signed by ContextIndex are offered, and an administrator approves each one. Everything else works without an
  account. This is a beta: please report what does not work on GitHub.
- **Logs you can investigate, monitoring you can connect:** ContextIndex keeps its log on disk and shows it under
  *Administration → Logs* (search, follow live, export to Excel, send by e-mail), with a separate, tamper-evident security log. The new
  *Observability* page sends metrics, traces and logs to Grafana Cloud, Prometheus, Loki or any OpenTelemetry backend without a
  restart, and a ready Grafana dashboard is included.
- **Find anything in seconds:** press Ctrl+K (⌘K on a Mac) and search pages, settings, projects, code and your own chats from the top bar.
- **Watch the AI think, and it asks before it looks at your projects:** models that can reason show their thinking in a panel you can
  open, and the *Think* button under the message box switches it on or off (ContextIndex remembers your choice). Ask a general chat about
  your own projects and it asks for your permission first,
  then answers from your project data.
- **Many more programming languages:** TypeScript, Python, Java, Go, Rust, PHP and many more are understood, not only stored as text.
  In TypeScript, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell scripts, Haskell and Julia ContextIndex
  also knows which functions call which, across files, so the impact of a change shows the code that really uses it. The Plugins page
  shows how deeply each language is analyzed on your machine.
- **Faster everywhere, measured honestly, and your computer stays responsive:** ContextIndex now uses at most 80 % of the processor and of
  every GPU and NPU by default, so indexing no longer makes other programs, the desktop or this page stutter (each device, feature, model and
  project can have its own limit; above 80 % is allowed and clearly warned about). The System monitor shows processor use the same way the Windows Task Manager does, and moving
  between pages no longer waits for slow work in the background, the Overview opens much faster when there is a lot of history, the
  first search after a start is prepared in the background, and updating the links between your files after indexing is much quicker. Embedding models now use your GPU whenever they run well there (with a new EmbeddingGemma variant made for GPUs), and
  ContextIndex never mixes vectors of devices that give different results.
  The model cards show live whether a model is indexing, answering searches or chatting, which GPU or CPU it runs on and how busy that
  hardware is, and how far all running indexing is, with the time left. On Windows, embeddings now run on the graphics card.
  Large repositories index much faster: files are read by several workers at once, embedding starts as soon as the first files are stored,
  every running stage and worker has its own progress bar with the time left, and runs can be paused and resumed without redoing work. On NVIDIA
  GPUs the free *NVIDIA acceleration* plugin runs embedding models with CUDA or TensorRT for RTX (measured on an RTX 5080: up to three
  times faster indexing, searches in a few milliseconds), AMD and Intel GPUs get their vendors' providers, ContextIndex suggests the
  right acceleration plugin when it finds a GPU or NPU that one serves, free plugins get their free licence automatically, and the plugin
  store shows whether a plugin fits your computer.
- **A new look and clearer forms:** a new ContextIndex logo and app icon, loading animations built from the logo that show what is
  happening (searching your sources, thinking, writing, loading a model onto your GPU), and forms mark every field that needs attention
  and take you straight to the first problem.
- **Easier AI model downloads:** search Hugging Face in one large window and download a model with a single click. Embedding models
  for your projects too: ContextIndex checks before the download whether a model runs on your server and tells you why not, and
  English models of the BERT family (bge, MiniLM, Nomic, Jina) now run as well.
- **Safer sign-in, and no more lost passwords:** protect your account with a second step - an authenticator app, a passkey, or a code by
  e-mail or SMS - or sign in with a passkey or an e-mail link and no password at all; administrators decide who must use a second step.
  Every account gets 10 recovery codes to set a new password without help, and where e-mail is set up, "Forgot password?" sends a reset
  link. The first start asks for a one-time setup token from the console or the log, and every e-mail ContextIndex sends has a clean
  design that works on phones, in dark mode and in Arabic.
- **Everything from the command line and the API:** every action of the web interface can now also be done with the `contextindex`
  command-line tool and the HTTP API: projects and folders, indexing, users and permissions, API keys, AI models and their hardware,
  monitoring, logs, settings, notifications, updates and plugins. The tool works on the server's data folder or, with `--server`, against a
  running server with an API key.

### Added

- **Free-plugin licences, requested automatically:** installing a free plugin now requests its free licence from the ContextIndex
  Cloud with no extra click, and ContextIndex renews it while the server is online; free plugins installed earlier get theirs on the next
  start. The new licence kind is for free plugins only, includes commercial use and needs no confirmation; it runs 14 days and, once
  activated, works offline with the rules of the other plugin licences (until it expires plus the 7-day grace period). While the ContextIndex Cloud is
  switched on, a free plugin without a valid licence is loaded but inactive (for Dark Mode: the dark theme stays off); its licence panel
  says why and offers *Get the free licence*. Also as `POST /api/v1/admin/cloud/free-plugin-licenses/{pluginId}` and
  `contextindex cloud free-plugin-license`; requests, renewals and every change between active and inactive are audited.
- **Free licence of free plugins in the licence panel:** instead of *Free — no license needed*, the panel of a free plugin shows the state of
  its free licence from the ContextIndex Cloud: active until a date (renews automatically), not obtained yet (with *Get the free licence*),
  could not be renewed with the reason, expired, an uploaded licence that is not renewed, or that no free licence exists here (ContextIndex
  Cloud switched off, or the plugin offers none).
- **New free-plugin terms** (version 2026-12-03): *This plugin is free. It needs a free licence for this computer, which ContextIndex requests
  and renews automatically while you use the plugin.* Administrators confirm them once; earlier confirmations keep their text.

- **Acceleration pack suggestion:** when the hardware detection finds a GPU or NPU that an official acceleration pack serves (NVIDIA, AMD
  or Intel) and the pack is not installed or not active, the Hardware tab of the embedding models and the AI models settings show a calm
  suggestion with one action: **Install** opens the pack in the plugin store (approval, signature check and vendor licences are unchanged),
  **Activate** opens an installed pack, and where installing plugins is off a link to the pack's guide replaces it. The pack that serves a
  device comes from the pack's `requirements.hardware` declaration in the catalog. **Not now** hides the
  suggestion for a week and **Don't suggest again for this device** for good (per user, audited as `plugin.acceleration-suggestion-dismissed`);
  **Show them again** brings it back (`plugin.acceleration-suggestion-reset`). New usage counts: `accelerators.pack-suggestion.*`.
- **Plugin API 1.7** adds `UiRequest.GetProjectsAsync` for page rendering and availability checks. It reads the current project settings,
  indexing state and document counts for projects the viewer may read, on SQLite and PostgreSQL.
- **Share this plugin's usage statistics:** every installed plugin has its own switch on its card and on its page. It follows the usage
  statistics settings by default; off keeps the plugin's meters (`feature:plugin.<id>.*`, or its share of the third-party totals) out of every
  report and deletes the counts it already made. *Administration → Usage statistics* lists every plugin with its state in the next report.
  Every change is audited with the plugin id and the old and new value (`usage-statistics.plugin-usage-enabled` and
  `usage-statistics.plugin-usage-disabled`). HTTP API: `GET /api/v1/admin/usage-statistics/plugins` and
  `PUT /api/v1/admin/usage-statistics/plugins/{pluginId}`; CLI: `usage-statistics plugins` and `usage-statistics plugin <plugin-id> <on|off>`.
  New usage statistics keys: `feature:plugins.usage-sharing.enabled` and `feature:plugins.usage-sharing.disabled` (counts of changes, no names).
- **Plugin API 1.8** adds two read-only SDK features around project links, in the developer guide and the plugin pages documentation (9 languages).
  Analyzers can check whether keys exist in a project linked from the analysed project: `AnalysisContext.LinkedProjects` and
  `CorpusContext.LinkedProjects` offer `LookupKeysAsync` (one call for a list of up to 1,000 keys; the answer says whether each key exists and its entity
  kind; only projects the analysed project links to are read, any other project ID answers "not linked" without data). A plugin can read the links of the
  project it runs for, with the other project, the link kind and the direction (`ILinkedProjects.Links` for analyzers, `UiRequest.GetProjectLinksAsync` for
  plugin pages), never the links of another project. Plugins of plugin API 1.7 and earlier work unchanged; the new usage key is `plugin-api.1.8`.

- **Accessibility audit and statement (WCAG 2.1 AA, eCH-0059):** an automated audit with axe-core (WCAG 2.0/2.1 A and AA rules) of every
  page and the main dialogs and popups, in English and Arabic, as an end-to-end test (`AccessibilityTests`) with a reviewed baseline
  (`tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json`): a new serious or critical violation fails the build. Browser checks for
  what axe cannot decide (`lang`/`dir`, skip link and landmarks, visible focus, no keyboard trap, Escape and focus return, reflow at
  320 CSS px) and component tests for the contrast of the design tokens. The documentation has an accessibility statement (*partially
  conforms*, with the known gaps and how to report a barrier) and a guide to check accessibility yourself, in all nine languages; the
  findings are in `docs/ACCESSIBILITY-AUDIT.md`.
- **Plugin catalog by configuration:** `ContextIndex:Plugins:Catalog:Enabled` and `ContextIndex:Plugins:Catalog:Url` take precedence over
  the administrators' setting (written into the database, audited as `plugin.catalog.settings-configured`, read-only in the UI and refused
  by the API with `409` `plugin-catalog-locked`). In the official container image the catalog address comes only from the configuration;
  switching the catalog on or off stays allowed. Development: `http://127.0.0.1`, `http://localhost` and `http://[::1]` catalog and download
  addresses are accepted in the Development environment or with `ContextIndex:Plugins:Catalog:AllowLoopbackHttp` (never in the container);
  redirects to http are refused everywhere.

- **ContextIndex Cloud client:** link the server to a ContextIndex Cloud account with a device code (the instance token
  is stored encrypted), the cloud's plugin catalog of exactly this version from the signed catalog (verified with the cloud's licence key,
  not the package publisher keys), free Personal licences for non-commercial use with the licence terms and the yearly re-confirmation,
  renewed automatically every 30 days while online, and the automatic install and renewal of the account's licences with 7 days of grace.
  API `/api/v1/admin/cloud`, CLI `contextindex cloud ...`, audit `cloud.*`. The licence format gains the optional `userSeats` and
  `nonCommercial` members and the seat kinds `worker` and `user` (older hosts and plugins ignore them). When the server reaches the cloud again after being offline, the pending usage statistics are sent at once if they are on.

- **Attachments** (docs: *Attachments*): PDF, Word (.docx), PowerPoint (.pptx) and Excel (.xlsx) files in documentation and mixed folders are
  indexed with their text and the page, slide or sheet of every passage (PdfPig, Apache-2.0; Open XML SDK, MIT; pure managed code); images
  (PNG, JPEG, GIF, WebP, BMP) are registered with their size, dimensions and the alt texts of the pages that show them. Markdown and HTML
  references (`![alt](image.png)`, `<img>`, links to files) become `embeds` / `links_to` edges to `attachment` entities with
  `attachment_part` entities per page, slide and sheet. Search results, chat sources and a new strip under chat answers show the attachments
  with preview (images, PDF at the page) and download; the document page shows the file, the pages that reference it and a short-lived
  download link. New endpoints `GET /api/v1/documents/{id}/attachment`, `GET /api/v1/documents/{id}/file`,
  `POST /api/v1/documents/{id}/download-link` and `GET /api/v1/attachments/download`, CLI `documents attachment`, `documents download`,
  `documents download-link`; MCP `get_document` returns the metadata and a download link for attachments (never bytes). Downloads and links
  are permission-checked per project and audited (`attachment.downloaded`, `attachment.download-link-issued`); links are signed, bound to
  their user and to the indexed version, valid 10 minutes by default. Settings per type (on/off, maximum size), code folders, time limit and
  link lifetime. Password-protected, malformed, oversized and zip-bomb files are skipped with their reason (`encrypted`, `unreadable`,
  `attachment-size`); memory stays bounded. Plugin SDK: plugin API **1.5** adds `IBinaryContentAnalyzer` and `IAttachmentTextContributor`
  (the hook of text recognition plugins) with the manifest capabilities `binary-analyzer` and `attachment-text`; hosts older than 1.5 refuse
  plugins that declare them.
  **Behaviour change:** attachments are indexed by default in documentation and mixed folders (not in code folders), so the next run after the
  update adds the PDF, Office and image files of those folders; turn types off or lower their maximum size under Settings → Attachments.

- **Figures from plugins in the top bar:** a new extension point, `top-bar-indicators`
  (`ITopBarIndicatorProvider`): figures from the monitoring module's devices (stable history keys) and the user's settings, a settings form
  the host renders as a dialog (also reachable from the System monitor's header), per-user settings validated against the form and audited
  (`top-bar.settings-changed`), 2-second limit, nothing shown for a contribution that refuses, fails or is too slow; it may replace the
  built-in GPU figure. API `GET /api/v1/admin/top-bar`, `GET`/`PUT /api/v1/admin/top-bar/settings`, CLI `top-bar figures|settings|set`;
  usage counts `top-bar-indicators.settings-opened` / `.settings-saved` and the extension-point meters. Repeated extension-point fallbacks
  are logged as warnings once an hour per contribution and reason (debug otherwise).
- **Embedding on several devices at once (device pools)** (extension point `indexing-engine` contract 2):
  - The core keeps the device pools of the local ONNX runtime, the vector-space check per device, the failure handling, the
    progress, the device selection, the API/CLI and the audit; a device-pool scheduler plugin chooses the devices and routes the batches.
  - Plugin SDK (indexing-engine contract 2, additive; contract 1 schedulers keep working): `IEmbeddingDevicePoolScheduler`
    (`PlanDevices`, `PoolOpened`), `IEmbeddingBatchObserver`, `EmbeddingDevicePoolRequest`/`EmbeddingPoolDevice`/`EmbeddingDevicePoolPlan`,
    `IndexingEngineApi.HoldRoute` (hold a batch for a busy, faster executor; at most 2 s), `EmbeddingSchedulePlan.StealTail`, and
    `AllExecutors`/`QueuedTexts`/`RemainingTexts`/`Holds` on the routing request.
  - Host: `IEmbeddingDevicePoolSource` on the local ONNX provider (also through the metrics decorator and the embedding cache): one
    executor per device with its own sessions - DirectML per GPU (sessions by memory; integrated GPUs with small batches), the NPU with its
    prepared shapes (only with *Use the NPU* on for the model), the CPU with the threads the plan gives it; the model's own device shares its
    sessions. Every device's probe vectors are checked against the vector space's device before it gets work; a device below the threshold,
    without enough memory or not prepared is refused with the reason, whatever the plan says. The model's own placement keeps serving
    queries.
  - Embedding stage: one executor per device, a failing or pausing device leaves the run and its batch is rerouted (the stage fails only
    when every device failed), held batches, work stealing at the tail (a free fast device also computes a slow device's last batch; the
    first result is stored, the other cancelled), per-device throughput, busy share and share of the texts in the progress
    (`IndexStageProgress.Devices`), the outcome per device in the run result and the device's last throughput per model for the next plan.
  - UI: *Administration → Plugins → Parallel embedding* (shown with a device-pool scheduler): status (active, inactive
    with the reason; the selection is kept), *Use all suitable devices*, one row per device with kind, vendor, integrated, vector-space and
    consistency badges, the last run's throughput and share, reasons and warnings; the indexing page and the run page list the devices
    under the embedding stage. New strings English only.
  - API `GET /api/v1/admin/embedding-device-pool`, `PUT /api/v1/admin/embedding-device-pool/devices`; CLI `embedding device-pool`,
    `embedding device-pool devices <all|ids>`. Audit `indexing.embedding-device-pool-changed` (selection old → new),
    `indexing.embedding-device-pool-used` (every device's texts, throughput and share per run), `indexing.embedding-device-failed`. Usage
    keys `indexing.device-pool.*` (size, device kinds, refused, failed, selection).
- **GPU acceleration packs for NVIDIA, AMD and Intel GPUs, as free plugins** (*NVIDIA acceleration* `contextindex.nvidia-acceleration`,
  *AMD acceleration* `contextindex.amd-acceleration`, *Intel acceleration* `contextindex.intel-acceleration`; extension point
  `execution-providers`; docs: *NVIDIA acceleration*, *AMD acceleration*, *Intel acceleration*):
  - The extension point takes several packs at once (one per vendor) and a provider per GPU: *Administration →
    Plugins → GPU acceleration* lists the GPUs with their provider (automatic, built-in DirectML/CoreML/CPU, or a pack's CUDA, TensorRT for
    RTX, MIGraphX or OpenVINO; audited `execution-provider.device-selection-changed`), every pack's components and their state.
  - Contract 2 of `IExecutionProviderPack`: packs describe, the host acts - it registers the packs' ONNX Runtime plugin libraries with its own
    ONNX Runtime (one per process, shared with the NPU support), appends the GPU's device, installs components on an administrator's request
    in the background (vendor licences accepted first, `execution-provider.license-accepted`, outcome `execution-provider.component-installed`)
    and falls back to the built-in provider with the reason when a pack's provider cannot run on a GPU.
  - NVIDIA: CUDA on Windows (ONNX Runtime 1.24.4's CUDA provider with CUDA 12.9 and cuDNN 9.28) and Linux (1.32.0 with CUDA 13.0), downloaded
    from NVIDIA and NuGet into the data directory with pinned SHA-256 (offline: archives placed in the data directory); TensorRT for RTX from the
    Windows ML catalog; llama.cpp's CUDA 12 build for chat models. AMD: MIGraphX, Intel: OpenVINO - from the Windows ML catalog or a configured
    provider on Linux (`ContextIndex:Acceleration:ProviderLibraries`, `ContextIndex:Acceleration:AllowDownloads`).
  - Linux: GPUs that only a pack can use (no DirectML there) become embedding GPUs of that pack; the model status names the pack's provider
    ("CUDA (GPU 0: …; acceleration pack)").
- **The plugin store shows whether each plugin fits this computer, installs from the catalog, and asks before installing free plugins with
  free-plugin terms**: manifests (and the signed catalog) declare `requirements` (operating systems, architectures, the oldest Windows build,
  the GPU or NPU they need) and whether they are free; the catalog shows *Compatible* / *Not compatible* with the reasons, installs a plugin with a
  verified download (SHA-256 against the catalog, `plugin.catalog.installed`) and refuses one that does not fit. A free plugin with free-plugin terms is
  installed - by upload or from the catalog, there before the download - only after the administrator confirms the terms; the acceptance (terms
  version) is kept with the install record and audited (`plugin.free-terms.accepted`). API: `GET /api/v1/admin/plugins/catalog/plugins`,
  `POST /api/v1/admin/plugins/catalog/plugins/{pluginId}/install`, `acceptFreeTerms` on package uploads; CLI: `plugins catalog-plugins`,
  `plugins catalog-install`, `plugins install --accept-free-terms`, `extensions acceleration-device`, `extensions acceleration-install`.
- **Large files** (docs: *Large files*):
  - Files above 16 MB are read as a stream and chunked at the structure of their format (Markdown headings, JSON values by JSON Pointer,
    YAML keys, XML elements, CSV rows, top-level code declarations, paragraphs and log records), with size-based chunks as the fallback:
    memory stays bounded whatever the size (measured peak of the indexing process: 230-380 MB instead of 833 MB for a 50 MB handbook,
    180-230 MB instead of 726 MB for a 45 MB JSON file, about 410 MB for a 200 MB handbook that could not be indexed before). Chunks are exact slices of the file, so its text is stored once (in the chunks) and `get_document` rebuilds any
    line range from them; keyword search also covers phrases across chunk boundaries. Binary and generated files are recognized by their
    content, never by their size. Connectors stream (`ISourceConnector.OpenReadAsync`, a default implementation for plugins; Git refs
    stream large blobs from `git cat-file`).
  - Maximum file size on three levels, the most specific wins: server (Administration → Settings, default **256 MB**, was 2 MB), project
    (project page, *Large files*) and folder (0 inherits), 1 KB to 4 GB; above 50 MB the pages warn about indexing time, disk space and
    embedding cost. `PUT /api/v1/manage/projects/{id}/file-size-limit`, `contextindex projects file-size-limit`, `--max-file-size` on
    `projects update` and `projects folders update`; audited as `project.file-size-limit-changed` (old → new).
  - Never silent: every file a run skips (size, binary, generated, encoding) or indexes with a limit (analyzer, embedding) and every large
    file read as a stream is a diagnostic with its reason and size, listed under *Skipped and limited files* on the run page and the
    project's quality tab with a one-click *Raise to …* for the folder; the run summary counts them.
    `GET /api/v1/monitoring/indexing/runs/{runId}/file-limits`, `GET /api/v1/monitoring/projects/{projectId}/file-limits`,
    `contextindex projects file-limits`.
  - JSON of any size is analyzed by a streaming analyzer (`Utf8JsonReader`; the limit of 20,000 keys is gone): chunks cut at values with
    their JSON Pointer as heading path, sections, and JSON value entities (kind `json_value`: pointer, type, line range, size, children,
    a value hash that ignores formatting; at most 10,000 per file, by depth).
  - The read-only MCP tool `get_json_value` reads one value by JSON Pointer (`/cases/12/result`) without loading the file, with its type,
    lines, size, hash and the pointers of its first children; `GET /api/v1/documents/{id}/json`,
    `GET /api/v1/projects/{projectId}/document/json`, `contextindex documents json` / `documents json-get`.
  - Embedding cost control: *Embedding limit per file (chunks)* (default 20,000, 0 = no limit) keeps further chunks of a file keyword-only;
    the project page and the *Full rebuild* confirmation estimate the chunks, vectors and time of files above 50 MB.
- **NPU support for local embedding models** (extension point `npu-acceleration`):
  - The core keeps the NPU discovery (resource monitor), the NPU support evaluation per model, the general and per-model
    "Use the NPU" options, the NPU section of *Administration → Embedding models → Hardware*, the API/CLI, the model preparation worker,
    placement, audit and usage counts; a plugin of the extension point brings the vendors' execution providers
    (`ContextIndex:Embeddings:Npu:ProviderLibraries` registers configured provider libraries, e.g. OpenVINO for Intel NPUs on Linux).
  - Installing a vendor's provider is an explicit, confirmed administrator action (download through the Microsoft Store via Windows ML),
    audited `npu.provider-installed`; offline it fails with the reason and embeddings keep running on the GPU or the CPU.
  - "Prepare for the NPU" compiles a model once per fixed input shape (8×128, 4×256, 2×512 tokens; padded, filled batches) in a worker
    process (a failing vendor compiler cannot end the server), checks the share of its computing time on the NPU (ONNX Runtime profile, at
    least 50 %), its vectors against the CPU (cosine ≥ 0.99) and its speed, and caches the compiled shapes in the data directory; audited
    `npu.model-preparation-started` / `npu.model-prepared` / `npu.model-preparation-removed`. Decoder models with a key/value cache and
    profiles longer than 512 tokens are reported as incompatible.
  - A prepared model with the NPU option on runs on the NPU (the general option for models on automatic hardware, the model's own option
    always), as an embedding device of its own (`gpu:npu:<vendor>-<device>`): the vector-space guard, the resource limits (80 % default,
    the NPU's own share from the GPU Engine counters) and the monitor's NPU busy % apply.
  - API: `GET /api/v1/admin/npu`, `POST /api/v1/admin/npu/providers/install`, `POST /api/v1/admin/npu/models/{model}/prepare`,
    `DELETE /api/v1/admin/npu/models/{model}/preparation`; CLI `embedding npu [install|prepare|forget]`. Usage keys `npu.*`,
    `plugins.upsell.npu.shown/opened`. New UI strings English only.
  - The top bar's resource indicator shows "NPU 12 %" next to CPU, RAM and GPU while NPU acceleration is active and the computer has an NPU.
- **Resource limits for every CPU, GPU and NPU consumer** (*Administration → Settings → Resource limits*, docs: *Resource limits*):
  - *General hardware settings*: a limit per device — the processor, every GPU of any vendor (integrated or discrete) and every NPU, found
    dynamically — **80 % by default**, with each device's live utilization, ContextIndex's own share and the time work waited for the limit.
  - The **GPU limit** is a duty-cycle controller (`GpuBudget`): every embedding batch and chat token is recorded per device, and background
    work pauses before its next call so that ContextIndex's busy share over every recent period stays at or below the limit; on Windows it
    also reads its own share from the GPU counters (the busiest engine of the ContextIndex process, new `processUtilizationPercent` of each
    GPU) and pauses longer at once when it is above the limit. Other applications' GPU use is not limited (no cross-vendor driver cap exists).
  - **CPU limits** through worker counts and thread caps (one processor thread always stays free below 100 %): parse workers, CPU embedding
    workers and tokenizing (now within the indexing CPU budget on the GPU path too), chat generation threads.
  - **Background priority** (default on): indexing and embedding run below normal CPU priority (also the analysis on thread-pool workers), and
    on Windows the process's GPU work is scheduled below normal (`D3DKMTSetProcessSchedulingPriorityClass`).
  - Scopes, the most specific wins: project (*Resource limits (this project)*, `Project.GpuLimitPercent`/`CpuLimitPercent`, migration
    `ProjectResourceLimits`) → model (*Hardware limits* of each chat and embedding model: inherited general values, *Custom settings for this
    model* per device and NPU) → feature (embedding GPU/CPU, chat GPU/CPU; indexing keeps its CPU limit) → device → system default.
  - *Use the NPU* (general and per model): always shown, enabled only with an NPU, and per model only when its runtime can really use it.
    Today none can, and the notes say why: this build's ONNX Runtime has no NPU execution provider (QNN, OpenVINO, VitisAI; DirectML reaches
    GPUs only) and llama.cpp has no NPU backend. The settings and the extension point (`NpuSupport`) are ready.
  - A red warning for every limit above 80 % (settings page, model and project settings, `warning:` lines of the CLI, `warnings` of the API).
  - `GET /api/v1/admin/monitoring/resources/limits` and `contextindex monitoring limits`; `contextindex projects update <id> --gpu-limit/--cpu-limit`;
    all settings through `PUT /api/v1/admin/settings` / `contextindex settings set`. Every change is audited with old → new (`settings.updated`,
    `project.updated`); usage keys `resource-limits.*` (settings changed, NPU, model settings, features slowed down by the GPU limit).
  - Measured (RTX 5080 Laptop GPU, 19,097 chunks, multilingual-e5-small on DirectML): at 80 % ContextIndex's share of the GPU averaged 47 %
    with no second above 73 %; without a limit 62 % with peaks of 97 %; the embedding stage took about a quarter longer.
- **GPU and NPU details in the System monitor:** each card shows its kind — *Integrated GPU*, *Discrete GPU*, *GPU, type unknown* when the
  operating system does not report it (never guessed) or *NPU · AI accelerator* — its vendor and
  driver version, the trend of the last minute, dedicated and shared memory, and on Windows the GPU temperature of every vendor as Task
  Manager shows it (`ContextIndex:Monitoring:SystemMonitor:AdapterQueryIntervalSeconds`, default 10 s). The live chart has one line per
  device (up to eight, identical cards kept apart). `GET /api/v1/admin/monitoring/resources/gpus` and `contextindex monitoring gpus`
  return the list with each device's average utilization over a window; the OpenTelemetry metrics `hw.gpu.*` carry `hw.vendor`,
  `hw.type` and `hw.gpu.kind` and add `hw.gpu.memory.shared.usage`. `IGpuUtilizationSource` gives other services (resource budgets)
  the per-device utilization of the monitor's samples. Anonymous usage statistics count the device classes seen
  (`monitoring.gpu.<type>.<vendor>`, `monitoring.gpu.no-utilization.<platform>`).
- **Kind groups in search filters:** `documentKinds` (MCP `search_knowledge`), `kind` (HTTP API `/api/v1/search`) and `--kind` (CLI
  `search`) accept the groups `documentation` (also `docs`: Markdown, text, HTML, SVG, Mermaid), `code`, `schema` and `configuration`
  (also `config`) besides single kinds, case-insensitive. `documentKinds=Documentation` used to match nothing; it now finds the Markdown
  files of folders indexed as code too (for example `docs/design/**/*.md` of a repository indexed as one code folder), on SQLite and
  PostgreSQL. A document's kind always comes from the file, never from its folder.
- [DISCLAIMER.md](DISCLAIMER.md) and a *Disclaimer* section in the README: provided as is, the operator's responsibilities (indexed
  data, security, backups, compliance), AI-generated content, third-party model terms, performance figures, trademarks; the license
  prevails.
- **Plugin API 1.3: extension points for advanced plugins.** Generic, licence-gated extension points (MCP tools including write tools behind
  the `mcp:write` scope, vector space versions with atomic swap and rollback, embedding cache, vector search backend, execution providers,
  branding, indexing schedule policy, run analytics, project compositions, feature map, savings facts) with their built-in defaults,
  selection under *Administration → Plugins → Extension points*, HTTP API, CLI (`contextindex extensions …`) and audit entries;
  nothing changes without a selected plugin. Also the opt-in signed plugin catalog and instance events for chat placement strategies
  ([docs/PLUGINS.md](docs/PLUGINS.md)).
- *Administration → Plugins* manages what these extension points work with: **Vector spaces** (per project the vector search
  backend, building a vector space with another embedding model in the background, activate, roll back, cancel, remove) and **Project
  compositions** (create, edit, delete, the partitioning plugin's proposal). Without the plugin a section says what it needs; every step is
  audited as before.
- The scope `mcp:write` for MCP tools of plugins that change data is offered on the *API Access* page (the key list shows it) and as an
  OAuth scope: the consent page names it, warns and asks again when a client that was allowed to read requests it; such tokens manage
  only on MCP and within the user's rights. OAuth clients registered earlier get the scope permission at startup (`oauth.client-updated`).
- Embeddings on the GPU: *Automatic* uses a discrete GPU for every model that runs well there (fp32, fp16 and 4-bit), not only for the
  fp16 model; int8 models stay on the CPU (their GPU vectors depend on the batch, and one text per call is slower). New catalog model
  *EmbeddingGemma 300M (fp32, GPU)* (`embeddinggemma-300m-fp32`, about 1.2 GB, Gemma licence acceptance like the 4-bit model), linked
  as the GPU variant of EmbeddingGemma (multilingual-e5-small fp16 likewise of the default model). DirectML sessions load a graph with the
  Gelu activation written out as elementary operators (`model.directml.onnx` next to the model): EmbeddingGemma no longer falls back to
  the CPU on DirectML. Measured on an RTX 5080 Laptop GPU: fp32 EmbeddingGemma 37 / 74 / 73 chunks/s with 1 / 2 / 4 sessions (4-bit on
  the CPU: 6-8).
- Vector consistency: every local model embeds 16 probe texts on each device it loads on (once per model, device and ONNX Runtime
  version) and is compared with the device that made the profile's vectors; devices whose minimum cosine reaches the threshold (default
  0.999) stand in for each other seamlessly, for the others *Automatic* keeps the original device and a fallback follows the new policy:
  pause and notify (default; resumes and queues indexing when the device is back), continue and re-embed later, or switch the vector space
  (the previous one is kept 30 days). Hardware tab *Vector consistency*, the vector space and per-device consistency in every profile row,
  *Re-embed on …* in its menu, a notice on the indexing run page; `PUT /api/v1/admin/embedding-hardware/consistency`,
  `POST /api/v1/admin/embedding-hardware/profiles/{id}/vector-space`; notifications `embedding.paused`, `embedding.resumed`; audited.
- Vector consistency after driver updates and moves: every probe records the GPU driver, the operating system and a hashed machine
  fingerprint, and every vector space keeps the probe of the device that made its vectors; a new driver, ONNX Runtime, operating system or
  machine re-runs the probe texts and compares them with the vectors as made (a model loaded during a driver update is reloaded). A
  periodic spot check (*Spot check every*, default 168 hours, 0 = off; *Check vectors now* in the row menu) does the same for loaded models;
  a drop below the threshold applies the fallback policy and notifies (`embedding.vectors_drifted`). When the device that made a profile's
  vectors is missing for *Ask when a device is missing for* days (default 7) or the data folder runs on another machine, the profile row
  asks *Re-embed here* (old vectors kept 30 days) / *Continue and mark* / *Keep waiting* and administrators are notified
  (`embedding.decision_needed`); a device of the new machine that makes the same vectors takes over without asking. *Vector space details*
  in every profile row (model, precision, device, driver, ONNX Runtime, operating system, last and next check, threshold, policy), a
  vector line in the profiles table, *When are vectors embedded again?* on the Hardware tab. `PUT /api/v1/admin/embedding-hardware/vector-checks`,
  `POST /api/v1/admin/embedding-hardware/profiles/{id}/vector-space/decision`, `POST /api/v1/admin/embedding-hardware/profiles/{id}/vector-space/check`;
  audited (`embedding-hardware.reprobed`, `.spot-checked`, `.machine-changed`, `.device-gone`, `.vector-checks-changed`,
  `embedding-profile.vector-space-decided`); usage statistics `embeddingVectorChecks` and `embedding.reprobe.*`, `embedding.spot-check.*`,
  `embedding.decision*` counters.
- GPU sessions: 1-4 ONNX Runtime sessions per GPU (automatic: 4 for models up to 512 MB, 2 for larger ones, 1 on integrated GPUs, within
  the GPU's and the machine's memory), shared by concurrent calls through a session pool; GPU memory of the sessions counted against the
  chat models. Hardware tab *GPU sessions*, `PUT /api/v1/admin/embedding-hardware/sessions`, audited.
- Plugin SDK 1.2: the `embedding-placement` capability (`IEmbeddingPlacementStrategy`, reusing the chat placement types) lets a licensed
  plugin run an embedding profile on several GPUs at once; host fallback to the built-in placement with audited reasons;
  `PUT /api/v1/admin/embedding-hardware/profiles/{id}/placement`.
- Usage statistics: the vector-space fallback policy, the sessions per GPU, consistency and batch-independence classes per precision and
  GPU vendor, and feature counts of automatic device decisions and fallbacks (no names or values).
- **CLI and API parity** (`docs/CLI-API-PARITY.md`): every action and read view of the web UI is listed with its service, endpoint, CLI
  command, permission and audit entry. `ParityGuardTests` keep it green: every endpoint and command it names exists, every state-changing
  endpoint has a CLI command, every audited action is in the matrix (a new UI action fails the build until it has both), and the document
  is generated from the matrix.
- **CLI remote mode:** `--server <url>` (or `CONTEXTINDEX_SERVER`) runs a command against a running server's HTTP API with an API key from
  `CONTEXTINDEX_API_KEY` or `--api-key-file` (never on the command line). Commands that change what a server holds in memory (devices,
  loaded models, runs, logs, the sign-in policy, notification channels, monitoring) are remote only.
- **About 290 CLI commands** in the form `contextindex <noun> <verb>`: `api-keys`, `users`, `permissions`, `sign-in`, `oauth-clients`,
  `projects` (show, update, enable, disable, folders, links, Git, structure, embedding model, database), `runs` (status with live counters,
  `--watch`, cancel, retry, log, diagnostics), `documents`, `entities`, `tables`, `graph`, `reports`, `account`, `alerts`, `models`,
  `embedding` (profiles, hardware: default device, pin, idle unload, load, unload, consistency, GPU sessions, placement,
  vector checks, vector-space switch, decision and spot check; DirectML), `chat` and `chat models`, `monitoring`,
  `logs`, `observability`, `audit`, `settings` (with `settings keys`, generated from the settings), `notifications`, `updates`,
  `usage-statistics`, `plugins`, `database`, `connectors`, `storage`, `source-policy`, `support`. Every read command has `--json`,
  destructive commands confirm like the UI's dialogs (`--yes` for scripts), `--help` per command; exit code `4` for a refused API key.
- **Generated CLI reference** on the documentation site in all nine languages (`cli/reference`), and a page on remote mode and API keys.
- **API key scopes:** `read` (default, as every existing key), `write` (the owner's non-administrative actions over the HTTP API) and
  `admin` (administration; administrators' keys only). Chosen on the API keys page (*Access*), with `POST /api/v1/account/api-keys`
  (`scopes`, `ownerUserId` for administrators) and `contextindex api-keys create --user --scope --expires-in-days`.
- **New endpoints:** users (create, edit, delete, password reset, unlock, recovery codes, sign-in method reset, sign-in methods), permission
  grant and revoke, the sign-in policy (policy, SMS secrets, test SMS), embedding profile delete, test, re-embed and usage, model file
  verification, the chat model event log, live model usage, the sub-project structure of a project, the interface language, the
  caller's own MCP usage, the watch state and Git availability, the hardware fit of a model that is not installed, the knowledge storage
  size and the diagnostics page as one document. Each change writes the same audit entry as the page.
- **Live run counters:** the live progress of a run (`GET /api/v1/monitoring/indexing/runs/{runId}`, `contextindex runs show --watch`)
  carries the run's counters while it runs (files discovered, added, changed, skipped, chunks written and embedded, entities, relations).
- **Change signals:** project and settings changes made by the CLI in local mode reach a web app running on the same data folder within
  two seconds (`<data>/signals`): it refreshes its watchers, queues configuration-change runs and reloads the settings.
- **Usage statistics:** CLI commands by command and mode (`cli:projects.update.local`, `cli:embedding.hardware.pin.remote`), the project
  structure endpoint (`api:structure`) and created API keys by scope (`feature:api-key.read|write|admin`).
- Plugin licenses in format 2 (plugin API 1.3) for licensed plugins: a license is signed by the publisher, bound to the licence holder's e-mail
  (which must belong to an administrator account, or to an account chosen under *License settings*) and usable on a number of seats -
  installations, or single servers for server seats. Renewals, extra seats and seat changes are new license files that apply without
  reinstalling the plugin (upload or paste; older files of the same licence are refused). Seats are assigned in the license,
  reserved for an e-mail and activated locally, or granted by a seat certificate: offline installations download an activation request
  signed with their own installation key and import the certificate the publisher returns; *Release seat* writes a signed receipt for
  moving a seat to another device; licenses that name a license service activate online. The plugin card shows the lifecycle (valid,
  expiring soon, grace period, expired, seat not activated, e-mail mismatch, tampering suspected, signature invalid), the licence holder, the
  seats and certificates; a new *Licenses* section lists every license and holds the expiry warning period. Expiry and grace period are
  enforced offline, also with the clock turned back (the signed issue date now counts as evidence). Administrators are notified before a
  license expires (at the warning period, 7 days and 1 day before) and when a license has a problem. Every action is audited
  (`plugin.license.renewed`, `plugin.license.seat-activated`, `plugin.license.seat-request-exported`,
  `plugin.license.seat-certificate-imported`, `plugin.license.seat-deactivated`, `plugin.license.settings-changed`), available in the HTTP
  API under `/api/v1/admin/plugins/licenses…` and `/api/v1/admin/plugins/license-settings` and in the CLI (`contextindex plugins licenses`,
  `license`, `license-set`, `license-remove`, `license-settings`, `seat-claim`, `seat-request`, `seat-activate-online`, `seat-import`,
  `seat-deactivate`, `seat-receipt`), and counted anonymously in the usage statistics (`plugin-license.*`: actions, seat and expiry
  buckets, states; never an e-mail, a name or an id). Format-1 license files keep working unchanged.
- Publisher license and seat management: format-2
  licenses from the command line or a JSON file, a seat ledger on the publisher's machine that enforces the seat count across a
  licence holder's installations, verified release receipts, revocation of lost devices, and seat certificates that end with the
  license term plus its grace period unless the publisher sets another end.
- **Licensed plugins are activated online.** Installing and activating a licensed plugin and claiming any seat - also a reserved seat - goes
  to the publisher's license service named in the license (`POST <serviceUrl>/v1/activations`; contract: `LicenseServiceProtocol`):
  the request is signed with the installation key, the seat certificate that comes back is checked against the request (request id,
  installation, e-mail, seat, hardware binding) before it is imported. After activation the plugin works offline until the license
  term plus grace ends. Red warnings on the plugin upload, the license panel and the activation dialog say that activation needs an
  internet connection; without one the activation fails after the retries with a clear, translated message and changes nothing.
  Time limit, attempts and backoff: `ContextIndex:Plugins:Licensing:ServiceTimeoutSeconds`, `ServiceAttempts`,
  `ServiceRetryDelayMilliseconds` (Retry-After honoured, the request id as idempotency key, no redirects). Releasing a seat reports the
  receipt to the service (`/v1/deactivations`). New audit actions `plugin.license.seat-activated-online` and
  `plugin.license.seat-transferred` (also failures, with the service's error code); new endpoint
  `POST /api/v1/admin/plugins/licenses/{pluginId}/seats/transfer`.
- **Offline activation only by arrangement:** activation request and seat certificate files and the local activation of reserved seats
  need the server setting `ContextIndex:Plugins:Licensing:AllowOfflineActivation` (off by default) and a license the publisher issued
  with `offlineActivation`; otherwise they are refused, and plugins
  ignore local claims of online-only licenses.
- **Hardware binding of seats:** with a `hardware` policy in the license (added by `license issue` by default: *k* = 2, a random salt per
  licence, 600 000 PBKDF2 iterations), the activation request carries one hash per hardware component (`os-machine-id`,
  `system-board`, `disk-serial`, and `instance-key` from `<data>/licensing/instance.key` in containers, virtual machines and when fewer
  than three components can be read) - PBKDF2-HMAC-SHA256 salted per license and installation, never a hardware value in a request,
  log, audit entry or stored setting. The seat certificate stores the hashes; every check recomputes them in the plugin and needs *k* of
  them (one replaced disk keeps the seat). Fewer report the new state `hardware-changed` (plugin API 1.3), and *Transfer to this
  hardware* moves the seat online within the publisher's transfer limit (`seat sign-activation --transfers-per-period`). Sources per
  operating system: Windows MachineGuid, SMBIOS system UUID, system disk serial; Linux `/etc/machine-id`, `product_uuid`, root disk
  serial; macOS `IOPlatformUUID`, `IOPlatformSerialNumber`, internal disk serial.
- CLI: the license and seat commands are part of the command catalog (local and remote mode): `plugins licenses`, `license`,
  `license-set`, `license-remove`, `license-settings`, `seat-activate-online`, `seat-transfer`, `seat-deactivate` (asks first),
  `seat-receipt`, and the offline-only `seat-claim`, `seat-request`, `seat-import`; parity rows and the generated CLI reference in nine
  languages.
- Usage statistics: `plugin-license.offline-refused`, `plugin-license.hardware-transfer`, `plugin-license.online.retried|unreachable|invalid-answer`,
  `plugin-license.online.refused.<code>`, `plugin-license.release.online|online-failed`, `plugin-license.hardware.components-1…4|container|virtual-machine`,
  `plugin-license.state.hardware-changed`, and the `plugins.*` CLI commands by mode.
- Indexing pipeline: the file stage parses changed files with parallel workers (*Parse workers*, automatic: the indexing CPU budget's
  threads, at most 8) and one writer per project database stores them in batched transactions strictly in file order, so document and
  chunk ids, rename detection and facts are identical to a sequential run. Plugin analyzers run one call at a time. The embedding stage
  runs alongside the file stage (on GPUs and servers, or when *When embedding starts* says so), code analysis and linking; it fetches
  pending chunks by keyset (chunk id) instead of rescanning embedded chunks on every fetch, prepares batches ahead, sorts them by length,
  keeps as many batches in flight as the model has sessions (*Embedding batches in flight*; one at a time for servers and plugin
  providers) and stores vectors in batched transactions. A run ends when every stage has finished. When the model pauses for vector
  consistency, the embedding stage shows *paused — waiting for its device* instead of failing: the run succeeds, the remaining chunks
  stay pending and are embedded when the device is back. Settings under *Administration → Settings → Indexing performance* (automatic by default, effective value
  shown, validated, audited) and per-project overrides on the project page (*Indexing performance (this project)*).
- Pause and resume of indexing runs (run page, indexing page, project page; `POST /api/v1/manage/runs/{runId}/pause|resume`;
  `contextindex runs pause|resume`; audited
  as `indexing.run-paused` and `indexing.run-resumed`): a paused run keeps its state across restarts and continues without redoing
  finished work. New run status *Paused*. Checkpoints in the project database let the next run link the documents and re-analyze the
  code of a run that crashed or was cancelled.
- Live progress per stage (scan, parse, write, code analysis, linking, embedding, vector index) and per worker (each parse worker, each
  embedding session per device), with counts, throughput, estimated time left and one weighted bar for the whole run: on the run page
  (detailed), on the indexing and project pages (compact), in `GET /api/v1/monitoring/indexing/runs/{runId}` and in the MCP tool
  `get_indexing_status`, which now also says whether a project's index is up to date, lists paused runs and the vector index state. A
  running run persists its phase and counters every few seconds (*Save progress every*), so they are no longer 0 until the end.
- PostgreSQL: a large first load of vectors builds the HNSW index once at the end (concurrently) instead of maintaining it per insert;
  searches are exact (correct and complete) until the index is valid, and the run shows *Building vector index*. Later vectors update the
  index. *Build the PostgreSQL vector index after the bulk load* (on), *Defer from*, *Memory for the index build*.
- Opt-in, off by default: *Huge projects: no vectors for test and generated folders* (projects above a chunk threshold). Nothing is
  deleted: the files stay indexed, keyword-searchable and in the knowledge graph; only their semantic vectors are skipped. Turning it off
  embeds them in the next run.
- Plugin API 1.3: the `indexing-engine` capability (`IEmbeddingWorkScheduler`, `IIndexingProgressObserver`, resource snapshot) for
  indexing-engine plugins, licence-gated with an audited fallback (`indexing.embedding-scheduler-fell-back`) to the built-in
  scheduler; the executor contract `IEmbeddingExecutor`/`IEmbeddingExecutorFactory` lets embedding providers bring their own session pools
  and devices, each of whose sessions gets its own progress bar.
- Usage statistics (opt-in): anonymous, bucketed `feature:indexing.*` counts (workers and sessions automatic or set, overlap, pause,
  resume, cancel, checkpoint resumes, embedding scope opt-in, vector index builds, scheduler, throughput ranges per stage and device class).
- The license in the app: a quiet *ContextIndex <version> · License* line at the bottom of the sidebar (the version opens the release
  notes as before; hidden while the sidebar is collapsed, shown in the phone drawer) and a *License* entry in the user menu open the new
  page `/license` for every signed-in user. It says that ContextIndex is source-available under CISAL 1.0 and shows the full `LICENSE.md`
  and `THIRD-PARTY-NOTICES.md`, both embedded in the build like the release notes (works offline, also in the self-contained and container
  builds). Title and headings are in the nine UI languages; the texts stay English with a note that the English text is binding.
- A heart in the top bar, between the notifications and the language picker (*Do you like ContextIndex? Support the project*,
  in all nine UI languages), opens the *Support ContextIndex* page. It is shown at every window width, down to 320 px phones: below
  420 px the tools move closer and the language picker shows only its flag, below 360 px the help icon makes room (*Documentation*
  stays in the user menu); every tool keeps its 40 px touch target. Like the page's navigation entry it is hidden only while
  `ContextIndex:Support:Enabled` is `false` (also shown when no donation links are configured).
- Local embedding models are unloaded automatically after 15 minutes without use (calls that run finish first; a model a call runs on is
  never unloaded; the next use loads it again). The idle time is set under *Embeddings → Hardware → Unload when idle* (0: never; empty:
  `ContextIndex:Embeddings:IdleUnloadMinutes`, default 15) and with `PUT /api/v1/admin/embedding-hardware/idle-unload`; the change is
  audited as `embedding-hardware.idle-unload-changed`, every automatic unload as `embedding-profile.model-unloaded` with the actor
  `system` and the reason. The live line of a model and the Hardware tab say why it is not loaded (*Unloaded after 15 min idle*) and when
  an idle model will be unloaded.
- GPUs shared by embedding and chat models: before a local chat model loads on a GPU whose free memory is too small for it, an idle
  embedding model on that GPU is unloaded first (audited; the chat model's events show *Freed the GPU*), and an embedding model loads on
  the CPU instead of a GPU whose memory the loaded chat models need (reason *The chat models loaded on this GPU need its memory*). Both
  rules use the same estimates and never unload a model in use; CPU-only machines, unmatched GPUs and CoreML are not affected.
  `ContextIndex:Embeddings:ShareGpuWithChat = false` turns it off.
- Help in the top bar: a question-mark button between the theme toggle and the user menu opens the documentation page of the current
  screen (for example *AI → Models & Embeddings* opens *User guide → Models & Embeddings*) in the user's UI language and in a
  new tab, or the start page of the documentation for a screen without one; the user menu gets a *Documentation* entry for the start
  page. The screen-to-page map is one list in the code (`DocumentationLinks`), checked against the pages in `docs-site/docs`. The site
  is `https://context-index.github.io/ContextIndex/` by default; `ContextIndex:Documentation:BaseUrl` points it to another copy, and an
  empty value hides both links. Nothing is fetched: the browser only follows the link.
- Documentation site (preview) in `docs-site/`: Docusaurus 3 with the product's colours and fonts (light and dark, no third-party
  fonts, scripts or search service; local search), the nine UI languages with Arabic right-to-left, and the full plan of sections
  (getting started, user guide, administration and configuration, installation, developer guide, CLI, MCP, HTTP API, troubleshooting,
  benchmarks). Complete pages: *First-run setup*, *Local AI models*, *pgvector is not available* and *Run ContextIndex from Visual
  Studio*, also in German and Arabic; the other pages are outlined. Screenshots come from the real application with six public
  example projects: `dotnet run --project tools/showcase -c Release -- --scenario docs` renews them in light, dark and Arabic.
- Media maintenance for the documentation screenshots and the videos (`tools/media`, `AGENTS.md`): a registry of every screenshot
  (263 screenshots in 9 languages and 2 themes: 4,734 variants with checksum, dependency fingerprint, date, commit and validity) and of
  every video composition, generated indexes (`SCREENSHOT_INDEX.md`, `VIDEO_INDEX.md`) and a dependency graph of the UI (components,
  style rules and design tokens per theme and writing direction, resource keys per language, icons, fonts, page scripts, capture code
  and demo data). `media affected` tells which screenshot variants and videos a change affects, `media regenerate` renews only those
  (staging, unchanged images kept, a failed run changes nothing), never everything by default. The screenshot generator records what is
  in each picture (`media ingest`) and takes `--themes`, `--compare-with` and a capture-level `--only`. The intro videos, the chat-model tutorial and a
  multilingual feature clip are compositions of one Remotion project in the repository; their binary inputs are on the branch
  `media-assets`, rendered videos are release assets. A feature catalog (pages, sections, elements, behaviours, settings, dialogs,
  actions) links every screenshot, video and tutorial to what it shows; a changed feature flags the assets that cover it, its parent
  pages and its related features until they are regenerated and confirmed; SQLite is the query store, the committed form is text.
- Translation catalog (`tools/media`, "Translation catalog"; `AGENTS.md`): every UI string (resource key) records the English text its
  translations were made for. When an English text changes, `media sync` marks every translation that did not change with it as stale
  until it is re-translated or confirmed (`media translations stale|confirm`), and lists the stale translations as gaps. Each key has its
  context (components, the `data-ui-id` around it, catalog features, screenshots, documentation pages, placeholders, plural arguments,
  translator note, glossary terms; `media translations context <key>`), a glossary with approved translations of the product's terms
  checks the wording (`media translations glossary`), translators get and return strings with `media translations export|import`, and
  documentation quotes can name their resource key (`<span class="ci-ui" data-key="…">`), which `media validate` checks against the
  resource text of the page's language. Seeded with 7,915 keys in three resource sets, every translation current.
- GPU embeddings in the release archives (docs/RELEASING.md, "GPU embeddings in the release archives"; docs/EMBEDDINGS.md, "Hardware"):
  the `win-*` archives use the DirectML build of ONNX Runtime (1.24.4), the other archives keep the CPU build (1.32).
  `DirectML.dll` is never shipped: Windows' own DirectML is used when it is 1.14.0 or newer (measured minimum; Windows 11), otherwise
  the Hardware tab says so (`directml-outdated`: the GPUs are listed but cannot be chosen) and offers the official redistributable for
  Windows 10: `Microsoft.AI.DirectML` 1.15.4 from the NuGet feed (`ContextIndex:Embeddings:DirectMlFeed`, nuget.org by default, a
  mirror or `off`), checked against the SHA-512 of the feed's catalog (pinned for nuget.org), its license shown from the package and
  accepted by its hash, only `DirectML.dll` of this architecture and the license extracted into `<data>/native/directml/1.15.4` and
  loaded from there (no restart unless another DirectML was loaded already); removing it finishes at the next start when it is in use.
  API: `POST /api/v1/admin/embedding-hardware/directml/download`, `POST .../directml/install`, `DELETE .../directml`; audited:
  `embedding-hardware.directml-downloaded`, `embedding-hardware.directml-installed`, `embedding-hardware.directml-removed`. macOS on Apple
  Silicon: the CoreML execution provider of the CPU package as one device, *Apple GPU / Neural Engine (CoreML)* (`gpu:coreml`), only
  when an administrator chooses it, marked as not verified on real hardware (`coreml-unverified`), the CPU on any failure. Linux: CPU
  only, said so on the Hardware tab (CUDA would need extra installations). `scripts/release/onnx-flavor.sh` and
  `scripts/release/check-onnx-runtime.sh` choose and check the ONNX Runtime build of each archive; CI compiles the DirectML build on
  Windows.

- Live usage on the model cards (docs/MODEL-LIVE-USAGE.md): *Administration → Embedding models* (every catalog card of a model in use and
  the new *Live usage* section of the *Hardware* tab) and the *Loaded models* cards of *AI models* show whether a model is in use now -
  indexing (animated orbit), embedding, answering search queries or chats (breathing mark), idle - where it runs (the GPU with the vendor's
  name next to a neutral chip icon drawn by us, no vendor logos; the CPU with its threads; or its own server; "when next loaded" for a
  planned placement), the busy % and memory of that GPU from the system monitor (found by the Windows adapter LUID, the NVIDIA UUID, the
  PCI address or a unique name, never by position), the process's CPU, the model's memory estimate next to the process's working set,
  the rows and estimated bytes per second written into the databases of the projects indexing with it, which projects index with it and
  their combined progress with the time left. *All running indexing* (runs, combined percent in the indexing page's units, the slowest
  run's time left) is also shown on the *Indexing* page. Values a system cannot provide say why ("Not available on this system",
  "System monitoring is off", "Its hardware is not visible from here") instead of 0. One shared snapshot per moment from in-memory sources
  and one clock per browser tab that ticks only while a card is shown, the tab is visible and something is in use, woken by events;
  texts in nine languages. New resource history series `indexing.db_write_rows_per_second` and `indexing.db_write_bytes_per_second`; the
  system monitor's GPU samples carry the adapter LUID (Windows), the NVIDIA UUID (NVML) and the PCI address (Linux DRM). Anonymous usage
  statistics (classes only, nothing while they are off): `embedding.indexing_seconds{device}`, `index.concurrency_minutes{runs}` and
  `index.db_write_minutes{le}` (docs/USAGE-STATISTICS.md).

- Embedding models from Hugging Face (docs/EMBEDDINGS.md, "Models from Hugging Face"): *Administration → Embedding models* searches
  Hugging Face for ONNX exports of embedding models (pipelines feature-extraction and sentence-similarity; filters for language,
  multilingual, permissive license, estimated size and precision; sort by downloads, likes or updated; nothing is contacted until an
  administrator searches). *Check compatibility* pins the repository to its commit and checks the chosen ONNX file on this server
  before anything is downloaded: graph inputs, outputs and operator sets (read from the file's first and last bytes with two range
  requests, small files completely), tokenizer type, pooling, Dense and Normalize modules, vector size, maximum sequence length and
  prompts from the sentence-transformers files (of the base model for ONNX conversions without them), checksums, download limit, disk,
  memory and the CPU's instruction sets; blocking reasons, unknowns and warnings are listed with their source, an incompatible file
  cannot be downloaded. The download pins the commit, verifies every file (LFS SHA-256, git blob SHA-1 for small files), can be
  cancelled and resumed, follows the download host and mirror rules of the other model downloads and needs the license accepted
  unless it is a standard permissive one; a test inference must pass, else the model is removed again. Installed models behave like
  catalog models (profiles, projects, verify, delete) and survive restarts (`<data>/models/<id>/contextindex-hf.json`); the model id
  and the pinned commit make the model key. HTTP API under `/api/v1/admin/models/huggingface`; audited (`model.hf-license-accepted`,
  `model.hf-download-started`, `-cancelled`, `-discarded`, `-failed`, `model.hf-installed`, `model.hf-deleted`); texts in nine
  languages. They go through the embedding hardware rules like catalog models (the Hardware tab, the per-profile device choice, the
  hardware block on the check and on installed models); a conversion without a license shows its base model's license as a hint;
  `contextindex models list` lists them.
- Embedding profile prefixes hold up to 256 characters (migration `EmbeddingPrefixLength`; PostgreSQL stored 64, so a Qwen3-Embedding
  profile with its 87-character instruction could not be saved there); longer prefixes are refused with a clear message.
- WordPiece tokenizer for the built-in ONNX provider (BERT family: bge, all-MiniLM, e5 English, gte, Nomic, Jina v2), verified
  against the Hugging Face tokenizers library with golden token ids.
- Usage statistics: models installed from Hugging Face count only as the class `huggingface` (projects per embedding model, installed
  embedding models, the embedding counters; never the repository), `embedding.model_downloads{source=catalog|huggingface}` counts
  installed embedding models, and the feature key `huggingface.embedding-search` counts searches (never the query). The private
  receiver's allow-list copy needs the new key.
- Embedding hardware (docs/CONFIGURATION.md, "GPU acceleration"; docs/EMBEDDINGS.md, "Hardware: CPU or GPU"): *Administration →
  Embedding models → Hardware* sets the hardware of the local (ONNX) embedding models - a default for all models (*Automatic*, *CPU* or
  one GPU) and, per embedding profile, *Default* or its own choice - stored in the management database (`ContextIndex:Embeddings`
  stays the deployment default and limit: `Acceleration = Cpu` allows only the CPU, `DeviceId` is now empty by default and only steers
  *Automatic*). The tab lists the detected GPUs with their DirectML adapter and their chat (Vulkan) device - the two orders can differ,
  so the adapters are matched by LUID and a choice is stored by the GPU's stable id, the same as a chat model's device pin - where each
  profile's model will run (with the reason when not on a GPU) and where the loaded model runs now, with *Load now*. Only options
  that can work are enabled; the others are disabled with the reason (no DirectML in this build, not Windows, the configuration, too
  little GPU memory for the model), and options that work but are usually slower carry a warning (integrated GPU, a model made for
  the CPU). Every catalog model, also before its download, shows where it could run on this machine (CPU memory, GPU memory per GPU).
  *Automatic* uses only discrete GPUs. Changes apply without a restart: a loaded model is loaded again on the new hardware at its next
  call while running calls finish on the old sessions. A GPU that fails during embedding falls back to the CPU for that call and the
  following ones; integrated GPUs get smaller batches. API: `GET /api/v1/admin/embedding-hardware`, `PUT .../default`,
  `PUT .../profiles/{id}`. Audited: `embedding-hardware.default-changed`, `embedding-hardware.profile-changed`,
  `embedding-hardware.fell-back`. Usage statistics: `state.embeddingDeviceChoices`, `state.embeddingDevices` and
  `state.embeddingFallbacks` (classes only; docs/USAGE-STATISTICS.md). The Windows release archives embed on the GPU
  with DirectML (docs/RELEASING.md, "GPU embeddings in the release archives").

- Expected indexing speed of embedding models (docs/EMBEDDINGS.md, "Expected indexing speed"): every catalog model card shows the
  chunks per second on the CPU and on each GPU of this machine, the time for a typical project (the average chunk count of the indexed
  projects, else an example of 10,000 chunks) and the fastest device; a GPU that cannot run the model here says why instead of showing
  a speed. The *Hardware* tab lists every local profile with the device its model runs on, the speed expected and the speed measured
  there, and a faster device when there is one. Estimates scale the catalog's reference measurements by the CPU threads, instruction
  sets, GPU class and precision; models without a reference are estimated from their size. Each number states its confidence
  (*Measured here*, *Estimated* from similar hardware, *Rough estimate*); an estimate is never shown as a measurement. The local provider
  measures its indexing calls (one timestamp per call), stores the sums per machine in the management database every five minutes, and
  measured models calibrate the estimates of the other models on the same device. API: `GET /api/v1/admin/embedding-speed` and
  `GET /api/v1/admin/embedding-speed/estimate` (also for a model described by weights, size, precision and dimensions, such as a Hugging
  Face search result; the Hugging Face search shows a one-line rough estimate per result and the full block for a checked file and the installed models). Usage statistics: hourly `embedding.throughput` counters per chunks-per-second class, device class, model and
  precision (classes only, nothing while the statistics are off; docs/USAGE-STATISTICS.md). The re-embedding estimates of the models
  page use the expected speed where the profile's model runs.

- Observability (docs/OBSERVABILITY.md): *Administration → Observability* configures the OpenTelemetry export at runtime (no restart):
  OTLP endpoint, gRPC or HTTP, headers stored encrypted and never shown again, export interval 1–60 s (below 5 s with a warning about the
  cost and a second confirmation), metrics, traces (sample ratio) and logs with a minimum level, *Test connection* with the exporter's
  error. Metrics are chosen in groups with sub-options: HTTP requests by channel, API routes and (optionally) API keys, MCP tool calls,
  sign-ins, sessions, OAuth tokens and rate limits, search, chat tokens per model, tokens per second and time to first token, consent
  decisions, model loads and downloads, indexing runs, files, chunks and watching, knowledge size per project, embeddings and the vector
  cache, notification deliveries, plugins, backups and migrations, connection pools and database size, system resources (CPU as the
  operating system shows it, memory, GPU where available, data volume) and the .NET runtime. Names follow the OpenTelemetry semantic
  conventions (gen_ai.*, mcp.*, db.client.*, system.*, hw.*); labels are low-cardinality and user names only on request; query texts,
  prompts, file contents and secrets are never exported. The `OTEL_EXPORTER_OTLP_*` variables and `ContextIndex:Observability` keep
  working (the dashboard overrides them; empty fields fall back to them). Every change and test is audited.
- Log store: the application log is written to `<data directory>/logs` (or a local folder, mapped drive or UNC share) as JSON Lines with
  time, level, category, message, exception, event, trace and request id, user, project and channel; files rotate daily and by size and
  are compressed. Nothing is deleted automatically unless an administrator sets a retention or chooses "delete oldest" for a size cap
  (default at the cap: stop and warn), both with a second confirmation and audited. Warnings for an unwritable folder (with a fallback
  to the default folder), a full store and low disk space. A separate security log (audit events, Identity messages) with a SHA-256
  hash chain and its own limits.
- *Administration → Logs*: search the application or security log by text, level, time, category, trace id, user, project and channel;
  entry details with the exception and related entries of the same request; live tail; export as JSON Lines, CSV or a ZIP of whole files;
  e-mail a ZIP (SMTP of the notifications, at most 10 MB); delete after typing DELETE and a second confirmation; verify the security log's
  integrity. Every export, e-mail and deletion is audited; a deletion of the security log records the range, the number of entries and
  the hash of the last deleted entry. HTTP API under `/api/v1/admin/observability` and `/api/v1/admin/logs`; all texts in nine languages.
- Grafana: `deploy/grafana/contextindex-dashboard.json` (a row per metric group, data source variables, 10 s refresh with 1 s and 5 s
  choices), a docker-compose example (OpenTelemetry Collector, Prometheus, Loki, Tempo, Grafana) and a Grafana Alloy configuration;
  docs for Grafana Cloud, self-hosting and a setup without Docker.
- Aspire: the AppHost starts the MailDev development mail server with `npx` (Node.js, no Docker; SMTP 1025 and web UI 1080 as endpoints)
  and, in Development, points empty e-mail settings at it, so e-mail works out of the box; the Aspire dashboard also receives the logs.
- Tree-sitter analysis of TypeScript/TSX, JavaScript (with JSX), Python, Java and Go (docs/ANALYZERS.md, "Tree-sitter"; analyzer
  `tree-sitter` above the structural analyzer, TreeSitter.DotNet 1.3.0 with the native Tree-sitter runtime 0.26.3, MIT). Same entity keys,
  sections and chunk rules as before, but exact declaration ranges (multi-line decorators and annotations, classes with multi-line type
  parameters keep their members, braces in result types), no declarations from local scopes, comments or strings, Go types in
  `type ( … )` groups and CommonJS functions (`exports.parse = function …`). New `calls` and `uses` relations between declarations, within
  a file and across the files of a source folder (corpus analyzer `tree-sitter-calls`: imports, re-exports, `this`/`self`, declared and
  constructed types of parameters, fields and variables, base types); only existing targets are written, so they are never unresolved.
  Measured on FastAPI, Gin, Spring PetClinic, Hono and Express: 854/1/5/46 corrected ranges, 430 local declarations of Hono no longer at
  file level and 139 members found, 71 Express functions found, 10,825 call and use relations (all resolved), 5 of 42 keyword queries better, 1
  worse (rank 1 to 2); a full index took 0.3 to 1.0 s longer (FastAPI 20.1 → 20.7 s, Hono 5.0 → 6.0 s, Gin 1.8 → 2.5 s). Releases grow by 1.1 to 1.9 MB packed per platform (about 9 to 10 MB unpacked), the CLI tool packages by 0.6 to 1.0 MB.
  Files of these languages are analyzed once more after the upgrade. Per file the structural analyzer remains the fallback (file larger
  than 2,000,000 characters, parser failure, syntax errors hiding declarations), and for all files on platforms without the native
  library or with `CONTEXTINDEX_TREE_SITTER=0`. Only the target platform's runtime and the six grammars used are shipped.
- Tree-sitter analysis of Rust, PHP, Ruby, C, C++, Scala, shell scripts and the `<script>` blocks of Vue and Svelte components, and
  Haskell (`.hs`) and Julia (`.jl`) as new languages (docs/ANALYZERS.md, "Tree-sitter"; analyzers `tree-sitter` and `tree-sitter-calls`
  1.1.0): the structural keys with exact ranges (Rust impl blocks over several lines and `default` methods, Ruby setters and
  `private def`, PHP methods on the line of their interface, C return types on their own line, C++ templates over several lines,
  specializations and conversion operators, Haskell functions with their signature and all equations, Julia short functions), and calls
  within and across files (implicit `this`, `self`/`Self::`/`$this->`/`@field`, module and namespace paths, wildcard imports, sourced
  shell scripts, `include` in Julia). Component scripts are parsed as TypeScript (`lang="ts"`) or JavaScript with the component's line
  numbers. Measured on ripgrep, Slim, Rack, jq, {fmt}, os-lib, bats-core, VitePress, shadcn-svelte, Hakyll and DataFrames.jl: 10,424
  calls and uses within files and 4,567 across files (all resolved), up to 243 declarations found per project that the line patterns
  missed and as many false ones gone, keyword search unchanged; C and C++ files whose macros break the syntax tree (8 of 49 in jq, 24 of
  75 in {fmt}) stay structural. Defaults revision 5 adds `.hs` and `.jl` to the stored code extensions once. Releases grow by about
  4 to 5 MB packed per platform (the nine grammars, 21 to 22 MB unpacked per copy). Every code file is analyzed once more after the
  upgrade. Swift and TOML stay structural/configuration on every platform (the binding has their grammars for Windows only); Kotlin,
  PowerShell, Lua and the other languages without a grammar keep the structural analyzer; JSON, HTML and CSS keep their analyzers;
  Agda, Verilog and CodeQL are not added (reasons in docs/ANALYZERS.md).

- Anonymous usage statistics: **feature usage** (report schema 2, docs/USAGE-STATISTICS.md lists every key). Aggregated counts per
  period of which pages are opened (as route templates such as `/projects/{id}`, never addresses with ids), features used (search by mode,
  Ctrl+K search, documents, knowledge explorer, impact analysis, graph explorer views, AI chat answers of a local or a remote model, HTML and
  PDF reports, finished index runs by trigger), built-in MCP tools, HTTP API route groups, CLI commands, the kinds of errors the UI shows,
  and theme and UI language per interactive session; plus settings as kinds and ranges (SSO on/off, notification channel kinds, numbers of
  projects, users and approved plugins as `0`, `1`, `2-5`, `6-20`, `21-100`, `101-500`, `501+`). Counts only: no click positions, no session
  recording, no times of single actions, no names, paths, queries or content. Only keys of the allow-list
  `src/ContextIndex.Core/Usage/feature-usage-keys.json` are counted (tests check that every page route, MCP tool, API route group and CLI
  command is on it). Collection: thread-safe in-memory counters (no database write per use; bounded to 1,024 keys, counts capped), stored
  every five minutes and at shutdown by the web host and the stdio MCP server and at the end of a CLI command (new table `ci_feature_usage`,
  migration `FeatureUsageCounts`, SQLite and PostgreSQL; atomic additions), taken by the next report, resent unchanged after a lost answer
  and reset once the receiver acknowledged it; nothing leaves the server while it is offline. A separate switch *Include feature usage*
  (on by default while statistics are on; also in the first-run setup) keeps the basic statistics without it: off deletes the feature
  counts at once and the reports stay schema 1; `PUT /api/v1/admin/usage-statistics/feature-usage`. The preview shows the feature section
  exactly as it will be sent. Compatibility: the registration and the hourly hash chain are unchanged; a receiver that refuses schema 2 gets
  the same report again as schema 1 (same batch id) and schema 2 is retried after 7 days (the page says so). Every change of the usage
  statistics is audited with the channel (ui, api, setup, system) and old → new values: on/off, feature usage on/off, every send that
  reached the receiver (`usage-statistics.sent` / `usage-statistics.send-failed`, also background sends as `system`, with batch, buckets,
  schema and the feature counts reset), registration, *Delete local statistics* and pruning. Texts in all nine languages.
- Anonymous usage statistics: **model placement** of local chat models, to see how often a model does not fit one GPU. Every successful
  load stores its placement as classes with the load event (new columns of `ci_chat_model_events`, migration `ModelLoadPlacementClasses`,
  SQLite and PostgreSQL): the outcome (`gpu-full`, `gpu-partial`, `gpu-partial-limited`, `cpu-no-fit`, `cpu`, `gpu-split`,
  `multi-instance`), the administrator's choice (`automatic`, `pinned-gpu`, `pinned-cpu`, `plugin`), the memory the whole model needs
  (placement estimate with the caches of its parallel chats) and, for a model that did not fit the chosen GPU on a machine with two or
  more usable GPUs, whether another GPU alone, the free or the total memory of all GPUs together would have held it. The hourly buckets
  count `ai.model_load_placements{choice,outcome,size}`, `ai.model_load_no_single_gpu_fit{fit,gpus,outcome,size}` and, for the loads
  that only the GPUs together would have held, `ai.model_load_fits_combined_gpus{gpus,memory,outcome,size}` (size classes `0-1gb` …
  `96gb+`; no model, GPU name or device id);
  `ai.model_loads` is unchanged. The report's `state` adds `chatModelPlacements` (installed local chat models per placement setting,
  counts only), an optional field within schemas 1 and 2. Shown in the preview of the next report, documented in
  docs/USAGE-STATISTICS.md; the "What is sent" text in all nine languages mentions it.
- Anonymous usage statistics: **embedding tokens** per embedding model (`embedding.tokens_embedded{model=…}` in the hourly buckets, next to
  `embedding.chunks_embedded`; catalog id, else `custom`, never a model name). Every index run records the tokens sent to the embedding
  model (new column `ci_index_runs.TokensEmbedded`, migration `IndexRunTokensEmbedded`, SQLite and PostgreSQL): local ONNX models count
  the token ids after truncation exactly (the ids computed for the inference, no second tokenization); Ollama (`prompt_eval_count`) and
  OpenAI-compatible servers (`usage.prompt_tokens`, else `usage.total_tokens`) report their own usage, and servers without one, as well
  as plugin providers, are estimated like the chunks (about four characters per token). The report schema, the signature and the hash
  chain are unchanged, and receivers accept the new counter without an update (they check the key grammar, not a list of metric names).
- Recovery codes: every local account has 10 one-time codes (`xxxxx-xxxxx`) to set a new password without e-mail ("Use a recovery
  code" on the sign-in page). The first administrator saves them in the setup (or gets them from `contextindex setup-admin`); new users,
  users whose codes an administrator regenerated or whose password was reset, and existing local accounts save a set at their next
  sign-in and cannot use the application before (only signing out). Download (.txt), copy and print; users regenerate them in their
  profile with the current password (warning at 2 or fewer left), administrators under Users & Access. Codes are stored as password
  hashes, work once, are limited per account and client address, end all sessions and a lockout when used, and are audited
  (`user.recovery-code-used`, administrators are notified). Accounts of an identity provider reset their password there.
- Password reset by e-mail: "Forgot password?" on the sign-in page, offered only while the e-mail channel works (its last test message
  with the current settings succeeded) and the new setting *Password reset by e-mail* (on by default) is on. The same answer for every
  request, a link in the user's language that is valid 30 minutes and works once, at most 3 e-mails per account and hour; the reset ends
  all sessions. Administrators see under Users & Access when it is unavailable and why.
- First-run setup: steps for the recovery codes and an optional e-mail (SMTP) step with a test message, which can be skipped.
- Sign-in methods for local accounts (docs/SECURITY.md, "Sign-in methods"): a second step after the password with an **authenticator app**
  (TOTP, RFC 6238, ±30 s, each code once, the key encrypted with Data Protection, QR code generated locally, works offline), a **passkey**
  (ASP.NET Core Identity's WebAuthn support, user verification required, several per user, also without user name or password), a **code by
  e-mail** (6 digits, 10 minutes, once, only while e-mail works) or a **code by SMS** (Twilio or an HTTP gateway, secrets encrypted, *Send
  test SMS*, off by default, never an administrator's only factor); recovery codes always work instead. **Sign-in links by e-mail**
  (off by default; 15 minutes, once, only in the browser that asked for them; a second factor is still asked). Users manage their methods in
  the profile's *Security* section after confirming with their password or a passkey. Administration → *Sign-in methods*: who needs a second
  factor (optional, administrators, everyone; accounts without one set it up at the next sign-in), allowed methods, "Remember this device"
  for N days (off by default), the SMS provider. Users & Access shows every account's methods and *Reset sign-in methods*; on the server
  `contextindex reset-sign-in-methods <user>`. Limits per account and client address, everything audited. `ContextIndex:Passkeys:ServerDomain`
  and `Origins` for reverse proxies (docs/CONFIGURATION.md). New tables `AspNetUserPasskeys` and `ci_user_sign_in_methods` (migration
  `SignInMethods`, SQLite and PostgreSQL). Otp.NET 1.4.1 (MIT) for TOTP codes.
- Setup token: `contextindex setup-token` shows where to find the token and whether it is valid; `--new` issues a new one. The setup page
  says where the token is (console, `journalctl -u contextindex`, Windows Event Viewer, `docker logs`, the CLI), shows its expiry and
  offers *Request a new token* (printed in the console and the log, at most once a minute). `ContextIndex:Setup:TokenLifetime`
  (default 30 minutes).
- E-mails: one professional layout for all e-mails (notifications, test message, password reset) with a plain-text alternative, table
  layout with inline styles for Outlook, Gmail and Apple Mail, phone and dark-mode friendly, right-to-left for Arabic, the logo as an
  inline image (nothing is loaded from outside) and localized footers (instance, why you got it, notification settings).
- Audit: every recovery code, password reset and setup token action, the e-mail test message, and the changed e-mail settings field by
  field (`old -> new`).

- Users & Access: an *Unlock* button on locked-out accounts (administrators only). It ends the lockout and resets the failed sign-ins
  without changing the password or ending sessions, like `contextindex unlock`; audited as `user.unlocked` and notified as an
  administrative change.
- Watch mode: a folder that cannot be watched for changes (for example when the Linux inotify limit is reached; the message names
  `fs.inotify.max_user_watches` and `fs.inotify.max_user_instances`) or whose watcher stops with an error is shown on the project
  page and raises the project notification `indexing.watch_failed` (resolved once the folder is watched again). Before, only the
  log said so and changes silently stopped being indexed. A stopped watcher is set up again at the next scheduler cycle.
- Chat access requests: *Allow once* next to *Allow for this conversation* and *Cancel*. It allows the access for this single answer:
  the permissions are checked the same way (all readable projects or the chosen ones), the same question is answered with the project
  data, but the conversation keeps its scope and nothing is remembered, so the next question about the projects asks again. The
  decision is recorded like the other choices: stored with the request (state `allowed-once`, projects, time), written to the
  application log and shown in the history as *Access allowed once · Projects (n)* (also in the Markdown export). HTTP API:
  `POST …/messages/{messageId}/consent` with `{"allow": true, "once": true}` (docs/API.md, docs/CHAT.md). Texts in all nine languages
  (button, its tooltip, the outcome and the API reference).
- Global search: a *Logs* group finds indexing log entries of the projects the user can read (Ctrl+K, like the run logs): diagnostics
  of the most recent 5,000 entries by message, file, stage or component, and the errors of the most recent 500 runs. An entry shows its
  level, project, time and file and opens its run's log filtered to that file (`/indexing/runs/{id}?file=...`). For projects the user
  cannot manage, absolute server paths are redacted and are not searchable either, so the search does not reveal them. The search is
  `IndexingLogService.SearchAsync` on the server; group heading in all nine languages.
- Native service hosting of the web host (docs/DEPLOYMENT.md, "Running as a service"). As a **Windows service** (package
  `Microsoft.Extensions.Hosting.WindowsServices`, service name `ContextIndex`) it reports its state to the Service Control Manager,
  uses the folder of `ContextIndex.Web.exe` as content root and also logs warnings and errors to the Event Log (Application, source
  `ContextIndex`); under **systemd** (`Microsoft.Extensions.Hosting.Systemd`) it reports readiness and shutdown (`Type=notify`) and
  writes the journal's log format with priorities. Both detect their service manager: console runs, Docker, launchd and test hosts behave
  as before. A stop is graceful within the host's shutdown timeout (running indexing runs end as *Interrupted*). A restart requested by
  the first-run setup ends the process with exit code 75 under a service manager, which starts it again (recovery actions with failure
  actions on non-crash failures / `Restart=on-failure`). A service running on its account's default data directory logs a warning that
  names the directory and explains that it is not the interactive user's installation.
- `contextindex service install|uninstall|status`: Windows (elevated): `sc.exe create` with delayed automatic start, `LocalService`
  (`--account NetworkService|LocalSystem`), recovery actions (restart after 5 s, 30 s, then 60 s; `failureflag`), the data directory
  `%ProgramData%\ContextIndex` (created for SYSTEM, Administrators and the service account only) set in the service environment, and the
  Event Log source. Linux: a system user `contextindex` (added to `render` for GPU access), the data directory `/var/lib/contextindex`
  (mode 0700), the unit in `/etc/systemd/system` and `systemctl enable --now` as root; without root the unit is written to the current
  folder and the `sudo` commands are printed. `--web`, `--data`, `--name`, `--user`, `--no-start`; `status` exits 0 (running), 3 (not
  running) or 4 (not installed). The command says whether the service's data directory already holds an installation and when the
  user's own installation is not the one the service will use. Verified with real install, start, stop, restart-after-failure and
  uninstall cycles on systemd 259 (Ubuntu 26.04 under WSL).
- Release archives: `contrib/systemd/contextindex.service` (Linux) - `Type=notify`, dedicated user, explicit
  `ContextIndex__DataDirectory=/var/lib/contextindex`, `Restart=on-failure`, hardening (`NoNewPrivileges`, `ProtectSystem=strict` with
  `ReadWritePaths`, `ProtectHome=read-only`, `PrivateTmp`, no capabilities, kernel and namespace protections; `systemd-analyze security`
  3.8 *OK*) without the settings that would hide the GPU from the chat's Vulkan backend (`PrivateDevices`, `ProtectClock`,
  `DevicePolicy`) - and `contrib/launchd/local.contextindex.plist` (macOS launch agent). `build-artifact.sh` checks the archive layout
  (programs, documents, the platform's service sample) before packing.
- Search warm-up: once the web host has started, it prepares the first search in the background
  (`SearchWarmupService`, `ContextIndex:Search:WarmUp`, docs/CONFIGURATION.md): a keyword search over the enabled projects (project
  databases, full-text indexes, database queries and compiled code; through a search service that records no usage) and, with
  `Auto` (default), the local ONNX embedding models the enabled projects use (session and tokenizer) with their vectors (SQLite:
  the in-memory vector cache; PostgreSQL: the pgvector index pages). Startup and requests never wait for it: it starts after the
  host reported "started", stops after 3 minutes, and a search that needs something still being loaded shares that load. Any
  hardware: a model is only loaded ahead of time on machines with at least 4 GB of memory that keep 1 GB free beyond twice the
  model's files, and its vectors only when that much is still free beyond them too (one byte per dimension and vector plus
  bookkeeping), otherwise only the keyword part runs; `Keyword` never loads models or vectors and `Off` switches the warm-up off.
  Only configured models are loaded (models of embedding servers such as Ollama are never called, nothing is downloaded) and the
  vector cache is dropped again after the usual idle time. What the first search used to load (Release build): the ONNX session
  and tokenizer (1.2 s for multilingual-e5-small, 2.8 s for EmbeddingGemma) and, on SQLite, the project's vectors (0.8 s for
  11,000 chunks, 8.7 s for 130,000 768-dimensional ones); databases, full-text indexes and compiled code about 0.2 s. First hybrid
  search after startup, warm-up done: 2.2 s → 0.12 s (11,000 chunks) and 11.7 s → 0.8 s (a copy of an 18,129-file project with
  130,000 chunks); a search sent right at startup waits for the loads in progress instead of starting them again (1.1 s and
  11.0 s). Startup is unchanged. `FirstSearchMeasurementTests` (`CONTEXTINDEX_MEASURE_FIRST_SEARCH`) measures it.
- The CLI as a .NET tool (command `contextindex`, package `ContextIndex.Cli`), in addition to `cli/` of the release archives:
  RID-specific tool packages, i.e. a pointer package `ContextIndex.Cli.<version>.nupkg` plus one framework-dependent package per
  platform (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`, about 32 MB each) with only that platform's native libraries (ONNX
  Runtime, SQLite); a single platform-neutral package would carry the native libraries of every platform, iOS and Android included
  (about 230 MB). The tool runs with `dotnet contextindex.dll` (no apphost, so no unsigned macOS binary) on the .NET 11 SDK's runtimes.
  Install and update: `dotnet tool install|update -g ContextIndex.Cli --version <version> --source <folder>` (docs/DEPLOYMENT.md,
  "CLI as a .NET tool"). The Release pipeline packs them in the new job *Test · CLI .NET tool packages*, checks them
  (`scripts/release/check-cli-tool-packages.py`: package set, ids, versions, tool settings, runner, runtime configuration, native
  libraries of the package's own platform only, no apphost, nuget.org size limit), installs the tool from these packages alone and
  checks the reported version; they are release assets with SBOMs, `SHA256SUMS` and build provenance like the plugin SDK package, and
  are not pushed to nuget.org (a later owner decision, docs/RELEASING.md). CI packs, checks, installs and runs them on every pull request;
  the release self-test covers the package check with a well-formed set and five defects.
- *Integrations & MCP*: Codex CLI presets in Codex's `config.toml` format, local (stdio: `[mcp_servers.contextindex]` with the CLI
  next to the web host or `contextindex` on the PATH, `args = ["mcp"]` and `ContextIndex__DataDirectory` in `env`, the same logic as
  the other local presets) and remote (Streamable HTTP: `url` of this host's `/mcp` endpoint and `bearer_token_env_var =
  "CONTEXTINDEX_API_KEY"`, so the API key stays in the environment), each with the equivalent `codex mcp add` command. Windows paths are
  written as TOML literal strings, as `codex mcp add` writes them. Texts in all nine languages; docs/MCP.md has a Codex CLI section.
- Donation channels on *Support ContextIndex*: two QR cards side by side (stacked on phones), Buy Me a Coffee and a Stripe card
  payment link, and below them a row of equal buttons for the channels without a QR code: *Sponsor on GitHub* (GitHub Sponsors,
  a native link with the sponsor heart; GitHub's button and card iframes are not used, nothing is loaded from GitHub) and PayPal,
  shown only once a PayPal link is configured. Every QR code is now encoded locally from the configured link (ZXing.Net) and drawn
  as crisp inline SVG in the same frame, so a changed link always gets a matching code; the bundled Buy Me a Coffee image is gone.
  The links are configuration (`ContextIndex:Support:BuyMeACoffee`, `Stripe`, `GitHubSponsors`, `PayPal`) with the maintainer's
  links as defaults; an empty value hides a channel and `Support:Enabled=false` hides them all. The bundled PayPal QR code
  (`Support:PayPalQrCode`, on by default) is the third QR card, without a button or link. `.github/FUNDING.yml` lists GitHub
  Sponsors, Buy Me a Coffee and Stripe. All texts in the nine UI languages.
- pgvector setup guide: when a PostgreSQL connection test finds pgvector missing, or installed but not usable in new databases (not
  trusted, not in template1, no superuser), Administration → Database connections, Administration → Database and the first-run setup
  show a collapsible "How to fix" under the failed check. The installation method of the detected server comes first (Windows with the
  EDB installer: the official build steps of the pgvector README for Visual Studio's x64 Native Tools prompt; Debian/Ubuntu and
  RHEL/Fedora packages from the PostgreSQL repositories; Homebrew; the `pgvector/pgvector:pg<major>` Docker image; managed clouds),
  with the server's major version filled into the commands. A second step enables pgvector in template1 so new project databases
  inherit it (`CREATE EXTENSION IF NOT EXISTS vector;`, the psql command with host and port but never a password, and the check
  `SELECT extversion FROM pg_extension WHERE extname='vector';`), followed by "Test again". An "Ask an AI assistant" tab offers a
  ready-made prompt with the detected facts and the goal, with advice to use a capable general-purpose model (small local models are
  not reliable for server administration) and never to paste passwords. The connection tests read these facts read-only and return
  them as `setupFacts` (server version, operating system from `version()`, superuser, pgvector status and template1) in
  `POST /api/v1/admin/database-connectors/{type}/test` and, with `pgvectorIssue`, in `POST /api/v1/admin/database/test`. The setup
  page's copy buttons and method list work without an interactive connection. In all nine languages.
- Anonymous usage statistics (Administration → Settings → *Usage statistics*, page `/admin/usage-statistics`; on by default and shown,
  pre-selected and explained, in the first-run setup). Counters of closed hours are collected locally from the telemetry the product already
  stores (request analytics, search usage events, index runs, chat usage records, model runtime events, audited model installs; no second
  instrumentation): API requests by route group, MCP tool calls by built-in tool and transport, searches by mode with a latency histogram,
  index runs, chunks embedded per catalog embedding model, chat answers, tokens and tokens/s per catalog chat model, chat tool use, model
  loads per device class and model downloads, plus installation classes (version, OS, architecture, CPU cores, memory, GPU vendor/kind/memory
  class, deployment mode, database, UI languages) and bucketed totals (projects per database, files, chunks, entities, relations, models,
  approved plugins). Never names, paths, queries, prompts, file contents or user names. Once a day all unsent hourly buckets go to the
  receiver as one signed report (schema 1, `usage-report.schema.json`; HMAC with a per-installation secret issued at registration and kept
  encrypted with Data Protection; idempotent batch ids; retries with back-off and jitter); sent buckets are marked and pruned after 30 days.
  Stored buckets form a hash chain with a local MAC: edited rows are detected and not sent. *Preview the next report* shows the real JSON;
  *Send now* and *Delete local statistics*; switching off stops collecting and sending at once (audited). Release builds send to the built-in
  receiver (`UsageStatisticsDefaults.Endpoint`, used by beta and stable release builds only); `ContextIndex:UsageStatistics:Endpoint` overrides
  it and an empty value turns sending off; development builds never use the built-in receiver. Admin API: `GET /api/v1/admin/usage-statistics`,
  `GET …/preview`, `PUT …/enabled`, `POST …/send` (409 `usage-statistics-disabled` / `usage-statistics-no-endpoint`), `DELETE …/data`.
  New table `ci_usage_buckets` (migration `UsageBuckets`, SQLite and PostgreSQL).
- Developers page: the HTTP API's base URL (`<server>/api/v1`) and its interactive docs (`/api/docs`) are shown next to the MCP endpoint,
  each with a copy button, with a hint that requests need an API key (the `X-Api-Key` header or `Authorization: Bearer cix_…`) and a link
  to create one. The account menu has a new entry, *Developers: API & MCP*, so the page is one click away from everywhere.
- Databases: PostgreSQL is not used without CREATEDB, because each project can get its own database. Saving the PostgreSQL
  connection under Administration → Database connections first tests the values and refuses a provisioning user that signs in but
  cannot create databases (with the fix `ALTER ROLE … CREATEDB;`; a profile that project databases already use can still be edited);
  PostgreSQL as the default for new projects and as the management database is refused the same way. The API answers with a `409`
  problem `create-database-privilege-missing` (role, fix, reasons); new endpoints `GET /api/v1/admin/database`,
  `POST /api/v1/admin/database/test` and `PUT /api/v1/admin/database/selection` test and select the management database, and the
  test reports whether the role can create databases. Administration → Database now warns next to the provider choice that switching
  the management database later does not move users, settings, API keys, projects or history (project knowledge databases move per
  project with Change database) and shows a disabled "Migrate existing data from SQLite to PostgreSQL" (or back) option that is not
  available yet.
- Databases: a recurring check of the saved PostgreSQL connection (shortly after the start, then every
  `ContextIndex:Storage:ConnectorCheckIntervalMinutes`, default 60, at least 5, 0 = off; nothing runs without a profile) tests
  connectivity, authentication, CREATEDB, pgvector and the runtime role. When it fails (for example CREATEDB revoked or the password
  changed), administrators get one notification `storage.connector_check_failed` with the server, the reasons and their fixes, linked
  to Database connections; it resolves itself when a check passes. The page shows the time, trigger and result of the last check.
- First-run setup: a database step before the administrator account. SQLite stays the default and needs no input; PostgreSQL (host,
  port, user, password, database name, TLS mode) is accepted only when every connection check passes, including CREATEDB and
  pgvector, and is then saved like Administration → Database and as the saved PostgreSQL connection. The host restarts itself in the
  same process with the new database and the page continues with the administrator account. A database set by configuration is
  shown read-only.
- API reference (`/api/docs`) in your language: it follows the UI language (culture cookie). Scalar's own interface uses its
  built-in English, German, French, Spanish, Portuguese and Arabic (right-to-left); Italian, Turkish and Greek come from
  `ScalarUi.<code>.resx`, so no Scalar label stays English. The content is translated too: Scalar loads
  `/openapi/v1.json?lang=<code>`, whose introduction (authentication table, 401/403, errors), tag names (`x-displayName`), operation
  summaries and descriptions, parameter descriptions and allowed values, example names, response, schema and security scheme
  descriptions come from the new `ApiDocs.<code>.resx` files (714 texts in all nine languages). Paths, tag names, parameter and
  schema names, enum values and JSON examples are unchanged, and `/openapi/v1.json` without `lang` stays English whatever the
  browser language, so code generators get a stable document. Tests check that every text of the document has a translation
  in every language.
- Local AI models: the model events (loaded, loaded automatically, reloaded, load failed, unloaded by an administrator, by energy saving, by
  a schedule or to make room, refused questions, device and placement fallbacks) are now kept in the database instead of only the last 40
  in memory until a restart. They are written in batches in the background, so loads and answers never wait for them. Each model card
  shows the latest five with *All events of this model*, a new page (*Model events*) with every stored event, newest first, filtered by
  model, event and time range and paged. The new AI setting *Delete model events older than* (1 month, 3 months, 6 months, 1 year,
  2 years, Never) is **Never** by default, so the full history is kept; the daily maintenance applies it. New table
  `ci_chat_model_events` (SQLite and PostgreSQL migration `ChatModelEvents`).
- Local AI models settings: the *Per model* settings work for hundreds of models. Instead of one large block of fields per model, every
  model is one compact row with its name and a short summary of its own settings (for example *3 chats · RTX 5080 · 10 min*, or
  *Defaults*) and its memory, with a search box, the filter *Customized* / *Loaded* / *All* (with more than ten models it starts with the
  customized ones) and pages of ten. *Edit* opens the model's settings in a dialog (parallel chats, automatic loading, its own idle time,
  never unload, not unloaded by schedules, device, placement), with *Save* and *Cancel*. The model cards' links to a model's own setting
  (*Change for this model*, *Increase parallel chats*, *Change device*, *Change placement*) open the same editor with that field focused,
  also when they come from another page (for example the chat's queue hint). Works at phone width, right to left and in both themes.
- *Unload idle models to make room*: when a model could not be loaded because there was no room and the setting is off, its card (and,
  for administrators, the chat's "Not enough memory" notice) suggests turning it on, with a link to the setting.
- Daily search-quality rollups: `ci_search_quality_days` (migration `SearchQualityDays`, SQLite and PostgreSQL) keeps one row per
  closed UTC day and combination of channel, mode and outcome with the number of searches and their exact latency histogram (no query
  text, project or user). The search-quality report reads whole rolled-up days from it and the edges (partial first and last day,
  today, days not rolled up yet, the oldest day with events) from the usage events, with the same figures as from the events alone
  (compared on SQLite and PostgreSQL by `SearchQualityRollupTests`). The monitoring rollup job adds each day after its UTC midnight,
  re-checks the newest two days against their events, backfills existing history once after the upgrade (a year of 730,000 searches
  in one pass of about 2 s) and removes the rows of days the usage retention emptied (also in the retention run). The report has a new
  `rollupDays` field. A partial index of the usage events with query text (`IX_ci_usage_events_query_text`) serves the most frequent
  zero-result queries.
- Database connections at a glance: *Administration → Database connections* has a *Connections* section. For PostgreSQL it shows,
  per server, every pool of the web host (management database, shared knowledge tables, project databases, schema owner) with its
  effective settings (Max/Min Pool Size, connection and command timeout, idle lifetime, application name — never passwords or
  connection strings), the connections in use and idle (Npgsql pool statistics), the server's `max_connections` and reserved
  connections, and the sessions of ContextIndex's databases by application and state (`pg_stat_activity`). Given the number of
  ContextIndex processes (web hosts, CLI commands, stdio MCP servers), it warns when the worst case can exceed the available
  connections and lists what to change (pool sizes, `PostgresMaxOpenDatabases`, `max_connections`, PgBouncer, fewer processes).
  SQLite installations see the management database file, journal mode and timeouts instead. Works at phone width, in Arabic (RTL)
  and in both themes; also `GET /api/v1/admin/storage/connections` (docs/DATABASE.md, "PostgreSQL connection budget").
- Interactive API docs with examples everywhere: in `/api/docs` every parameter has a description, its default, its allowed values
  with what each one does (for example `mode`: hybrid, keyword, semantic) and realistic, named examples; every JSON request body has
  named example bodies that the example selector fills in; problem responses show example bodies. The introduction explains how to
  create an API key, which endpoints are public and what 401 and 403 mean. The authentication panel opens on *Bearer* for
  `cix_…` API keys; signed-in users need to enter nothing (the browser sends the session cookie), and state-changing operations
  list the prefilled `X-Requested-With: ContextIndex` header.
- Each model's own device on its card: *Administration → Local AI models* shows a compact *Device* selector on every model card of the
  *Loaded models* panel and on every installed model (also before it is loaded) — *Automatic (follows the global setting: …)* with what
  Automatic means now, *CPU only*, and every detected GPU with its kind and free memory (GPUs that cannot run models are listed disabled
  with the reason; a pinned GPU that is not detected stays selectable as "(not detected)"). A change is saved at once through the new
  `PUT /api/v1/admin/chat/models/{ref}/device` (only that model's device changes; validated like the settings form, audited as
  `chat.model-device-pinned`, applied to the stored settings under the store's write lock so that a concurrent settings save is never
  lost). A loaded, idle model then offers *Reload now to apply*; an answering model says *Applies after the current answers finish* and
  is never interrupted (without Reload it reloads with the new device when it is next idle and used, as before). The live status says
  which models still run with their previous device (`devicePending`, `loadedDevicePin`). The settings form's per-model *Device* and the
  cards show the same value and follow each other live, also across administrators.
- A model that runs elsewhere than its pin is never silent: its card shows a warning such as "Pinned to Radeon 890M, running on RTX
  5080" with the reason (for example an integrated GPU refused because the free system memory is too small) and a link to the selector.
  That refusal has its own reason, `no-system-memory` ("Integrated GPU: too little free system memory", in all nine languages), and
  its detail names the free system memory as the limit next to the GPU-visible memory (before: "0.0 GB usable of 14.8 GB free").
- Long monitoring ranges: one time range picker for the system monitor, API, MCP and AI chat analytics and search quality — presets 1 h,
  24 h, 7 days, 30 days, 90 days and 1 year (disabled beyond the retention of the page's data) and a custom from/until range (date and
  time in the display time zone, up to the retention), kept in the URL query (`?range=7d`, `?range=custom&from=…Z&to=…Z`) so a view is
  shareable and survives a reload; phone and right-to-left layouts. The APIs accept `range=1y` and custom ranges up to 3,660 days.
- Daily rollups of the resource history and the request analytics (`ResolutionMinutes = 1440`, UTC days) next to the minute and hourly
  buckets, written by every flush; hourly and daily resource rollups carry the 95th percentile of their minute averages (migration
  `MonitoringRollups`: nullable `P95` column on `ci_metric_samples`, both providers). The background `MetricRollupService` sets the
  percentiles of closed buckets and, once after the upgrade, rebuilds the daily rows of earlier days from their hourly rows. The last hour
  of samples is kept in memory for the raw resolution of 1-hour ranges.
- Resolution by range: resources raw ≤ 1 h, minutes ≤ 2 days, hours ≤ 60 days, days beyond; requests minutes ≤ 6 h, hours ≤ 60 days, days
  beyond, plus a coarser tier when a tier holds more than 60,000 matching rows; a tier is skipped when its retention does not reach back
  to the start. A year of resource history reads 366 rows per metric. Charts name the resolution ("Hourly averages"), show minimum,
  maximum and 95th percentile in hover tooltips and thin series above 1,200 points per pixel column (peaks kept).
- Retention per tier and record type: resource history minute/hour/day (defaults 7 / 365 / 1825 days), API and MCP analytics
  minute/hour/day (7 / 90 / 1825; settings saved by earlier versions keep their previous request periods); minute buckets up to 365 days
  (was 90), every other retention up to 3,650 days. *Monitoring* settings show rows per day, retention and the estimated storage of every
  kind of history (resource and request tiers, usage events, indexing runs, notifications, audit, AI chat), updated while a retention
  is edited; `GET /api/v1/admin/monitoring/storage`.
- Diagnostics package as **HTML** (one self-contained page: inline CSS and SVG charts, no scripts or external requests) and **PDF**
  (PDFsharp-MigraDoc 6.2) next to the ZIP (`?format=zip|html|pdf`, split button on *Monitoring*), all three rendered from the same
  sanitized data: system, versions, configuration, database and storage, indexing status and recent failures, alerts, a 7-day resource
  summary, AI runtime and GPU, plugins and recent errors. Labels in the UI language; the PDF shapes Arabic, wraps it line by line and
  lays it out right to left.
- AI chat: answers run in the background (`ChatAnswerManager`, one per process) instead of on the page's circuit. While an answer is
  written the user can start a new chat, open another conversation and ask there too (within the model's chat slots and queue), or leave
  the page; the answer continues and is stored. Opening the conversation again attaches to it: the text so far at once, then the live
  tokens; *Stop* works from any page of the owner. At most 3 answers per user at a time (*Answers per user at a time*, 1-20, in the model
  runtime settings). The text of a running answer is checkpointed every 2 seconds; after a restart, answers that were being written are
  stored as *Interrupted* with that text and a clear message (status `interrupted`), so nothing stays "generating". Only the owner can
  find, attach to, stop or hear about a run (docs/CHAT.md#answers-in-the-background).
- AI chat: the conversation list shows each conversation's answer state with a tooltip and screen reader text - *Answering…* (animated
  dots, static with reduced motion), *Waiting for a free slot (position N)*, *New answer* (an accent dot for an answer that finished
  while the user was elsewhere), *Answer failed*, *Answer interrupted* and *Stopped* - updated live by events pushed to the user's open
  pages (no polling). Opening the conversation clears the mark; the seen state is stored per user and conversation on the server, so it
  is the same in every tab and on every device. A polite live region says "Answer ready in <title>"; *AI chat* in the navigation shows
  the number of conversations with an unseen answer. HTTP API: `POST /api/v1/chat/conversations/{id}/viewed`, and `generating`,
  `lastAnswerStatus`, `lastAnswerAt` and `unseen` in the conversation list. Migration `ChatBackgroundAnswers` (SQLite and PostgreSQL).

- Project structure from build manifests (deterministic, no build tool or network): .NET solutions (`.sln`, `.slnx`, with solution
  folders) and projects (`.csproj`/`.fsproj`/`.vbproj`: SDK, output type, target frameworks, assembly name, test projects,
  `ProjectReference`, `PackageReference` with central versions from `Directory.Packages.props`, inherited `Directory.Build.props`), npm/pnpm/yarn
  workspaces, Dart/Flutter (pub workspaces, Melos, path dependencies), Go (`go.mod`, `go.work`), Cargo workspaces, Maven modules, Gradle
  includes and project dependencies (best effort) and Python (`pyproject.toml`: PEP 621, Poetry, uv workspaces). Sub-projects are `module`
  entities with `contains`, `depends_on` and `references` (to `package:` keys) relations and show up in the architecture map. Only the next
  run analyzes manifest files; every other file keeps its fingerprint (settings defaults revision 2 adds the manifest extensions). See
  docs/ANALYZERS.md#build-manifests-and-project-structure.
- MCP tool `get_project_structure`: sub-projects with type, framework, path and file counts, project-to-project dependencies, entry points,
  test projects, solutions/workspaces with members, a compact folder tree and the configured source folders (readable projects only,
  bounded). `get_project_information(projectId)` adds a short `subProjects` summary; the tool descriptions and server instructions point
  structure questions to the new tool (docs/MCP.md).
- AI chat: the read-only project tool `get_project_structure`; "has X sub projects?", "which projects are in the solution?", "what depends
  on Y?" and similar questions are recognized in the nine UI languages and answered from the structure.
- Project page: a *Structure* section with the sub-projects, type badges and dependencies.
- Secrets: `nuget.config` (package source passwords), `.yarnrc`, `pip.conf`, Cargo `credentials.toml`, Maven `settings-security.xml` and `.m2/` are
  never indexed; the manifest analyzer stores only names, versions, paths and member lists.
- Chat: a new model picker in the composer (`ChatModelPicker`) replaces the native list. One row per model (the default model carries a
  *Default* badge instead of a second "Default (…)" entry; choosing it follows the default, as before) with a state dot (loaded, loading,
  not loaded, failed, external endpoint: shape and color), the live chat slots ("2 of 3 chats free — answers start immediately", "1 of 3",
  "All 2 chats busy — you would wait (3 in queue, position 4)", "1 chat at a time", the server's limit reached, "Loads first (about 2 s)",
  automatic loading off), icons for thinking and the project tools, and device and memory as a muted line. Every icon has a tooltip and
  the words for screen readers; the active row spells everything out (its accessible description). ARIA listbox pattern (arrows,
  Home/End, Page Up/Down, type-ahead, Enter, Escape, `aria-activedescendant`, focus back to the button), a full-width sheet on phones,
  right to left in Arabic, the pulse of a loading model off with reduced motion. When the selected model is full, *Free now: …* switches
  to a model that answers at once. Live from the page's 5-second refresh (no polling per row).
- Chat composer: the model's capabilities are icons with tooltips and accessible names (`ModelCapabilityIcons`): a filled lightbulb while
  the model thinks (Think on, or a model that always thinks), an outline lightbulb while Think is off, none for models that cannot think;
  a wrench for the project tools. The button and the chip under the input show the name and icons only (the admin model lists keep their
  text badges).
- `GET /api/v1/chat/models/states` (and `load` of the chat status) also carry `device`, `onCpu`, `memoryBytes`, `autoLoad`, `lastLoadMs`,
  `error` (server paths removed for users who are not administrators) and the server-wide `serverRunning` / `serverMaxConcurrent` (counts
  only); a model the runtime has not seen yet reports the parallel chats it will have.
- Per-model device pinning for local chat models: *Automatic* (the global GPU choice), *CPU only* or a detected GPU, under *Model runtime →
  per model → Device*. GPUs are identified by a stable id - the Vulkan device UUID (`VkPhysicalDeviceIDProperties`, also the driver UUID),
  else the PCI address (`VK_EXT_pci_bus_info`), else vendor, device id and name - never by the loader index that changes after driver
  updates. A pinned GPU that is missing, not usable, failed before or not initialized by llama.cpp's Vulkan backend falls back to the
  automatic placement with a warning on the model card, an event, a log warning and the audit entry `chat.model-device-pin-fallback`.
  The video memory of a GPU is shared by the models loaded on it: each plan sees the device's free memory minus what the loaded models
  reserve there, and a pinned model makes room on its GPU by unloading idle models there when that lets it fit. Validated
  (`cpu` or `gpu:<stable id>`) and audited (`chat.model-device-pinned`). See docs/CHAT.md#per-model-device-pinning.
- Model instances in the shared model runtime: every model has a list of instances with their own target, slots, memory, speed and
  events (the core creates exactly one); questions go to an instance with a free slot; eject, reload, energy saving and automatic loading
  act on all instances; AI model notifications carry the instance id (`NotificationEvent.Data`); the live panel lists the instances and
  `GET /api/v1/admin/chat/runtime` returns them with the device pin, the placement strategy and its fallback.
- Plugin API 1.1 (`PluginSdk.ApiMinorVersion`, manifest `pluginApiMinorVersion`) with the **`model-placement`** capability:
  `IModelPlacementStrategy` (a versioned placement contract, `ModelPlacementApi.Version` 1) plans one device, a layer split across GPUs
  (main GPU, ratios) or replicas from the model's size, layers, cache per slot and slots, the detected devices with their free memory, the
  pin, typed per-model settings fields and the other models' instances; optional `IInstanceRouter` and `IPlacementStatusProvider` (rows on
  the model card). Plans are validated (`PlacementPlanValidator`); calls are time-bound and exception-guarded; a missing, disabled,
  unlicensed, slow or failing plugin, an invalid plan or a plan that cannot be loaded falls back to the automatic placement with the reason
  on the card and the audit entry `chat.model-placement-fallback`. The llama.cpp backend loads a split with split mode *layer*, the main
  GPU, tensor split ratios and only the split's devices visible (Vulkan supports the layer split only). No placement plugin ships with
  ContextIndex; a test-only plugin proves the extension points end to end. See docs/PLUGINS.md.

- *Supported languages* on the Plugins page: every recognized language with the analysis level that applies on this machine
  (*Compiler (Roslyn/ScriptDom)*, *Language parser*, *Syntax (Tree-sitter)*, *Structural*, *Configuration*, *Text*), the analyzers and
  Tree-sitter grammars, what is extracted (declarations, imports, calls, calls between files), the Tree-sitter runtime status and, for a
  language that fell back to the structural analyzer, why (a grammar that did not load, or `CONTEXTINDEX_TREE_SITTER=0`); extensions and
  file names, and a link to the file types in the settings. In all nine UI languages.
- AI chat answers questions about ContextIndex's own releases ("what's new in this version?", "what changed in 0.9.0?", "was the GPU
  support released?") from the embedded release notes, recognized in the nine UI languages: a read-only `get_release_notes` source (`[D#]`,
  attributed as *Release notes*) with the installed version's Highlights first, then the entries that mention the question's topic and the
  version's changes; in every chat mode and without any project permission; also offered to models that call tools. See
  docs/CHAT.md#release-notes.
- AI model notifications are wired: the model runtime notifies loaded, unloaded (eject, forced eject, to make room), load failed (file
  paths removed), no room / out of memory and energy-saving unloads (idle timeout or schedule), and chat model downloads notify finished
  and failed (`ai.model.*`, docs/NOTIFICATIONS.md#for-developers). Sent in the background: a failing notification never blocks or fails
  a load, an unload or an answer.
- Chat: a question that waits for a free chat slot shows "Waiting for a free chat slot on <model> (position N)", updated live as the queue
  moves; a model with one parallel chat adds "This model answers one chat at a time"; administrators get *Increase parallel chats*, which
  opens *Local AI models* with the exact field focused (the model's own value or the default), other users "Ask your administrator to
  allow more parallel chats". The `queued` stream event carries `parallelChats`, `ownParallelChats` and `serverLimit`.
- Chat: a model that energy saving unloaded says why it loads first ("Loading the model … it was unloaded to save energy after 30 min
  idle"); the `loading` stream event carries `loadReason`.
- *Loaded models* panel: a model with one parallel chat explains that further requests wait in the queue, links to the field that sets its
  parallel chats and shows the memory of one more; energy saving shows what it does while off (with a link to the switch) and the current
  rule while on ("On: idle models unload after 30 min; Nightly (20:00–06:00)" with *Edit*); each model card names its effective rule
  (inherits, own timeout, never unload) with a link to its own field. The links scroll to and focus the field.

- Model runtime per model: parallel chats per model (default 1, each with its own key/value cache) within a server-wide limit (default 4)
  and a queue per model; several local models loaded at once (default 2) within a memory budget (default 75 %); automatic loading for the
  question that needs a model (globally and per model); when there is no room, the least recently used idle model is unloaded (switchable;
  never a model that answers or has waiting questions, never a "never unload" model). Clear messages in the chat when a model is not
  loaded and automatic loading is off ("please contact your administrator"), when there is no room or when its load failed (with the
  reason), each with a card of the models that can answer now (*Use …*). See docs/CHAT.md#model-runtime-parallel-chats-loaded-models-automatic-loading-energy-saving.
- *Local AI models → Status*: a live *Loaded models* panel (refreshed every 2 s while visible and at every change): generations and queue
  of all models, loaded models, memory reserved within the budget, energy saving with the open or next schedule and the server time zone,
  the machine's CPU and GPU load (labelled as totals), and per model a colored state chip, parallel chats as slots, device and layers,
  RAM and VRAM, memory per parallel chat, tokens per second now and last, loaded and idle time, when energy saving unloads it, the last 40
  events and *Eject* / *Stop and eject*, *Reload* / *Load*, *Set as default*. Catalog cards, installed models and the chat's model picker
  show the live state ("Generating · busy: 3 chat(s)", "Loaded · idle", "Not loaded").
- Energy saving: idle models are unloaded after 30 minutes (per model: an own idle time or *Never unload*) and inside schedules (weekdays,
  from/until in the server time zone, crossing midnight, a minimum idle time; models can be excluded); never while a model answers.
  Every load, unload and failure is in the application log, the audit log (`chat.model-auto-loaded`, `chat.model-loaded`,
  `chat.model-reloaded`, `chat.model-load-failed`, `chat.model-eject-requested`, `chat.model-unloaded` with the reason) and the model's events.
- HTTP: `GET /api/v1/admin/chat/runtime` (the panel's data), `POST /api/v1/admin/chat/runtime/eject` (`force` stops running answers) and
  `/runtime/reload`, `GET /api/v1/chat/models/states`; answer streams have a `loading` event and the error codes `model-not-loaded`,
  `model-no-room`, `model-load-failed` and `model-ejected` with `alternatives`.
- **Notifications** (docs/NOTIFICATIONS.md): a new module (`ContextIndex.Modules.Notifications`) delivers events by **e-mail** (SMTP via
  MailKit 5.0.0, MIT: STARTTLS, implicit TLS or plain; HTML and plain text), **Telegram** (Bot API over HTTPS, MarkdownV2 escaped; chats
  connected with a one-time code or entered by an administrator), **webhooks** (generic JSON, Microsoft Teams Workflows Adaptive Card -
  the retired Office 365 connectors are not used -, Slack-compatible, Discord; optional secret header and `X-ContextIndex-Signature`
  HMAC-SHA256) and **in-app** (personal entries in the notification bell). 31 event types in six groups (system, resources, usage, AI
  models, updates, security) with severity, localized title/body (nine languages) and a link: the monitoring alerts (same thresholds,
  plus the new *Rate-limited requests* threshold), service start/stop/crash recovery, failed project database changes, the opt-in update
  check, sign-in lockouts, new API keys and administrative changes (from the audit log), embedding model downloads, and the AI model
  events of `IAiModelNotifications` for the model runtime. **Administration → Notifications**: channels with *Send test*, system
  webhooks, the event type matrix (administrators only, mandatory, default channels, per-channel user access and minimum severity) and
  the delivery log (*Send again*). **My notifications**: the subscription matrix of the types a user may receive, targets, quiet hours and
  message language. Durable outbox `ci_notification_deliveries` with leases, exponential backoff, deduplication and rate limiting;
  permissions enforced on the server; SSRF guard for webhooks (https only, no internal addresses unless allowed, re-checked at send time
  and on connect, no redirects, timeout, 64 KiB answer limit); secrets encrypted with Data Protection and write-only. API under
  `/api/v1/admin/notifications` and `/api/v1/account/notifications` (docs/API.md). Management database migration `Notifications` (four
  tables; `UserId` and `Link` columns of `ci_notifications`).

- GPU status: on Windows and Linux x64 a small info button explains which systems have GPU acceleration; on macOS, ARM64 and the
  container image a note says that models run on the CPU.
- **GPU acceleration for local AI models** through llama.cpp's Vulkan backend (`LLamaSharp.Backend.Vulkan.Windows` / `.Linux` 0.30.0, MIT;
  win-x64 and linux-x64, +52 / +55 MB): NVIDIA, AMD and Intel GPUs with nothing but the driver. *GPU acceleration* (Auto, default / Off),
  *GPU* (automatic: discrete before integrated by Vulkan device type, then the most free memory; or a detected GPU) and *GPU layers*
  (0 = all that fit into the free video memory with a 10 % / 512 MB reserve, the cache for the context length counted; integrated GPUs are
  capped by the free system memory; less than half of the layers stays on the CPU). A one-time self-test per device, driver and version
  compares the GPU with the CPU; Auto never makes things worse than the CPU path - no driver, no usable device, a Vulkan build that cannot
  load, a failing load or self-test, a slower GPU, a GPU lost during an answer or a driver that ended the process all fall back to the CPU
  with a localized reason, remembered failures offer **Retry GPU** (audited, `POST /api/v1/admin/chat/gpu/retry`). *Local AI models* shows
  backend, device, layers on the GPU, measured video memory, threads, self-test and detected GPUs; catalog cards show where a model would
  run; every answer's metrics end with *GPU · RTX 5080* or *CPU* (management database migration `ChatAnswerAccelerator`: nullable
  `Accelerator` column of `ci_chat_messages`). Generation uses 4 CPU threads with the whole model on the GPU. Measured on an RTX 5080 Laptop
  GPU: Qwen3 4B Q4_K_M 116 instead of 21 tokens/s, prompts about 1,450 instead of 155 tokens/s (docs/CHAT.md, "GPU acceleration"). The
  container image stays CPU-only (`-p:ContextIndexLlamaVulkan=false`).

- **Release notes** (`/release-notes`, *Release notes* in the user menu and the navigation, and the version in the sidebar): the
  `CHANGELOG.md` compiled into the build (an embedded resource, no network), the versions up to the installed one newest first (a
  development build shows `[Unreleased]` as *In development*), each with its date and a *Stable* / *Beta* / *Release candidate* /
  *Development* badge, the user-facing `### Highlights` first and the technical sections behind *All changes* (icons and badges per
  section), a search with marked matches and a filter by section; Markdown is rendered like the update check's notes (no raw HTML, no
  images, http(s) links only with `rel="noopener noreferrer"`). The page chrome is localized, the notes stay English (a note says so in
  the other languages; code stays left-to-right in Arabic). Administrators see *Newer release available* with a link to *Updates* when
  the update check is enabled and found one (from its cached result). **What's new:** after an upgrade a dot on the user menu, *New* at
  *Release notes* and a one-time, dismissible notice "ContextIndex was updated to vX - see what's new"; opening the page marks the
  notes as seen (per user, a `release-notes.seen:<user id>` row in `ci_settings`, no migration). The convention for `### Highlights`
  is in [docs/RELEASING.md](docs/RELEASING.md#release-notes-and-highlights).
- AI chat **access requests** instead of "I don't have access to your projects": a question about the user's own projects in a *General* or
  *Web* conversation ("give me list of my projects", "welche Projekte habe ich?", "ما هي مشاريعي؟"; recognized in the nine UI languages) is
  not given to the model - the assistant shows *Allow access to your projects?* with what would be read (project names, counts and
  statistics, search over the indexed files, short read-only excerpts; nothing is changed, secret files are never read) and the readable
  projects (all, or chosen ones). *Allow for this conversation* re-checks the permissions, switches the conversation to *My projects* and
  answers the same question again with the project tools; *Cancel* (or Esc) answers from general knowledge and says the projects are not
  visible. Users without projects get *You don't have access to any project yet* with the way to *Projects*. An answer that still says it
  cannot see the projects offers access afterwards. The request stays in the history with its outcome ("Access allowed · My projects (3)").
  HTTP API: the `consent-required` stream event, `POST /api/v1/chat/conversations/{id}/messages/{messageId}/consent` and `consentMessageId`
  on `POST .../messages`; management database migration `ChatConsentRequests` (nullable `ConsentJson` column of `ci_chat_messages`).
- AI chat **Think** toggle under the input (like ChatGPT's *Think* / Claude's extended thinking): `aria-pressed`, remembered per user for
  new conversations (the administrator default stays off), disabled with an explanation and the way to a thinking model for models that
  cannot think, an "answers take longer" note while on. The current model is shown under the input with its capability; every model in the
  picker and on *Local AI models* (catalog, installed models, Hugging Face results) carries a *Can think (switchable)* / *Thinks* / *No
  reasoning* badge (and *Uses project tools*), with a *Can think* filter.
- Catalog: **Qwen3 8B Q4_K_M** (stronger thinking model, 16 GB RAM or more) and **Qwen3 1.7B Q8_0** (fast thinking model), pinned to the
  official Qwen repositories with their SHA-256.
- The AI assistant's own mark (the brand mark with a sparkle instead of the dot, `docs/brand/contextindex-assistant-*.svg`) as the answer
  avatar, the empty conversation's icon and (simplified) the *AI chat* navigation icon; the sparkle pulses while an answer is prepared.
- **Find a model on Hugging Face** as one large master-detail dialog: results with a one-click *Download <quantization> · <size>* on each
  card, the selected repository with its files, model card and the license step beside them (full screen with *Back* on phones); download
  progress and *Installed* on the cards.
- Language support: a structural code analyzer for TypeScript, JavaScript, Vue, Svelte, Python, Java, Kotlin, Scala, Groovy/Gradle, Go,
  Rust, PHP, Ruby, Swift, C, C++, C# scripts, shell, PowerShell, Lua, Perl, GraphQL, Terraform, Dockerfiles,
  Makefiles and CMake (declarations with line ranges, `imports` and `inherits`/`implements` graph edges, declaration-aligned chunks;
  detection by extension, well-known file name and shebang) and a configuration analyzer with key-path-aware chunks for YAML, JSON,
  TOML, INI/properties and `.env` templates. The document kind is the language (`typescript`, `python`, ...); the search page offers
  the languages as kind filters and the *Code* tab includes them. Secret files (`.env`, private keys, credential and Terraform state
  files) are never indexed. Stored settings get the new code extensions and exclusion patterns once (docs/UPGRADING.md). Supported
  languages and their depth: [Analyzer reference](docs-site/docs/developer-guide/analyzers.md).
- **Global search in the top bar** (Ctrl/⌘ K, or `/` on pages without their own search field): results while typing (debounced, each
  keystroke cancels the previous query and interrupts its SQLite reads) in groups — pages and individual settings (in the UI language and
  English; a setting opens its page with the field focused), actions (*New project*, *New chat*, *Open settings*, *Index project X*),
  projects, code and docs (keyword search over every readable project: path, line, project and the matching line, highlighted), entities
  and symbols, your own chat conversations (title and questions), API keys (names only; administrators: all keys), and for administrators
  models, plugins, users, OAuth clients and recent audit entries. Every group is authorized like its page; administrator groups are never
  searched for other users. ARIA combobox with a grouped listbox, ↑/↓, Enter, Tab between groups, Esc, *Show all in …*, *See all results*
  (search page), recent searches and opened items per user in the browser, a full-screen sheet on phones, right-to-left layout with paths
  and code left-to-right. Typeahead searches are recorded as `quick_search`, not as searches, in the usage statistics.

- Donation: *Buy Me a Coffee* on the *Support ContextIndex* page with a QR code for phones (shown only while the configured link is the
  one the bundled code leads to), and a PayPal QR code to scan with the PayPal app (`Support:PayPalQrCode`, no browser link); `.github/FUNDING.yml` for the GitHub *Sponsor* button; a *Support*
  section in the README.

- AI chat assistant: **read-only project tools** (projects in scope, project statistics with files by type and on disk, entities by kind and
  name, files by name or glob, file excerpts) looked up before the answer for questions about project data and offered to function-calling
  models (Qwen3, Qwen2.5); every call authorized per project, disk access limited to the registered local folders with the path policy,
  secret files refused, excerpts redacted; lookups are listed above the answer and attributed as *Project data* (`[D#]`).
- **Visible reasoning** for models that reason (Qwen3): *Show reasoning* per conversation (administrator default), the thinking streams into a
  collapsible panel with its duration, never into the answer, never a source; off keeps thinking off for speed. New phases *Looking up
  project data*, *Reading N sources*, *Thinking*.
- **Language rule:** the answer follows the question's clearly identifiable language; short or ambiguous messages use the UI language; a
  requested language is kept for the conversation.
- **Balanced multi-project retrieval:** small projects get their best matching passage even when a large project dominates the ranking.
- **Chat analytics** for administrators (`/monitoring/chat`, CSV) and **My usage** for every user (own chat and MCP usage); MCP analytics
  show estimated tokens per user, key and client. Usage records hold no text and follow the usage retention.
- Hugging Face search with filters (parameters, quantization, file size, fits in memory, permissive license, language, task, sort) and result
  cards with estimates for this machine and the model card.
- Web search setup: *Test SearXNG* in the chat settings, a local SearXNG guide (docs/CHAT.md), actionable messages when an instance blocks
  the JSON format; administrators see a disabled *Web* toggle with *Set up web search* while it is not set up.
- Conversation options show the effective values with *Default*/*Custom*, the administrator's defaults and limits, and reset per value.
- New brand logo ("Wrapped Index" mark, wordmark *Context*/*Index* in Space Grotesk SemiBold, tagline *Project knowledge, ready
  for your AI agents.*): theme-aware mark and wordmark in the sidebar (mark only when collapsed) and on the sign-in, setup and error
  pages; new favicon (`favicon.svg`, `favicon.ico`, PNG fallbacks, touch icon) and a web app manifest; README header, social preview
  image and NuGet package icons; brand assets and usage guide in [docs/brand](docs/brand/README.md). The container image description
  is the tagline.

- AI chat redesign: one framed chat panel with a searchable, date-grouped conversation list; obvious one-click modes (*General*, *My
  projects* with its scope, *Web*), always shown as "Answering from: …" in the header and under the input, with mode cards on the empty
  conversation; message rows with avatars, model names and times; a streaming cursor; code blocks with a header and copy button; compact
  source cards behind *Sources (n)*; *Helpful* / *Not helpful* feedback on answers (`PUT /api/v1/chat/conversations/{id}/messages/{messageId}/feedback`);
  *Export chat as Markdown*.

- Product versioning: one SemVer version for every assembly, the web UI, the HTTP API, both MCP transports, the CLI and the container
  image, derived from approved `v*` tags; development builds are `<prefix>-dev+<commit>`. `contextindex --version` and
  `contextindex version`.
- Database upgrade safety: controlled migration ownership (web host and `contextindex migrate`), cross-process schema locks, verified
  SQLite backups (database, key ring, `database.json`) before upgrades, downgrade protection for the management database and the
  knowledge databases, `contextindex migrate status`, `contextindex backup` and `contextindex backup verify`.
- GitHub release infrastructure: release workflow for `v*` tags (platform archives, container images for linux/amd64 and linux/arm64,
  SHA-256 checksums, SBOMs, build provenance attestations, keyless image signatures) behind a protected `release` environment;
  CodeQL, Dependabot and a dependency vulnerability check.
- Production Compose files for published images (`compose.release.yaml`, `compose.release.postgres.yaml`).
- Optional update check against GitHub Releases (disabled until an administrator enables it) and the *Administration → Updates* page
  with release notes, verified downloads of release archives and upgrade instructions.
- Plugin SDK package `ContextIndex.Plugins.Sdk` and a versioned plugin manifest (`contextindex-plugin.json`).
- Plug-and-play plugin packages (`.cipkg`): upload under *Administration → Plugins* (drag & drop, progress), `POST
  /api/v1/admin/plugins/packages` or `contextindex plugins install|list|uninstall`; strict archive validation (zip-slip, links, device
  names, file types, sizes, zip bombs), staging and atomic installation; approve to activate without a restart, hot updates that swap the
  running version atomically after approval (rolled back if the new version fails), runtime removal, and an honest *unload pending*
  notice when a plugin's load context cannot be freed. See [docs/PLUGINS.md](docs/PLUGINS.md).
- Publisher signatures for plugin packages (ECDSA P-256/P-384, built-in .NET cryptography) with a trust store (administrator-added keys
  with fingerprint confirmation, configured keys, an empty official key slot), verification state and fingerprint on every plugin, and a
  package policy for unsigned/untrusted packages (off by default).
- Plugin licensing SDK `ContextIndex.Plugins.Licensing`: signed license files bound to the plugin and to a new stable installation id,
  validity/grace/features, optional online refresh, clock-rollback detection (authenticated high-water mark in two places plus database
  evidence), and the plugin host services behind it (`IPluginRegistration.Host`: installation id, encrypted per-plugin store, license file,
  status reporting). License upload/removal and status on the plugin card. Publisher tooling (keys, packages,
  signatures, licenses) and the licensed sample plugin. See [docs/LICENSING.md](docs/LICENSING.md) - including its limitations.
- Optional AI chat (*AI chat*, off until an administrator enables it): conversations per user with a scope (one, several or all readable
  projects), streamed answers grounded in hybrid retrieval with bounded relationship expansion, validated citations with an evidence panel,
  stop, model and budget selection, retention; prompt-injection containment and secret redaction. HTTP API with server-sent events.
- *Administration → Local AI models*: curated GGUF catalog (Qwen3 4B, Gemma 3 4B, Phi-4-mini, IBM Granite 4.0 Micro and 3.3 2B, Qwen2.5 0.5B)
  pinned to revisions and SHA-256, Hugging Face search and links, license acceptance, verified resumable downloads, offline installation,
  shared llama.cpp runtime (LLamaSharp) with queue, timeouts and memory checks, optional local Ollama/OpenAI-compatible endpoints.
- Embedding model per project: projects choose the default, a profile or an installed catalog model (its preset profile is created on
  demand) when they are created and on their project page, with recommendations and time estimates. *Administration → Embedding
  models → Projects* lists every project's model and embedding progress (search, model filter) and changes one, several or all
  projects (all: second confirmation by typing `CHANGE ALL`, optionally keeping own profiles), audited, with re-embedding runs.
  HTTP API: `/api/v1/admin/project-embeddings` (overview, preview, change) and `?embeddingModel=` on project create/update.
- UI languages: English, Deutsch, العربية, Türkçe, Français, Español, Italiano, Português (European) and Ελληνικά, chosen with an
  accessible language picker (self-hosted flags, native names, keyboard support; culture cookie). Arabic is laid out right-to-left
  (logical CSS properties, mirrored directional icons, code/paths/numbers kept left-to-right); self-hosted Greek and Arabic fonts.
  Translations other than English and German are machine-assisted; native-speaker reviews are welcome ([docs/LOCALIZATION.md](docs/LOCALIZATION.md)).
- "Made with ♥ in Switzerland" with the Swiss flag in the sidebar footer and on the sign-in and setup pages.
- The German UI uses the informal address ("du") and Swiss Standard German spelling (no "ß").
- Redesigned System monitor (inspired by netdata and Task Manager): samples every second pushed live to the page; CPU of the whole
  computer vs ContextIndex vs other programs, per logical processor and clock; memory breakdown, commit and swap; physical disks
  (active time, throughput, IOPS, queue, latency) and volumes; network interfaces (bit/s or byte/s, packets, errors, drops); GPUs and
  NPUs per engine with dedicated/shared memory, temperature and power; temperature sensors; container limits vs host; 1 h / 24 h /
  7 d history; a table alternative for every chart. Collected from operating-system interfaces only (Windows performance counters,
  Linux `/proc`, `/sys` and cgroups, macOS Mach/sysctl), measured below 1 % of one logical processor at 1 s. Optional alerts for
  disk active time, network errors, GPU memory, temperature and free space on all volumes ([docs/OBSERVABILITY.md](docs/OBSERVABILITY.md)).
- **Settings → Indexing CPU limit** (default 50 % of the logical processors): one process-wide budget for all CPU-heavy indexing
  stages (file analysis and storing, linking, Roslyn corpus analysis, Git working-tree hashing, tokenizing and embedding) and all
  runs together; parallel indexing work runs on dedicated below-normal-priority threads. Search, chat and the UI are not limited.
  See [docs/CONFIGURATION.md](docs/CONFIGURATION.md#indexing-cpu-limit).
- Large SQLite projects (default: 50,000 chunks or a 1 GB database, `ContextIndex:Storage:LargeSqliteProjectChunks` /
  `LargeSqliteProjectSizeMb`): the project's database panel recommends PostgreSQL + pgvector with a *Change database* button, and
  administrators get one notification per project when it crosses the threshold and again at four times it (no repeats within 30
  days; resolved when the project no longer qualifies).
- AI chat: loading a local model shows a progress bar with the percentage, the phase (*Waiting to load*, *Reading the model file*,
  *Loading the weights onto the GPU*, *Preparing the context*, *Testing the GPU (first load only)*) and the remaining time - in the waiting
  answer (with the reason it loads, as before), on the model's card and per instance in the *Loaded models* panel, and as a percentage next
  to the amber dot of the model picker. The progress comes from llama.cpp's `progress_callback` (through LLamaSharp's
  `LoadFromFileAsync`), per model instance, throttled to about eight updates a second, never backwards and never 100 % before the model
  is ready; without native progress it is estimated from the last load time or the file size and marked *estimated*. The callback stops
  llama.cpp when the load is cancelled. The design system's `ProgressBar` with `aria-valuenow`, announcements at 25/50/75/100 % only,
  reduced motion, right to left, both themes, phones. API: `loadProgress` in `GET /api/v1/admin/chat/runtime` (per model and instance)
  and `GET /api/v1/chat/models/states`, and the answer stream's `load-progress` event (docs/CHAT.md#load-progress).
- Motion catalogue (docs/design-system.md#motion): fifteen animations built from the logo, each with one fixed meaning - index scan
  (loading), frame sweep (busy button), breathe (live), orbit (background work), spark morph (an answer starts), assemble (app start),
  "Thinking" shimmer, sources flying in (retrieval), constellation (a graph is computed), glowing caret with fading new words
  (streaming), skeleton shimmer (tables and reports), index-line typing indicator, model warm-up meter, logo progress and the long-task
  aura. They replace the spinners, pulsing dots, blinking cursor and progress stripes across the app; every state keeps its words for
  screen readers, `prefers-reduced-motion` gets still or nearly still versions, and animations pause off-screen and in hidden tabs.
  The `/ui-kit` page shows all of them, live and reduced, in both themes.
- Model loads report where the layers go (`totalLayers`, `gpuLayers` in `loadProgress` and the `load-progress` event): the waiting answer
  shows one cell per layer, GPU or CPU, filling as the weights load, with the load's steps (docs/CHAT.md#load-progress).
- A project in watch mode shows *Watching for changes*, and the developer page shows that the remote MCP endpoint is listening.
- Security releases are flagged (docs/UPDATES.md#notifications): when a newer release found by the opt-in update check has a non-empty
  `Security` section in its GitHub release notes (the `### Security` section of `CHANGELOG.md`), the administrators' bell entry is a
  warning (*Security update available*, kind `update.security`), *Administration → Updates* shows a warning and a *Security* badge on
  the release, and the e-mail, Telegram and webhook notification has warning severity. Read from the cached notes; no extra request.
- *Release notes* after an upgrade: the versions since the user's last seen one carry a *New for you* badge, their changes are open and
  a summary names the last seen version (embedded notes, works offline; docs/UPDATES.md#release-notes-in-the-app).

### Changed

- **Plugins are on by default:** `ContextIndex:Plugins:Enabled` and `ContextIndex:Plugins:PackageInstallAvailable` now default to `true`
  (the shipped `appsettings.json` sets `Enabled` too), so a plugin installed from the store runs once an administrator approved it, with
  no environment variable to set first. Trust is unchanged: only approved plugins are loaded, and approving stays an administrator
  action. With `Enabled=false` no plugin is loaded and the store and *Plugin loading* show the variable that turns it on again (a
  restart is needed). With `PackageInstallAvailable=false` *Install or update a plugin* says *Installing plugins is turned off*, and
  `POST /api/v1/admin/plugins/packages` answers `409` with the problem code `plugin-install-unavailable` before it reads the body;
  installed plugins keep working and are listed, approved, revoked and removed as before.
- **Device pools remember which device set was faster (P-26):** after every embedding stage of a device-pool scheduler that embedded at
  least 1,000 texts, ContextIndex stores the whole stage's throughput per embedding model and device set (the model's own device alone, and
  each pool set) in the device pool settings, as a moving average, at most 64 sets. The next pool request passes them to the scheduler in
  the new optional `EmbeddingDevicePoolRequest.MeasuredSetRates` (plugin API unchanged, older schedulers ignore it), so a scheduler
  can keep one device after a restart when the pool was not faster (for example two GPUs on a host whose processor cannot
  feed both) instead of measuring every set again. A stage whose pool joins while it runs counts as the pool's stage, from its start. When
  the scheduler plans no device, the log has its note and the devices it left out show the reason under *Administration → Plugins →
  Parallel embedding*.
- **First-party plugins: real compatibility instead of the exact version lockstep.** Updating ContextIndex no longer forces a plugin
  update. An installed first-party plugin keeps running while the plugin API it needs is present. The plugin page, the store and the notice
  after an update show *Compatible and tested with this version*, *Compatible, not tested with this version — update recommended* or *Not
  compatible* with the reason. The tested hosts come only from the signed catalog (`versions[].verifiedHosts`), and only the signed catalog
  blocks a version (`revoked`, `withdrawn`, `minimumVersion`). Administrators can keep untested plugins running
  (`POST /api/v1/admin/plugins/host-version/acknowledge`, `contextindex plugins host-version-acknowledge`, audited). The release side has
  `scripts/release/verify-plugin-compatibility.sh` and the release tool commands `verified-hosts` and `sign-catalog`.
- **Relations into linked projects are dropped when their target key is missing:** a relation whose analyzer names a linked project
  (`ExtractedRelation.TargetProjectId`, plugin API 1.7) and whose key does not exist there is no longer kept as an unresolved reference. The host does not
  create it, counts it in the indexing run summary (`N relations dropped: target missing in linked project`), records a warning for each analyzer in the
  diagnostics of the run and logs the analyzer ID. The dropped relation stays inactive and is checked again at every link run: it appears when the key is
  indexed later, and it is dropped again when the key disappears from the linked project (Analyzers page, "Relations to a missing key are dropped").
- **Remote MCP (`/mcp`) is stateful for clients that initialize:** a request with the `MCP-Protocol-Version` header but no
  `Mcp-Session-Id` is answered with HTTP 400 unless it is `initialize`, so scripted HTTP clients must initialize first and send the
  session ID on every later request. Coding assistants that are MCP clients are not affected (Remote MCP page, "Scripted HTTP clients").

- Administration → Plugins → *Plugin assemblies*: one compact row per installed plugin instead of a card with every detail, built for
  hundreds of plugins - the status, the publisher with its verification, the licence in short (*Free*, *Licensed*,
  *License needed*), *Update available* when the catalog offers a newer version, *Approve* while it waits and a menu (details, approve,
  revoke, remove); search, filters (status, licence, publisher, capability) and pages of 25 rows. A row opens to its details with hashes
  shortened to their first and last characters (copy button for the full value) and the dependency files behind one summary
  ("8 dependency files — all approved"). Every section of the page and the plugin store updates live after a plugin is installed,
  approved, revoked or removed, or a licence, permission or selection changes (`PluginRuntime.StateChanged`).
- Installed but not approved plugins are never silently left out: *Extension points* lists them greyed out with "approve the plugin
  first", and the store toast after an install, the store's detail view, a note above the list and the Dark Mode dialog say
  "<Name> is installed. Approve it under Plugin assemblies to use it." with a link that opens, scrolls to and highlights the plugin's row
  (`PluginStoreLinks.Installed`). The Dark Mode dialog now picks the right state and link: the store when it is not installed, the row
  when it is not approved, the exact `ui-contributions` selector under Extension points when it is not selected.

- System monitor → GPU: two devices are shown as full cards (before: three); with more devices the others are compact rows that open
  into the full card, and the sort control (*Busiest*, *Memory in use*, *Name*) appears from three devices on.
- Indexing progress: the icon of the stage that works right now (Scanning, Reading and parsing, Writing documents, Code analysis, Linking,
  Embedding, Vector index) breathes calmly (its opacity and a soft glow in its own colour; nothing moves, no layout shift); finished,
  waiting and pending stages stay still. Also on the run page, the project pages and in *Recently finished* while a run is active; still
  with reduced motion, paused off-screen and in hidden tabs.
- System monitor → GPU: every GPU and NPU has its own line chart again, now with two lines – *Processing* (utilization, busiest engine) and
  the memory in use (*Dedicated memory in use* for a discrete GPU, *Shared memory in use* for an integrated GPU or an NPU) – over the page's
  range: the last five minutes live, and 1 h, 24 h, 7 d and custom ranges from each device's own stored history (new series
  `gpu.device.<key>.utilization_percent` / `.memory_used_percent`, keyed by PCI address, NVIDIA UUID or Linux device name, never the Windows
  LUID; `GET /api/v1/admin/monitoring/resources/gpus` returns each device's key in `historyKeys`). The figures (utilization, temperature,
  power), memory bars, engines, vendor and driver sit next to the chart. With more than three devices, *Sort devices* (Busiest, the default,
  by the last minute's or the range's average; Memory in use; Name) decides which three are cards; the others are compact rows under *More
  devices* with kind, utilization, memory and trend that open into the full card.
- The Hugging Face searches for embedding models and chat models start with a short explanation and suggested searches (and *Show the most
  downloaded* for embedding models) instead of an empty dialog; a suggestion searches at once. Escape and a click outside the dialog close
  them (not while a download is being started or its license step is open). The embedding search's results and repository view scroll
  inside the dialog (long result lists were cut off).
- Indexing: the default maximum file size is 256 MB (was 2 MB) and the ceiling 4 GB (was 100 MB). Server settings that still had 2,048 KB
  and source folders that still had the old folder default of 2,048 KB (they never chose it) use the new limits after the upgrade (the
  folders inherit the project's or the server's limit); a limit someone chose is kept. The management database gets the migration
  `LargeFileLimits` (project limit, reason and size of diagnostics). The configuration analyzer's JSON chunks and sections use JSON Pointers
  (`/scripts/build` instead of `scripts > build`); JSON files are analyzed again once.
- Indexing page: *Recently finished* is compact. It is folded by default (the open or closed state is remembered per user in this
  browser) and, open, shows one row per finished run (outcome, project, when it finished, how long it took, files, embeddings, errors,
  *Details*), the newest five first with *Show more* for the rest. A row's expander shows every stage bar of the run in its final state, so
  nothing is lost; the run page keeps the full view. Before, every finished run (up to three) showed all its stage bars, about 1,700 px at
  1280 px and 2,800 px at phone width; now the folded section is 41 px and the open list of five runs 274 px (364 px at phone width).
  Feature usage counts `indexing.finished-runs.opened`, `indexing.finished-runs.run-expanded` and `indexing.finished-runs.show-more`; the
  private receiver's allow-list copy needs the new keys. New texts are in English only (translations pending).
- Page titles end in the product name of the branding plugin instead of a fixed "ContextIndex" (white label); every page sets its title
  with the new `BrandedPageTitle` component.
- Arabic: "extension points" is نقاط التوسعة everywhere (interface, API reference, CLI reference and documentation).

- Documentation: the new page *Installing the CLI* (`cli/install`, in all nine languages) shows how to put the `contextindex` command
  on the `PATH` on Windows (settings dialog or PowerShell), Linux and macOS (links in `~/.local/bin` or `/usr/local/bin`, quarantine on
  macOS), how to run it in the Docker container, how to install it from source as a .NET tool (on Windows `dotnet pack` writes only
  `ContextIndex.Cli.win-x64`; reinstall after a rebuild of the same `-dev` version), and what to do when the command is *not recognized*
  or *not found*. *Integrations & MCP* says under the CLI command that `contextindex` must be on the `PATH` and links to that page; the
  hint no longer refers to DEPLOYMENT.md.
- **Searches on large projects are fast from the first query:** measured with the MCP tools on dotnet/runtime (47,000 files, 511,000
  chunks, 900,000 entities, 500,000 vectors), a cold first semantic or hybrid query now needs about one second besides loading the
  embedding model, instead of 30 to 70 seconds. A project database searched without document filters needs no set of chunk hashes (it
  took 22 to 40 seconds to read), filtered searches read them from an index; the vectors are streamed into memory on several connections
  and quantized as they are read (4 to 5 seconds instead of 15, never 1.5 GB of float32 rows at once) while the model loads; the vector
  scan runs on several cores; keyword retrieval, semantic retrieval and the related entities really run at the same time. The stdio MCP
  server (`contextindex mcp`) prepares the first search in the background like the web host (`ContextIndex:Search:WarmUp`). Warm hybrid
  queries take 0.7 to 0.8 seconds instead of 1.2 to 1.8.
- **`find_entities` in milliseconds:** entity lookups by name (`find_entities`, `/api/v1/entities`, the chat) match names in the name index
  alone instead of reading every entity, and read only the rows of the page they return: 0.6 to 1.3 seconds with a cold cache and about
  0.1 seconds warm, instead of 18 to 26 seconds cold and up to 20 seconds warm. A plain name no longer matches entity keys (a qualified
  name with `.`, `:` or `/` still does). `get_document` by path looks the document up in the path index instead of reading every document.
- **Knowledge schema version 4** (indexes only, no backup needed, built once when a project database is opened, about a minute on a
  project of that size): the ranked entity name index (SQLite and PostgreSQL), the chunk-hash index of filtered semantic searches (SQLite)
  and, where the `pg_trgm` extension can be created, a trigram index of entity names (PostgreSQL). See
  [Upgrading](docs-site/docs/installation/upgrading.md#knowledge-schema-version-4).
- `contextindex projects add` chooses the kind of a folder from its files when `kind=` is not given (mostly code: code, mostly
  documentation: documentation, both: mixed; a remote mirror: mixed); a folder that cannot be read needs `kind=`. It used to default to
  documentation.
- The CLI's options are checked per command definition: flags never take the next word, `--flag=value` is an error, and
  `contextindex <command> --help` shows the command's mode, endpoint, audit entries and options. `projects remove`, `models delete`,
  `plugins uninstall`, `users delete` and the other destructive commands ask first (`--yes` without a terminal).
- `PUT /api/v1/admin/observability` needs `confirmShortInterval=true` for an export interval below 5 seconds and `confirmAutoDelete=true`
  to turn on automatic deletion of log files, like the page's second confirmations.
- `contextindex models download` also writes `model.download-started`, `models verify` writes `model.verified`.
- Translations: one term per concept where the reviews offered a choice, in the app, the API reference and the translated
  documentation. Spanish says "Descargar de memoria" for unloading a model (never just "descargar", which also means download);
  Greek writes "email", treats PostgreSQL and SQLite as neuter ("το PostgreSQL") and calls the host machine "σύστημα υποδοχής";
  Turkish uses "mesaj", "cihaz", "politika" and "port"; Arabic calls language-model tokens "الوحدات النصية" and a retired project
  database "متقاعدة"; European Portuguese shows on/off states as "Ativado"/"Desativado"; the French API reference uses the same
  non-breaking spaces before ":", ";", "?", "!" and inside « » as the rest of the French UI; Italian, Spanish and Portuguese quote
  UI labels with « », German with „ “.
- Windows builds use the DirectML build of ONNX Runtime by default (developer builds, Visual Studio, Aspire and the release archives),
  so local embedding models can run on the GPU without extra build options; `-p:ContextIndexDirectML=false` builds the CPU-only
  variant. The Hardware tab always lists the machine's GPUs, with the reason when this build or operating system cannot use one.
  A loaded local embedding model can be unloaded from the profile row's menu (audited as `embedding-profile.model-unloaded`); it loads
  again at its next use. The embedding models page is calmer: device chips with hints, one "fastest here" line with all devices on
  request, card details and explanations collapsed, and a one-line live status while a model is idle.
- Half-precision (fp16) embedding models are no longer allowed on integrated GPUs used through DirectML (`integrated-fp16`): the option is
  disabled with a visible explanation (one batch can exceed Windows' GPU timeout and reset the GPU, measured on a Radeon 890M), and a
  choice stored before runs on the CPU with that reason. int8 models stay selectable on an integrated GPU (with the warning that it is
  usually slower than the CPU) and on a discrete GPU (with the warning that the model is made for the CPU).

- Structural analyzer 1.1.0 (the languages without a Tree-sitter grammar and the per-file fallback): Kotlin functions with nested type
  parameters or receiver types (`fun <reified T : Enum<T>> Collection<T>.toEnumSet()`, `Map<String, Set<T>>.f()`), nullable receivers
  and backtick class names are found; annotations with nested arguments (`@Deprecated("x", ReplaceWith("y"))`) and annotations whose
  arguments span several lines belong to their declaration; a Vue/Svelte template on one line (`<template><div /></template>`) no longer
  hides the script after it.
- The release checksum file is now `SHA256SUMS.txt` (was `SHA256SUMS`, same `sha256sum` format) and comes with its Sigstore signature
  `SHA256SUMS.txt.sigstore.json`. *Administration → Updates* looks for `SHA256SUMS.txt` when it downloads and verifies an archive;
  no release with the old name was ever published.
- First-run setup always needs the setup token, also in a browser on the same machine (before, a direct loopback request needed none).
  The token expires after 30 minutes, only its hash is stored (in the data directory, owner-only), and it is removed as soon as the first
  administrator exists. The console shows it in a framed banner; the log entry stays for services.
- `contextindex reset-password` also invalidates the user's recovery codes; the user saves a new set at the next sign-in.
- Search ranking: a mild prior ranks the file that defines a symbol above the test files that use it ("OrderService" used to list
  `OrderServiceTests.cs` above `OrderService.cs`, notably in the global search and the chat's evidence, which run without the
  related-entity boost). When the query names a symbol (an identifier-like term) that a source file among the leading results defines
  (its file name, e.g. `OrderService.cs` or `order_service.go`, or an indexed entity of that name), hits in test files lose a share of
  their score. Test files are recognized by path conventions across languages (`test/`, `tests/`, `__tests__/`, `spec/`, `testdata/`,
  .NET test projects such as `Shop.Tests/`, Gradle source sets such as `src/test/` and `androidTest/`, `*Tests.cs`, `*Test.java`,
  `*IT.java`, `*Spec.scala`, `*_test.go`, `test_*.py`, `*_test.py`, `conftest.py`, `*.spec.ts`, `*.test.js`, `*.e2e-spec.ts`,
  `*_spec.rb`, `*_test.dart`, ...). Queries about tests ("OrderService tests", "OrderServiceTests", "test_cart", "spec", "mock") are
  not affected, and the tests stay in the results. Configurable as *Administration → Settings → Search defaults → Test file penalty*
  (`SearchTestFilePenaltyPercent`, 0-50 %, default 10, 0 turns it off; findable in the global search); texts in all nine languages.
  Ranking tests on a small C#/Go/Python/TypeScript fixture corpus show the tests first without the prior and the definition first with it.
- PostgreSQL keyword search finds and ranks exactly like SQLite (knowledge schema version 2): the store tokenizes chunks and queries
  like FTS5's `unicode61 remove_diacritics 2` tokenizer and writes them as a `tsvector` (`kn_chunks.search_vector`, GIN index, plus
  the token count `search_tokens`), and ranks with FTS5's BM25 (exact term frequencies from `ts_rank_cd`, FTS5's IDF, k1 1.2,
  b 0.75). PostgreSQL's parser kept `System.Text.Json`, paths, URLs, e-mail addresses and versions as single words, dropped
  `<string>` as an HTML tag, kept diacritics and, under the `C` locale, upper-case non-ASCII letters: on a 4,000-chunk test corpus
  only 2 of 34 queries returned SQLite's top 10 (mean overlap 29.7 %, 6 queries found nothing); now all 34 return the same chunks
  with the same scores, and the search service returns the same keyword and hybrid results for the examples corpus on both
  engines. No extension besides pgvector. Warm latency on that corpus: p50 11-20 ms / p95 31-36 ms (before 15-16 / 23-27 ms; SQLite
  2-3 / 8-11 ms); exact term counts use the GIN index, each candidate's vector is decompressed once. Upgrade: PostgreSQL knowledge
  databases need `contextindex migrate --confirm-backup` (or `AutomaticUpgrade=Always`); the step only adds the columns, existing
  chunks are filled in the background in batches of 1,000 and the index is built concurrently, keyword search uses the previous
  column until then. The shared knowledge tables get the step from the EF Core migration `KnowledgeSchemaV2` (SQLite and
  PostgreSQL). SQLite databases record version 2 without a change and without the pre-upgrade copy (docs/DATABASE.md, "Keyword search
  on PostgreSQL").
- License: ContextIndex is now source-available under the **ContextIndex Source Available License (CISAL) 1.0** (`LICENSE.md`,
  identifier `LicenseRef-ContextIndex-SAL-1.0`), which replaces the previous license. The plugin SDK, the plugin licensing helpers
  and the samples are covered by it too; developing plugins requires a written authorization. Contributions are handled by the new
  `CONTRIBUTING.md` and the Contributor Copyright Assignment Agreement 1.0 (`CONTRIBUTOR_ASSIGNMENT.md`), with a pull request
  template; external contributions are accepted once the electronic acceptance workflow is enabled.
- Contributions: the CCA check (`.github/workflows/cla.yml`, CLA Assistant Lite pinned to a commit) asks pull request authors to
  accept the Contributor Copyright Assignment Agreement 1.0 with a sentence that names its version and SHA-256; the records are
  written to a private repository. A repository test fails when the agreement changes without a new version and hash. It runs once
  GitHub Actions is enabled for the repository.
- Side navigation: the long *Operations* section is split into *Monitoring* (indexing jobs, operations dashboard, system monitor,
  MCP, AI chat and API analytics, search quality, reports, my usage, my notifications), *AI* (models & embeddings, local AI
  models, model performance) and *Developers* (integrations & MCP, the new *API docs* entry, API access, OAuth clients,
  plugins); *Workspace* and *Administration* are unchanged. *API docs* opens the API reference (`/api/docs`) in a new tab, with an
  external-link mark and "(opens in a new tab)" for screen readers; the global search opens it with a full page load. A section
  whose entries are all for administrators (*AI*) is not shown to other users. Section headings are set in the accent text colour
  (WCAG AA on the sidebar in both themes: 13.0:1 dark, 5.1:1 light) with a hairline above every section but the first; the
  collapsed sidebar keeps one line per section. Breadcrumbs follow the new sections. Section names and *API docs* in all nine
  languages.
- The administration page for monitoring is now called *Monitoring settings*, so it is no longer confused with the new *Monitoring*
  section; the button on the Developers page that opens `/api/docs` is called *API docs*, like the side navigation entry.
- "Made with ♥ in Switzerland": the Swiss flag is now the square official flag drawn inline (red field, white cross with the
  official proportions) instead of a 4:3 image, as on the website.

- *Unload idle models to make room* is now off by default: a model that does not fit next to the loaded ones is refused and the loaded
  models stay. Its hint explains when to turn it on (when you switch between more models than fit in memory). Installs that saved their AI
  settings keep the value they saved (the settings are stored as a whole, so an install that saved them before has it on).
- *Show reasoning* is now called *Think* everywhere: the chat options, the default for new conversations (*Think in new conversations*),
  the thinking budget, the model picker's *No thinking* and the tooltips, in all nine languages, with a clearer description: "The model
  thinks step by step before answering: better for hard questions, slower. Only models that support thinking." The API, JSON and setting
  names are unchanged.
- Local AI models: a model that does not run where it is pinned says so once, in one banner on its card (where it runs, the short reason,
  *Change device*, and the technical detail folded away); the banner says plainly when a restart is what helps. The device row and the
  instance rows show only the device (*CPU*, *CPU · pinned*), with a warning icon whose tooltip gives the reason. Before, the same reason
  was repeated up to four times on a card.
- The project's *Usage* tab (*Statistics & quality*) and *My usage* use the time range picker of the monitoring pages instead of their
  fixed buttons: presets 1 h … 1 year (disabled beyond the retention of the data: the daily request rollups; on *My usage* the longer of
  the chat usage and request retentions) and a custom from/until range, kept in the URL (`?tab=usage&range=…`, `?range=custom&from=…&to=…`)
  so a reload or a shared link shows the same view. A year is read from the daily request rollups; *My usage* now shows a year of MCP
  calls (it showed 90 days for "365 days") and exports the chat usage of the selected range. `GET /api/v1/monitoring/projects/{id}/usage`,
  `GET /api/v1/chat/usage` and `GET /api/v1/chat/usage.csv` accept `from`/`to`. bUnit and browser tests cover the URL state, retention,
  phone width, Arabic right to left and both themes.
- Search quality over long ranges is fast on both databases: with a year of 730,000 searches the report takes 59 ms instead of 1.7 s
  on SQLite and 76 ms instead of 0.97 s on PostgreSQL (90 days: 18 ms instead of 378 ms / 37 ms instead of 486 ms), read from the
  daily rollups. Latency by mode and by channel is sorted by name when two have the same number of searches, and the most frequent
  zero-result queries by query text when two are equally frequent (the order was undefined).
- HTTP API validation: missing or blank required parameters, values outside a closed set (`mode`, `direction`, `minimumCertainty`,
  `storage`, export formats), numbers below their minimum (`page=0`, `offset=-1`) and invalid JSON bodies are a `400` validation
  problem naming the field, for example `q: The search text is required.`; service validation messages such as
  `groupBy must be one of …` carry their field too. Values above a documented maximum are still reduced to the server limit.
- The API reference no longer loads web fonts and has Scalar's telemetry, AI agent and MCP integration switched off (offline use).
- Local AI models settings: the global GPU fields are now the group *Defaults for all models: GPU acceleration* (below the per-model
  settings, away from the default-model choice), and the GPU field is labelled *Default GPU for models set to Automatic* with the hint
  that one model's GPU is chosen on its card — it was easy to take the old *GPU* field for a setting of the model chosen above it.
- AI chat: leaving the conversation or the chat page (or closing the tab) no longer stops a running answer - it continues in the
  background and is stored; *Stop* is the only way to end it early. *New chat* is available while an answer streams.
- Chat: *General* and *Web* can be on together (model knowledge + web search). *General* and *My projects* choose the source; *Web* is
  an independent addition to either, and choosing *General* no longer switches the web search off.
- Releases: `release.yml` became the staged **Release pipeline** (docs/RELEASING.md). *Run workflow* with `action` (`prerelease` or
  `promote`), `version`, optional `commit` and `dry_run`; a pushed prerelease tag `vX.Y.Z-PRE` also starts it, stable tags never do.
  Stage **test** (environment `test`, automatic): plan (SemVer, branch `main` or `release/X.Y` with matching `X.Y`, commit on that branch,
  existing tags never moved, mandatory CHANGELOG section with `### Highlights` first), the whole CI on the commit, archives of the four
  RIDs, SDK package, SBOMs, the image (amd64 checked for version and non-root and scanned by Trivy, multi-arch built). Stage
  **prerelease** (environment `prerelease`, required reviewers): tag `vX.Y.Z-PRE` on the tested commit, the tested archives, package and
  SBOMs, image `X.Y.Z-PRE` (never `latest`) built from the test stage's cache and checked again, attestations, cosign signature, GitHub
  prerelease (draft first). Stage **release** (environment `release`, a separate *promote* run): requires a published beta (checksums and
  build provenance of every asset and of its image) and a `## [X.Y.Z]` CHANGELOG section at the head of the branch, rebuilds the
  beta's commit with the stable version and runs the whole test stage on it, then tags `vX.Y.Z` on that commit, pushes the image as
  `X.Y.Z` plus `X.Y`/`latest` only for the newest versions and publishes the stable release. The stable release is built from the same
  commit as the tested beta; the build is reproducible except for the version. Hotfixes run the same way from `release/X.Y`. New
  scripts `scripts/release/plan.sh`, `create-tag.sh`, `github-release.sh` and `release-body.sh`, covered by
  `scripts/release/self-test.sh` (scratch Git repository, a stub of `gh`); `scripts/release/changelog-notes.sh` refuses highlights that
  are not the first section;
  `scripts/ci/check-workflows.py` also refuses self-hosted runners, `pull_request_target`/`workflow_run` and write permissions outside
  the protected, publish-gated jobs. The tag ruleset no longer restricts the creation of `v*` tags (the pipeline creates them; the
  environments' reviewers decide), see the updated "When the repository goes public" checklist.

- Chat settings: *Concurrent generations* now counts all models together (default 4, was 1) and the queue is per model; *Unload after idle
  time* became energy saving (*Unload idle models* with an idle time and schedules). Settings saved before are upgraded once (an idle
  time of 0 turns energy saving off). The settings validate the memory of every usable model with its parallel chats.
- AI chat setting *GPU layers*: 0 now means "automatic" (all layers that fit) instead of "CPU only"; *GPU acceleration: Off* is the CPU-only
  switch. Saved settings read as *Auto*.
- The overview (home page), the reports page and `GET /api/v1/reports/statistics` aggregate usage and indexing history in the
  database (a search-latency histogram for the exact average and p95, an MCP tool-call count, and for reports GROUP BY channel/operation
  and per-day buckets; per project the latest run and last success) instead of loading up to 200,000 usage events and every indexing
  run into memory on each view. With 1 million usage events the overview's data load takes about 0.07 s on SQLite and 0.2-0.3 s on
  PostgreSQL (both about 0.5 s before) and allocates about 2 MB instead of 90 MB; memory no longer grows with the history. MCP tool
  calls are counted with an index-friendly ordinal prefix test (`UsageDbFunctions.StartsWithOrdinal`: a key range on SQLite,
  `starts_with` on PostgreSQL). Usage figures now cover
  **every** event of the period: before, a period with more than 200,000 events was silently cut to the newest 200,000. The overview
  skips the breakdown it does not show (`StatisticsService.GetAsync(..., includeUsageBreakdown: false, ...)`). `IndexStatusService`
  (overview, indexing pages, `get_indexing_status`) reads the latest and latest successful run per project, the queued/running counts
  and the newest runs instead of the whole run history (three full loads per overview before). Covering indexes on `ci_usage_events`
  (`Channel, Operation, Timestamp, ProjectId, UserId` and `Operation, DurationMs, Timestamp, ProjectId, UserId`, replacing
  `Operation, Timestamp`; migration `UsageEventAggregationIndexes` for SQLite and PostgreSQL).
- Linking after indexing (relation resolution and inferred mentions) writes only what changed. The mentions a run infers are
  resolved by the same run (before, every re-inserted mention stayed `pending` and the next run updated all of them again);
  documents whose mentions did not change keep their stored rows (`AnalysisReplacement.SkipIfUnchanged`: no delete, no insert, no
  generation change); the stores look up the documents and their stored facts once per batch instead of a query per document;
  each distinct target key is resolved once per run with precomputed name candidates; mention phrases are only built at words that
  start a multi-word name. A run without changed documents in which neither the project's knowledge nor that of a linked project
  was written since its last complete link (the change counter of each project database, `linker:state:<project>`) reports the
  stored result instead of resolving every relation again (watch and scheduled runs). Resolutions, mentions and counts are the same
  as before (re-linking the measured project's 255,692 relations with the new code updated none). Re-linking a copy of an
  18,129-file SQLite project (Release build, median of three runs): full re-link 23.5 s → 6.3-9.1 s, 10 changed files 6.9 s →
  2.9-5.5 s, no changes 5.0 s → under 5 ms (the same machine under heavy load, baseline and new run one after the other: 74 s →
  6.3 s, 11.4 s → 2.9 s, 9.1 s → 1 ms). PostgreSQL project storage (1,034-file project) is not slower: full re-link about 1.1 s →
  0.5-0.6 s, 10 changed files 0.4-0.5 s before and after, no changes about 0.35 s → 3 ms. `LinkingMeasurementTests` measures both
  providers (`CONTEXTINDEX_MEASURE_LINKING`, `CONTEXTINDEX_MEASURE_LINKING_DATA`).
- The model-performance page and the indexing analytics (project pages, operations dashboard, alerts and the freshness part of the
  search-quality report) aggregate in the database instead of loading history into memory: search latency per project as a
  histogram (GROUP BY project and duration: exact count, average and p95) and embedding throughput as sums per project (before, the
  newest 200,000 searches and every embedding run of 30 days were loaded; a period with more searches is now counted in full),
  and per project only the newest runs of each kind the figures use ("newest N" subqueries on the `(ProjectId, QueuedAt)` index,
  the same SQL on SQLite and PostgreSQL) with queued and running runs counted in the database (before, every run of up to a year
  with every column). The figures are those of the previous computation (tests compare both on seeded data). With 730,000 searches
  and 60,000 runs: indexing analytics 482 ms and 50 MB allocated → 75 ms and 1.5 MB on PostgreSQL (SQLite: 945 ms / 61 MB →
  190 ms / 2.8 MB), model performance 129 ms / 11.8 MB → 99 ms / 0.7 MB (SQLite: 160 ms / 11.8 MB → 121 ms / 0.7 MB);
  `AnalyticsMeasurementTests` (`CONTEXTINDEX_MEASURE_ANALYTICS=1`).
- The first release will be `0.9.0-beta.1` (tag `v0.9.0-beta.1`, a GitHub prerelease; the image tags `0.9` and `latest` move only with
  a stable release). Development builds are now `0.9.0-dev+<commit>` (were `1.0.0-dev+<commit>`); see the version plan in
  [docs/VERSIONING.md](docs/VERSIONING.md#version-plan).
- Plugin host ranges compare prerelease and development hosts by their release line: `host.minVersion "0.9.0"` accepts
  `0.9.0-beta.1`, `0.9.0-rc.N` and `0.9.0-dev+<commit>` (plain SemVer precedence sorts them before `0.9.0`), and an exclusive
  `host.maxVersion "1.0.0"` also refuses `1.0.0-rc.N`; a prerelease bound such as `"0.9.0-beta.2"` is compared exactly. The sample
  plugins and the documentation declare `host.minVersion "0.9.0"` (was `"1.0.0"`, which a 0.9 host refuses)
  ([plugin installation](docs/PLUGINS.md)).
- `Storage:PostgresMaxPoolSizePerDatabase` defaults to 5 (was 2): a hybrid search uses three connections, so 2 serialized even a
  single user's search (10 tripled PostgreSQL keyword and hybrid throughput in the benchmark). The worst-case connection budget of one
  process stays at 84 because `Storage:PostgresMaxOpenDatabases` now defaults to 14 (was 24): below PostgreSQL's default
  `max_connections` of 100 together with the management database. The Docker Compose PostgreSQL services set `max_connections=200`
  for CLI and stdio MCP processes next to the web host ([docs/DATABASE.md](docs/DATABASE.md#postgresql-connection-budget)).
- Form validation shows every problem where it is: the field is marked invalid (`aria-invalid`, its message linked with
  `aria-describedby`), its section gets an error border and an "n problems" label, the project wizard's step indicator marks steps
  that need attention, and an error summary (an alert) lists the problems as links that scroll to and focus the field; after a failed
  submit the focus moves to the first invalid field. The project wizard keeps *Next* and *Create* enabled and highlights the exact
  folder row and path field of an empty folder, with *Remove empty folder* next to the message. Applied to the project wizard and
  project page, settings, monitoring settings, the PostgreSQL connection, users and project permissions, OAuth clients, API keys,
  password change, trusted plugin publishers, plugin approval and reference queries.
- `PUT /api/v1/admin/settings` reports invalid values as a validation problem keyed by setting (e.g. `SearchDefaultPageSize`) instead
  of a single message; user creation reports password rules under `password`, user name problems under `userName` and email problems
  under `email` (previously all under `user`).
- Embedding model picker: "Follow the system default" and "Pin <model>" are two equal cards side by side (stacked on phones) under
  *System default model*, which names the default model, its technical line, speed and install state once.

- SQLite semantic search keeps the vectors in memory as int8 (per-vector scale, about a quarter of float32) and re-ranks the best
  candidates with the exact float32 vectors from the database, so results and similarities are unchanged (retrieval gate:
  identical Recall@10 / MRR@10). Vectors are still loaded only by the first semantic search of a project and are now dropped
  after `ContextIndex:Storage:VectorCacheIdleMinutes` (default 15) without semantic searches, or after one minute under memory
  pressure. The search page no longer waits for the first (cold) search while prerendering.

- The resource sampling interval defaults to 1 second (was 10; 1–300 allowed); a value saved in the monitoring settings is kept.
- AI chat answers like a normal assistant: a friendly persona in every mode (greetings, the user's language, complete answers with code
  examples), project answers use only relevant sources and still help from general knowledge when the projects have nothing, catalog
  models use their recommended sampling (Qwen3 non-thinking settings), the default answer length is 1,024 tokens and a warning says when
  an answer was cut off. New conversations start as a general chat unless an administrator chooses "My projects" as the default.
- The PDF knowledge report was redesigned: A4 portrait (a landscape page only when the projects table cannot fit), column widths
  measured with the embedded fonts so that no table exceeds the page, long values wrapped, a branded header and a "Page X of Y"
  footer, KPI tiles, zebra tables with repeated header rows, right-aligned numbers with thousands separators, bar charts for
  documents by type, entities by kind and relationships by certainty, a table of contents for multi-project reports, and short
  notes instead of empty tables. Arabic project names are shaped and in visual order (embedded Noto Sans Arabic, SIL OFL 1.1).
- *Administration → Database* can use the saved PostgreSQL connection of *Database connections* for the management database
  (database name only; the connection string is built and encrypted on the server, the password is never shown) or a manual
  connection string; without a saved connection a note links to *Database connections*.
- The project embedding model picker no longer lists the default model twice: **Follow the system default** with **Pin …** below
  it, the other models grouped into Recommended, Installed and Not installed (warning tone with a Download link), and a GPU only
  badge for the fp16 model.

- Plugin approvals cover all package file types that `.cipkg` packages may contain (also `.json`, `.xml`, `.txt`, `.md`, `LICENSE`,
  `NOTICE` and `signature`): a hand-copied plugin folder with such files needs to be approved again once after upgrading. In folders with
  a manifest, only assemblies with plugin entry points are listed as plugins (libraries such as `ContextIndex.Plugins.Licensing` are
  dependencies).
- The plugin contracts moved from `ContextIndex.Core` to `ContextIndex.Plugins.Sdk` (same namespaces; `ContextIndex.Core` forwards
  them, so existing plugin binaries keep loading).
- Plugin approvals now also cover `.deps.json`, `.runtimeconfig.json` and the plugin manifest of a package. Packages that contain such
  files show as *changed since approval* after the upgrade and must be approved again.
- Ordinary CLI commands no longer upgrade an existing database, and the stdio MCP server never creates or upgrades one: run
  `contextindex migrate` (or start the web host) after installing a new version.
- PostgreSQL management databases are no longer upgraded automatically by the web host: back up, then run
  `contextindex migrate --confirm-backup` (or set `ContextIndex:Database:Migrations:AutomaticUpgrade=Always`).
- Container base images are pinned by digest; the image publishes only the target architecture's native libraries.
- **Dependencies:** ONNX Runtime 1.32.0 (embeddings; still MIT), Roslyn (`Microsoft.CodeAnalysis.*`) 5.12.0 (C# analysis parses
  with the newest language version, where `union`, `closed` and `safe` are contextual keywords), Markdig 1.6.0, AngleSharp 1.10.5;
  tests: Microsoft.NET.Test.Sdk 18.12.0, xunit.v3 4.0.3, xunit.runner.visualstudio 4.0.1, bunit 2.15.2, Playwright 1.65.1
  (Chromium 159; run `playwright.ps1 install chromium` once). Aspire 17.0.0 for the optional AppHost: it is now a plain
  `Microsoft.NET.Sdk` project that registers the web host by path (`AddDotnetProject`, `Aspire.Hosting.Dotnet`) and builds it when
  it starts. CI actions: `actions/checkout` 7.0.1, `actions/setup-dotnet` 6.1.0, `actions/upload-artifact` 7.0.2,
  `actions/download-artifact` 8.0.2 (artifact digest mismatches now fail the download), `github/codeql-action` 4.39.3 (all on
  Node.js 24, pinned by commit SHA).
- **.NET 11:** ContextIndex targets `net11.0` and builds with the .NET 11 SDK (`global.json`: 11.0.100, later 11.0 feature bands
  accepted; CI and releases use `11.0.x`). The self-contained release archives include the .NET 11 runtime; builds from source need
  the .NET 11 SDK / ASP.NET Core 11 runtime. The container image is based on `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04,
  before `aspnet:10.0` on Ubuntu 24.04; pinned digests, still non-root UID 1654). .NET 11 is an STS release; it is supported until
  November 14, 2028, the same day as .NET 10 LTS ([support policy](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)).
  No schema change: EF Core 11 generates the recorded SQL for every released migration (only EF Core's own history-table bookkeeping
  differs - Npgsql 11 creates `__EFMigrationsHistory` inside a guarded `DO` block, and the history row carries the EF Core version;
  `MigrationHistoryTests` normalizes both instead of re-recording). Operator notes:
  [UPGRADING.md](docs/UPGRADING.md#runtime-net-10-to-net-11).
- **Plugin SDK:** `ContextIndex.Plugins.Sdk`, `ContextIndex.Plugins.Licensing` target `net10.0` and
  `net11.0`: plugins built for .NET 10 keep compiling and loading ([plugin installation](docs/PLUGINS.md)).
- **Dependencies for .NET 11:** ASP.NET Core, EF Core, Microsoft.Data.Sqlite, Microsoft.Extensions.* and System.* 11.0.0; Npgsql and
  Npgsql.EntityFrameworkCore.PostgreSQL 11.0.0, Pgvector 0.3.2; OpenIddict 7.9.0 (adds `net11.0`); System.CommandLine 3.0.0;
  ModelContextProtocol 2.4.0; OpenTelemetry 1.21.0; Dapper 2.1.100; Scalar.AspNetCore 3.1.1 (3.0 only drops .NET 8 and 9); MailKit 5.0.0
  (with MimeKit.Core; BouncyCastle is no longer shipped; a server's "530 authentication required" fails the delivery with that reason);
  ScriptDom 180.154.0; `dotnet-ef` 11.0.0. The Microsoft.Extensions abstractions (dependency injection, logging, hosting, options)
  are part of the .NET 11 shared framework and are no longer package references. The OpenAPI document stays OpenAPI 3.1
  (ASP.NET Core 11 would emit 3.2 by default).
- Blazor (.NET 11 analyzers): `StateHasChanged` calls that the renderer makes anyway after an event handler are removed; the circuit's
  permission cache, chat activity and "What's new" state now follow authentication changes (a circuit signed out by session
  revalidation drops the cached permissions and the previous user's chat subscription at once instead of after up to 30 seconds).

### Fixed

- **Chat: an answer in another language than the interface reads in its own direction:** in the Arabic interface an English answer showed
  its sentence-final periods and code spans at the wrong end of the line. Every paragraph, heading, list item, quote and table cell now
  follows the direction of its own text (list bullets and quote bars included), as do your question, the conversation titles, the reasoning
  text and web source titles; code stays left-to-right. The majority of the words decides, not the first letter, so an Arabic sentence that
  starts with a product name ("ContextIndex …", "Docker …") stays right-to-left.
- **Device pool: warnings, reasons and notices are translated:** *Administration → AI models → Hardware* showed the integrated-GPU reset
  warning, why a device cannot be used or was left out of the last run, why device pools are not active and why no devices are listed in
  English in every language; the device list of a running index did the same. Texts of plugins, runtimes and drivers are shown as they are
  sent. The device pool overview of the API and of `contextindex embedding device-pool` keeps the English texts and adds their stable codes
  `warningCode`, `unusableReasonCode`, `lastReasonCode`, `inactiveCode` and `devicesUnavailableCode`.
- **Some texts were embedded twice in one run:** when a text occurred in more than one chunk and its vector was saved while the embedding
  stage read the next page of pending chunks, the stage sent it to the model again. The second vector was not stored, but the call was made
  and counted: the run's embedded texts and tokens, the texts per second and the measured device set rates of device pools could be
  slightly too high (about 1 % on a 3,225-text corpus). Each text is now embedded and counted once.
- **Two GPUs no longer wait for the device pool before embedding:** with a device-pool scheduler, a full index embedded nothing until
  every device of the pool had loaded its sessions and passed its probe (measured on two Tesla T4: the embedding stage overlapped the file
  stage by 0.6 s instead of about 5 s on one T4, so two GPUs indexed slower than one). The stage now starts at once on the device the
  model is loaded on and adds the other devices when they are open (planned and opened in the background); their figures, the audit entry
  and the "on a device pool" log are unchanged, the model's own sessions count for their device, and they take over again when every pool
  device fails. A pool is kept for the next run of the same model on the same devices and freed when the selection, the model or the
  scheduler changes, a device failed, or the model is unloaded (idle unload included). Providers say where their own sessions run
  (`IEmbeddingDevicePoolSource.OwnPoolDeviceId`) and free a kept pool (`ReleasePools`); both optional, in the core, not in the plugin SDK.
- **Plugins → Features, *Review and approve*:** the button did nothing for a package this installation does not accept (a production
  installation and a package without an accepted signature), for an approved plugin that still waits for permissions, with plugin loading
  switched off, and for a package whose manifest id differs from the id its assembly declares (its *Licence* button too). It now opens
  the approval dialog, which says why a package is refused and offers no confirmation fields then (also under *Installed*), or leads to
  the plugin's page where the next step is something else.
- **Settings pages without a save bar:** ticking a box under *Notifications → types* (administrators only, mandatory, default channels),
  or the background-priority and NPU switches under *Settings → Indexing and search*, changed the draft without showing *Save* and
  *Discard*.
- **Licensed plugins right after a server start:** a plugin that checked its licence while ContextIndex was still starting reported
  *The license cannot be checked yet*, the check after the start skipped it, and the plugin stayed inactive until its licence was uploaded
  again. Such a report now counts as provisional and the start-up check runs again for it; the licensing helpers no longer report or keep
  that answer (`LicenseGuard.AwaitingHost`, `CheckIfReadyAsync`) and pass every result, also of the host's checks, to the plugin
  (`LicenseGuard.Checked`). A valid licence is usable for the first piece of work after every start; an invalid or missing one is refused
  as before, and activated licences keep working offline.
  A licence check that fails while the server is still busy starting (the licence file or the database could not be read) reports
  *invalid*, and nothing checked such a plugin again: the start-up check now repeats after 5, 15 and 40 seconds, and the hourly check
  repeats for every plugin whose licence was reported invalid. Missing, expired and other refused licences are not checked again by these
  passes, and every check is the plugin's own full check.
- **Embedding device pools on a full index:** the embedding stage starts while the files are still being stored, so the device pool
  scheduler saw 0 pending texts and kept one device. The stage now waits (at most 30 seconds) until the files are listed and passes the
  texts it will embed in the new `EmbeddingDevicePoolRequest.PlannedTexts` (the pending texts plus an estimate from the sizes of the new
  and changed files; plugin API unchanged, older schedulers keep `PendingTexts`).
- **Chat: asking for a reply language as a question works:** polite and question forms such as *can you answer in Arabic?*,
  *kannst du auf Deutsch antworten?* or *هل يمكنك الإجابة بالعربية؟* are recognized in all nine interface languages, with the language
  named in any of them. A message that is only such a request searches no files and no web page; the answer confirms the language, and
  later answers follow it. Questions that merely mention a language (*how do I make my bot reply in German?*) no longer switch it.
- **Accessibility (WCAG 2.1 AA, second audit):** below 1024 pixels (also at 200 % zoom) the open menu keeps the keyboard and screen readers
  in it and gives the focus back when it closes; after saving or discarding settings the focus returns to the control used before instead of
  getting lost; the relationships of a table and long badges no longer widen the page at 400 % zoom; processor core figures and highlighted
  search results reach the required contrast in the dark theme. The automated audit now covers every tab in the light and dark theme, the
  first-run and sign-in pages, zoom, reduced motion and the main keyboard flows, and the accessibility statement says what was and was not
  tested.
- **Accessibility, dark theme:** the focus indicator and the borders of form controls of the Dark Mode theme reach at least 3:1 against
  every dark background (WCAG 1.4.11, 2.4.7; with the updated Dark Mode plugin). The gap leaves the accessibility statement.

- **Plugin API 1.7:** `IPluginDataStore.DeleteAsync` atomically deletes the entry whose ETag matches on SQLite and PostgreSQL.
  A missing entry returns `false`, and a mismatched ETag raises `PluginDataConflictException`. Refresh cached ETags after upgrading from plugin API 1.6. An entry and its replacement under the same key have different ETags.
- **NVIDIA CUDA on Linux no longer ends the server:** the Linux x64 release archive, the `linux/amd64` container image and builds on Linux x64
  carry the core and provider-bridge library (`libonnxruntime.so`, `libonnxruntime_providers_shared.so`) of ONNX Runtime 1.32.0's CUDA-capable
  build (`Microsoft.ML.OnnxRuntime.Gpu.Linux`, +3.2 MB) instead of the CPU package's pair. The CPU package's core cannot bridge the CUDA
  provider that the NVIDIA acceleration plugin downloads: the server died with SIGSEGV in the first CUDA embedding session (reproduced on two
  Tesla T4 GPUs); with the matching core the same run embeds on the GPU. The pair has no dependency on a CUDA library and runs on the CPU
  like before; the package's CUDA and TensorRT providers are not shipped. `-p:ContextIndexOnnxGpuCore=false` (build) and
  `CONTEXTINDEX_ONNX_GPU_CORE=false` (release script) keep the CPU package's core; Linux arm64 stays on it (no GPU-core package exists). The
  release check (`scripts/release/check-onnx-runtime.sh`, also run by the Dockerfile) verifies the core's exports and that no CUDA library is
  shipped (release archive documentation: "GPU embeddings in the release archives").
- **Execution provider packs report why they failed:** the fallback reasons "Choosing the chat backend failed", "Detection failed" and
  "Configuring a session failed" name the exception's message (one line, at most 200 characters, secrets redacted) and not only its type.

- Accessibility (audit findings F-03 to F-09, A11Y-01): bar lists (API, MCP and report charts) are no longer an ARIA list without list
  items; the GPU platform note is a disclosure (`aria-expanded`) without an `aria-controls` that points nowhere; the Observability group
  switches sit outside the disclosure summary (no nested interactive control); the CPU core tiles' small text reaches 4.5:1; links inside
  running text are underlined; the focus indicator token reaches at least 3:1 on every surface; status chips wrap instead of widening the
  page at 320 px; the toast area is a named region landmark (`role="region"`), so screen readers no longer ignore its name.
- Plugins: a free plugin (manifest licence model `free`, such as Dark Mode) showed an alarming licence block ("No license", "Licensed
  functions are disabled", a red online-activation error and the upload buttons). It now shows the plugin as free, with a quiet
  *Add a license*. The online-activation warning appears only for a plugin that needs a
  licence and has no usable licence with a seat active on this installation.
- Plugin store: installing failed with "The downloaded package does not match the signed catalog (SHA-256)" when the catalog server was
  rebuilt after this server had loaded its catalog. The install now loads the signed catalog again once, verifies it and retries with the
  fresh entry; only a second mismatch fails (HTTP 409, problem code `plugin-catalog-stale`), with *Check catalog* in the install dialog.
  Both outcomes are audited (`plugin.catalog.stale-retry`) and counted. The store loads a catalog older than an hour again when it opens.
  Install errors are shown once, in the dialog, without the form prefix "Please correct the highlighted fields".

- Themes: an installed and approved Dark Mode plugin was not offered in the theme switch, which kept opening the dialog "Dark Mode is a
  plugin". The plugin looked for its manifest next to its assembly to learn that it is free, but the host loads plugin assemblies from
  verified bytes (no file location), so it counted itself as needing a licence and withheld its theme. Plugins now read the verified
  manifest's licence model from the host (`IPluginHost.Pricing`, plugin API 1.6). The theme switch also reads the themes again when its menu
  opens and when a plugin is activated or selected (the page gets the new themes and style sheet without a reload), applies a dark theme
  offered by then instead of opening the dialog, and, for an installed plugin, says why its theme is missing (not selected under
  Extension points, hidden, licence) with a button to the right place, instead of asking to install it.
- Plugins: the version shown for an active plugin (log, Plugins page, audit) is the verified manifest's, the one the store compares with
  the catalog; it was the version the plugin's code reports. The store's detail view no longer offers Update when the version on offer is
  installed. The plugin events of the runtime (loads, licence checks after an activation or at startup) are written to the audit log as
  they happen and appear in the log like every audit event; a startup licence check used to wait until the Plugins page was opened.
- Chat: in a long conversation list the footer (Delete all, the retention note) was drawn over the entries; only the list scrolls now,
  the footer stays below it, the last entry scrolls fully into view, and a title ends with an ellipsis before the rename and delete buttons.
- Plugins: a licensed plugin stayed unusable ("The plugin has not reported its licence yet.") until a licence was uploaded or the hourly
  licence pass covered it. Its licence check now runs once right after the activation (install and approval, update, startup) in the
  background, so a licence uploaded before the approval is valid at once, a plugin that needs a licence and has none says so, and a free
  plugin with a licence guard (manifest `pricing.model` `free`, for example Dark Mode) is usable without a licence.

- Indexing: leaving the page while the knowledge counts of the project status were still loading (a 6 GB index: seconds, minutes on a
  busy machine) kept that computation running to its end: SQLite statements ignore cancellation, so the counts kept the database, the disk
  and the store's statistics gate busy, and the next page that shows counts (Overview, Projects, a project page) queued behind it. The
  SQLite store now shares one computation between the requests for the same projects (the next page joins it) and interrupts it
  (`sqlite3_interrupt`) when nobody has waited for it for two seconds. Resolving the caller's permissions (a database read whenever the
  cached scope has expired, on every page) no longer runs on the circuit's dispatcher either, so a busy database never holds navigation
  or clicks.
- **A model that is loading can be cancelled** (owner report: "when a model is loading, why can I not cancel the loading?"). Before, the
  card of a loading model showed a disabled *Eject*, and an eject (also from the API) waited until the load had finished and only then
  unloaded the model; the API and the CLI had no cancel, and the load's cancellation came only from the page or request that started it.
  Now:
  - *Administration → AI models*: the *Loaded models* card and the installed model's card show **Cancel loading** while the model loads
    (also while it waits for room or for another model's load); it shows *Cancelling…* until the load has stopped. The load has its own
    cancellation: llama.cpp's progress callback stops the native load (measured with Gemma 3 4B on an RTX 5080 Laptop GPU: 0.39-0.40 s
    after the cancel on the GPU, 0.29-0.38 s on the CPU; about 1.2 s when llama.cpp still allocates its buffers before its first progress
    callback), a running GPU self-test stops and releases its GPU copy of the weights, and weights already loaded are unloaded again, so
    the model is left *Not loaded* with its memory released (process memory 3.1 GB → 0.19 GB, GPU free memory back to 15.2 GB). Questions
    that waited for the load end with *Loading the model '…' was cancelled by an administrator.* (`model-load-cancelled`) instead of
    loading it again; *Eject* (also the API's) on a model an administrator is loading cancels the load instead of waiting for it. Event *Loading cancelled by …*, audited
    `chat.model-load-cancelled` (the phase and share reached, the stop time), usage key `chat.model-load-cancelled`;
    `POST /api/v1/admin/chat/runtime/cancel-load`, `contextindex chat models cancel-load <model>`.
  - *Administration → Embedding models → Hardware*: a local model that loads shows *Loading…* with **Cancel loading**. The ONNX model now
    loads outside the provider's lock (its state stays readable while it loads), and a cancel ends the waiting calls at once (measured 7 ms
    with embeddinggemma-300m on the CPU); ONNX Runtime cannot interrupt a session's creation, so the load is abandoned and its sessions are
    disposed as soon as the creation returns (62 ms later in the measurement). Audited `embedding-profile.model-load-cancelled`, usage key
    `embedding.load-cancelled`; `POST /api/v1/admin/embedding-hardware/profiles/{id}/cancel-load`,
    `contextindex embedding hardware cancel-load <profile>`.
- System monitor → GPU: the memory values next to their bars were cut off in narrow cards ("228.0 KB o", "4.7 GB of 1"). Every "used of
  total" value is now shown in full above its bar (it moves to its own line when space is short), also in Arabic and at 390 px.
- Administration → Plugins: the *Plugin catalog* description, switch, address field and Save button, the *Extension points* description and
  warning sat flush against the card's edge (flush table sections without inner padding). They keep the section padding now
  (`ci-section-inset`); an E2E test checks every flush section on the administration, account and monitoring pages at 1200 and 390 px.

- A Blazor circuit that ends while its page is still loading, or that outlives a stopped host (disconnected circuits are kept, also across
  the restart after the first-run database choice), no longer logs `ObjectDisposedException` warnings and errors. The "What's new" state
  and the chat activity of the navigation disposed their lock under a running load (the release then threw into the layout and ended the
  circuit with an error; a chat activity started at that moment could also stay subscribed to the user's answers after the circuit ended),
  and the page title, the brand mark and the wordmark read the branding from the stopped host's disposed services while the closing page
  rendered again. The states now stop waiting when the circuit ends and return quietly, the brand components and the top bar's resource
  indicator resolve their services once when they start, and a host that has stopped is no longer reported as a failed read.
- Tests: the throttling test of the model load progress (at most about eight updates a second) no longer fails on a loaded machine; it
  ran on the wall clock from before the loading thread had started and counted the updates on the thread pool after a fixed wait. It uses
  a fake clock now and counts the updates when they are handed over.
- The selects of *Administration → Plugins → Extension points* did not save a choice (their options were not registered with the select).
- The live progress of an indexing run shows every stage all the time. The views showed only the stages working at that moment, so bars
  appeared, vanished and others appeared while a run went from stage to stage (while linking ran, only *Whole run*, *Linking* and
  *Embedding* were left). Now every stage of the pipeline has its bar in a fixed order before it starts (not started), while it works and
  after it ended (done with a check mark and how long it took, skipped, failed, or stopped when the run was cancelled or paused), also
  after the whole run: the indexing page keeps the last finished runs, the project, statistics and run pages show the last run's bars.
  The stages are stored with the run (state, count, step, duration, start and end; database migration `IndexRunStages` for SQLite and
  PostgreSQL), so the bars are still there after a restart of the server; runs recorded before show every stage as "not recorded". The
  server reports every stage from the start of a run with its final state at the end, and the HTTP API (the run detail and every run
  summary), the MCP status and the CLI (`runs show`, `--watch`) list all of them too.
- The *Indexing now* card no longer grows and shrinks while a run works: every row has a fixed height and fixed columns, longer texts end
  with an ellipsis and show in full as a tooltip, the rate, the time left and the prepared batches keep their place when they appear,
  Pause and Cancel and the percent never move, and the numbers of the head line use the same digit grouping as the stage rows
  ("47,527 / 47,527 files" instead of "47527 / 47527 files"). Checked in English, German, Arabic and Greek, on a desktop and at phone width.
- Calmer progress bars: a bar fills with the real count wherever one exists (the scan counts the files it found so far and says it is
  still discovering, writing counts the documents written of those parsed so far); work without a count shows a slow, soft pulse instead
  of a fast sweep, running bars a slow shimmer; the motion pauses in a hidden tab and stops under reduced motion.
- Linking shows what it does: "finding mentions in the documents…" (without a count), then "120,000 / 480,000 references" resolved with
  its percent and time left, instead of "0 / 1 0 % 0.0/s estimating time left…" for minutes; the vector index build says what it does
  instead of "0 / 1".
- Clearer indexing progress. Each running project is a card of its own with a coloured accent stripe, so several runs are told apart at
  a glance. The head of a card has two lines: the project with its current stage as a chip with an icon, then the labelled counters with
  icons (files, embeddings, the workers of the stages working now, errors); every stage row has its icon and its number of workers
  ("8 workers", how many are busy in the tooltip). *All running indexing* at the top adds the files, texts and workers of all runs, and
  administrators see what the server uses (CPU as the operating system's monitor shows it, the ContextIndex process, every GPU with its
  load and memory, a link to the system monitor) and, on each card, the device of the run's embedding model with its load. Hints explain
  *Whole run* (this run of this project) and *All running indexing* (every project together).
- The embedding total no longer starts small and grows while files are parsed ("14,435 / 27,293" when the run needs 490,000 texts):
  while files are still parsed, the embedding stage shows the estimated final total ("14,435 / ≈ 490,000 texts", from the texts per file
  processed so far, exact once every file is processed) and measures its bar, percent and time left against it. The embedding bar shows
  the vectors computed but not written yet as its lighter part, so it moves with every batch; the bars glide between updates instead of
  stalling and jumping, and the *Whole run* bar no longer moves backwards. Code analysis says what it analyzes now ("now: C# semantic
  model · src") and that its count is analyzer runs (each analyzer once per source folder). The CLI's run view shows the estimate and the
  workers too, and the number of workers of each stage is stored with the run.
- The dialog that appears when the connection to the server is lost (the server was stopped or restarted, or the network dropped) is
  readable again. It was the framework's default dialog: a white box whose light text came from the dark theme, nearly invisible. It is
  now part of the design system: it follows the light and the dark theme (also a theme change while the server is unreachable), speaks
  all nine UI languages with correct plural forms in the countdown ("Trying again in 5 seconds"), reads right to left in Arabic, says
  *Server unavailable* with **Retry** and **Reload page** once reconnecting stops, offers **Resume** when the server paused the session,
  and closes by itself when the connection is back. It is a real modal dialog for screen readers (each state announced once, the focus
  on the main action). The Content-Security-Policy no longer needs to allow the old dialog's inline style sheet.
- The embedding stage's total (the texts that need a vector) is counted again as soon as the file stage has stored its last chunks, so
  the stage bar, its percent and the time left use the final total right away. Before, the total was recounted only on its timer (every
  10 seconds, or 20 times as long as the last count took), so on a large project or a loaded machine, where the count is slow, the bar
  could follow a total that was too small for a long time after the file stage had finished.
- **System monitor: every GPU and NPU of every vendor.** The GPU section, the API and the CLI now list each device the operating system
  knows — an integrated GPU next to a discrete one (for example an AMD Radeon 890M next to an NVIDIA RTX 5080), several cards of any
  vendor, NPUs (AMD XDNA, Intel AI Boost, Qualcomm Hexagon) and machines with only an NPU or no GPU at all. The device list comes from
  the operating system's adapter inventory (Windows DXCore, Linux `/sys/class/drm` and `/sys/class/accel`, macOS IOKit) instead of the
  utilization sources, so a device never disappears when a counter cannot be read (before, a sample without readable Windows GPU
  counters fell back to the NVIDIA driver library alone and showed only the NVIDIA GPU), and a device without figures is shown with
  "No utilization data on this system". Utilization matches the operating system's monitor: Windows the busiest engine per adapter from
  the counters Task Manager reads, Linux the device busy share (amdgpu) or the busiest engine from the clients' engine times in
  `/proc/*/fdinfo` (Intel i915/xe and other drivers, as `intel_gpu_top`), macOS the device utilization Activity Monitor shows. The NVIDIA
  driver library is matched to its adapter by PCI address, so a GPU is never listed twice.
- Deleting a project can no longer leave its database behind. A `contextindex projects remove` of a 5.9 GB project removed the project
  but kept its database row (still marked active) and its files (.db, -wal, -shm, .schema.lock) with no way to remove them: the
  deletion ran inside the HTTP request and honoured the request's cancellation, it removed the project row first and only then deleted
  millions of rows from the project database, so a client that went away midway (the CLI process ended, a second DELETE arrived) stopped
  it after the project was gone; the audit showed two failures ("was not found", "cancelled"). Now a deletion is written to a journal
  (`ci_project_deletions`) and runs in the background, never on a request's token: it cancels the project's indexing runs, retires and
  then removes its databases (the SQLite files, or `DROP DATABASE` on PostgreSQL, instead of deleting their rows), and removes the
  project last. It is resumed at the next start when the server stopped, a repeated DELETE joins it, a failed one is retried by
  deleting again, and exactly one `project.deleted` audit entry records the outcome (who requested it and when, what was removed with
  its size). While it runs the project is hidden, cannot be changed or indexed, and its id cannot be reused. `DELETE
  /api/v1/manage/projects/{id}` waits up to `wait` seconds (default 10) and answers 204, 202 with the status (new: `GET
  .../deletion`) or 409 when it failed; the CLI sends exactly one DELETE and polls the status (`--no-wait`, `--timeout`), and
  `contextindex projects deletion <id>` shows it.
- Leftovers of earlier interrupted deletions are found and can be removed: *Administration → Database connections → Storage cleanup*,
  `contextindex storage orphans` / `orphans-remove` and `GET /api/v1/admin/storage/orphans`, `POST .../orphans/remove` list database
  rows without a project, and SQLite files and PostgreSQL databases (ci_ prefix) of this installation without a row; only names that
  this installation provably generated (the hash in the name covers the installation id) are listed, other files are never touched.
  Removal needs the typed confirmation REMOVE and is audited per database (`project.storage.orphan-removed`). A self-check at startup
  resumes unfinished deletions and notifies administrators about leftovers (`storage.cleanup_needed`).
- Creating a project never reuses a database it did not create: the file or database name skips every name that a row uses or that
  exists on disk or on the server, and an id whose earlier project still has active databases or is still being deleted is refused
  with an explanation instead of starting on the old knowledge.
- **`find_entities` returns the real implementation first:** exact class names such as `Dictionary`, `Utf8JsonReader` or `Span` ranked
  reference-assembly declarations (`src/libraries/*/ref/*.cs`), tests and constructors above the implementation, or left the type out of
  the first page. Entities are now ranked by how the name matches (same name, prefix, substring), definitions before members, the exact
  spelling, the role of the file from general path conventions (implementation before generated code, reference-assembly sources,
  samples and tests), visibility and certainty, and an entity defined in several files is located at its implementation.
- The Indexing page no longer waits for the knowledge counts of large projects. With a project of 47,000 files and half a million
  chunks it showed nothing for about 38 seconds after it was opened (the page waited on the server for every query before it was sent),
  then all sections at once; a language switch or a reload after *Refresh* took as long (32 seconds), because the new page waited for
  the same queries. Now the page is sent at once with a skeleton per section, the project status, the run history and the diagnostics
  load at the same time and each appears as soon as its own data is there (0.2 to 0.6 seconds on that installation), and the counts of
  documents, embeddings and unresolved relations fill in afterwards. While a run is active the tables refresh in the background without
  skeletons or the *Refresh* button's spinner, and the counts refresh at most every 30 seconds. The Overview, Projects, project
  statistics, Reports, project details and Operations pages are also sent at once and load their data afterwards.
- Project statistics (documents per kind with their size, relations per certainty) are read from two new covering indexes (knowledge
  schema version 3): on the project above these two counts took 15 to 40 seconds each, now 14 milliseconds and under half a second. The
  indexes are created once when a project database is opened by the new version (about half a minute on such a project, no backup copy
  needed: nothing but indexes is added; PostgreSQL needs no confirmed backup for this step either). The management database gets an
  index for warnings and errors of indexing diagnostics, which the Indexing page counted from all entries before.
- The embedding stage's progress is the real work again: its total was only the texts the prefetch had found so far (it kept growing,
  for example 16,547 → 27,293 of 490,540 texts on a large repository), so the Embedding bar and the whole run jumped to about 95 % and the
  time left said a minute for hours of work. The total is now the distinct texts without a vector of the model (an index-only count
  at the start of the stage, recounted at a measured low cost while the file stage still stores chunks); the time left is the texts
  left at a rate smoothed over the last minutes ("estimating time left…" until the rate is stable); every stage bar shows its percent
  of the real total; the whole run weights each stage by the time it really takes, and *All running indexing* weights each run by its
  real work and uses its estimate. "4 queued" now says what it means: "4 batches (≈ 768 texts) ready for the GPU" (or the CPU,
  the embedding server). The API, MCP and CLI progress carry the same totals, the stage percent, the prepared texts and their device.
- Administration → Plugins → Licenses: the empty state, the license settings fields, their note and the Save button sat flush
  against the card's edge and the empty state touched the settings heading (the section is a flush table section and the blocks used a
  padding class that does not exist outside the monitoring settings page). The table now shows the shared empty state in its empty row,
  the license settings are a section of their own with the regular padding, form grid and action row, the description uses the section's
  description style, and the table fits phone widths (expiry and seats move under the state). An E2E test checks the padding in English
  and Arabic at 1200 and 390 px.
- Stopping an answer on the chat page is audited: the stop button wrote no `chat.answer-stopped` event (only the API's stop did). Both
  now stop through the same service, which writes exactly one event per stop.
- The notifications of embedding model downloads (built-in catalog and Hugging Face; finished and failed) link to the embedding models
  (`/admin/models`) instead of the chat models (`/admin/ai-models`), in the app and in e-mail, Telegram and webhook messages.
- The hint of the AI models' *Threads* setting states what automatic means: it shows the number of threads this server uses (half of
  the logical processors as an estimate of the physical cores, all of them with 4 or fewer, at most 32; at most 4 when the whole model
  runs on the GPU). The documentation said "the number of physical cores", which the code only estimates.
- Embedding vectors of different devices were mixed in one index: a GPU that fell back to the CPU (device lost, memory needed by a chat
  model) kept writing vectors under the same model key, although 4-bit and int8 models produce measurably other vectors there. The
  vector-space guard decides now (see Added); spaces that existed before are recorded with the device their rules used.
- The vector of a text depended on the other texts of its GPU batch for int8 models (dynamic quantization, minimum cosine 0.9945): such
  devices now embed one text per call, detected with the probe texts.
- The top bar's menus close like menus should: the user menu (and every other menu: project switcher, row actions) closes on a click,
  tap or focus outside it, on Escape (the focus returns to its button) and after choosing an entry or navigating; before, it stayed open
  until its button was clicked again, because its invisible backdrop only covered the top bar. Menus, the language picker and the chat's
  model picker share one way of closing on outside clicks and Escape, and the notifications sheet also closes on a click beside it.
- Translations: Arabic counts are grammatical for every number (one and two as words, «3 دقائق», «15 دقيقةً»): minutes, seconds,
  hours, days, tokens, dimensions, chunks, layers, connections and the other counted texts now use plural forms, and service messages
  are phrased so that any number reads correctly. Arabic uses one term each for the rate limit's token bucket («دلو الرموز»), the
  key ring («حلقة المفاتيح»), the user's profile («الملف التعريفي») and remote MCP («عن بُعد · HTTP»). Italian, Spanish and Portuguese
  messages quote values with «…» like the rest of the interface, and Spanish says *descargar de memoria* for unloading embedding
  models too. The documentation quotes the new texts.
- Sections on the embedding models page (and other places that used only a size class such as `ci-stack-lg`) touched each other:
  the size classes `ci-stack-sm`, `ci-stack-xs` and `ci-stack-lg` now stack with their gap on their own too.
- Translations: the value range of a parameter in the API reference (`/api/docs`) reads correctly up to the server limit in German,
  Spanish, Italian and Portuguese; *Check target* is a verb in French, and the account status *Locked out* agrees with *Active* and
  *Disabled* in Greek. The translated API reference of the documentation site is now generated from the same translations as
  `/api/docs`.
- The connection checks of a PostgreSQL test (first-run setup, Administration → Database connections) are laid out in two aligned
  columns again: their styles were scoped to another page and did not apply, so status and check name overlapped.
- Local AI models: *Change for this model* and the other settings links on a model card look like links again instead of plain browser
  buttons (their styles did not reach elements built in code).
- MCP: a tool call that fails because of the request (unknown project, document or entity, no access, invalid, missing or ambiguous
  arguments) is no longer logged as an Error with a stack trace. Every "not found" an AI client caused appeared as an error in the
  Logs page, the log export, the alerts and the error counters. The client still gets the same message as an error result
  (`isError: true`); the server logs one Information line, and the MCP analytics count the call as failed with the status the HTTP
  API uses for the same error (400, 401, 403, 404 or 409) instead of 500. Unexpected server errors are still logged at Error with the
  stack trace.
- Tables: a long URL or token without spaces in the line under a cell's title (for example a project description) no longer widens
  its column: the projects list needed a 1,298 px window at 1200 px. Such text now wraps inside the column.
- AI models: a chat model can no longer be pinned to a GPU while GPU acceleration is off; the GPUs are listed disabled with that reason.
- Embedding models: an ONNX session is no longer disposed while a call still uses it (changing a profile or deleting a model during
  indexing); its sessions are disposed when the last call ends.

- Wide tables fit the page: at 1200 px no table is wider than the page any more (the projects list was 1,320 px wide and the
  indexing runs 1,520 px), and none scrolls sideways at 1440 px. Each table adapts to the width of its own box: less important
  columns give way (their values move under another column where they matter), long values are cut off with the full text as
  tooltip, headers wrap, and row actions become icons and then one *Actions* menu. On phones the page never scrolls sideways; a
  table scrolls inside its own box only as the last resort. A browser test checks every page with tables at 1200 and 1440 px, in
  English and Arabic.
- Portuguese: the UI is European Portuguese throughout. 110 texts, mostly the newer ones (AI chat options and phases, the model
  picker and load phases, Hugging Face search, the SearXNG guide, Administration → Database connections, Structure), used
  Brazilian forms; they now say *ficheiro*, *utilizador*, *ligação*, *base de dados*, *palavra-passe*, *definições*,
  *predefinição*, *partilhar*, *A carregar…*/*A pensar…* (instead of gerunds), the article with possessives and no *você*. A
  test fails on typical Brazilian-only words in the Portuguese resources.
- Support ContextIndex: the PayPal QR card is back by default (`Support:PayPalQrCode` is `true` in `appsettings.json`). It is a QR
  code only, without a button or link (PayPal's QR link works only in the PayPal app; in a browser it opens PayPal's wallet page),
  and has the layout of the Buy Me a Coffee and Stripe cards: the same size, icon slot, text, QR frame (the bundled image is cropped
  to the same module size), caption and an empty button row. The three cards form one even row (1200 px and wider) or are stacked
  as a whole on narrow screens instead of wrapping one card into a second row, in light and dark and right to left. A configured
  PayPal link still replaces the QR card with a button; a browser test checks that the bundled code scans to a PayPal https link.
- New project wizard: leaving the wizard while a folder path was being checked (*Checking…*) logged an `ObjectDisposedException`
  on the server; the folder row disposed the cancellation source the running check still used. The row (and the folder editor of
  the project page) now only cancels the check when it closes; the check disposes its own cancellation when it ends.
- AI models: the banner of a model that does not run on its pinned GPU no longer contradicts itself. When the pinned GPU failed to
  load and the automatic placement ran the model on another GPU, the title said "Pinned to Radeon 890M, running on RTX 5080" while
  the reason, the GPU status's text, added "it runs on the CPU". The title says where the model runs (another GPU, the CPU, or not
  loaded yet) and the reason only why the pinned GPU is not used: its own texts in all nine languages for a failed load and for a GPU
  llama.cpp cannot use.
- API reference (`/api/docs`): the authentication table of the introduction (and every other markdown table) no longer wraps one
  letter per line, in Arabic nearly every column, in English the *Method* column. Scalar gives such tables fixed column widths from
  the header row and breaks words anywhere; the new style sheet `css/api-docs.css` (same origin, no change to the
  Content-Security-Policy) sizes the columns by their content and, in Arabic, puts the headers, column lines and corners on the
  right side and keeps inline code left-to-right. Checked on a desktop and on a phone in a browser test.
- Profile: the change-password hint said that other sessions stay signed in until their cookie expires. Changing the password
  rotates the security stamp, so every session of the account (the current one included) and its OAuth tokens end within the
  session revalidation interval (1 minute by default); API keys keep working. Hint and success message say so now.
- Users & Access: after an administrator reset a password, the list kept showing *Locked out* until it was reloaded (the reset
  itself already ended the lockout); the list reloads now.
- Integrations & MCP: the local (stdio) MCP commands used `contextindex` unless the CLI was next to the web host, so a release
  archive (`web/` and `cli/` side by side) produced commands that only worked with the CLI on the PATH. The page now finds the CLI
  next to the host, in its `cli/` subfolder or in the archive's `cli/` folder and uses its full path; otherwise it keeps
  `contextindex` (the .NET tool, the container image) and says how to install the CLI.
- PostgreSQL connection checks: a server at its connection limit ("too many clients", also a role's `CONNECTION LIMIT`) or one that
  is starting up showed the server's English text, marked the sign-in as "not tested (the server could not be reached)" although
  the server answered, and the recurring check notified only "did not verify every requirement". Such servers now fail the sign-in
  check with a clear, translated explanation; "could not be reached" appears only when the server was not reached; an unclassified
  failure no longer names an exception type; the notification of the recurring check lists its reasons in the recipient's language.
  Stored reports of earlier versions still show translated texts.
- Administration → Database: the result of *Test connection* (PostgreSQL and SQLite) was English, with raw driver messages for
  failures; it is translated now and explains connection failures like the connection checks.
- Outdated texts: the AI model catalog said that all models run on the CPU (they use a Vulkan GPU when one is usable); an unused
  text and docs/CHAT.md claimed Metal on Apple Silicon (ContextIndex offloads only through Vulkan; macOS runs local models on the
  CPU); multilingual-e5-small was described as about 118 MB (the download is about 135 MB); the indexing options said one parallel
  run was recommended for SQLite while every host uses two.
- Indexing progress showed the raw phase `starting` at the beginning of a run; it has a name in every language now.
- The publisher help command printed the usage but ended with exit code `1` (`--help` was parsed as an option, so the tool saw
  no command). `--help` and `-h`, also after a command (`keygen --help`), now print the usage with exit code `0`; only a call without
  any command still ends with `1`.
- CLI `info`: the JSON lacked what `contextindex version` prints (build time, runtime, runtime identifier, plugin API), mixed
  property casing (`"Id"` next to `"installed"`) and escaped the `+` of development versions as a Unicode escape sequence. It now has `buildTime`,
  `buildTimeApproximate`, `runtime`, `runtimeIdentifier`, `pluginApi` and per model `id`, `displayName`, `installed`, all camelCase,
  with the version written as is; `info --json` is accepted (JSON stays the only format).
- CLI `projects add --folder`: the order of `ref=` and `remote=` decided the Git mode (the last one won), so
  `remote=<url>;ref=main` became a `Ref` folder on an empty path instead of a remote mirror, although the usage text and the
  `projects add` error showed the parts in a fixed (and different) order. The parts after `name=path` may now come in any order: the
  Git mode is `git=` when given, else `RemoteMirror` with `remote=`, else `Ref` with `ref=`. Unknown, duplicate or malformed parts
  and invalid `kind=`/`scope=`/`git=` values are errors that name the allowed values (a part without `=` used to crash the CLI);
  the usage text and the `projects add` error show the same specification (with `git=`), and `projects list` shows a folder's
  remote URL.
- CLI: unknown options were ignored silently (`contextindex index --project shop` indexed every project, `search q --projct x` searched
  all projects). An option a command does not have, and an option without its value (`--project` at the end, `--data` without a
  directory), now end with `error: Unknown option '--…' for '<command>'. Its options: …` (or `… needs a value.`), the usage text and
  exit code `2`.
- CLI: network errors no longer end in an unhandled exception with a stack trace. An unreachable or timed-out PostgreSQL server
  and an unreachable model download host print one `error:` line that names what could not be reached and what to check, and end
  with the new exit code `3` (retrying may help); other database errors and HTTP error statuses of a download print one line with
  exit code `2`. The usage text lists the exit codes.
- Chat settings API: the validation message of `PUT /api/v1/admin/chat/settings` called the per-question budget of retrieved
  evidence the "context budget", while the UI and the docs call it the *Evidence budget* (`contextBudgetTokens`,
  `limits.maxContextBudgetTokens`). The message, its translations (French, Spanish, Italian, Portuguese, Turkish, Greek, Arabic) and
  the chat warning about shortened passages now say "evidence budget"; the JSON names are unchanged.
- The UI language comes from the culture cookie only (*Language* picker, `/culture/set`), as documented: the request localization
  also took the browser's `Accept-Language` and `?culture=` / `?ui-culture=`, so a browser set to German showed a German UI to a
  user who never chose a language. The diagnostics package follows the cookie (its `?culture=&ui-culture=` parameters are gone).
- OAuth authorization server metadata (`/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration`): every
  client is public (PKCE, no secret), but `token_endpoint_auth_methods_supported` listed only OpenIddict's secret-based methods
  (`client_secret_post`, `private_key_jwt`, `client_secret_basic`) and not `none`. The token and revocation endpoints now advertise
  `none` only.
- `401` responses of the HTTP API and MCP always carry a `WWW-Authenticate` challenge: an unknown, expired or revoked API key
  (`X-Api-Key` or `Authorization: Bearer cix_...`) used to get a bare `401` from the API key handler; it now answers
  `Bearer realm="ContextIndex", error="invalid_token"`, and any other `401` under `/api` gets the challenge too.
- Remote MCP (`/mcp`): `DELETE` (session termination) and `GET` now answer explicitly with `405`, `Allow: POST` and a problem body
  that explains why. The endpoint is stateless Streamable HTTP without sessions, and `405` is the answer the MCP specification
  provides for servers that do not let clients terminate sessions; `GET` used to advertise `Allow: POST, DELETE`, and `DELETE` got
  an empty `405` from routing.
- HTTP API problem responses are consistent: every one has `type`, `title`, `status` and `detail`. Service validation errors
  (`Validation failed`) had no `detail` (now the first error as `field: message`), `429` responses had no `type` (now RFC 6585) and
  error statuses without a message of their own had neither; a central completion fills them for every problem the server writes.
- HTTP API and MCP rate limit: a caller was rejected after 120 requests although the limit is 240 requests per minute
  (`RemoteMcp:RequestsPerMinute`, shown under *Usage and resource budgets* and in the docs), because the token bucket's size
  (`RateLimiting:ApiBurst`) defaulted to half the per-minute limit. The bucket now holds the whole minute by default (`ApiBurst` =
  `ApiRequestsPerMinute`) and refills continuously; an explicit `ApiBurst` still wins.
- HTTP API: the `Location` header of a queued indexing run (`POST /api/v1/manage/projects/{id}/index`) pointed to
  `/api/v1/manage/runs/{id}`, which does not exist (404); it now points to `GET /api/v1/monitoring/indexing/runs/{runId}` (status,
  timings, live progress), like *retry failed files*. The `Location` of a created project, reference query and system webhook now
  answers too: new `GET /api/v1/manage/projects/{id}`, `GET /api/v1/admin/monitoring/reference-queries/{id}` and
  `GET /api/v1/admin/notifications/webhooks/{id}`.
- Counts use the singular and plural of the UI language: "1 project", "1 local branch · 1 remote" and "1 uncommitted file" instead
  of "1 projects", "1 remotes" or "file(s)", in about 150 texts and all nine languages, including Arabic with its six forms (one,
  two, 3–10, 11–99 …) and French with the singular for 0. The resources use ICU-style plural arguments
  (`{0, plural, one {# project} other {# projects}}`) with the CLDR rules of each language, also for notifications
  ([docs/LOCALIZATION.md](docs/LOCALIZATION.md#counts-and-plurals)).
- The project count in the project switcher is shown in the UI font with tabular digits; Arabic letters no longer fall apart in a
  monospace fallback font. Arabic text in other monospace elements now uses Noto Sans Arabic, so its letters join.
- Impact analysis graph: node labels show underscores and descenders (`TR_OrderLines_Stock`, `usp_CloseOrder`, `Query`) instead of
  cutting off their bottom line.
- Architecture & graph explorer table view: rows are one line high again; long names, groups, projects and paths are elided and shown
  in full in their tooltip.
- Add a project: the folder path field is about twice as wide at 1200 px. It shares its line only with the remove button (the check
  state follows below), and the folder name field moves below the path when the row is narrow.
- A Git working tree on a detached HEAD is shown as "detached HEAD" in the UI language (folder editor, worktree table, project
  switcher, Overview, search results, sources and the branch filter of the graph explorer) instead of the untranslated "(detached)".
- Source locations in the Knowledge Explorer and the other entity and relationship tables stay on one line: the middle of a long path
  is elided while the file name and lines stay visible, the full path (with scope, branch and commit) is in the tooltip, and paths
  stay left to right in Arabic. Qualified names are elided at the start, so their end stays visible.
- Wording: ContextIndex is source-available (CISAL 1.0), and our own texts now say so consistently. README, LICENSE, CONTRIBUTING
  and the docs say "not an OSI-approved license"; the model license note (*license terms beyond a standard permissive license such
  as Apache-2.0, MIT or BSD*) and the API reference's own Scalar texts were rephrased in all nine languages; the evidence button that
  opens the source file is now labelled *Open file*. Tests scan every resource value of every UI language and README, LICENSE,
  CONTRIBUTING, CHANGELOG and docs.
- An administrator's password reset under Administration → Users & Access now also ends a lockout and resets the failed sign-in
  count, like `contextindex reset-password`; it stays audited as `user.password-reset`.
- Notification quiet hours without a saved time zone (or with one the server does not know) follow the server's local time zone
  instead of UTC, and My notifications shows which time zone they are evaluated in.
- The API reference (`/api/docs`) no longer shows Scalar's developer toolbar (*Deploy .NET*, *Generate SDK*, *Developer Tools*).
- Localized UI texts: the *Database change* run trigger (storage migrations), the short descriptions of the MCP tools
  `get_project_structure`, `get_architecture_map`, `get_file_dependencies` and `get_cross_project_map` on the Developers page, the
  channel names of Reports → *Requests by channel* (and the search-quality latency per channel) instead of raw ids, and a notice when
  chat usage is cut at 200,000 answers. Tests check that every run trigger and every registered MCP tool has a text in every
  language.
- Hints name the real labels: the search-quality hint quotes the *Record search query text* setting, the first-run usage statistics
  option points to Administration → *Usage statistics*, and the Users page is titled *Users & Access* like its navigation entry.
- Documentation: the parallel indexing default is two runs on every database (`Monitoring:Budgets:MaxConcurrentIndexingRuns`), not one
  on SQLite. The Reader role hint and docs/SECURITY.md state how *Manage* grants to identity-provider groups take effect (the role now
  caps them like user and role grants, see *Security*).
- A new user can start several first conversations at once. The chat preferences of a user (the last model and *Think* choice, the
  memory for all conversations) were created with a check-then-insert, so concurrent first requests failed with `UNIQUE constraint
  failed: ci_chat_user_settings.UserId` (PostgreSQL: duplicate key). Per-user and per-key rows are now created with an atomic
  `INSERT … ON CONFLICT DO NOTHING` and then read, on SQLite and PostgreSQL; the same fix covers the notification settings of a user
  (the language picker in several tabs, a Telegram code), personal notification preferences and the protected values of plugins.
  Integration tests start many first requests of one user in parallel on both providers.
- The model cards of *Administration → AI models* no longer show nonsense values while a model loads: *Per parallel chat* showed
  "≈ 940 MB at 0 tokens" because the context is only reported once the model is loaded. It now shows the context of the settings that
  the model is being loaded with (the loaded context once it is loaded), the memory alone when no context is known, and "–" (not
  "0 B") for the memory rows before an estimate exists, keeping the stable layout of the card. bUnit tests cover every load phase.
- Durations are shown in the UI language. The compact durations ("29m 56s": *Loaded for*, *Idle*, *Unloads in* on the AI models card,
  indexing and queue times, run history, uptimes, reasoning and answer times in the chat, database change estimates, embedding
  estimates) and the latencies of monitoring, search quality, chat usage and diagnostics ("850 ms", "1.2 s") used English units in
  every language, for example in Arabic. One shared formatter now takes the units from the resources in all nine languages (Arabic
  "29 د 56 ث" with Latin digits, like every other number of the Arabic UI), and the unit suffixes of the number fields (s, ms, min,
  h, days) are localized too. Tests cover every language.
- Tests: the session revalidation of a Blazor circuit that outlives its host (disconnected circuits are kept for a while, also across
  the restart after the first-run database choice) no longer runs against the stopped host's disposed services; it logged an error
  every interval through disposed loggers (on Windows the event log provider then threw) and signed the circuit out. Overlapping alert
  evaluations (the minute timer and *Evaluate now*) no longer raise the same alert twice. Test hosts no longer write to the Windows event
  log, and load-dependent test races were removed (full-suite runs on a loaded machine).
- Live updates no longer switch the UI language and formats. Renders triggered by background events (the indexer's progress, the
  system sampler, downloads, runtime and settings changes, notifications, toasts, timers and pollers) used the culture of the thread
  that raised the event, so pages such as the home page, *Indexing*, a project, the run details, the monitoring pages, the AI chat and
  the shell (sidebar badges, notifications, toasts) flipped between the user's language and the server's (for example English text in
  the Arabic UI, *1:02 PM* instead of *13:01*), moving the layout. Every interactive component now renders such updates with the
  circuit's cultures (`CultureAwareComponentBase`, which the pages' base class and the layout use), and the thread that raised the
  event keeps its own culture (the previous fix on the AI models page changed it). bUnit and end-to-end tests drive background events
  in Arabic and German.
- The top bar wrapped onto two lines at 1280 and 1440 px on pages with a three-level breadcrumb (the graph explorer) and in long
  languages. It now stays on one line from 720 px on: the breadcrumb truncates its earlier segments first with an ellipsis (the full
  text is the tooltip) and the search field shrinks to a usable minimum, dropping its shortcut hint when narrow. On phones the
  breadcrumb is one line above the tools and the search field. An end-to-end test checks 1280, 1440 and 1920 px, Arabic and a phone.
- Local AI models: the *Loaded models* panel no longer moves while a model loads, runs and unloads. The load's progress and the chat
  slots share one row of a fixed height (the progress used to push the card down and back), the load's text stays on one line, every
  value row is shown in every state (with "–" until it is known) and the long live values (device, memory, the energy-saving countdown)
  have their own rows, so they do not wrap when they grow. The state's text keeps its room next to the badges, an instance's numbers
  (with the speed always shown) wrap by the card's width only, the memory tile has two fixed lines, the machine-load figures sit in
  columns, and numbers use tabular figures. At the top, the default model and the GPU's device, video memory and self-test use two
  columns where there is room, so they keep one line. Measured in the browser (layout-shift score of the panel during a load, idle and
  unload cycle): 0.089 → 0.001 on a desktop, 0.071 → 0.001 on a phone, 1.75 → 0.004 in Arabic. A new end-to-end test fails on a shift.
- Local AI models: live refreshes rendered the page in the culture of the thread that changed the runtime (a chat of another user, a
  background job), so the page switched its language and time format back and forth (for example *13:01* and *1:02 PM*, or English
  texts in the Arabic UI, which moved the whole panel). The page now keeps its own UI language and formats for every live refresh.
- Local AI models: a model pinned to the GPU could stay on the CPU with "This process started its runtime on the CPU; restart
  ContextIndex to use the GPU". llama.cpp's native library is chosen once per process, by the first model that loads, and a first model
  pinned to the CPU (for example loaded automatically at startup) skipped the GPU check, so the CPU build was loaded and every later GPU
  model needed a restart. The first load now always checks the GPU (guarded as before) and loads the Vulkan build whenever a usable GPU
  exists; it runs CPU-pinned models on the CPU (no GPU layers, the CPU's threads). Only *GPU acceleration: Off*, a build without the
  Vulkan backend, a GPU remembered as failing, or an earlier GPU attempt that crashed the process keep the CPU build. When the Vulkan
  build itself cannot be loaded, the reason now says so instead of asking for a restart that would not help.
- Monorepo workspaces in `packages/*` (npm, pnpm, Yarn, Lerna, Turborepo, Melos) were not indexed: the default exclusion `packages/`,
  meant for the legacy NuGet folder, hid them and their members in `get_project_structure`. It is now `**/packages/*.[0-9]*.[0-9]*/`,
  which matches only NuGet's `<Id>.<Version>` package folders (`packages/Newtonsoft.Json.13.0.1/`) at any depth — a path pattern, so
  the file system, Git working tree and Git ref connectors and the watcher decide alike. Settings defaults revision 3 replaces it in a
  stored exclusion list that is still exactly the previous default; a customized list is never changed. The chat's count of files
  in build or dependency folders follows the same rule.
- `/api/docs`: calling the search endpoint without `q` answered `400` with the developer exception page — a stack trace that also
  echoed the request headers and cookies — in Development, and with an empty body in Production. Bad input on any `/api/...` route
  is now an RFC 7807 problem with a clear message and the offending field in every environment; body-less `401`, `403`, `404` and
  `405` responses get a problem body; unexpected errors are a generic `500`. No API response contains stack traces, headers or
  cookies.
- With OAuth enabled, an `Authorization: Bearer` header without a token (an API client's empty token field) was treated as an
  invalid access token (`401`) even with a valid browser session; a blank token now counts as no credential and the session applies.

- AI chat after a language switch: the switch reloads the page, and while the new page was still starting its message box already
  accepted typing. That text was thrown away a moment later when the page became interactive, so the box was empty and *Send* stayed
  disabled. The message box now accepts typing only once the page is ready (usually a fraction of a second), and what is typed then can
  be sent. Since the language is also stored for notifications, the switch takes a little longer, which made this much more likely.
- Tests that failed now and then only in the full test run: MCP connections of the integration tests no longer fail with status 499 when
  the first request of a busy test server takes longer than the MCP client's 5-second `server/discover` probe (the in-memory test
  server reports the cancelled probe as 499 instead of a cancellation, so the client did not fall back to `initialize`; the server was
  not at fault). The circuit tests prove that nothing waits for blocked work by checking that the work is still blocked instead of
  using 2-second budgets; the project wizard tests wait until the page has finished loading before they click; the release notes page
  tests await their clicks and typing (the synchronous helpers only queued them while the page was busy marking the notes as seen)
  and wait for the stored "seen" state on the store itself (a wait tied to renders missed a late write and timed out);
  the request analytics test pins the clock of the minute buckets (its two flushes sometimes straddled a minute boundary; production
  still uses the system clock); the graph explorer performance test keeps its strict size limits and compares the median of several
  timings with its time budgets, scaled by the measured slowdown of a fixed reference workload when the whole machine is busy. The
  opt-in test with a real chat model checks the model's card in the *Loaded models* panel instead of a removed element.
- GPU self-test: the speed comparison of GPU and CPU is measured through an injectable clock (the system clock in production, unchanged
  behaviour), so its unit tests compare exact speeds instead of wall-clock timing and no longer fail sometimes under load.
- AI chat composer: after a text direction was switched with Ctrl+Shift (Windows, Chromium browsers, with a right-to-left keyboard layout
  installed), the empty composer kept it once the question was sent, so the placeholder moved to the other side and the caret blinked
  right after "Ask anything". The chosen direction now applies to the text being written; sent or left empty, the composer returns to the
  page's direction.
- AI models status: with two chats on two different models the card showed only the model loaded last with "1 running, 1 waiting", as if
  both used it - the server had one generation slot and one loaded model, so the second chat waited and the models were swapped for every
  question. Each model now has its own slots, queue and state; *Load default model* is shown only while the default model is not loaded,
  and every loaded model can be ejected on its own.
- Hugging Face results: the parameter count of repositories with draft or MTP helper models came from the helper (a 27B model showed
  "1.9B" and far too small estimates); draft, MTP and imatrix files are no longer offered as models; k-quants with vendor suffixes (`Q4_K_P`)
  get size estimates; real file sizes replace estimates once known; long file names wrap inside the card; *Files and details* opened far
  below the result list and looked like it did nothing - it now opens beside the results, and load errors are shown with *Retry*.
- Tokens per second of answers with visible thinking counted only the time after the thinking.
- Navigating away from a page could take up to ~30 seconds (e.g. leaving the project list right after a search, or going back to a
  search). A Blazor Server circuit handles its events and navigations one at a time, and page work ran on it: Microsoft.Data.Sqlite and
  EF Core on SQLite execute "async" commands synchronously, ONNX loads and runs models synchronously, so a cold search (embedding
  model load, loading a large project's vectors after the cache was evicted under memory pressure), a statistics recomputation after an
  indexing run or a Git inspection held the circuit and every click waited for it (measured on a 116,000-chunk project: 7.3 s in a
  Release build, 27.9 s in a Debug build). Page work now runs off the circuit's dispatcher (`AppComponentBase.QueryAsync`/`ExecuteAsync`,
  `WithServicesAsync`, `InBackgroundAsync`; also the notification bell, resource indicator and project switcher on every page): pages
  render their loading state at once, navigation takes ~20 ms, and leaving a page stops waiting for its work and cancels it (the work
  finishes or stops in the background and releases its per-user operation slot there). Loading a SQLite project's vectors into the
  cache is no longer abandoned when the query that started it is cancelled (leaving the search page, a federated query timeout): it
  completes on its own connection for the next search instead of starting from scratch.
- Cancelled SQLite searches kept running: Microsoft.Data.Sqlite checks the cancellation token only before a statement starts, so a
  cancelled keyword, vector or entity query scanned a large index to its end. Search reads now interrupt their running statement
  (`sqlite3_interrupt`) when cancelled and report a cancellation; an abandoned search stops within ~0.1-0.3 s.
- System monitor CPU did not match Task Manager on Windows: it used the clock-scaled `% Processor Utility` capped at 100 % (a busy
  turbo-boosted machine showed 100 % while Task Manager showed 84 %; per logical processor almost all cores at 100 %). Since the May 2025
  update Task Manager shows the busy share of processor *time* on its Processes, Performance and Users pages; ContextIndex now reports
  the same in total (`GetSystemTimes`) and per logical processor (`% Processor Time`), and the ContextIndex process share uses the same
  denominator, so *ContextIndex + other programs = whole computer*. Measured against Task Manager's displayed value (read by OCR at
  the same instants, 4 runs): mean error 6–10 points instead of 19–29, never stuck at 100 % (docs/OBSERVABILITY.md).
- Section links of the System monitor (and every other in-page link, e.g. *Skip to content*) navigated to the home page: with
  `<base href="/">` a bare `#cpu` resolved to `/#cpu`. In-page links now scroll to the section, record the fragment in the history and
  move the focus to the section heading.

- Switching the UI language in the chat keeps the current conversation (and an unsent question) instead of opening a new chat.
- PostgreSQL keyword search ranked by frequent words and was slow on large projects: `ts_rank_cd` over the OR of all query terms
  weighted "the" like "passport" and had to rank every chunk that contained any query word (68,700 chunks: keyword Recall@10 2 %
  instead of SQLite's 58 %, p95 4.6 s, hybrid p95 4.0 s, connection-pool timeouts under load). Terms are now weighted with their
  inverse document frequency (planner statistics of the `tsv` column), each term's `ts_rank` is length-normalized like BM25 and
  only chunks containing one of the rarer terms are ranked: keyword Recall@10 51 %, p95 0.12 s; hybrid Recall@10 equal to SQLite.
- PostgreSQL semantic search lost recall in the HNSW scan (`hnsw.ef_search = 100`: semantic Recall@10 55.6 % against 60.0 % for the
  exact scan and SQLite on the same project); it now uses 400 (≈ 20 ms per query on 68,700 vectors).
- PostgreSQL project pages recomputed the project statistics and the pending-embedding count on every request (about 120 ms and
  100 ms on 68,700 chunks); both are cached per knowledge generation like on SQLite (Overview 317 → 122 ms, project API 125 → 4 ms).

- Cross-project keyword and hybrid ranking with several SQLite project databases: since the per-project databases, keyword hits of
  different databases were merged by their raw BM25 scores, although FTS5 computes the IDF of each term from its own database only.
  Terms that are common in a small project (IDF near zero there) but rare overall made that project's best matches lose against
  weak matches of a large project (retrieval-quality gate: hybrid MRR@10 0.6683 instead of 0.6874). Searches over several
  databases of one engine now re-score the hits with corpus-wide term counts and average chunk length before merging (SQLite: the
  scores of one shared FTS5 index exactly — the gate ranks all 111 queries as before the per-project databases again; PostgreSQL
  likewise for its IDF-weighted ranking); single-project searches are unchanged.

- High CPU use, a hanging sign-in and very slow pages with large projects (SQLite): the embedding count of the project statistics
  (dashboard, projects, project page, reports, monitoring, alert evaluation every minute) joined the embeddings on the text hash
  alone, which SQLite executed as a scan of all embeddings for every chunk — hours of CPU per request on a project with 100 000
  chunks, not cancellable, and a new stuck query (one more busy processor) with every page visit. The count now uses the unique
  (model, text hash) index (≈0.1 s instead of hours on a 1.4 GB database), the statistics queries were merged, and results are
  cached per database until the next write (concurrent requests compute them once).
- The SQLite write-ahead log of a project no longer keeps its high-water mark (it grew to ~500 MB behind the stuck read
  transactions above): it is truncated to 64 MB after checkpoints (`journal_size_limit`).
- The project page and *Administration → AI models* counted the chunks without a vector once per model on every load (one scan of
  all chunks each); the counts are cached per database until the next write (project page of a 117,000-chunk project: 1.4 s →
  0.2 s until interactive).
- Leaving a page while Git was still inspecting a working tree killed the whole process tree, which walks every process of the
  system and threw hundreds of "access denied" exceptions per call (slow under a debugger); local Git commands now stop only the
  Git process.
- The administrators' update entry in the notification bell named the first version found until the next restart; a newer release now
  replaces it.

### Security

- API keys stay read-only unless created with the `write` or `admin` scope. Scopes apply only on the HTTP API (never on MCP), never exceed
  the owner's current rights (a demoted administrator's admin key loses administration at once), and never reach the account's own
  credentials (password, recovery codes, sign-in methods stay browser-only). Only `admin` keys may create keys, never with more scopes
  than they have. Every refused administrative request is audited as before.
- **Every change is audited** (docs/SECURITY.md#audit), not only security events and a few settings: projects, folders and indexing
  runs (queued, cancelled and finished, also by the scheduler, the watcher and the CLI), chat conversations, consent decisions, model
  selection, ratings and memory changes (never their text), personal notification settings, Telegram links and test messages,
  notification acknowledgements and failed deliveries, model verification and profile tests, database connection tests, schema
  upgrades and backups, alert and search-quality evaluations, and the daily retention cleanup. Security-relevant reads are audited too:
  the exports of the audit log, request analytics, indexing logs, chat memory, chat usage and analytics, and the summary reports.
  Each entry records who (user name and id, the API key or OAuth client, `system`, or `cli:<operating-system user>`), when (UTC), the
  channel (`ui`, `api`, `mcp`, `cli`, `system`) and client address, the action and target, old → new values with secrets masked, and the
  result with the reason of a failure. Refused administrative requests are audited as `access.denied`; changes of users, grants, OAuth
  clients, projects, notification settings, webhooks, chat conversations and the default project database now record old → new values.
- **Audit coverage guard:** a test enumerates every endpoint of the running application and fails when a state-changing endpoint is neither
  audited (`.Audited("area.action")`, which also records refused and failed requests the service did not audit itself) nor on an
  allow-list with its reason; it also checks the MCP tools (read-only), the CLI commands and that every action written in the code is in
  the catalog that docs/SECURITY.md lists.
- **Audit log page and API:** filters by actor, action, area, channel, target and time (UTC days), old → new values shown as such, and an
  export as CSV or JSON (`GET /api/v1/admin/audit/export`, audited as `audit.exported`); `GET /api/v1/admin/audit` takes the same filters.
- **Audit entries are kept forever by default.** The daily maintenance deleted them after 365 days; now `AuditRetentionDays` is 0 (keep)
  and upgraded installations keep their entries too. Turning the deletion on, or shortening it, needs a second confirmation (a dialog;
  `confirmAuditCleanup=true` in the API), and every cleanup is audited (`audit.purged`).
- Audit actions are named `area.action` in the past tense: `logout` is now `login.signed-out`, and `chat.gpu-retry`,
  `chat.web-search-test`, `chat.remote-endpoints-consent`, `chat.web-search-consent`, `embedding-profile.reembed`,
  `monitoring.retention-run`, `chat.model-placement-strategy`, `chat.model-placement-fallback` and `chat.model-device-pin-fallback`
  end in `-retried`, `-tested`, `-consented`, `-reembed-queued`, `-retention-completed`, `-strategy-changed` and `-fell-back`. The
  password recovery action `user.recovery_code_used` is written `user.recovery-code-used`. Older
  entries keep their names; the filters find both.

- **Release integrity without paid code signing** (docs/VERIFY-DOWNLOAD.md, docs/RELEASING.md "Checksums and signatures"). Every
  release attaches `SHA256SUMS.txt` (the SHA-256 of every archive, `.nupkg` package and SBOM) and `SHA256SUMS.txt.sigstore.json`, a
  keyless Sigstore signature of it made with the Release pipeline's GitHub OIDC identity (cosign, no key to keep); the container image
  is signed by digest. Users verify with `cosign verify-blob` / `cosign verify` and the exact identity: `.github/workflows/release.yml`
  of this repository started from `main`, `release/X.Y` or a prerelease tag, issuer `https://token.actions.githubusercontent.com`.
  The pipeline verifies both signatures in the same run right after signing (a broken signature fails the release), and
  `scripts/release/check-checksums.py` checks that the checksum file lists exactly the attached files with matching hashes and that
  the release is complete: in the test stage, again before publishing, on the draft release's downloaded assets before it is published,
  and on the beta before a promotion (which also verifies the beta's signatures). The checksum file is signed in the test stage, so a
  dry run signs and verifies it too; only attestations, the image signature, the tag and the release need publishing. That job gets
  `id-token: write` and nothing else; `scripts/ci/check-workflows.py` allows this only for a test-stage job in the environment `test`
  that uses no secrets and verifies what it signs, and now also refuses write permissions at the top level of `release.yml`
  (`scripts/ci/test-check-workflows.py`: 11 new refusal cases). The new page *Verify a download* explains the Windows SmartScreen and
  macOS Gatekeeper warnings for the unsigned archives and how to continue safely, the checksum commands for PowerShell, macOS and
  Linux, and the notes for the .NET tool and the Docker image.
- **A user's role now caps every project grant, also *Manage* grants to identity-provider groups.** Until now a *Manage* grant to an
  external group made every member of the group a manager of the project, Readers included. Now the role is the ceiling of all grants
  (to the user, to a role and to a group) in the access resolver that the HTTP API, MCP and the UI use: Maintainers and Administrators
  manage, and for a Reader a *Manage* grant counts as *Read*. Administration → Users & Access shows the effective level of each grant
  a role caps and why, notes on a group's *Manage* grant that only members whose role allows it manage, and warns in the grant form;
  `GET /api/v1/admin/permissions` adds `effectiveLevel`, `ceiling` and `ceilingRole`, and demoting a user records their capped
  *Manage* grants in the audit log. **Who is affected on upgrade:** members of an identity-provider group with a *Manage* grant whose
  own role is Reader (users signed in with company SSO who are not in a configured maintainer or administrator group). They keep read
  access to those projects but can no longer change settings, folders or exclusions or start indexing there. No data migration is
  needed (permissions are computed at access time, no grant is changed). **To restore management** for such a user, make their role
  Maintainer and keep the *Manage* grant (to the group or directly to the user): company sign-in accounts take their role from the
  identity-provider groups at every sign-in, so add the person to a group listed in `ContextIndex:Oidc:MaintainerGroups` (or list
  their group there); local accounts are changed under Administration → Users & Access. A direct *Manage* grant to a Reader is capped
  the same way and does not restore management on its own. Administrators always manage every project, and the last enabled
  administrator cannot be disabled, demoted or deleted, so no project is left without someone who can manage it.

- Global search: the *Plugins* group offers only plugins that are approved and trusted, i.e. in effect from an approved, unchanged
  package (active, or approved and waiting for a restart; database or configuration approval). Before, every database approval that
  was not revoked was listed, also when its package had changed, failed to load, was removed or was never activated. The *Models* group
  no longer depends on the UI to hide the model inventory: administrators get every installed chat and embedding model, other
  signed-in users only the chat models they may choose in the chat (the default model, the activated models and the models of projects
  they can read, while the chat is allowed and enabled, installed or with an enabled endpoint), by display name only (no file names,
  sizes or repositories), opening the chat; API keys get none. Both rules are enforced in `QuickSearchService` on the server.
- Workflow policy: the contributor agreement check (`cla.yml`) is the only workflow allowed to use `pull_request_target`, and only
  while it cannot fetch or run pull request code (one pinned `contributor-assistant/github-action` step, no checkout, no `run:`
  steps, no reference to the pull request's head, no `contents: write`). `scripts/ci/check-workflows.py` enforces it and
  `scripts/ci/test-check-workflows.py` (CI) proves that each forbidden change fails ([docs/RELEASING.md](docs/RELEASING.md#contributor-agreement-check)).
- Chat: the `read_file` tool reads a file from disk only when an index run of its folder would include it: never secret-like files
  (keys, credentials, Terraform state, `local.settings.json`, anything in `.ssh`, `.aws`, `.azure`, `.kube`, `.gnupg` or `.m2`), never
  files the folder's file types, exclusion patterns or the global exclusions leave out, and never files ignored by `.gitignore` when
  the folder respects it.
- Indexing status: run errors, summaries and diagnostic messages are shown without server paths to callers who cannot manage the
  project (HTTP API, MCP `get_indexing_status`, web UI). `/api/v1/manage/runs` and `/api/v1/manage/runs/diagnostics` list only
  projects the caller can manage.
- Webhooks: personal webhooks never reach internal addresses, even when internal targets are allowed for system webhooks, and their
  delivery errors no longer include response text. Link-local addresses (169.254.0.0/16, fe80::/10) are never connected to; 6to4,
  Teredo and 192.88.99.0/24 addresses are no longer treated as public by any outbound connection.
- Project folders: the Git ref, the kind (without an extension list), the knowledge scope and the `.gitignore` setting are
  administrator-only, like the path and the file types. Git refs outside branch, tag and commit history (stash, notes, bisect,
  `FETCH_HEAD`, ...) are refused.
- Source folders: paths are compared case-insensitively on Windows and macOS, Windows short (8.3) names are expanded, paths with
  `:` after the drive or wildcard characters are refused, and the backup directory, certificate files, a SQLite database directory
  outside the data directory and the program directory are protected like the data directory.
- Source connectors check a scanned file again when they open it: a file or folder replaced by a link, or a file that grew beyond
  the size limit, between the scan and the read is not read. The check uses the real path of the opened file on Windows, Linux and
  macOS (`fcntl(F_GETPATH)`, compared with the folder's real path from the same query).
- YAML build manifests are parsed with a 1 MB size limit and a budget of 50,000 values, so nested aliases cannot exhaust the server.
- Outbound connections: chat web page fetches always connect directly (never through an HTTP proxy, so the public-address check
  sees the real server); embedding model downloads follow redirects only to the mirror itself or to the allowed HTTPS download
  hosts on public addresses; Telegram Bot API calls and webhook posts are never recorded in OpenTelemetry traces.
- Linux and macOS: the data directory and the key ring directory are readable by the service account only (mode 0700).
- Company sign-in (OIDC): sessions end after an absolute lifetime (`ContextIndex:Oidc:MaxSessionLifetime`, default 24 hours), also
  while in use. External accounts are identified by issuer and subject; existing accounts are bound to the configured issuer on their
  next sign-in.
- Content-Security-Policy: scripts only from the server itself or with the per-response nonce (no `'unsafe-inline'`), connections
  only to the server itself and its own WebSocket. The HTML summary report is served in a sandbox.
- Content-Security-Policy for styles: style elements only from the server itself or with the per-response nonce
  (`style-src-elem`, no `'unsafe-inline'`), so injected `<style>` markup is blocked; Blazor's reconnection dialog is allowed by the
  hash of its style sheet, the API reference gives its style elements the nonce, and the graph explorer no longer inserts one.
  Style attributes (dynamic widths and positions) stay allowed (`style-src-attr 'unsafe-inline'`); `style-src 'self' 'unsafe-inline'`
  remains only as the fallback of browsers without the two directives. The HTML summary report and the diagnostics report allow
  only their own style sheet, by hash.
- OAuth: in central mode the authorization server needs `ContextIndex:PublicBaseUrl` (or explicit `AllowedHosts`); without it the
  OAuth endpoints answer 503 and a warning is logged at startup, instead of deriving the issuer from the request. With a public base
  URL every endpoint of the discovery document uses it. Self-registered (dynamic) clients always show the consent page and no longer
  widen the sign-in page's form targets.
- First-run setup: the setup token is skipped only in local mode for direct requests from the same machine, for the database step
  too; in central mode it is always required. The setup page shows only known error messages.
- Accounts: wrong current passwords of password changes are limited to 5 in 15 minutes per account; signing in with an unknown user
  name takes as long as with a known one.
- The stored OpenAI-compatible API key is removed when its endpoint moves to another server and has to be entered again.
- With `ContextIndex:Plugins:Signing:RequireTrustedSignature`, plugins copied into the plugins folder by hand cannot be approved
  unless a trusted publisher signed them.
- Documents of disabled projects can no longer be read by document id.
- `compose.postgres.yaml` pins the pgvector image by digest.
- Docker with PostgreSQL: ContextIndex no longer connects as the PostgreSQL superuser. On a new volume the Compose overlays run
  `docker/postgres/initdb/10-contextindex.sh` once, as the superuser `postgres`: it creates the application role `contextindex`
  (`LOGIN CREATEDB`, no superuser, password `CONTEXTINDEX_DB_PASSWORD`), the management database owned by it and pgvector in
  `template1` and in the management database (optionally a runtime role without `CREATEDB`). The superuser has its own password,
  `CONTEXTINDEX_DB_SUPERUSER_PASSWORD`, now required in `.env` and never used by ContextIndex. The health check waits until the
  initialization has finished. Existing deployments add `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` to `.env` (on an existing volume it is
  only read when a volume is initialized; use the current `CONTEXTINDEX_DB_PASSWORD`) and keep working as before; docs/UPGRADING.md
  shows how to switch such a volume to an application role (`docker/postgres/transfer-ownership.sql`).
