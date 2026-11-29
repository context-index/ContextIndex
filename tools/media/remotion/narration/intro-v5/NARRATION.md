# Narration for ContextIndex intro v5

**208 spoken English words.** Seven Jesse takes fill a measured edit of **2,746 frames at 30 fps (91.53 s)**. Count whitespace-delimited words in `say` when present, otherwise in `text`. Jesse pronounces the brand as “Context Index”.

| Take | Picture (s) | Speech (s) | English script |
|---|---:|---:|---|
| open | 0.00–9.80 | 0.53–8.77 | How does Gin get a name out of a request path? Let’s follow that question through ContextIndex, starting with the repository. |
| index | 9.13–23.70 | 9.67–21.87 | First, index the project. ContextIndex scans the files, extracts their contents, and connects the symbols it finds. Watch the stage counts advance until the run finishes. |
| search | 23.03–35.80 | 23.57–33.50 | Type the question the way you’d ask a teammate. The results lead from the router code to an example in the guide, with a file and line range for each match. |
| load | 35.13–58.67 | 35.67–54.53 | To ask the next question on this machine, load a local chat model. Watch it read the file and move layers onto the graphics card. On this first load, it tests the device before preparing the context. When the model starts answering, its card shows how fast it generates text. |
| answer | 58.00–71.63 | 58.53–69.13 | Now ask how the handler reads that name. Follow the citation beneath the answer to the guide, where you can check the route pattern and the call that reads the parameter. |
| connect | 70.97–84.20 | 71.50–82.33 | There’s another way into this question. The connections beside the search results show how Gin registers a route. Follow both calls from its routing method to see the evidence for each link. |
| close | 83.53–91.53 | 84.40–89.73 | Open your own project in ContextIndex and follow a question back to its source. |

## Recording

ElevenLabs Jesse – Elearning (`4N8zjn9tVNuDEBFWVHAq`), `eleven_multilingual_v2`, stability 0.5, similarity 0.75, style 0, speaker boost enabled, speed 1.0. The neighbouring lines supply intonation context. Each take is archived as `intro-v5/voice-raw/<line id>.mp3` on `media-assets`.

`scripts/intro-tour/build-timeline.py --intro intro-v5` trims each take, measures its speech window and places it on a 30 fps timeline. The `holdAfterFrames` values in `narration.json` reserve reading time after the line, including 108 frames for the GPU, 54 for the search results and 60 for the cited answer. Adjacent pictures overlap by 20 frames. The voice lines are sequential. The closing picture holds for 1.8 seconds after the last word.

The final `public/intro-v5/voice.wav` is stereo PCM at 48 kHz. FFmpeg’s EBU R128 pass measured −16.0 LUFS integrated, 4.9 LU loudness range and −4.5 dBTP. `src/compositions/intro-v5/timeline.json` supplies the scene boundaries and composition length.

See [the storyboard and production commands](STORYBOARD.md) for input preparation, Studio preview and export.
