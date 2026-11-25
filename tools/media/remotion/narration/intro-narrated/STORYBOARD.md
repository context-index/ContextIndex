# Storyboard: ContextIndex intro v2 (narrated, 49.7 s)

1920 × 1080, 30 fps, 1492 frames, English voice-over (Kokoro `af_heart`), subtitles as SRT/VTT and as a burned-in variant.
Dark theme throughout, on one persistent backdrop: brand ink `#0A0C10`, a slow mint glow (top left) and violet glow (bottom right),
a faint 64 px grid like the documentation backdrop, a vignette.

v2 keeps the look of the 20 s cut (owner: "style is very nice") and fixes the pace ("very quick"):

- every scene lasts as long as its narration plus a pause, and at least 5 to 9 s (`src/timeline.json`, made by `scripts/narrate.py`);
- the choreography of each scene runs 1.6 to 2.0 times slower (`pace`) and finishes about a second before the scene fades;
- the cross-fades are twice as long: scenes overlap by 20 frames (0.67 s), the outgoing one fades with a slight push (scale 1.025)
  and a 4 px blur while the next fades in;
- the end card holds for 2.8 s after the last word.

Every scene keeps the same layout: caption column on the left (x 110), the product on the right, tilted in 3D. Narration text and
the exact voice times: [NARRATION.md](NARRATION.md).

| # | Frames | Time | Pace | Scene | What happens | Narration | Motion from the gallery |
|---|---|---|---|---|---|---|---|
| 1 | 0–177 | 0.0–5.9 s | 1.67 | Opening | The mark builds itself in the centre: the frame draws, the three index lines follow, the violet dot lands with an overshoot and a soft bloom. The mark slides left into the horizontal lockup while "ContextIndex" (the lockup's own outlines) wipes in. Tagline: *Your code and docs, understood.* | "This is ContextIndex." while the lockup forms; "Your code and docs, understood." with the tagline | A6 Assemble |
| 2 | 157–462 | 5.2–15.4 s | 2.00 | Dashboard | The overview page slides in from the right in a browser window (rotateY −24° → −13°, soft deep shadow, mint glow), the camera glides down from the hero to the stat tiles and the indexing chart. The system monitor sits far behind it (parallax). Caption **Index every project. / Offline.** | projects, code, documentation, database schemas; works offline | — |
| 3 | 442–705 | 14.7–23.5 s | 1.77 | Search + graph | The search page, zoomed on the search box: the query *How does Gin match a route with path parameters?* types in with the glowing caret, the Search button flashes, the camera pulls out, results and related entities land, rings highlight the top result and the related entities, then a "Knowledge graph" card grows out of them (it lands with the graph sentence): the question connects to gin.go, routergroup.go, doc.md, then Engine, RouterGroup, Match(), addRoute, methodTree, c.Param(). Caption **Hybrid search / + knowledge graph.** | keywords and meaning in one query; the graph connects files and symbols | B4 caret, B6 index lines, B3 Constellation |
| 4 | 685–955 | 22.8–31.8 s | 1.62 | AI chat | The real chat page dims behind a large conversation card. The question appears; the assistant mark pulses; *Thinking* shimmers; *Searching the index · 4 sources* with four source cards flying in (gin.go, routergroup.go, doc.md, gins.go with line ranges); the answer streams token by token from a slight blur with the glowing caret; then *Sources (4) · 113.2 tokens/s · GPU*. Caption **Ask your codebase. / Answers with sources.** | ask in plain language; a local model answers from the index and cites the files | B1 Shimmer, B6, B2 Sources fly in, B4 Stream + caret |
| 5 | 935–1303 | 31.2–43.4 s | 2.00 | Local AI + MCP | The Local AI models page behind, the warm-up meter in front: 40 layer cells fill in load order (32 teal on the GPU, 8 violet on the CPU), percentage, the three load steps, badge *Loading → Loaded*. With the MCP sentence (from 37.7 s): **Works with your coding agent (MCP)** with real MCP tool names. Caption **Local AI on your / GPU or CPU.** | GPU, CPU or both, layers where the hardware has room; MCP for coding agents | B7 Model warm-up meter, B1, B6 |
| 6 | 1283–1492 | 42.8–49.7 s | 2.00 | End card | The mark assembles once more (faster) and the lockup forms; **Source-available · Self-hosted**; a placeholder URL pill. Holds to the last frame. | "ContextIndex. Source-available and self-hosted." | A6 Assemble |

## Burned-in captions (`IntroCaptions`)

The same video with the subtitle cues drawn into the picture: Inter 36 px, white on a dark glass pill (the product's surface and
border tokens), centred 40 px above the bottom edge, one line for most cues (balanced wrap for the two longest), 5-frame fade.
The scenes shrink to 92 % towards the top so the captions cover no part of the product.

## Content sources

- Screens: the raw, unannotated captures of the real application behind the documentation images (`tools/showcase --scenario docs`,
  real public example projects, real local models). Cropped by `scripts/prepare-assets.py`.
- Chat question, source files and line ranges, the model name and the token rate: from the real conversation in those captures.
  The streamed answer is a shortened paraphrase of the real answer.
- The warm-up meter's 32/8 GPU/CPU split is an illustration of mixed placement (the captured machine ran every layer on its GPU).
- MCP tool names: `src/ContextIndex.Mcp/KnowledgeTools.cs`.
- Narration claims: checked against the product's README and `docs/CHAT.md` (table in NARRATION.md).

## Ideas not used (kept short on purpose)

- A graph explorer screen: the architecture map's canvas is small and sparse at video size; the constellation tells the same story.
- Music: none (no track with a clear enough licence was picked). A quiet track could be added with `<Html5Audio>` in `src/Intro.tsx`.
- A male voice: Kokoro's best-rated American voices are female (`af_heart` A, `af_bella` A-); the male ones are rated C+ or lower.
