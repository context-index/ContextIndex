# Narration: ContextIndex intro v5

The script and the takes of v4 (see `../media-intro-v4/NARRATION.md` for the facts behind each line): ElevenLabs **Jesse**
(`4N8zjn9tVNuDEBFWVHAq`), `eleven_multilingual_v2`, stability 0.5, similarity 0.75, style 0, speaker boost on, speed 1.0. The ten
takes in `voice-raw/` are copies of v4's; nothing was synthesized again (0 characters spent). `scripts/build-timeline.py` trims
them, places them (0.6 s between lines, 1.3 s after the opening line, 0.8 s before the closing line, 2.2 s hold at the end), mixes
and levels the track to −16 LUFS integrated, true peak ≤ −1.5 dBTP, into `public/voice.wav`, and writes `src/timeline.json`.

Each product scene starts 16 frames before its line; neighbouring scenes overlap by 20 frames (v2's cross-fade with push and blur).

| # | Scene | Voice (s) | Line |
|---|---|---|---|
| 1 | Opening | 1.00–2.78 | This is ContextIndex. |
| 2 | Dashboard | 4.07–11.96 | A local, offline-first knowledge engine for your code, documentation and database schemas, running on your own machine. |
| 3 | Indexing | 12.57–17.53 | Add your folders or Git repositories, and ContextIndex indexes them. |
| 4 | Search | 18.13–25.79 | Hybrid search combines keywords and meaning in one ranking, and every result points to its exact lines. |
| 5 | Knowledge graph | 26.40–32.16 | A knowledge graph maps how your services, classes, endpoints and tables connect. |
| 6 | Impact analysis | 32.77–36.67 | And impact analysis shows what may be affected before you change something. |
| 7 | AI chat | 37.27–44.06 | Ask the AI chat a question, and a local model answers from your own index, citing file and line. |
| 8 | MCP | 44.67–50.53 | Through MCP, coding agents like Claude Code, Cursor and VS Code use the same index. |
| 9 | Hardware | 51.13–57.12 | Embeddings and local models run on your own hardware, on your CPU and your GPUs. |
| 10 | End card | 57.93–61.93 | ContextIndex. Source-available and self-hosted. |

Total 64.13 s (1924 frames). No narration text on the picture.
