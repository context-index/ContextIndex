# Narration: ContextIndex intro v2

English voice-over of the narrated intro (1920 × 1080, 30 fps, 1492 frames = **49.7 s**). Voice: Kokoro-82M, voice `af_heart`
(American English, female), speed 0.94, generated offline by `scripts/narrate.py` (engine, voice and licences: [README](README.md#voice-over)).

The source of the text is `scripts/narration.json`. `text` is what the subtitles show; where the voice needs help, `say` is what Kokoro
reads (for example "Context Index" so that the name is spoken as two words). Every claim is checked against the product's README and
`docs/CHAT.md` (see "Facts" below).

## Script and timings

Times are seconds from the start of the video. *Scene* is the time the scene is on screen (neighbouring scenes overlap by 20 frames,
0.67 s, during the cross-fade). *Voice* is when the sentence is spoken (the subtitle cue starts 0.05 s earlier and stays 0.5 s longer).

| # | Scene | Scene on screen | Voice | Narration |
|---|---|---|---|---|
| 1 | Opening | 0.00–5.90 | 1.20–2.68 | This is ContextIndex. |
| | | | 3.08–4.88 | Your code and docs, understood. |
| 2 | Dashboard | 5.23–15.40 | 5.77–11.62 | Add your projects, and ContextIndex indexes code, documentation and database schemas. |
| | | | 12.02–14.05 | It works offline, on your own machine. |
| 3 | Search + graph | 14.73–23.50 | 15.27–18.60 | Hybrid search combines keywords and meaning in one query. |
| | | | 19.00–22.01 | The knowledge graph shows how files and symbols connect. |
| 4 | AI chat | 22.83–31.83 | 23.37–25.32 | Ask a question in plain language. |
| | | | 25.72–29.66 | A local model answers from your index and cites the files it used. |
| 5 | Local AI + MCP | 31.17–43.43 | 31.70–37.60 | Models run on your GPU, your CPU, or both: the layers go where your hardware has room. |
| | | | 38.00–41.96 | And through MCP, your coding agent can use the same index. |
| 6 | End card | 42.77–49.73 | 43.63–46.92 | ContextIndex. Source-available and self-hosted. |

0.9 to 2.0 s of silence between the scenes' voices, 0.4 s between the sentences of a scene, 2.8 s of quiet hold on the end card.
95 words in 36.5 s of speech: about 2.6 words per second while speaking.

The exact frames are in `src/timeline.json`; the subtitles are `subtitles/contextindex-intro-v2.en.srt` and `.vtt`.

## Facts behind the lines

| Line | Source in the ContextIndex repository |
|---|---|
| indexes code, documentation and database schemas | README: documentation, source code (C#, SQL, …) and configuration; knowledge graph of tables, columns, keys, triggers, procedures |
| works offline, on your own machine | README: "offline-first", built-in ONNX embedding model, self-hosted web UI |
| hybrid search combines keywords and meaning | README: BM25 keyword + local embeddings, reciprocal-rank fusion |
| the knowledge graph shows how files and symbols connect | README: knowledge graph and impact analysis (entities and their relationships) |
| a local model answers from your index and cites the files it used | README / docs/CHAT.md: optional AI chat with local models, answers grounded in the projects' evidence with validated citations |
| GPU, CPU, or both; layers go where the hardware has room | docs/CHAT.md: GPU layers "0 = automatic: all layers that fit into the free video memory (the rest on the CPU)"; *Off* = CPU only |
| through MCP, your coding agent can use the same index | README: Model Context Protocol server (stdio and Streamable HTTP), read-only tools |
| source-available and self-hosted | README / LICENSE.md: ContextIndex Source Available License (CISAL) 1.0, not open source |

Not said on purpose: "open source", speed or accuracy claims, "private" or "secure" as a promise, anything about the
optional web search of the chat.
