# Intro v5 production cost and measurements

## Approved cut 4 export · November 29, 2026

The main README and the media guide link to the approved **1:48.333 English MP4**. Both Markdown paths opened the same video in Chromium. Playback and seeking succeeded through all ten chapters. [Play the local MP4](../../../../../artifacts/media/renders/contextindex-intro-v5.en.mp4) · [Editable Studio version](http://127.0.0.1:38851/IntroV5)

| Export measure | Verified value |
|---|---|
| Source and media revisions | `ad01579db` on main, `d21eeb538` on media-assets |
| Picture | H.264 High, 1920 × 1080, 30 fps, 3,250 frames |
| Audio | AAC-LC stereo at 48 kHz, 108.333 s, starts with the picture at 0.000 s |
| File size | 25,949,723 bytes |
| SHA-256 | `49ca66961dd47eb09d3fc3b3fd89d02b98c9bd629101c33702b5c9a4f4bbdaff` |
| Local render and mux | 5 min 32 s |
| Inputs and capture | All 29 hashes matched. Ten screenshot files and ten recorded takes were reused. |
| New speech generations, screenshots, Gin scans and composition lines for this export | 0 each |
| Additional Codex tokens through 17:03:11 CET | 6,204,849 (23,257 uncached input, 6,169,600 cached input, 11,992 output) |
| Incremental Standard API equivalent to that checkpoint | $3.13, or $1.74 per finished minute |

FFmpeg decoded the complete picture and audio streams. At the recorded speech boundaries in each chapter, the decoded AAC correlated at 0.99989 or better with the Studio WAV at zero offset, including the GPU-to-chat handoff. The 91.533-second first export is kept separately on the workstation. [Archived first export](../../../../../artifacts/media/renders/history/contextindex-intro-v5.cut-1.en.mp4)

The export estimate uses 32 metered requests between the owner’s Markdown request and the checkpoint above. It uses the dated model rates in the Studio report below and excludes unmeasured workstation costs. The registry records the verified MP4 hash. Its dependency status remains `outdated` because the nine corresponding light-theme documentation variants await the screenshot pass. The English dark inputs used in the video passed verification. [Video index](../../../videos/VIDEO_INDEX.md)

## Studio cut 4 · MCP, embedding choices and external models

The narrated review runs **108.333 seconds**, up **12.867 seconds** from cut 3. It contains 3,250 frames at 30 fps, ten scenes and 237 spoken words. The assistant opens cited Gin source in the first 19 seconds. Two new guides occupy 32.27 seconds of picture, including their transitions. Shorter search, graph and chat passages and shorter holds keep the increase to 386 frames. The editable scenes and versioned audio reproduce this cut locally. At the Studio review checkpoint, the previous MP4 was the 91.533-second first delivery. [Open this review](http://127.0.0.1:38851/IntroV5) · [Scene timings and edit locations](STORYBOARD.md)

| Measure for this revision | Amount |
|---|---:|
| Codex uncached input / cached input / output | 126,636 / 12,921,728 / 39,386 tokens |
| Total during this revision through November 29, 2026 at 16:36:44 CET | 13,087,750 tokens |
| Codex equivalent at Standard API rates | $7.75722 |
| ElevenLabs Multilingual v2, 627 new characters | $0.05016 |
| Incremental API equivalent at that checkpoint | **$7.81** |
| Incremental equivalent per minute of the 108.333 s preview | $4.32 |
| New / reused voice takes | 5 / 5 |
| New / reused screenshot files | 0 / 10 |
| Distinct capture IDs / scene picture references | 9 / 11 |
| New repository scans / files in the demonstrated Gin run | 0 / 121 |
| Gin source represented by that run | 28,846 physical lines |
| Composition TS and TSX additions / removals from `e68735f79` | 146 / 15 lines |
| Total dedicated composition TS and TSX | 1,125 lines in 14 files |
| Final MP4 encodes for this revision | 0 |

The token count covers the root session from the request about the clipped card through the stated checkpoint. There were 98 metered requests, with a maximum of 242,283 input tokens per request. The dated calculation uses $8 per million uncached inputs, $0.40 per million cached inputs and $40 per million outputs. The five successful voice takes are priced by submitted characters. The subscription counter moved by 252 during the immediate checks and can include delayed activity. An itemized cash charge for this revision is unavailable. Replaying or scrubbing Studio uses the local files. [OpenAI Standard rates](https://developers.openai.com/api/docs/models/gpt-6.2-astra) · [ElevenLabs rates](https://elevenlabs.io/pricing/api)

The 29 restored input hashes matched. The new audio is archived on local `media-assets` at `d21eeb538`, under `intro-v5/review-04/`. The 48 kHz stereo mix measures −16.0 LUFS, 2.7 LU range and −4.5 dBTP. Its ten speech windows cover 98.67 seconds. The two model guides use editable graphics based on the application and its catalogs. The registered product dependencies across all ten scenes comprise 33 files and 8,684 physical lines. The Qwen download example uses catalog metadata and generated no model-weight traffic. [Narration and mix](NARRATION.md) · [Original Gin scan measurements](#pictures-source-and-generated-code)

Chromium checked all 604 frames of the Granite sequence. The closest approach of the card to the visible browser body was **31.3 composition pixels** and its smallest margin inside the picture was **130.5 pixels**. The footer stayed inside the card through the four loading phases, ready and generating. Studio played four narrated intervals, including the GPU-to-chat handoff at 94.97–95.57 s. Browser checks also exercised all ten chapters, both MCP responses, the five catalog families and both download paths. All 61 relevant application and translation tests passed, as did TypeScript and the three Remotion project tests. [Repeat the framing check](../../scripts/intro-v5/check-framing.cjs)

Change detection identified one affected English video and zero affected screenshot variants. The media sync raised zero catalog flags, with 15,288 already open. It changed zero feature definitions and raised or cleared zero stale translations. All eight translation languages have zero pending keys, stale keys and pending docs pages. Across the project, 2,367 screenshot variants are outdated, 729 missing and zero failed. At this review checkpoint, the first export was marked outdated. The approved cut 4 export is recorded above.

## Studio cut 3 · MCP

The editable review runs **95.467 s**, 2,864 frames and 220 English words. Its opening and close name MCP. The new **9.90-second** MCP scene runs from 23.33 to 33.23 s. Two read-only calls to the local Gin index supply the search citation and the four returned lines. The GPU shot is 20.13 s. The first delivered MP4 is still the earlier 91.533-second export. [Current Studio review](http://127.0.0.1:38851/IntroV5) · [Editable workflow and proof](STORYBOARD.md)

| Revision measure | Amount |
|---|---:|
| Codex uncached input / cached input / output | 44,633 / 11,513,344 / 36,221 tokens |
| Codex total through 2026-11-29 16:04:27 CET | **11,594,198 tokens** |
| Codex at the dated Standard API prices | $6.4112 |
| Three Jesse takes, 314 characters at $0.08 per 1,000 | $0.02512 |
| Incremental list-price equivalent through this checkpoint | **$6.44** |
| Incremental equivalent per minute of this preview | $4.05 |
| New / reused voice takes | 3 / 5 |
| New / reused screenshot files | 0 / 10 |
| Distinct screenshot capture IDs | 9 |
| New Gin indexing runs / files in the existing run | 0 / 121 |
| Composition TypeScript changes from `50cbbe996` | 90 added / 9 removed lines |
| Complete dedicated composition source | 994 physical lines in 12 TS and TSX files |
| New MP4 encodes | 0 |

The token reading starts at the owner’s request to feature MCP and stops at the timestamp above. The estimate uses the same model and dated rates as the preceding revision. The largest request carried 214,757 input tokens. The provider’s immediate voice counters showed zero change after each generation. The figures express an API list-price equivalent. The subscription records do not provide a settled charge for this work. Playing the saved review uses the browser and local files. [OpenAI model rates](https://developers.openai.com/api/docs/models/gpt-6.2-astra) · [ElevenLabs voice rates](https://elevenlabs.io/pricing/api)

Nine existing pictures carry over from cut 2. The tenth is an archived 1,820 × 840 Dark Mode crop of the MCP tool directory from the earlier tour. The revised registration names 31 backing source files. The Gin scan remains the recorded 121 files and 28,846 physical lines. The new MCP example is a checked-in JSON excerpt from the two verified stdio responses. Input verification restored all 27 assets. The eight-scene Studio check played both MCP and the GPU-to-chat join, and verified both displayed replies against the saved example. Source and inputs reconstruct the preview with no active MCP server, speech synthesis or video encode. [Recorded tool arguments and replies](../../src/compositions/intro-v5/mcp-example.json) · [Narration](NARRATION.md)

Media change detection found one affected video, zero affected screenshot variants and zero failed captures. Catalog sync raised zero flags and changed zero features. There are 15,288 existing open flags, 2,367 outdated screenshot variants and 729 missing variants project-wide. The translation check reported zero pending and zero stale entries. The new voice assets are in local `media-assets` commit `6c1a49e1c`.

## Studio cut 2 · revision cost and scope

The browser preview archived in source commit `50cbbe996` runs **92.433 seconds** at 30 fps, with 2,773 frames and 214 spoken words. The GPU shot occupies 20.13 seconds. The previous MP4 still identifies the 91.533-second first cut. Browser playback reads the scene code, images and prepared WAV locally. Watching or scrubbing it invokes neither a language model nor the speech service. To reproduce this historical cut, use source `50cbbe996` with assets `0215a78e9`.

| Revision measure | Value |
|---|---:|
| Codex uncached input / cached input / output | 127,487 / 8,201,088 / 44,391 tokens |
| Codex total through 2026-11-29 15:40:38 CET | **8,372,966 tokens** |
| Codex at Standard API list prices | $6.0760 |
| ElevenLabs, 404 new characters at $0.08 per 1,000 | $0.03232 |
| Incremental API equivalent through the cutoff | **$6.11** |
| Incremental equivalent per minute of this preview | $3.96 |
| New / reused voice takes | 3 / 4 |
| Fresh / reused screenshot files | 0 / 9 |
| New Gin indexing runs / files in the recorded run | 0 / 121 |
| Revised composition TypeScript, diff from `bac23953e` | 105 added / 29 removed lines |
| Complete editable composition source | 913 lines in 11 TS and TSX files |
| New MP4 exports for this review | 0 |

The token reading is the change in this session’s cumulative meter since the owner reported the audio at 00:54. It includes the revision work and browser checks recorded by the cutoff. The largest input request was 240,309 tokens. Standard prices were $8.00 per million uncached input, $0.40 per million cached input and $40.00 per million output tokens. The list-price equivalent is an estimate of usage value. The subscription records do not give a settled charge for this video. [OpenAI model rates](https://developers.openai.com/api/docs/models/gpt-6.2-astra)

The new opening, chat and closing takes used 152, 153 and 99 synthesis characters respectively. Four recordings and all nine dark pictures were reused. The three immediate provider counter checks reported zero change. The Gin data, including 28,846 physical source lines, 2,371 linked references and 1,113 embedded texts, comes from the recorded run described below. The current mix and changed takes are archived at `0215a78e9` on `media-assets`. [ElevenLabs API rates](https://elevenlabs.io/pricing/api) · [Picture and dataset provenance](STORYBOARD.md) · [Editable scene code](../../src/compositions/intro-v5/)

The browser check played the 54–59 s section with audio enabled, scrubbed both bookends and verified the five moving product windows and the indexing illustration. The new mix contains speech through 57.67 s. Chat starts at 58.27 s. All 25 input hashes match. The affected-assets check found one video output and zero screenshot variants. The registry continues to flag the eight documentation capture dependencies already listed for the original MP4. Media sync reported 3,359 unchanged features, zero new flags, 15,288 existing open flags, zero pending translations and zero stale translations. Across the existing screenshot registry, 2,367 variants are outdated and 729 are missing. This revision reused all nine local pictures and requested zero captures.

## First delivered MP4

The English Gin walkthrough delivered on November 29, 2026 runs **91.533 seconds**. Implementation, rendering and verification used **67,732,506 Codex tokens**. At the published API rates on that date, the model work and all eight voice takes together were equivalent to **$37.42**, or **$24.53 per finished minute**. The sessions used a ChatGPT subscription. The available records establish usage and list-price equivalents. The actual cash charged to this production remains unverified. [OpenAI API rates](https://developers.openai.com/api/docs/pricing) · [Codex subscription billing](https://learn.chatgpt.com/docs/pricing) · [ElevenLabs API rates](https://elevenlabs.io/pricing/api)

## Production costs in USD

| Codex work | Uncached input | Cached input | Output | Total tokens | API equivalent |
|---|---:|---:|---:|---:|---:|
| Research, five interactions, narration preparation and pre-render tests | 507,230 | 58,386,048 | 143,195 | 59,036,473 | $33.1401 |
| Approved render, audio mux, verification and handoff | 16,142 | 8,665,728 | 14,163 | 8,696,033 | $4.1619 |
| **Direct production** | **523,372** | **67,051,776** | **157,358** | **67,732,506** | **$37.3020** |

GPT-6.2 Astra Standard cost $8 per million uncached input tokens, $0.40 per million cached input tokens and $40 per million output tokens. Reasoning tokens are included in output. Cache writes were zero, and the largest request had 244,808 input tokens, below the 272,000-token long-context threshold. The totals use one record for each change to a session’s cumulative usage counter across the main session and three workers. Inherited pre-fork records are counted once. [Model rates and context threshold](https://developers.openai.com/api/docs/models/gpt-6.2-astra)

The earlier **$33.23** estimate covered implementation and the first file-path question, before the render. Counting both intervening questions about the path and cost adds **1,833,290 tokens** and **$1.1826** to direct production. The complete conversation through MP4 delivery therefore used **69,565,796 tokens**, equivalent to **$38.4846** for Codex, or **$38.60** with voice generation. The reporting period closes at delivery of the video, before preparation of this note.

ElevenLabs received **1,421 characters** across eight successful Jesse / Multilingual v2 generations. The seven retained takes contain **1,168 characters and 208 spoken words**. The discarded first model-loading take used 253 characters. Its 275-character replacement is included in the retained text. At **$0.08 per 1,000 characters**, the voice work adds **$0.11368**. The two immediate subscription-counter checks each returned a zero change. The production key could not retrieve itemized history, so a settled per-take charge is unavailable. [Narration and timings](NARRATION.md) · [Voice generation script](../../scripts/intro-tour/eleven.py) · [ElevenLabs API pricing](https://elevenlabs.io/pricing/api)

The render ran locally. **8 min 34 s** elapsed from issuing the Remotion command to the completed MP4, including bundling and the audio mux. The Windows probe shortcut failed after the picture encoded. The successful mux and verification used the installed FFmpeg 9.0.2 `bin` directory directly. FFmpeg copied the encoded picture and added the finalized WAV as AAC. The workstation’s electricity, depreciation, operator time and any fixed subscription or licensing fees have no measured allocation in the estimate.

## Pictures, source and generated code

| Scene | Picture duration | Screenshot input uses | Product source files in the registry | Dedicated scene TSX lines |
|---|---:|---:|---:|---:|
| Open on the request | 9.80 s | 0 | 0 | 34 shared with the close |
| Index Gin | 14.57 s | 1 | 6 | 166 |
| Search for the route | 12.77 s | 1 | 4 | 104 |
| Load the local GPU model | 23.53 s | 3 | 7 | 170 |
| Open a chat citation | 13.63 s | 3 | 4 | 167 |
| Trace the verified calls | 13.23 s | 2 | 5 | 115 |
| Return to the request | 8.00 s | 0 | 0 | Same opening component |

The seven scenes occupy 2,866 frames before transitions. Six overlaps of 20 frames produce **2,746 delivered frames at 30 fps**. The seven measured speech windows cover 76.00 seconds. The remaining picture time accommodates pauses, transitions and the closing hold. [Measured timeline](../../src/compositions/intro-v5/timeline.json)

- **Screenshots.** All **nine** dark picture files were reused, comprising seven WebP crops and two original PNGs. They came from **eight** capture IDs and appear in **ten** scene references. Chat uses two crops of the answer capture, and search and graph reuse the same search image. **Zero** new screenshots were captured. One existing recording supplied GPU readings. The registry lists 25 inputs in total, including fonts, font licenses, takes and the voice mix. [Video registry](../../../videos/videos.registry.json) · [Picture provenance](STORYBOARD.md)
- **Code scanned in the demo.** Gin indexing run `dc158e1c-0430-4091-8bed-8a02f135785c` scanned and processed **121 files** and reported zero file failures. Its 121 indexed document paths map to **28,846 physical lines** at revision `73726dc60`, including **23,374 lines in 97 Go files**. The other 24 files contain documentation, configuration and build material. The run linked 2,371 references and embedded 1,113 texts. It took place on November 28, before video production. [Pinned Gin source tree](https://github.com/gin-gonic/gin/tree/73726dc606796a025971fe451f0aa6f1b9b847f6)
- **ContextIndex code inspected during production.** The tool transcripts contain **331 distinct, nonblank line-numbered matches from 51 existing files** across `src` (25), `tools` (21) and `tests` (5). Each match was checked against the same path and line at the pre-production commit `926e5770f`. This is a lower bound because whole-file reads and unnumbered excerpts also informed the work.
- **Product source behind the reconstructions.** The video registry identifies **eight product components and 26 distinct backing files**, containing **6,837 physical lines** at the implementation commit. These comprise 3,763 Razor lines, 2,325 C# lines and 749 CSS lines. This measures the size of the registered dependencies, which overlap the files inspected during production. [Registered components and paths](../../../videos/videos.registry.json)
- **Remotion code delivered.** Commit `fd6327efa` added **837 physical TSX lines in nine new composition files**, plus two registration lines in `Root.tsx`, for **839 added TSX lines**. The total includes 25 shared crop-helper lines and 56 composition-wrapper lines. Two new Python tools added 132 lines. Changes to two existing Python scripts added 52 and removed 31. The generated timeline contains a further 232 JSON lines. The TSX count excludes Python, JSON, narration and generated catalogs. [Composition source](../../src/compositions/intro-v5/) · [Production tools](../../scripts/intro-v5/)

## Unit costs for comparing future videos

Each row divides the same unrounded **$37.4156864** direct-production estimate by a different measure of this cut. Read each row independently. The local Gin scan and the reused screenshots have no separately measured production charge.

| Comparison unit | Quantity in this cut | Historical cost per unit |
|---|---:|---:|
| Finished second | 91.5333 | $0.41 |
| Finished minute | 1.5256 | $24.53 |
| Animated product interaction | 5 | $7.48 |
| Reused screenshot input | 9 | $4.16 |
| 100 added Remotion TSX lines | 8.39 hundreds | $4.46 |
| File indexed in the demonstrated Gin run | 121 | $0.31 |

For another production, record fresh captures and reused inputs separately, take duration from the final frame count, and count every synthesis attempt that returned audio. Apply the project’s dated model rates to its metered tokens, add the voice character cost and any measured render-service charges, then divide by finished minutes. This cut supplies a reference point for work with five reconstructions and existing captures. The cost of producing a new screenshot needs a run that actually captures one.

## Reproducing the measurements

The archived first delivery is `artifacts/media/renders/history/contextindex-intro-v5.cut-1.en.mp4`, **17,267,416 bytes**, H.264 at 1920 × 1080 with 48 kHz stereo AAC. Its SHA-256 is `c948820c98bc477f97fd49d65a999da091f07a2a2daad7d267c81dad2b9abdf3`. All 25 input hashes matched. The decoded export passed audio-alignment checks in all seven scenes. Commit `d8ad5ef72` records the MP4 fingerprint and `9816ef06f` on `media-assets` holds the voice takes and original model PNGs. [Export checks](../../scripts/intro-v5/verify.py) · [Studio and export commands](STORYBOARD.md)

To reproduce the first delivery, run the following in a checkout of `d8ad5ef72` with that revision’s inputs and MP4 present. Git counts added and removed physical lines, including blanks and comments. For the Gin line count, match the run’s 121 project document paths to blobs at its pinned revision and sum their `splitlines()` lengths. The pricing table preserves the aggregate token counts needed to recalculate costs without access to private session logs.

```powershell
git diff --numstat fd6327efa^ fd6327efa -- tools/media/remotion/src tools/media/remotion/scripts
python tools/media/remotion/scripts/intro-v5/verify.py --export artifacts/media/renders/contextindex-intro-v5.en.mp4
```
