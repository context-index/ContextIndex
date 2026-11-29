# Narration for ContextIndex intro v5

Studio cut 2 has **214 spoken English words** and **2,773 frames at 30 fps (92.43 s)**. Speech boundaries below are rounded to video frames. The word count uses each take’s pronunciation text when supplied. Jesse pronounces the brand as “Context Index”.

| Take | Picture (s) | Speech (s) | English script |
|---|---:|---:|---|
| open | 0.00–12.93 | 0.53–11.90 | How does a local AI find the right lines in your project? ContextIndex turns code and documentation into a searchable index. Let’s follow the evidence. |
| index | 12.27–26.83 | 12.80–25.00 | First, index the project. ContextIndex scans the files, extracts their contents, and connects the symbols it finds. Watch the stage counts advance until the run finishes. |
| search | 26.17–38.93 | 26.70–36.63 | Type the question the way you’d ask a teammate. The results lead from the router code to an example in the guide, with a file and line range for each match. |
| load | 38.27–58.40 | 38.80–57.67 | To ask the next question on this machine, load a local chat model. Watch it read the file and move layers onto the graphics card. On this first load, it tests the device before preparing the context. When the model starts answering, its card shows how fast it generates text. |
| answer | 57.73–70.37 | 58.27–67.83 | Now ask the local model about the code you found. Open the citation beneath its answer to see the passage it used and check the exact lines for yourself. |
| connect | 69.70–82.93 | 70.23–81.07 | There’s another way into this question. The connections beside the search results show how Gin registers a route. Follow both calls from its routing method to see the evidence for each link. |
| close | 82.27–92.43 | 83.13–90.63 | Index your own project, ask your local AI a question, and open the cited lines to check its answer. |

## Recording and the GPU-to-chat edit

ElevenLabs Jesse – Elearning (`4N8zjn9tVNuDEBFWVHAq`), `eleven_multilingual_v2`, stability 0.5, similarity 0.75, style 0, speaker boost on, speed 1.0. Cut 2 replaces the opening, chat and closing takes. Their 404 synthesis characters produced three new recordings. Indexing, search, GPU loading and graph reuse the previous performances. The registry resolves all seven raw takes and their mix from the local `media-assets` branch at `0215a78e9`. New audio lives under `intro-v5/review-02/`.

In the first delivered mix, the GPU narration ended at 54.53 s. A short sound from the take’s tail reached −10.2 dBFS near 55.2 s, followed by quiet until 58.53 s. The revised mixer includes 75 ms after each measured line and tapers the last 25 ms. Six reading frames after the GPU line replace the former 108. In cut 2 the line ends at 57.67 s and chat speech starts at 58.27 s. The central portion of that 0.60 s pause is digital silence. Check both 54–58 s and the new join during playback.

The seven takes sit in a stereo 48 kHz PCM WAV. FFmpeg measured −16.0 LUFS integrated, 3.6 LU loudness range and −4.5 dBTP. Adjacent pictures overlap by 20 frames. The closing lockup remains on screen for 1.8 seconds after speech. The verifier checks the length of the GPU-to-chat pause and samples the quiet part of every inter-take boundary. [Studio commands and storyboard](STORYBOARD.md)
