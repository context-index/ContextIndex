# Tutorial sample: How to load a chat model

A short tutorial (74.6 s, 1920 × 1080, 30 fps, H.264 CRF 18 + AAC 192 kbit/s, −16.0 LUFS) made only to check the approach for ContextIndex tutorial videos: a real recording
of the running web app, a drawn mouse pointer that moves to and clicks the real elements, a click ripple, a gentle highlight and
camera zoom on the element being explained, small step labels above the window, and the Jesse voice-over. No subtitles and no
narration text on the picture. Script: [`scripts/narration.json`](scripts/narration.json); render:
[`renders/tutorial-load-chat-model.mp4`](renders/tutorial-load-chat-model.mp4) (stills in `renders/stills/`; review copy in
`C:\Users\husam\Videos\ContextIndex\intro-v4\`).

Steps shown: 1 open Local AI models (sidebar), 2 pick a model (IBM Granite 3.3 2B, installed, in the curated models), 3 choose the
device (Automatic, CPU only, RTX 5080, Radeon 890M; RTX 5080 chosen), 4 load it (warm-up on the model's card in "Loaded models":
reading the file, loading the weights onto the GPU, the first-load GPU self-test), 5 check that it runs (device and layers, memory,
tokens per second while a question is answered in another tab), 6 eject it.

| Step | Command |
|---|---|
| Voice takes (ElevenLabs Jesse, only missing takes; spends characters) | `python scripts/eleven.py speak` |
| Spoken lengths of the takes -> `src/voice.json` (no API calls) | `python scripts/voice.py` |
| Recording (the app must run, see below) -> `public/clip.mp4`, `src/events.json` | `cd recorder && node rec.mjs` |
| Shorten a long GPU self-test wait (only when the load ran past its line) -> `public/clip.mp4`, `src/events.json` | `python scripts/retime.py` |
| Voice track + timeline -> `public/voice.wav`, `src/timeline.json` | `python scripts/build-audio.py` |
| Preview | `npx remotion studio` |
| Render (picture with Remotion, then the voice muxed) | `bash scripts/render.sh [out-dir] [concurrency]` |
| Stills | `node scripts/stills.mjs <dir> <frame>[:name] ...` |

The recorder writes `recorder/clip-raw.mp4` and `src/events-raw.json`; `retime.py` turns them into `public/clip.mp4` and
`src/events.json` (`clip-raw.mp4` is not committed: in the committed take it is identical to `public/clip.mp4`, so copy that file to
`recorder/clip-raw.mp4` before running `retime.py` again). On a busy machine the first-load GPU self-test can take 15 s instead of about 3 s; then `retime.py` plays only
that wait faster and the composition shows a small "N× speed" badge for exactly that span. In the take used for the render the
machine was quiet enough (load 9.5 s from the click, of which the self-test took 4.8 s): no speed-up, no badge. If the long path of the project makes
Remotion's browser exceed Windows' MAX_PATH through the `node_modules` junction, set `REMOTION_BROWSER` to the headless shell's
path (`remotion.config.ts`, `render.sh` and `stills.mjs` use it).

## How the recording works

`recorder/rec.mjs` drives headless Chrome with Playwright (1440 × 810 CSS px at device scale 1.5 = 2160 × 1215 frames, dark theme,
English) and captures the Chrome DevTools screencast as lossless PNG frames with timestamps, turned into a constant 30 fps clip.
Each step lasts as long as its narration line (from `src/voice.json`) plus 0.9 s, so the voice and the picture stay together; the
model load takes its real time. While it works the recorder writes `src/events.json`: the pointer path (eased moves), the clicks,
the highlighted boxes and zoom targets, the step labels and where each line starts. `src/Tutorial.tsx` draws the pointer, ripples,
rings and the camera (a critically damped zoom of at most 1.18×, so the 2160 px source stays sharp in the 1600 px window) from it.

The device list: the app uses a native `<select>`, and headless Chrome draws no popup for it. While the pointer chooses, the recorder
shows the select's own options (texts and disabled states read from the element) in a list under it, then sets the value with
`selectOption`, which is the real change (saved and audited by the app). Everything else is the real UI, clicked for real.

Before the recording the helper tab unloads every model and sets Granite's device back to Automatic.
`recorder/reset-selftest.py <cache>/chat-models <sha>` removes the GPU self-test result of the recorded build from the shared model
cache (and restart the app), so the load shows the first-load self-test.

## The app for the recording

ContextIndex.Web published (Release) from `git archive` of main at `906546a1` into the scratchpad, run on `http://127.0.0.1:5391`
with a temporary copy of the documentation demo data (`docs-b/work/data`: admin `admin` / the showcase password, six example
projects, chat enabled, default model Granite 3.3 2B) and the shared chat-model cache (`ContextIndex__Chat__ModelsDirectory` =
`docs-b/work/cache/chat-models`; Granite 3.3 2B Q4_K_M and Qwen2.5 0.5B, nothing downloaded):

```bash
ContextIndex__DataDirectory=<scratch>/tut-run/data ContextIndex__Chat__ModelsDirectory=<scratch>/docs-b/work/cache/chat-models \
  ./ContextIndex.Web.exe --urls http://127.0.0.1:5391
```

As in the docs captures, local paths are shown neutrally (`lib.mjs`) and the live resource indicator is hidden.
`recorder/probe.mjs` prints the boxes of the page's elements and takes screenshots; `recorder/loadtest.mjs` times one load.

`node_modules` (Remotion 4.0.546) and `recorder/node_modules` (playwright-core 1.56.1) were junctions to other scratchpad
projects; install with `npm install` in both folders.
