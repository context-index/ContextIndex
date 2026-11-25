# Video index

<!-- Generated from videos.registry.json by `dotnet run --project tools/media/ContextIndex.Media -- index`. Do not edit. -->

4 compositions in 1 project(s), 6 language outputs (0 valid, 6 outdated, 0 missing).

- Project `remotion`: renderer `remotion` 4.0.546, `tools/media/remotion/` (entry `src/index.ts`). Remotion licence: free for individuals and for-profit organisations of up to 3 people; larger organisations need a Company License (tools/media/README.md).

| Id | Title | Kind | Languages | Size | Duration | Screenshots | Recreated components | Outputs |
|---|---|---|---|---|---|---|---|---|
| `intro-animated` | ContextIndex intro (animated) | product intro | en | 1920×1080 @ 30 | 64.1 s | `overview/page`, `system-monitor/page`, `indexing/page`, `search/page`, `graph/knowledge`, `impact/page`, `chat/page`, `developers/page`, `embeddings/hardware` | IndexProgressView, ChatAnswer, ChatSources, ModelWarmupMeter | en: outdated |
| `intro-footage` | ContextIndex intro (recorded) | product intro | en | 1920×1080 @ 30 | 63.7 s | – | – | en: outdated |
| `intro-narrated` | ContextIndex intro v2 (narrated, Kokoro) | product intro | en | 1920×1080 @ 30 | 50 s | `overview/page`, `system-monitor/page`, `search/page`, `ai-models/status`, `chat/page` | ChatAnswer | en: outdated |
| `feature-clip` | Feature clip: Overview (multilingual) | feature explanation | en, de, ar | 1920×1080 @ 30 | 10 s | `overview/page`, `overview/health` | – | ar: outdated, de: outdated, en: outdated |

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
| overview: 01 Dashboard | `overview/page` (en.dark, raw-capture (crop 0,0,2400,2700)), `system-monitor/page` (en.dark, raw-capture (crop 0,0,2400,1500)) |  |  |
| indexing: 02 Indexing | `indexing/page` (en.dark, raw-capture (crop 0,0,2400,1900)) |  | IndexProgressView (recreated) |
| search: 03 Search | `search/page` (en.dark, raw-capture (crop 0,0,2400,2600)) |  |  |
| graph: 04 Knowledge graph | `graph/knowledge` (en.dark, raw-capture (crop 0,0,2400,3000)) |  |  |
| impact: 05 Impact analysis | `impact/page` (en.dark, raw-capture (crop 0,0,2400,2494)) |  |  |
| chat: 06 AI chat | `chat/page` (en.dark, raw-capture (crop 0,0,2400,1800)) |  | ChatAnswer (recreated), ChatSources (recreated) |
| mcp: 07 MCP | `developers/page` (en.dark, raw-capture (crop 0,0,2400,3300)) |  |  |
| hardware: 08 Hardware | `embeddings/hardware` (en.dark, raw-capture (crop 0,0,2400,1900)) |  | ModelWarmupMeter (recreated) |
| end: End card |  |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| en | `contextindex-intro-animated.en.mp4` | outdated (screenshots not valid: overview/page en.dark, system-monitor/page en.dark, indexing/page en.dark, search/page en.dark, graph/knowledge en.dark, impact/page en.dark, chat/page en.dark, developers/page en.dark, embeddings/hardware en.dark) | `781ed613b133…` | 2026-11-25 | local, not yet a release asset: C:\Users\husam\Videos\ContextIndex\intro-v4\contextindex-intro-animated.mp4 |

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
| overview: Overview | `overview/page` (en.dark, raw-capture (crop 0,0,2400,2300)), `system-monitor/page` (en.dark, raw-capture (crop 0,0,2400,1500)) |  |  |
| search: Search | `search/page` (en.dark, raw-capture (crop 0,0,2400,2160)) |  |  |
| models: Local AI models | `ai-models/status` (en.dark, raw-capture (crop 0,0,2400,2362)) |  |  |
| chat: AI chat | `chat/page` (en.dark, raw-capture (crop 0,0,2400,1800)) |  | ChatAnswer (recreated) |
| end: End card |  |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| en | `contextindex-intro-v2.en.mp4` | outdated (screenshots not valid: overview/page en.dark, system-monitor/page en.dark, search/page en.dark, ai-models/status en.dark, chat/page en.dark) | `ae9ac99d975b…` | 2026-11-24 | local, not yet a release asset: C:\Users\husam\AppData\Local\Temp\claude\b16908465ce11c49\aa05190e-40aa-4c48-b196-482db55ba222\scratchpad\media-intro-v2\renders\v2\contextindex-intro-v2.mp4 |

## feature-clip: Feature clip: Overview (multilingual)

10 s, no voice: the Overview page's title and subtitle in the UI language, the published Overview screenshot with a camera move, and the health panel. One render per language; right-to-left for Arabic.

- Composition `FeatureClip` of project `remotion`, entry `tools/media/remotion/src/compositions/feature-clip/index.tsx`, inputs in `public/feature-clip`.
- Render: h264 CRF 18; output `feature-clip-overview.{lang}.mp4`.
- Source files (12): `tools/media/remotion/package-lock.json`, `tools/media/remotion/package.json`, `tools/media/remotion/remotion.config.ts`, `tools/media/remotion/src/compositions/feature-clip/FeatureClip.tsx`, `tools/media/remotion/src/compositions/feature-clip/index.tsx`, `tools/media/remotion/src/shared/anim.ts`, `tools/media/remotion/src/shared/brand.ts`, `tools/media/remotion/src/shared/components/Backdrop.tsx`, `tools/media/remotion/src/shared/components/Brand.tsx`, `tools/media/remotion/src/shared/fonts.ts`, `tools/media/remotion/src/shared/theme.ts`, `tools/media/remotion/tsconfig.json`.
- UI strings: `NavOverview`, `OverviewSubtitle`.

| Scene | Screenshots | Footage / audio | Components |
|---|---|---|---|
| title: Title and subtitle of the page (UI strings) |  |  |  |
| page: The Overview page, camera from the top down | `overview/page` ({lang}.dark, published) |  |  |
| health: Close-up of the health panel | `overview/health` ({lang}.dark, published) |  |  |

| Language | File | Status | SHA-256 | Rendered | Location |
|---|---|---|---|---|---|
| ar | `feature-clip-overview.ar.mp4` | outdated (screenshots not valid: overview/page ar.dark) | `af123fdc69cf…` | 2026-11-25 | release media-renders (local: artifacts/media/renders/feature-clip-overview.ar.mp4) |
| de | `feature-clip-overview.de.mp4` | outdated (screenshots not valid: overview/page de.dark) | `508246c1ad88…` | 2026-11-25 | release media-renders (local: artifacts/media/renders/feature-clip-overview.de.mp4) |
| en | `feature-clip-overview.en.mp4` | outdated (screenshots not valid: overview/page en.dark) | `3dbbfe43e9cf…` | 2026-11-25 | release media-renders (local: artifacts/media/renders/feature-clip-overview.en.mp4) |
