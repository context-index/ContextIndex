# Video index

<!-- Generated from videos.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

7 compositions in 1 project(s), 9 language outputs (0 valid, 9 outdated, 0 missing).

- Project `remotion`: renderer `remotion` 4.0.546, `tools/media/remotion/` (entry `src/index.ts`). Remotion licence: free for individuals and for-profit organisations of up to 3 people; larger organisations need a Company License (tools/media/README.md).

| Id | Title | Kind | Languages | Size | Duration | Screenshots | Recreated components | Outputs |
|---|---|---|---|---|---|---|---|---|
| `intro-animated` | ContextIndex intro (animated) | product intro | en | 1920×1080 @ 30 | 64.1 s | `overview/page`, `system-monitor/page`, `indexing/page`, `search/page`, `graph/knowledge`, `impact/page`, `chat/page`, `developers/page`, `embeddings/hardware` | IndexProgressView, ChatAnswer, ChatSources, ModelWarmupMeter | en: outdated |
| `intro-footage` | ContextIndex intro (recorded) | product intro | en | 1920×1080 @ 30 | 63.7 s | – | – | en: outdated |
| `intro-narrated` | ContextIndex intro v2 (narrated, Kokoro) | product intro | en | 1920×1080 @ 30 | 50 s | `overview/page`, `system-monitor/page`, `search/page`, `ai-models/status`, `chat/page` | ChatAnswer | en: outdated |
| `intro-tour` | ContextIndex intro tour (narrated, about 1.7 minutes) | product intro | en | 1920×1080 @ 30 | 102.7 s | `projects/list`, `projects/wizard-sources`, `indexing/run`, `search/page`, `search/filters`, `graph/knowledge`, `explorer/entity`, `impact/page`, `impact/report`, `chat/page`, `chat/answer`, `ai-models/status`, `ai-models/card-loading`, `ai-models/card-idle`, `developers/page`, `users/page`, `audit/page` | – | en: outdated |
| `feature-clip` | Feature clip: Overview (multilingual) | feature explanation | en, de, ar | 1920×1080 @ 30 | 10 s | `overview/page`, `overview/health` | – | ar: outdated, de: outdated, en: outdated |
| `tutorial-load-chat-model` | Tutorial: how to load a chat model | tutorial | en | 1920×1080 @ 30 | 74.6 s | – | ModelDeviceSelect: the device list of its native <select> | en: outdated |
| `intro-v5` | ContextIndex intro v5 · Connect your coding assistant through MCP | product intro | en | 1920×1080 @ 30 | 108.3 s | `developers/page`, `indexing/run`, `search/page`, `explorer/entity`, `ai-models/status`, `ai-models/card-loading`, `ai-models/card-idle`, `chat/page`, `chat/answer` | IndexProgressView, SearchPage, EntityPage, ModelWarmupMeter, ModelLoadProgressBar, ModelRuntimePanel, ChatAnswer, ChatSources | en: outdated |

## intro-animated: ContextIndex intro (animated)

About 64 s: the real UI captures animated in a browser window with brand motion, the v4 script and the Jesse voice-over. No burned-in narration text.

- Composition `IntroAnimated` of project `remotion`, entry `tools/media/remotion/src/compositions/intro-animated/index.tsx`, inputs in `public/intro-animated`.
- Render: h264 CRF 18, voice `voice.wav` muxed after a muted render; output `contextindex-intro-animated.{lang}.mp4`.
- Source files (29): `tools/media/remotion/package-lock.json`, `tools/media/remotion/package.json`, `tools/media/remotion/remotion.config.ts`, `tools/media/remotion/src/compositions/intro-animated/Intro.tsx`, `tools/media/remotion/src/compositions/intro-animated/components/Motion.tsx`, `tools/media/remotion/src/compositions/intro-animated/components/Stage.tsx`, `tools/media/remotion/src/compositions/intro-animated/index.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Chat.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/EndCard.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Graph.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Hardware.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Impact.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Indexing.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Mcp.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Opening.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Overview.tsx`, `tools/media/remotion/src/compositions/intro-animated/scenes/Search.tsx`, `tools/media/remotion/src/compositions/intro-animated/timeline.json`, `tools/media/remotion/src/shared/anim.ts`, `tools/media/remotion/src/shared/brand.ts`, `tools/media/remotion/src/shared/components/Backdrop.tsx`, `tools/media/remotion/src/shared/components/Brand.tsx`, `tools/media/remotion/src/shared/components/Caption.tsx`, `tools/media/remotion/src/shared/components/Pace.tsx`, `tools/media/remotion/src/shared/components/Scene.tsx`, `tools/media/remotion/src/shared/components/Window.tsx`, `tools/media/remotion/src/shared/fonts.ts`, `tools/media/remotion/src/shared/theme.ts`, `tools/media/remotion/tsconfig.json`.
- Narration: ElevenLabs "Jesse" (4N8zjn9tVNuDEBFWVHAq), eleven_multilingual_v2, stability 0.5, similarity 0.75, style 0, speaker boost, speed 1.0, levelled to -16 LUFS; text `tools/media/remotion/narration/intro-animated/NARRATION.md`, `tools/media/remotion/narration/intro-animated/narration.json`; voices and settings: voice-over/README.md of the private repository context-index/ContextIndex-Media-Production.
- Notes: Imported from the scratchpad project media-intro-v5 (render of 2026-11-25); the import only moved shared code to src/shared and renamed the composition.

| Scene | Screenshots | Footage / audio | Components |
|---|---|---|---|
| opening: Opening (brand lockup, A6 Assemble) |  |  |  |
| overview: 01 Dashboard | `overview/page` (en.light, raw-capture (crop 0,0,2400,2700)), `system-monitor/page` (en.light, raw-capture (crop 0,0,2400,1500)) |  |  |
| indexing: 02 Indexing | `indexing/page` (en.light, raw-capture (crop 0,0,2400,1900)) |  | IndexProgressView (recreated) |
| search: 03 Search | `search/page` (en.light, raw-capture (crop 0,0,2400,2600)) |  |  |
| graph: 04 Knowledge graph | `graph/knowledge` (en.light, raw-capture (crop 0,0,2400,3000)) |  |  |
| impact: 05 Impact analysis | `impact/page` (en.light, raw-capture (crop 0,0,2400,2494)) |  |  |
| chat: 06 AI chat | `chat/page` (en.light, raw-capture (crop 0,0,2400,1800)) |  | ChatAnswer (recreated), ChatSources (recreated) |
| mcp: 07 MCP | `developers/page` (en.light, raw-capture (crop 0,0,2400,3300)) |  |  |
| hardware: 08 Hardware | `embeddings/hardware` (en.light, raw-capture (crop 0,0,2400,1900)) |  | ModelWarmupMeter (recreated) |
| end: End card |  |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| en | `contextindex-intro-animated.en.mp4` | outdated (changed: inputs, ui; screenshots not valid: overview/page en.light, system-monitor/page en.light, indexing/page en.light, search/page en.light, graph/knowledge en.light, impact/page en.light, chat/page en.light, developers/page en.light, embeddings/hardware en.light) | `781ed613b133…` | 2026-11-25 | local, not yet a release asset: C:\Users\husam\Videos\ContextIndex\intro-v4\contextindex-intro-animated.mp4 |

## intro-footage: ContextIndex intro (recorded)

About 64 s: screencast footage of the running app (CDP screencast, recorder/), centred, with the Jesse voice-over.

- Composition `IntroFootage` of project `remotion`, entry `tools/media/remotion/src/compositions/intro-footage/index.tsx`, inputs in `public/intro-footage`.
- Render: h264 CRF 18, voice `voice.wav` muxed after a muted render; output `contextindex-intro.{lang}.mp4`.
- Source files (7): `tools/media/remotion/package-lock.json`, `tools/media/remotion/package.json`, `tools/media/remotion/remotion.config.ts`, `tools/media/remotion/src/compositions/intro-footage/Intro.tsx`, `tools/media/remotion/src/compositions/intro-footage/index.tsx`, `tools/media/remotion/src/compositions/intro-footage/timeline.json`, `tools/media/remotion/tsconfig.json`.
- Narration: ElevenLabs "Jesse" (4N8zjn9tVNuDEBFWVHAq), eleven_multilingual_v2, stability 0.5, similarity 0.75, style 0, speaker boost, speed 1.0, levelled to -16 LUFS; text `tools/media/remotion/narration/intro-footage/NARRATION.md`, `tools/media/remotion/narration/intro-footage/narration.json`; voices and settings: voice-over/README.md of the private repository context-index/ContextIndex-Media-Production.
- Notes: Imported from the scratchpad project media-intro-v4. Footage shows the pages at the time of recording: a change to a recorded page marks the video outdated (record the clip again with recorder/).

| Scene | Screenshots | Footage / audio | Components |
|---|---|---|---|
| opening: Opening (lockup) |  |  |  |
| overview: overview (/) |  | `clips/overview.mp4` | Home, MainLayout (top bar, sidebar) |
| indexing: indexing (/indexing) |  | `clips/indexing.mp4` | IndexingPage, MainLayout (top bar, sidebar) |
| search: search (/search) |  | `clips/search.mp4` | SearchPage, MainLayout (top bar, sidebar) |
| graph: graph (/graph/architecture) |  | `clips/graph.mp4` | GraphExplorerPage, MainLayout (top bar, sidebar) |
| impact: impact (/impact) |  | `clips/impact.mp4` | ImpactPage, MainLayout (top bar, sidebar) |
| chat: chat (/chat) |  | `clips/chat.mp4` | ChatPage, MainLayout (top bar, sidebar) |
| mcp: mcp (/developers) |  | `clips/mcp.mp4` | DevelopersPage, MainLayout (top bar, sidebar) |
| hardware: hardware (/admin/models) |  | `clips/hardware.mp4` | ModelsPage, MainLayout (top bar, sidebar) |
| close: End card (lockup) |  |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| en | `contextindex-intro.en.mp4` | outdated (changed: ui) | `76fba1cc3a54…` | 2026-11-25 | local, not yet a release asset: C:\Users\husam\Videos\ContextIndex\intro-v4\contextindex-intro.mp4 |

## intro-narrated: ContextIndex intro v2 (narrated, Kokoro)

About 50 s: animated real UI captures with a caption column and the Kokoro voice-over; a second composition burns in the subtitles.

- Composition `IntroNarrated` of project `remotion`, entry `tools/media/remotion/src/compositions/intro-narrated/index.tsx`, inputs in `public/intro-narrated`.
- Render: h264 CRF 18; output `contextindex-intro-v2.{lang}.mp4`.
- Source files (25): `tools/media/remotion/package-lock.json`, `tools/media/remotion/package.json`, `tools/media/remotion/remotion.config.ts`, `tools/media/remotion/src/compositions/intro-narrated/Intro.tsx`, `tools/media/remotion/src/compositions/intro-narrated/components/Motion.tsx`, `tools/media/remotion/src/compositions/intro-narrated/components/Subtitles.tsx`, `tools/media/remotion/src/compositions/intro-narrated/index.tsx`, `tools/media/remotion/src/compositions/intro-narrated/scenes/Chat.tsx`, `tools/media/remotion/src/compositions/intro-narrated/scenes/EndCard.tsx`, `tools/media/remotion/src/compositions/intro-narrated/scenes/Models.tsx`, `tools/media/remotion/src/compositions/intro-narrated/scenes/Opening.tsx`, `tools/media/remotion/src/compositions/intro-narrated/scenes/Overview.tsx`, `tools/media/remotion/src/compositions/intro-narrated/scenes/Search.tsx`, `tools/media/remotion/src/compositions/intro-narrated/timeline.json`, `tools/media/remotion/src/shared/anim.ts`, `tools/media/remotion/src/shared/brand.ts`, `tools/media/remotion/src/shared/components/Backdrop.tsx`, `tools/media/remotion/src/shared/components/Brand.tsx`, `tools/media/remotion/src/shared/components/Caption.tsx`, `tools/media/remotion/src/shared/components/Pace.tsx`, `tools/media/remotion/src/shared/components/Scene.tsx`, `tools/media/remotion/src/shared/components/Window.tsx`, `tools/media/remotion/src/shared/fonts.ts`, `tools/media/remotion/src/shared/theme.ts`, `tools/media/remotion/tsconfig.json`.
- Narration: Kokoro (local text to speech, scripts/intro-narrated/narrate.py); text `tools/media/remotion/narration/intro-narrated/NARRATION.md`, `tools/media/remotion/narration/intro-narrated/narration.json`.
- Notes: Imported from the scratchpad project media-intro-v2; superseded by intro-animated and kept for reference.

| Scene | Screenshots | Footage / audio | Components |
|---|---|---|---|
| opening: Opening |  |  |  |
| overview: Overview | `overview/page` (en.light, raw-capture (crop 0,0,2400,2300)), `system-monitor/page` (en.light, raw-capture (crop 0,0,2400,1500)) |  |  |
| search: Search | `search/page` (en.light, raw-capture (crop 0,0,2400,2160)) |  |  |
| models: Local AI models | `ai-models/status` (en.light, raw-capture (crop 0,0,2400,2362)) |  |  |
| chat: AI chat | `chat/page` (en.light, raw-capture (crop 0,0,2400,1800)) |  | ChatAnswer (recreated) |
| end: End card |  |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| en | `contextindex-intro-v2.en.mp4` | outdated (changed: inputs, ui; screenshots not valid: overview/page en.light, system-monitor/page en.light, search/page en.light, ai-models/status en.light, chat/page en.light) | `ae9ac99d975b…` | 2026-11-24 | local, not yet a release asset: C:\Users\husam\AppData\Local\Temp\claude\b16908465ce11c49\aa05190e-40aa-4c48-b196-482db55ba222\scratchpad\media-intro-v2\renders\v2\contextindex-intro-v2.mp4 |

## intro-tour: ContextIndex intro tour (narrated, about 1.7 minutes)

About 1.7 minutes in the style of intro v2: fresh captures of the current build in the dark theme, animated in a tilted browser window with detail cards and brand motion; built-in features only; narrated. No burned-in narration text.

- Composition `IntroTour` of project `remotion`, entry `tools/media/remotion/src/compositions/intro-tour/index.tsx`, inputs in `public/intro-tour`.
- Render: h264 CRF 18, voice `voice.wav` muxed after a muted render; output `contextindex-intro-tour.{lang}.mp4`.
- Source files (29): `tools/media/remotion/package-lock.json`, `tools/media/remotion/package.json`, `tools/media/remotion/remotion.config.ts`, `tools/media/remotion/src/compositions/intro-tour/Intro.tsx`, `tools/media/remotion/src/compositions/intro-tour/components/Motion.tsx`, `tools/media/remotion/src/compositions/intro-tour/components/Tour.tsx`, `tools/media/remotion/src/compositions/intro-tour/index.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/Agents.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/Chat.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/EndCard.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/Graph.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/Impact.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/Models.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/Opening.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/Search.tsx`, `tools/media/remotion/src/compositions/intro-tour/scenes/Sources.tsx`, `tools/media/remotion/src/compositions/intro-tour/shots.ts`, `tools/media/remotion/src/compositions/intro-tour/timeline.json`, `tools/media/remotion/src/shared/anim.ts`, `tools/media/remotion/src/shared/brand.ts`, `tools/media/remotion/src/shared/components/Backdrop.tsx`, `tools/media/remotion/src/shared/components/Brand.tsx`, `tools/media/remotion/src/shared/components/Caption.tsx`, `tools/media/remotion/src/shared/components/Pace.tsx`, `tools/media/remotion/src/shared/components/Scene.tsx`, `tools/media/remotion/src/shared/components/Window.tsx`, `tools/media/remotion/src/shared/fonts.ts`, `tools/media/remotion/src/shared/theme.ts`, `tools/media/remotion/tsconfig.json`.
- Narration: ElevenLabs "Jesse – Elearning" (4N8zjn9tVNuDEBFWVHAq), eleven_multilingual_v2, stability 0.5, similarity 0.75, style 0, speaker boost, speed 1.0, levelled to -16 LUFS; text `tools/media/remotion/narration/intro-tour/NARRATION.md`, `tools/media/remotion/narration/intro-tour/narration.json`, `tools/media/remotion/narration/intro-tour/STORYBOARD.md`; scripts/intro-tour/eleven.py (one take per line), scripts/intro-tour/build-timeline.py (track and timeline).
- Notes: Approved by the owner on 2026-11-28: English, dark theme, voice Jesse, 1:43 (102.7 s). Captures taken for this video from the current build in the dark theme (CONTEXTINDEX_DOCS_EVERY_THEME=1 tools/showcase --scenario docs --langs en --themes dark, steps models, admin and workspace); every page cropped to its content area. Built-in features only; the dark theme (Dark Mode plugin, free) accepted by the owner on 2026-11-28. The screenshots are tracked through their light variants.

| Scene | Screenshots | Footage / audio | Components |
|---|---|---|---|
| opening: Opening (brand lockup, A6 Assemble) |  |  |  |
| sources: 01 Projects and indexing | `projects/list` (en.light, raw-capture, dark theme (crop 500,140,2400,2000)), `projects/wizard-sources` (en.light, raw-capture, dark theme (crop 559,186,2334,350)), `projects/wizard-sources` (en.light, raw-capture, dark theme (crop 562,1039,1462,1791)), `indexing/run` (en.light, raw-capture, dark theme (crop 560,180,2340,1966)) |  |  |
| search: 02 Search | `search/page` (en.light, raw-capture, dark theme (crop 500,140,2400,2400)), `search/filters` (en.light, raw-capture, dark theme) |  |  |
| graph: 03 Knowledge graph | `graph/knowledge` (en.light, raw-capture, dark theme (crop 500,140,2400,2400)), `explorer/entity` (en.light, raw-capture, dark theme (crop 500,140,2400,1500)) |  |  |
| impact: 04 Impact analysis | `impact/page` (en.light, raw-capture, dark theme (crop 500,140,2400,2400)), `impact/report` (en.light, raw-capture, dark theme (crop 0,0,1776,1300)) |  |  |
| chat: 05 AI chat | `chat/page` (en.light, raw-capture, dark theme (crop 500,140,2400,1800)), `chat/answer` (en.light, raw-capture, dark theme (crop 0,0,1228,1160)), `chat/answer` (en.light, raw-capture, dark theme (crop 60,1330,1228,2006)) |  |  |
| models: 06 Local AI models | `ai-models/status` (en.light, raw-capture, dark theme (crop 500,140,2400,1500)), `ai-models/card-loading` (en.light, raw-capture, dark theme (crop 0,0,1692,185)), `ai-models/card-idle` (en.light, raw-capture, dark theme (crop 0,0,1692,390)) |  |  |
| agents: 07 Agents and teams (MCP, HTTP API, CLI; users and audit log) | `developers/page` (en.light, raw-capture, dark theme (crop 500,140,2400,2330)), `developers/page` (en.light, raw-capture, dark theme (crop 540,2340,2360,3180)), `users/page` (en.light, raw-capture, dark theme (crop 562,530,2335,1568)), `audit/page` (en.light, raw-capture, dark theme (crop 560,1985,2340,3000)) |  |  |
| end: End card |  |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| en | `contextindex-intro-tour.en.mp4` | outdated (screenshots not valid: projects/list en.light, projects/wizard-sources en.light, indexing/run en.light, search/page en.light, search/filters en.light, graph/knowledge en.light, explorer/entity en.light, impact/page en.light, impact/report en.light, chat/page en.light, chat/answer en.light, ai-models/status en.light, ai-models/card-loading en.light, ai-models/card-idle en.light, developers/page en.light, users/page en.light, audit/page en.light) | `16aa669e7119…` | 2026-11-28 | release media-renders (local: artifacts/media/renders/contextindex-intro-tour.en.mp4) |

## feature-clip: Feature clip: Overview (multilingual)

10 s, no voice: the Overview page's title and subtitle in the UI language, the published Overview screenshot with a camera move, and the health panel. One render per language; right-to-left for Arabic.

- Composition `FeatureClip` of project `remotion`, entry `tools/media/remotion/src/compositions/feature-clip/index.tsx`, inputs in `public/feature-clip`.
- Render: h264 CRF 18; output `feature-clip-overview.{lang}.mp4`.
- Source files (12): `tools/media/remotion/package-lock.json`, `tools/media/remotion/package.json`, `tools/media/remotion/remotion.config.ts`, `tools/media/remotion/src/compositions/feature-clip/FeatureClip.tsx`, `tools/media/remotion/src/compositions/feature-clip/index.tsx`, `tools/media/remotion/src/shared/anim.ts`, `tools/media/remotion/src/shared/brand.ts`, `tools/media/remotion/src/shared/components/Backdrop.tsx`, `tools/media/remotion/src/shared/components/Brand.tsx`, `tools/media/remotion/src/shared/fonts.ts`, `tools/media/remotion/src/shared/theme.ts`, `tools/media/remotion/tsconfig.json`.
- UI strings: `NavOverview`, `OverviewSubtitle`.

| Scene | Screenshots | Footage / audio | Components |
|---|---|---|---|
| title: Title and subtitle of the page (UI strings) |  |  |  |
| page: The Overview page, camera from the top down | `overview/page` ({lang}.light, published) |  |  |
| health: Close-up of the health panel | `overview/health` ({lang}.light, published) |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| ar | `feature-clip-overview.ar.mp4` | outdated (changed: inputs; screenshots not valid: overview/page ar.light, overview/health ar.light) | `af123fdc69cf…` | 2026-11-25 | release media-renders (local: artifacts/media/renders/feature-clip-overview.ar.mp4) |
| de | `feature-clip-overview.de.mp4` | outdated (changed: inputs; screenshots not valid: overview/page de.light, overview/health de.light) | `508246c1ad88…` | 2026-11-25 | release media-renders (local: artifacts/media/renders/feature-clip-overview.de.mp4) |
| en | `feature-clip-overview.en.mp4` | outdated (changed: inputs; screenshots not valid: overview/page en.light, overview/health en.light) | `3dbbfe43e9cf…` | 2026-11-25 | release media-renders (local: artifacts/media/renders/feature-clip-overview.en.mp4) |

## tutorial-load-chat-model: Tutorial: how to load a chat model

Real recording of the running app (Local AI models): pick a model, choose its device, load it, check that it runs, eject it; drawn pointer, click ripples, highlights, camera zoom, step labels and the Jesse voice-over. No narration text on the picture.

- Composition `TutorialLoadChatModel` of project `remotion`, entry `tools/media/remotion/src/compositions/tutorial-load-chat-model/index.tsx`, inputs in `public/tutorial-load-chat-model`.
- Render: h264 CRF 18, voice `voice.wav` muxed after a muted render; output `tutorial-load-chat-model.{lang}.mp4`.
- Source files (9): `tools/media/remotion/package-lock.json`, `tools/media/remotion/package.json`, `tools/media/remotion/remotion.config.ts`, `tools/media/remotion/src/compositions/tutorial-load-chat-model/Tutorial.tsx`, `tools/media/remotion/src/compositions/tutorial-load-chat-model/events.json`, `tools/media/remotion/src/compositions/tutorial-load-chat-model/index.tsx`, `tools/media/remotion/src/compositions/tutorial-load-chat-model/timeline.json`, `tools/media/remotion/src/shared/fonts.ts`, `tools/media/remotion/tsconfig.json`.
- Narration: ElevenLabs "Jesse" (4N8zjn9tVNuDEBFWVHAq), eleven_multilingual_v2, stability 0.5, similarity 0.75, style 0, speaker boost, speed 1.0, levelled to -16 LUFS; text `tools/media/remotion/narration/tutorial-load-chat-model/narration.json`, `tools/media/remotion/narration/tutorial-load-chat-model/README.md`; voices and settings: voice-over/README.md of the private repository context-index/ContextIndex-Media-Production.
- Notes: Imported from the scratchpad project media-tutorial-chat-model (recorded from main at 906546a1). Headless Chrome draws no popup for a native <select>: the recorder draws the device list from the select's own options (texts and disabled states read from the element) and then sets the value with selectOption (the real, audited change); that list is a recreation of ModelDeviceSelect.

| Scene | Screenshots | Footage / audio | Components |
|---|---|---|---|
| intro: Here's how to load a local chat model in ContextIndex, and choose the hardware it runs on. |  |  |  |
| open: As an administrator, open Local AI models in the sidebar. |  | `clip.mp4` | AiModelsPage (Local AI models, with the main layout) |
| pick: Scroll down to the curated models. Installed models are marked; we'll use IBM Granite 3.3 2B. |  | `clip.mp4` | AiModelsPage (Local AI models, with the main layout) |
| device: Every model has its own device. Automatic follows the global setting, CPU only keeps it off the graphics card, or you can pin one GPU. Let's pick the NVIDIA RTX 5080. |  | `clip.mp4` | AiModelsPage (Local AI models, with the main layout), ModelDeviceSelect: the device list of its native <select> (recreated) |
| load: Click Load, and the model warms up. The progress shows each phase: reading the file, moving its layers onto the GPU, and on the first load, a short GPU test. |  | `clip.mp4` | AiModelsPage (Local AI models, with the main layout), ModelRuntimePanel and ModelLoadProgressBar (warm-up, loaded card, eject) |
| running: Once it's ready, the card shows the device and its layers, the memory it reserves, and its speed in tokens per second while it answers. |  | `clip.mp4` | AiModelsPage (Local AI models, with the main layout), ModelRuntimePanel and ModelLoadProgressBar (warm-up, loaded card, eject) |
| unload: When you no longer need it, click Eject to free the memory. |  | `clip.mp4` | AiModelsPage (Local AI models, with the main layout), ModelRuntimePanel and ModelLoadProgressBar (warm-up, loaded card, eject) |
| close: That's it: your model runs locally, on the hardware you chose. |  |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| en | `tutorial-load-chat-model.en.mp4` | outdated (changed: ui) | `2c2bac518a69…` | 2026-11-25 | local, not yet a release asset: C:\Users\husam\Videos\ContextIndex\intro-v4\tutorial-load-chat-model.mp4 |

## intro-v5: ContextIndex intro v5 · Connect your coding assistant through MCP

A coding assistant retrieves cited Gin source over MCP. Indexing, embedding choices, hybrid search and verified calls explain retrieval. The final scenes show a Hugging Face GGUF download, local GPU loading and a cited answer.

- Composition `IntroV5` of project `remotion`, entry `tools/media/remotion/src/compositions/intro-v5/index.tsx`, inputs in `public/intro-v5`.
- Render: h264 CRF 18, voice `voice.wav` muxed after a muted render; output `contextindex-intro-v5.{lang}.mp4`.
- Source files (33): `tools/media/remotion/package-lock.json`, `tools/media/remotion/package.json`, `tools/media/remotion/remotion.config.ts`, `tools/media/remotion/src/compositions/intro-tour/components/Motion.tsx`, `tools/media/remotion/src/compositions/intro-tour/components/Tour.tsx`, `tools/media/remotion/src/compositions/intro-tour/shots.ts`, `tools/media/remotion/src/compositions/intro-v5/Intro.tsx`, `tools/media/remotion/src/compositions/intro-v5/browserMotion.ts`, `tools/media/remotion/src/compositions/intro-v5/index.tsx`, `tools/media/remotion/src/compositions/intro-v5/mcp-example.json`, `tools/media/remotion/src/compositions/intro-v5/scenes/Bookend.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/Chat.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/ChatLibrary.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/Embeddings.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/GinCapture.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/Graph.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/Indexing.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/IndexingMath.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/Mcp.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/Models.tsx`, `tools/media/remotion/src/compositions/intro-v5/scenes/Search.tsx`, `tools/media/remotion/src/compositions/intro-v5/timeline.json`, `tools/media/remotion/src/shared/anim.ts`, `tools/media/remotion/src/shared/brand.ts`, `tools/media/remotion/src/shared/components/Backdrop.tsx`, `tools/media/remotion/src/shared/components/Brand.tsx`, `tools/media/remotion/src/shared/components/Caption.tsx`, `tools/media/remotion/src/shared/components/Pace.tsx`, `tools/media/remotion/src/shared/components/Scene.tsx`, `tools/media/remotion/src/shared/components/Window.tsx`, `tools/media/remotion/src/shared/fonts.ts`, `tools/media/remotion/src/shared/theme.ts`, `tools/media/remotion/tsconfig.json`.
- UI strings: `AiAcceptAndDownload`, `AiDownload`, `AiHfDetails`, `AiHfOpenSearch`, `AiHuggingFace`, `AiRtCancelLoad`, `AiRtDevice`, `AiRtEject`, `AiRtEjectNow`, `AiRtEjectWait`, `AiRtMemory`, `AiRtMemoryOf`, `AiRtMemoryValue`, `AiRtReload`, `AiRtSpeedValue`, `AiStateGenerating`, `AiStateReady`, `CertaintyVerifiedLong`, `ChatPhaseThinking`, `ChatSourcesButton`, `ChatSourcesCount`, `ChatSourcesTitle`, `EmbeddingTabModels`, `HfEmbCheckButton`, `HfEmbOpenSearch`, `IndexingNow`, `IndexingStages`, `McpTools`, `ModelLoadPhase_creating_context`, `ModelLoadPhase_offloading`, `ModelLoadPhase_queued`, `ModelLoadPhase_reading`, `ModelLoadPhase_ready`, `ModelLoadPhase_self_test`, `NavAiModels`, `NavModels`, `OpenAtLine`, `Phase_analyzing-corpus`, `Phase_embedding`, `Phase_indexing`, `Phase_linking`, `Phase_scanning`, `ReadOnly`, `SearchEmptyHint`, `SearchEmptyTitle`, `SearchPlaceholder`, `SlashFocusesSearch`, `Stage_corpus`, `Stage_embed`, `Stage_link`, `Stage_parse`, `Stage_scan`, `Stage_vector-index`, `Stage_write`, `StatusSucceeded`, `Tool_get_document`, `Tool_search_knowledge`, `UseThisModel`.
- Narration: ElevenLabs "Jesse – Elearning" (4N8zjn9tVNuDEBFWVHAq), eleven_multilingual_v2, stability 0.5, similarity 0.75, style 0, speaker boost, speed 1.0, levelled to -16 LUFS; text `tools/media/remotion/narration/intro-v5/NARRATION.md`, `tools/media/remotion/narration/intro-v5/narration.json`, `tools/media/remotion/narration/intro-v5/STORYBOARD.md`; scripts/intro-tour/eleven.py and build-timeline.py with --intro intro-v5.
- Notes: Studio cut 4 starts with two recorded read-only MCP calls. The embedding and chat-model guides use local catalog facts and application action labels. The full Granite card stays in frame through loading, ready and generation. The English MP4 is the approved 3,250-frame cut from ad01579db. The first export is archived locally in the renders/history directory. Each en.light screenshot reference tracks its published documentation counterpart; the picture inputs are archived English Dark Mode captures.

| Scene | Screenshots | Footage / audio | Components |
|---|---|---|---|
| opening: A6 · Your indexed code in an MCP client |  |  |  |
| mcp: 01 · Query the index from a coding assistant | `developers/page` (en.light, original dark MCP tools heading and read-only search_knowledge and get_document cards) |  | DevelopersPage, KnowledgeTools |
| indexing: 02 · Index the Gin repository | `indexing/run` (en.light, raw en.dark capture; content-area heading and stages label) |  | IndexProgressView (recreated) |
| embeddings: 03 · Choose and install an embedding model |  |  | ModelCatalog |
| search: 04 · Find a passage | `search/page` (en.light, raw en.dark capture; search form and individually framed results) |  | SearchPage (recreated) |
| graph: 05 · Follow both verified Gin calls | `search/page` (en.light, raw en.dark capture; related-entity result for Gin Match), `explorer/entity` (en.light, raw en.dark capture; theme, filter, table and certainty chrome shared by the entity pages) |  | EntityPage (recreated) |
| library: 06 · Find a larger GGUF chat model |  |  | ChatModelCatalog |
| models: 07 · Load Granite and read its runtime | `ai-models/status` (en.light, raw en.dark capture; CSS windows onto the title, device and runtime totals labels), `ai-models/card-loading` (en.light, raw en.dark capture; model identity above the compact load meter), `ai-models/card-idle` (en.light, raw en.dark capture; identity and device chrome in the loaded model card) |  | ModelWarmupMeter (recreated), ModelLoadProgressBar (recreated), ModelRuntimePanel (recreated) |
| chat: 08 · Open the passage behind the answer | `chat/page` (en.light, raw en.dark capture; conversation header and user question), `chat/answer` (en.light, raw en.dark capture; assistant message heading), `chat/answer` (en.light, raw en.dark capture; individual cited cards and actions) |  | ChatAnswer (recreated), ChatSources (recreated) |
| end: A6 · Connect through MCP |  |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| en | `contextindex-intro-v5.en.mp4` | outdated (screenshots not valid: developers/page en.light, indexing/run en.light, search/page en.light, explorer/entity en.light, ai-models/status en.light, ai-models/card-loading en.light, ai-models/card-idle en.light, chat/page en.light, chat/answer en.light) | `49ca66961dd4…` | 2026-11-29 | local: artifacts/media/renders/contextindex-intro-v5.en.mp4 |
