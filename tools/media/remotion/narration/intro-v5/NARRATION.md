# English narration for intro v5

Studio cut 4 runs **3,250 frames at 30 fps (108.33 s)**. Its ten Jesse recordings contain **237 spoken words** and **1,387 characters**. Counts use the pronunciation script where provided. Timing is rounded to video frames.

| Take | Picture (s) | Speech (s) | English script |
|---|---:|---:|---|
| open | 0.00–10.10 | 0.53–9.07 | ContextIndex connects your coding assistant to indexed code and documentation through the Model Context Protocol, or MCP. |
| mcp | 9.43–19.33 | 9.97–18.60 | Your assistant searches Gin with a read-only tool. The result gives a file path and line range. A second tool opens the cited passage. |
| index | 18.67–32.23 | 19.20–31.40 | First, index the project. ContextIndex scans the files, extracts their contents, and connects the symbols it finds. Watch the stage counts advance until the run finishes. |
| embed | 31.57–51.10 | 32.10–50.20 | Embeddings turn passages into searchable vectors. Choose multilingual E5 for speed, EmbeddingGemma for code, or BGE-M3 for long passages. To add another, find it on Hugging Face, check ONNX compatibility, then download it. |
| search | 50.43–58.77 | 50.97–57.70 | Hybrid search combines keywords and meaning. Each match points to the original file and lines. |
| connect | 58.10–64.17 | 58.63–63.17 | Follow Gin’s two outgoing calls to see the source behind each connection. |
| library | 63.50–76.23 | 64.03–75.33 | Chat models generate answers. For a larger one, open Local AI models, search Hugging Face, and download a GGUF file that fits your memory. |
| load | 75.57–95.70 | 76.10–94.97 | To ask the next question on this machine, load a local chat model. Watch it read the file and move layers onto the graphics card. On this first load, it tests the device before preparing the context. When the model starts answering, its card shows how fast it generates text. |
| answer | 95.03–102.20 | 95.57–101.20 | Ask about the code. Open the citation under the answer and check the lines yourself. |
| close | 101.53–108.33 | 102.40–106.53 | Connect your assistant through MCP. Check the cited lines. |

## Voice and timing

Jesse – Elearning (`4N8zjn9tVNuDEBFWVHAq`), ElevenLabs Multilingual v2, speed 1.0, stability 0.5, similarity 0.75, style 0 and speaker boost on. Five new takes cover embedding selection (234 characters), hybrid search (94), graph (73), chat-model download (142) and the cited answer (84). The other five takes reuse their recorded performances. The original review 3 mix and its eight-line script can be restored at source revision `e68735f79`. The current registry resolves all ten inputs and the new mix, archived at `d21eeb538` on local `media-assets`.

The GPU speech ends at **94.97 s** and chat starts at **95.57 s**, a **0.60-second** pause. The mix keeps 75 ms of audio after each measured line and tapers the last 25 ms. The verifier checks for unexpected signals between all ten takes. The closing invitation holds for 1.8 seconds after the final word.

The final mix is stereo PCM at 48 kHz. FFmpeg measured −16.0 LUFS integrated, 2.7 LU range and −4.5 dBTP. The generated timeline records its SHA-256 so Studio requests the correct audio after edits. Voice and picture timing come from the same timeline. [Mix and production measurements](PRODUCTION.md) · [Studio, editing and audio commands](STORYBOARD.md)
