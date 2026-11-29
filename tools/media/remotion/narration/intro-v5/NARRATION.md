# Narration for ContextIndex intro v5

Studio cut 3 leads with the **Model Context Protocol (MCP)**. Eight measured Jesse takes contain **220 spoken words** and fill **2,864 frames at 30 fps (95.47 s)**. Count the whitespace-delimited words of each pronunciation script when supplied. Speech boundaries are rounded to video frames.

| Take | Picture (s) | Speech (s) | English script |
|---|---:|---:|---|
| open | 0.00–10.10 | 0.53–9.07 | ContextIndex connects your coding assistant to indexed code and documentation through the Model Context Protocol, or MCP. |
| index | 9.43–24.00 | 9.97–22.17 | First, index the project. ContextIndex scans the files, extracts their contents, and connects the symbols it finds. Watch the stage counts advance until the run finishes. |
| mcp | 23.33–33.23 | 23.87–32.50 | Your assistant searches Gin with a read-only tool. The result gives a file path and line range. A second tool opens the cited passage. |
| search | 32.57–45.33 | 33.10–43.03 | Type the question the way you’d ask a teammate. The results lead from the router code to an example in the guide, with a file and line range for each match. |
| load | 44.67–64.80 | 45.20–64.07 | To ask the next question on this machine, load a local chat model. Watch it read the file and move layers onto the graphics card. On this first load, it tests the device before preparing the context. When the model starts answering, its card shows how fast it generates text. |
| answer | 64.13–76.77 | 64.67–74.23 | Now ask the local model about the code you found. Open the citation beneath its answer to see the passage it used and check the exact lines for yourself. |
| connect | 76.10–89.33 | 76.63–87.47 | There’s another way into this question. The connections beside the search results show how Gin registers a route. Follow both calls from its routing method to see the evidence for each link. |
| close | 88.67–95.47 | 89.53–93.67 | Connect your assistant through MCP. Check the cited lines. |

## Voice and timing

ElevenLabs Jesse – Elearning (`4N8zjn9tVNuDEBFWVHAq`), `eleven_multilingual_v2`, stability 0.5, similarity 0.75, style 0, speaker boost on, speed 1.0. Three fresh recordings introduce MCP, narrate its two tool calls and close on connecting a coding assistant. They used 122, 134 and 58 characters. Indexing, web search, local models, chat and graph reuse the previous performances. The complete spoken script contains 1,259 characters. The three new takes and their mix are in `intro-v5/review-03/` at `6c1a49e1c` on the local `media-assets` branch. The registry resolves the earlier five takes from their original paths.

The local GPU line ends at 64.07 s and chat begins at 64.67 s. The mix keeps a 75 ms tail after each measured line and tapers its last 25 ms. The verifier samples the quiet part of each join and checks the 0.60 s GPU-to-chat pause. Six reading frames on that shot preserve the repair made after the first MP4. Adjacent picture sequences overlap by 20 frames. The closing lockup holds 1.8 seconds after the last word.

The stereo 48 kHz mix measured −16.0 LUFS integrated, 3.7 LU loudness range and −4.5 dBTP. Rebuilding the measured timeline records the WAV’s SHA-256 so an already-open Studio tab requests the revised audio. For picture edits, save the TSX and continue previewing. [Studio, editing and audio commands](STORYBOARD.md)
