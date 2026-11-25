# Narration: ContextIndex intro v4

English voice-over of the intro (1920 × 1080, 30 fps, 1912 frames = **63.7 s**). Voice: ElevenLabs **Jesse**
(`4N8zjn9tVNuDEBFWVHAq`), model `eleven_multilingual_v2`, stability 0.5, similarity 0.75, style 0, speaker boost on, speed 1.0.
One take per line (`voice-raw/<id>.mp3`, made by `scripts/eleven.py`), no retries. `scripts/build-timeline.py` trims the takes,
places them with 0.6 s pauses, mixes them and levels the track to −16 LUFS integrated (true peak −1.5 dBTP ceiling) into
`public/voice.wav`. No music. No text on the picture: only the brand lockup and the app's own UI.

124 words, 772 characters.

## Script and timings

Times are seconds from the start of the video (`src/timeline.json`). Each product scene's picture arrives 0.6 s before its line
(0.5 s cross-dissolve inside the window).

| # | Scene (what is on screen) | Voice | Line |
|---|---|---|---|
| 1 | Opening: lockup centered on the brand backdrop | 1.00–2.77 | This is ContextIndex. |
| 2 | Overview dashboard (6 projects, files, chunks, entities, relationships) | 3.67–11.57 | A local, offline-first knowledge engine for your code, documentation and database schemas, running on your own machine. |
| 3 | Indexing Jobs: a full rebuild of MudBlazor running live (progress bar, files counting) | 12.17–17.13 | Add your folders or Git repositories, and ContextIndex indexes them. |
| 4 | Search: the question is typed, hybrid results appear, the list scrolls once to the cited results (gin.go L137–L189, doc.md L134–L168) | 17.73–25.40 | Hybrid search combines keywords and meaning in one ranking, and every result points to its exact lines. |
| 5 | Architecture map of eShop (graph explorer); one node is selected, its evidence appears | 26.00–31.77 | A knowledge graph maps how your services, classes, endpoints and tables connect. |
| 6 | Impact Analysis: "If I change owners, what breaks?" with the dependency graph and evidence (Spring PetClinic) | 32.37–36.27 | And impact analysis shows what may be affected before you change something. |
| 7 | AI chat (scope Gin, IBM Granite 3.3 2B, local): the question is sent, the answer streams, the sources (file and line) open | 36.87–43.67 | Ask the AI chat a question, and a local model answers from your own index, citing file and line. |
| 8 | Integrations & MCP: "Connect your coding agents", Claude Code / Codex CLI / any MCP client, read-only tools | 44.27–50.13 | Through MCP, coding agents like Claude Code, Cursor and VS Code use the same index. |
| 9 | Models & Embeddings, Hardware tab: detected GPUs (two), "Automatic" default | 50.73–56.73 | Embeddings and local models run on your own hardware, on your CPU and your GPUs. |
| 10 | End card: lockup centered, fade to black | 57.53–61.53 | ContextIndex. Source-available and self-hosted. |

## Facts behind the lines

| Line | Source in the ContextIndex repository |
|---|---|
| local, offline-first knowledge engine | README: "a source-available, offline-first knowledge and context engine"; self-hosted web UI, local embeddings |
| code, documentation and database schemas | README: indexes code, documentation and configuration; knowledge graph of tables, columns, keys, triggers (SQL) |
| folders or Git repositories, indexes them | README: "from read-only folders and Git repositories"; incremental, Git-aware indexing |
| hybrid search, keywords and meaning, one ranking | README: "BM25 keyword search and local multilingual embeddings fused into one ranking" |
| every result points to its exact lines | Search results show path and line range (e.g. `code/gin.go L137-L189`), "Open at line", "Copy citation" |
| knowledge graph of services, classes, endpoints, tables | README: "Applications, services, classes, endpoints, tables, columns and triggers … interactive graph explorer" |
| impact analysis, what may be affected | README: dependency paths and impact analysis; the page keeps confirmed and possible impact apart |
| local model answers from your index, citing file and line | README: "Optional models on llama.cpp (CPU or Vulkan GPU) answer from your projects' evidence and cite it"; "sources cited to file and line" |
| MCP: Claude Code, Cursor, VS Code use the same index | README: MCP server with read-only tools; the Integrations & MCP page generates the configuration "for Claude Code, Codex CLI, VS Code, Cursor and other MCP clients" |
| embeddings and local models on your CPU and your GPUs | Hardware tab: embedding profiles on CPU or a detected GPU (DirectML), "Automatic"; chat models on CPU or a Vulkan GPU (README); GPU pinning is part of the free core |
| source-available and self-hosted | README / LICENSE.md: ContextIndex Source Available License (CISAL) 1.0, not an OSI licence; self-hosted |

Not said on purpose: "open source", any speed or accuracy figure, "private"/"secure" as a promise, the optional web search of the
chat, splitting one model across several GPUs (a paid plugin).
