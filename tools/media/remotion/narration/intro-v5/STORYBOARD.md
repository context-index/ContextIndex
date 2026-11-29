# Give your coding assistant the index through MCP

ContextIndex gives coding assistants read-only access to indexed code and documentation through the Model Context Protocol (MCP). The viewer watches Gin get indexed, follows two real MCP tool calls from an editor workflow, then explores the same project in search, local chat and the knowledge graph. The closing invitation is to connect a coding assistant and check its cited lines.

The English Studio cut runs **95.47 seconds**, 1920 × 1080 at 30 fps. The six product scenes share a dark brand backdrop and tilted product windows. The A6 brand lockup opens and closes the piece. Adjacent scenes overlap by 20 frames, and the closing frame holds the final invitation. The report keeps the first MP4 and each later Studio revision identifiable. [Production report](PRODUCTION.md)

## Edit and picture sources

Times include the visual overlaps. [Full narration and speech boundaries](NARRATION.md)

| Scene and take | Duration | What the viewer sees | Source |
|---|---:|---|---|
| Opening · `open` | 10.10 s | “Your code, indexed.” resolves to “In your assistant via MCP.” The voice introduces the Model Context Protocol by name. | Shared brand lockup and built-in MCP server |
| Indexing · `index` | 14.57 s | A browser swings in from the right and moves closer to the stage table. A fragment of the site’s vector field lights up beside the counters. The run completes at 100% with the SQLite vector-index row skipped. | Dark `indexing/run`, `IndexProgressView`, recorded Gin run and website hero |
| MCP · `mcp` | 9.90 s | Start the local connection. An outline moves from the real `search_knowledge` card to `get_document` while the client readout changes from a search citation to four source lines. | Dark `developers/page` tool-directory crop and two recorded local stdio replies |
| Search · `search` | 12.77 s | The glass rises into view. A caret types the real Gin question. Results arrive separately. The camera straightens and settles on the guide’s line range. | Dark `search/page`, `SearchResultCard` |
| Local model · `load` | 20.13 s | The window glides in from the right. The camera pushes toward the GPU meter during offload, then settles so the model, device, memory, slots and live speed can be read. | Dark `ai-models/status`, `ai-models/card-loading`, `ai-models/card-idle` and runtime recording below |
| Chat · `answer` | 12.63 s | A rising browser frames the streamed answer. Its citation opens the P3 passage. The window recedes as the line-numbered source comes forward. | Dark `chat/page`, `chat/answer`, Gin `docs/doc.md` |
| Graph · `connect` | 13.23 s | The window turns into view. Open Gin’s Match entry, follow its two outgoing calls, and let the evidence diagram take the foreground. | Dark `search/page`, `explorer/entity`, verified Gin methods |
| Close · `close` | 6.80 s | “Connect through MCP.” resolves to “Follow the cited lines.” | Shared brand lockup |

The narrated v2 overview and the tour’s product windows supply the left-edge pivot, lateral and lower entrances, slow drift and depth change. This composition adapts these moves to the existing capture apertures and straightens the window when the viewer needs to read. [Earlier motion direction](../intro-tour/STORYBOARD.md) · [Current camera source](../../src/compositions/intro-v5/browserMotion.ts)

The indexing illustration adapts the marketing website’s `wwwroot/js/hero-background.js` at `908f34a59491482988f5da28c480ae23f617a607`. The teal fragments and violet mean-pooling, L2-normalisation and cosine expressions follow the original art. The links brighten as the stages advance. The illustration sits in the caption column, outside the run’s metrics. Frame time drives every position, including after a browser seek. [Indexing illustration](../../src/compositions/intro-v5/scenes/IndexingMath.tsx)

### The MCP interaction, 23.33–33.23 s

The local client starts `contextindex mcp` over stdio. ContextIndex also serves remote clients over Streamable HTTP. The product’s Integrations & MCP page supplies client-specific setup instructions. The shot names Codex and Claude Code as examples. [Connecting a client](../../../../../website/docs/mcp/connect-a-client.md)

The archived `developers-tools.webp` is a crop of the English Dark Mode `developers/page` capture (`[data-testid=tool-directory]`). The heading and first two read-only tool cards come from that image. The moving outline and the lower client readout are presentation graphics. The readout uses selected fields from two genuine replies from the bundled CLI against a temporary copy of the existing Gin showcase index at revision `73726dc606796a025971fe451f0aa6f1b9b847f6`. Playback reads that checked-in example locally.

| Tool | Recorded input | What the server returned |
|---|---|---|
| `search_knowledge` | Query `c.Param("name")`, project `gin`, keyword mode, path prefix `code/docs/doc.md`, page size 8 | `gin/code/docs/doc.md:134-168` |
| `get_document` | Project `gin`, path `docs/doc.md`, lines 139–142 | The four indexed lines that register the route and read the name inside that result. |

The capture can be checked by starting the local MCP server against the Gin showcase database, initializing a client, then submitting the two `tools/call` requests in the recorded order. The example file contains the exact arguments and the returned excerpt. The v5 verifier checks the shared project and path, the enclosing citation and the returned line count. [Recorded MCP example](../../src/compositions/intro-v5/mcp-example.json) · [Scene source](../../src/compositions/intro-v5/scenes/Mcp.tsx) · [Tool implementation](../../../../../src/ContextIndex.Mcp/KnowledgeTools.cs)

### From the running application

- The public showcase pins Gin at `73726dc606796a025971fe451f0aa6f1b9b847f6`. The recorded SQLite run `dc158e1c-0430-4091-8bed-8a02f135785c` on November 28, 2026 supplies the stage outcomes and totals. It scanned and parsed 121 files, wrote 121 documents, ran three analyzers, linked 2,371 references and embedded 1,113 texts. The edit interpolates counts against these endpoints and preserves the simultaneous parse/write and analysis/embedding stages. Stage rows and overall progress follow `IndexRun.cs` and `IndexProgressView.razor`. Capture selectors include `[data-testid=index-progress]` and `[data-ui-id="indexing.indexing-now.progress.whole-run"]`.
- The original search has 23 hits. Its first two shown here are `code/gin.go` L90–135 and `code/docs/doc.md` L134–168. The camera frames the original `.ci-search-row` and the two `[data-testid=search-result]` cards separately. The finished input text is covered for the entire typing sequence and the result cards first enter after submission.
- The original `chat/answer` assigns P3 to `doc.md` L134–168 and P2 to L170–215. Its generated prose misidentifies the file. The edited demonstration answer cites the captured P3 passage for route parameters and P2 for query strings. The selected excerpt reproduces L139–142. The static question, assistant heading, source cards and actions are cropped independently to keep the original answer and metrics outside the reconstructed message. The source components expose `chat-answer-body`, `chat-source-cards` and `chat-evidence`. [Gin Quick Start, pinned source](https://github.com/gin-gonic/gin/blob/73726dc606796a025971fe451f0aa6f1b9b847f6/docs/doc.md#L134-L180)
- The captured Related entities panel names `method:gin.routergroup.match`. Its indexed method spans `routergroup.go` L156–162. The recorded graph contains outgoing calls to `RouterGroup.handle` at L158 and `RouterGroup.returnObj` at L161. Both have exact resolution and source evidence. The captured entity template supplies only shared controls and certainty chips. The Gin names and line references come from its own index. [Gin route registration, pinned source](https://github.com/gin-gonic/gin/blob/73726dc606796a025971fe451f0aa6f1b9b847f6/routergroup.go#L156-L162)

### GPU evidence

`ModelLoadProgressTests` exercises the first Vulkan load in the order **reading → offloading → self-test → creating context → ready**. `ModelLoadTracker` preserves monotonic progress when the context follows the test. The depicted pace is editorial. In `ModelLoadProgressBar`’s compact row, `ModelWarmupMeter` represents the 40 transformer layers. The loaded card counts the output layer too, showing 41/41. The ready state replaces the meter with chat slots.

The screenshot strip keeps **NVIDIA GeForce RTX 5080 Laptop GPU** visible through loading. The model is IBM Granite 3.3 2B Instruct Q4_K_M. On `media-assets`, `tutorial-load-chat-model/clip.mp4` at 12.83 s records the 23.3 GB budget on a 31.1 GB machine. At 51.40 s (frame 1,542 of the original recording), the same session shows one of two chats active, 41/41 layers, RAM ≈ 750.0 MB, measured VRAM 2.2 GB and **94.2 tokens/s now**. The reservation tile uses the runtime’s sum of model RAM estimates for that single resident model. The recording supplies the readings. All pixels in the static application regions come from Dark Mode.

`ModelRuntimePanel.razor` owns the `runtime-memory` totals field and the per-model `runtime-device`, `runtime-chats` and `runtime-speed` fields. The capture definitions are in `tools/showcase/Docs/DocsScenario.cs`. The built-in panel provides all four requested readings. Dark Mode is listed as free in [the product’s plugin guide](../../../../../website/docs/plugins/dark-mode.mdx).

## Studio and asset preparation

Run these commands from the repository root for a fresh checkout. The local `media-assets` branch at `6c1a49e1c` supplies the new MCP, opening and closing takes and their mix. Its ancestors supply the five other performances, eight dark WebP crops and two dark PNGs. A fresh checkout needs that assets reference and its objects. The lockfile pins Remotion 4.0.546.

```powershell
Set-Location C:\source\repos\ContextIndex
npm.cmd --prefix tools/media/remotion ci --no-audit --no-fund
npm.cmd --prefix tools/media/remotion run fetch-inputs -- intro-v5
python tools/media/remotion/scripts/intro-v5/verify.py
node tools/media/remotion/scripts/intro-v5/preview.cjs
```

Open [IntroV5 in the browser](http://127.0.0.1:38851/IntroV5). Press **Space** to play or pause and use the timeline ruler to seek. Review **23.33–33.23 s** for both MCP calls, **63–66 s** for the local GPU-to-chat audio, and **89–95 s** for the close. The launcher binds to loopback. On this workstation only the final Node command is needed to restart it.

### Make an edit and preview it

| Change | File or action |
|---|---|
| Caption, call highlight or framing in the MCP scene | Edit and save [Mcp.tsx](../../src/compositions/intro-v5/scenes/Mcp.tsx). Studio updates the open tab. |
| Opening and closing headlines | Edit [Bookend.tsx](../../src/compositions/intro-v5/scenes/Bookend.tsx). |
| Product-window movement | Edit [browserMotion.ts](../../src/compositions/intro-v5/browserMotion.ts). |
| Demonstrated MCP query or excerpt | Repeat the read-only calls and update [mcp-example.json](../../src/compositions/intro-v5/mcp-example.json) with the matching response. |
| Spoken line | Edit [narration.json](narration.json), regenerate the changed take and rebuild the measured mix and timeline using the commands below. A visual-only edit reuses the existing narration. |

The ten dark pictures and eight voice takes are available locally. The screenshot registry tracks `en.light` for these nine capture IDs, while the video manifest pins the actual English dark files by checksum. The owner reviews this exact composition in the browser before authorizing its MP4 export.

### Optional fresh captures after owner approval

The existing capture calls cover the required surfaces. `DocsPartC.UserGuide.cs` captures `indexing/run`. `DocsWorkspace.cs` captures search, entity and chat. `DocsScenario.cs` captures the model status and cards. `DocsPartC.Developers.cs` captures the Integrations & MCP tool directory. Each call already has its catalog mapping and selectors.

The capture command below uses a dedicated work and site directory. The models step seeds a new work directory and reuses it on later runs. The local model cache used for this production is on D:. The crop script accepts English dark PNGs and writes exclusively into v5’s public folder. Full page crops remove the first 500 horizontal pixels and the first 140 vertical pixels. The model scene uses CSS apertures on the two full-resolution PNGs to keep device and card text legible.

```powershell
Set-Location C:\source\repos\ContextIndex
$env:CONTEXTINDEX_DOCS_EVERY_THEME = '1'
dotnet run --project tools/showcase -c Release -- --scenario docs --docs-steps models,admin,workspace --langs en --themes dark --only indexing/run,developers/page,search/page,explorer/entity,chat/page,chat/answer,ai-models/status,ai-models/card-loading,ai-models/card-idle --reuse-data --work artifacts/media/intro-v5-capture --cache D:\ContextIndex-media-cache --site artifacts/media/intro-v5-capture/site --screenshots artifacts/media/intro-v5-capture/site/screenshots
if ($LASTEXITCODE) { throw 'The showcase run failed' }
python tools/media/remotion/scripts/intro-v5/prepare-assets.py --captures artifacts/media/intro-v5-capture/docs-captures
```

If a new run changes the cited passages, card layout, device or readings, review the matching reconstruction before adopting those bytes. Keep fresh v5 crops under `intro-v5/shots/` on the assets branch, update the corresponding input’s `from` path and use `media video inputs intro-v5 --write` to record its checksum. The original tour paths continue to identify the approved prior cut.

### Rebuilding the narration

The fetched takes suffice for remixing. For an edit to the MCP line alone, use `python scripts/intro-tour/eleven.py speak --intro intro-v5 --redo mcp` and then run the timeline builder. Archive the resulting take and WAV under a new versioned assets path and update their registry checksums. Studio uses the new mix fingerprint to refresh playback. The `speak` command fills missing takes with Jesse using `ELEVENLABS_API_KEY`. To replace one changed line, append `--redo` and its take ID. Both scripts default to the older tour unless `--intro intro-v5` is supplied.

```powershell
Set-Location C:\source\repos\ContextIndex\tools\media\remotion
python scripts/intro-tour/eleven.py speak --intro intro-v5
python scripts/intro-tour/build-timeline.py --intro intro-v5
```

## Export after the owner reviews this cut

For this revision, export after the owner approves the Studio preview. On Windows, place the actual installed FFmpeg and FFprobe bin directory on PATH so the adapter can start both executables. The registry adapter renders **IntroV5** muted at H.264 CRF 18 with `voice=false`, then runs FFmpeg with `-c:v copy`, AAC 192 kb/s, 48 kHz, the picture duration and an audio fade over the last 0.8 s. It writes the output record and indexes. The verification command checks both stream ends to one frame and decodes the last two seconds. Review the exported picture for legibility, listen for the six product actions to land with their narration, and check the closing hold.

```powershell
Set-Location C:\source\repos\ContextIndex
$ffmpegBin = (Get-ChildItem -Path "$env:LOCALAPPDATA/Microsoft/WinGet/Packages/Gyan.FFmpeg_*/ffmpeg-*/bin/ffprobe.exe" | Select-Object -Last 1).DirectoryName
if ($ffmpegBin) { $env:PATH = $ffmpegBin + [IO.Path]::PathSeparator + $env:PATH }
python tools/media/remotion/scripts/intro-v5/verify.py
if ($LASTEXITCODE) { throw 'The v5 inputs or timeline need attention' }
dotnet run --project tools/media/ContextIndex.Media -- video render intro-v5 --lang en
if ($LASTEXITCODE) { throw 'The English export failed' }
python tools/media/remotion/scripts/intro-v5/verify.py --export artifacts/media/renders/contextindex-intro-v5.en.mp4
```

For a production desk that runs the encoder and muxer separately, the equivalent commands are below. The WAV includes the 1.8-second hold after the last word. The mux inherits the measured picture duration.

```powershell
Set-Location C:\source\repos\ContextIndex\tools\media\remotion
$out = (New-Item -Force -ItemType Directory -Path ../../../artifacts/media/renders).FullName
$picture = Join-Path $out 'intro-v5.picture.mp4'
$final = Join-Path $out 'contextindex-intro-v5.en.mp4'
node node_modules/@remotion/cli/remotion-cli.js render src/index.ts IntroV5 $picture --public-dir=public/intro-v5 --codec=h264 --crf=18 --muted
if ($LASTEXITCODE) { throw 'The picture render failed' }
$duration = (ffprobe -v error -show_entries format=duration -of csv=p=0 $picture).Trim()
$invariant = [Globalization.CultureInfo]::InvariantCulture
$fade = ([double]::Parse($duration, $invariant) - 0.8).ToString('0.######', $invariant)
ffmpeg -v error -y -i $picture -i public/intro-v5/voice.wav -map 0:v:0 -map 1:a:0 -c:v copy -c:a aac -b:a 192k -ar 48000 -af "afade=t=out:st=${fade}:d=0.8" -t $duration -movflags +faststart $final
if ($LASTEXITCODE) { throw 'The audio mux failed' }
python scripts/intro-v5/verify.py --export $final
```
