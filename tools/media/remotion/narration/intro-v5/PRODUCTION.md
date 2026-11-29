# Intro v5 production cost and measurements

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

The final local output is `artifacts/media/renders/contextindex-intro-v5.en.mp4`, **17,267,416 bytes**, H.264 at 1920 × 1080 with 48 kHz stereo AAC. Its SHA-256 is `c948820c98bc477f97fd49d65a999da091f07a2a2daad7d267c81dad2b9abdf3`. All 25 input hashes matched. The decoded export passed audio-alignment checks in all seven scenes. Commit `d8ad5ef72` records the MP4 fingerprint and `9816ef06f` on `media-assets` holds the voice takes and original model PNGs. [Export checks](../../scripts/intro-v5/verify.py) · [Studio and export commands](STORYBOARD.md)

Run the following from the repository root with the media inputs and output present. Git counts added and removed physical lines, including blanks and comments. For the Gin line count, match the run’s 121 project document paths to blobs at its pinned revision and sum their `splitlines()` lengths. The pricing table preserves the aggregate token counts needed to recalculate costs without access to private session logs.

```powershell
git diff --numstat fd6327efa^ fd6327efa -- tools/media/remotion/src tools/media/remotion/scripts
python tools/media/remotion/scripts/intro-v5/verify.py --export artifacts/media/renders/contextindex-intro-v5.en.mp4
```
