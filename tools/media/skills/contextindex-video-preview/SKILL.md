---
name: contextindex-video-preview
description: Revise a ContextIndex product intro, diagnose narration joins, and hand the owner a working Remotion Studio preview before rendering the reviewed cut.
---

# ContextIndex product intro review

Keep the editable TSX scenes, measured timeline, script and input manifest in the repository. For a new cut, record changed binary inputs under a versioned path on the local `media-assets` branch so a previous cut can still be restored. Reuse existing captures and unchanged voice takes. Synthesize only the lines whose delivery or text needs to change.

Lead ContextIndex intros with the Model Context Protocol (MCP). Show how the viewer’s own coding assistant can retrieve indexed sources. Give MCP its own early interaction. Run the featured read-only tools against the showcase index, save the arguments and selected response fields, and verify that the opened lines fall inside the returned citation. A checked-in example lets Studio replay the result locally. For built-in chat, show the local model and its own citations. For indexing, use readable vector fragments and formulas from the marketing website’s `wwwroot/js/hero-background.js`. Use the `intro-narrated` camera and `intro-tour` storyboard as references for entrances, drift, depth and a settled reading position.

Rank scenes by the primary viewer task. Show the MCP result before the setup chapters. Put the embedding choice next to indexing, name what each model suits, and connect the external ONNX search, compatibility check and profile selection to retrieval. In the local chat chapter, show the external GGUF file choice, memory estimate and download. Distinguish the example download from the recorded model when they differ. Shorten supporting narration to make room for the explanation.

Keep the entire model card, including its bottom actions, inside both the browser viewport and the composition through every phase. Exercise the camera entrance and push as well as rest positions. In intro v5, run `scripts/intro-v5/check-framing.cjs` against the live Studio after a framing change.

For a reported sound or pause, inspect the actual delivered audio around the timestamp, the raw take, the new mix and the neighbouring speech boundaries. Keep consonants, taper the tail and verify the silence between takes. Play the same section in the browser with narration enabled.

Serve the exact composition locally and provide the working deep link, the editable source location and the Windows restart command. Document where to change captions, motion, example data and spoken text. A visual edit should update Studio on save. A remixed voice should refresh even in an already-open tab. Verify the preview plays, scrubs, loads its assets and plays the correct voice. Let the owner review this revision before encoding its MP4. New screenshots and publication follow the owner’s existing media approvals.

Record finished or preview duration, frames, fresh and reused screenshots, take and character counts, demonstrated source volume, changed Remotion code and any measured generation costs. Mark estimates and their cutoff. The v5 source, commands, historical costs and timing evidence are in `tools/media/remotion/narration/intro-v5/` from the ContextIndex repository root.
