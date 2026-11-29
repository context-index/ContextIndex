# Follow a Gin request

A developer sees `/user/john` in a request and wants to know how the handler gets the name. Search finds the worked example, a local model explains it, and the graph takes the viewer into the code that registers routes. The final lockup returns the value from the opening request.

The measured English edit is **91.53 seconds**, 1920 × 1080 at 30 fps. The five product scenes share a continuous ink backdrop, a left caption column and a tilted product window. Each has one landing point that stays on screen for reading. The A6 lockups use the brand’s original paths. The 20-frame transitions use the shared push, blur and dissolve. The last frame holds the completed lockup over the backdrop.

The delivered cut has a [production cost and volume report](PRODUCTION.md) covering model and voice usage, cost per finished minute, screenshot reuse, indexed source and Remotion code.

## Edit and picture sources

The take IDs refer to the complete lines in [NARRATION.md](NARRATION.md). The durations include visual overlaps.

| Scene and take | Duration | Product action and camera | On-screen caption | Source |
|---|---:|---|---|---|
| Opening · `open` | 9.80 s | The brand mark assembles, moves into the wordmark and makes room for the request. | `GET /user/john` | `shared/components/Brand.tsx`, Gin Quick Start |
| Indexing · `index` | 14.57 s | The camera moves into the running stage table. Counters advance, stage icons change to checkmarks, the completed run reaches 100% and the SQLite vector-index row shows “skipped”. | **From files / to an index.** Watch Gin’s files become searchable passages. | Dark `indexing/run` title fragments, `IndexRunPage`, `IndexProgressView`, Gin run below |
| Search · `search` | 12.77 s | Focus enters the search field. A B4 caret follows each character of “How does Gin match a route with path parameters?” The Search button flashes. The camera pulls back as two captured results arrive separately, then settles on the Quick Start line range. | **Find the route. / Read the lines.** The search finds Gin’s router and its worked example. | Dark `search/page`, `DocsWorkspace.SearchShotsAsync`, `SearchPage`, `SearchResultCard` |
| Local model · `load` | 23.53 s | A push into the meter follows the weights onto the GPU. The first-load self-test and context preparation finish. The window expands as the activity strip becomes two chat slots. One fills, the live speed appears, and the camera holds the device and memory fields in frame. | **Run local chat / on your GPU.** Follow the model from disk to its first answer. | Dark `ai-models/status`, `ai-models/card-loading`, `ai-models/card-idle`. Runtime evidence below. |
| Chat · `answer` | 13.63 s | The question and message heading stay in place as prose and Go code stream down the answer. A narrow teal edge follows the active line. The camera scrolls to the B2 source cards, selects P3 and opens its line-numbered excerpt. | **Read the answer. / Follow the source.** Inspect the passage behind a citation. | Dark `chat/page`, `chat/answer`, `ChatAnswer`, `ChatSources`, Gin `docs/doc.md` |
| Graph · `connect` | 13.23 s | Open Gin’s Match entry in Related entities. The camera moves from the verified method to its outgoing calls. B3 draws the two branches in order and rings land on the evidence chips. | **Follow the / function calls.** Two calls lead back to Gin’s route registration code. | Dark `search/page` and neutral `explorer/entity` controls, `EntityPage`, `RelationshipTable`, `CertaintyBadge` |
| Close · `close` | 8.00 s | A6 reassembles. The expression resolves to the value in the opening request. | `c.Param("name") → "john"` | Gin Quick Start at the same revision, original lockup |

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

These PowerShell commands start from the repository root. The current checkout’s local `media-assets` branch includes the seven takes, their leveled mix and both original dark runtime PNGs in commit `9816ef06f`. Seven WebP inputs reuse the existing tour crops byte for byte. A second checkout needs that assets commit and its ancestors. The installed CLI and lockfile pin Remotion 4.0.546.

```powershell
Set-Location C:\source\repos\ContextIndex
npm.cmd --prefix tools/media/remotion ci --no-audit --no-fund
npm.cmd --prefix tools/media/remotion run fetch-inputs -- intro-v5
python tools/media/remotion/scripts/intro-v5/verify.py
dotnet run --project tools/media/ContextIndex.Media -- video preview intro-v5
```

Select **IntroV5** in Studio. The public directory is `tools/media/remotion/public/intro-v5`. A missing voice track or a provisional timeline gives a silent preview. All nine picture inputs are present. The documentation registry currently tracks `en.light` for these eight capture IDs. The video registry follows the established tour convention for change detection and records the actual dark file and its checksum independently.

### Optional fresh captures after owner approval

The existing capture calls cover the required surfaces. `DocsPartC.UserGuide.cs` captures `indexing/run`. `DocsWorkspace.cs` captures search, entity and chat. `DocsScenario.cs` captures the model status and cards. Each call already has its catalog mapping and selectors.

The capture command below uses a dedicated work and site directory. The models step seeds a new work directory and reuses it on later runs. The local model cache used for this production is on D:. The crop script accepts English dark PNGs and writes exclusively into v5’s public folder. Full page crops remove the first 500 horizontal pixels and the first 140 vertical pixels. The model scene uses CSS apertures on the two full-resolution PNGs to keep device and card text legible.

```powershell
Set-Location C:\source\repos\ContextIndex
$env:CONTEXTINDEX_DOCS_EVERY_THEME = '1'
dotnet run --project tools/showcase -c Release -- --scenario docs --docs-steps models,admin,workspace --langs en --themes dark --only indexing/run,search/page,explorer/entity,chat/page,chat/answer,ai-models/status,ai-models/card-loading,ai-models/card-idle --reuse-data --work artifacts/media/intro-v5-capture --cache D:\ContextIndex-media-cache --site artifacts/media/intro-v5-capture/site --screenshots artifacts/media/intro-v5-capture/site/screenshots
if ($LASTEXITCODE) { throw 'The showcase run failed' }
python tools/media/remotion/scripts/intro-v5/prepare-assets.py --captures artifacts/media/intro-v5-capture/docs-captures
```

If a new run changes the cited passages, card layout, device or readings, review the matching reconstruction before adopting those bytes. Keep fresh v5 crops under `intro-v5/shots/` on the assets branch, update the corresponding input’s `from` path and use `media video inputs intro-v5 --write` to record its checksum. The original tour paths continue to identify the approved prior cut.

### Rebuilding the narration

The fetched takes suffice for remixing. The `speak` command fills missing takes with Jesse using `ELEVENLABS_API_KEY`. To replace one changed line, append `--redo` and its take ID. Both scripts default to the older tour unless `--intro intro-v5` is supplied.

```powershell
Set-Location C:\source\repos\ContextIndex\tools\media\remotion
python scripts/intro-tour/eleven.py speak --intro intro-v5
python scripts/intro-tour/build-timeline.py --intro intro-v5
```

## Owner-approved export

Run these commands after approval. The registry adapter renders **IntroV5** muted at H.264 CRF 18 with `voice=false`, then runs FFmpeg with `-c:v copy`, AAC 192 kb/s, 48 kHz, the picture duration and an audio fade over the last 0.8 s. It writes the output record and indexes. The verification command checks both stream ends to one frame and decodes the last two seconds. Review the exported picture for legibility, listen for the five product actions to land with their narration, and check the closing hold.

```powershell
Set-Location C:\source\repos\ContextIndex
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
