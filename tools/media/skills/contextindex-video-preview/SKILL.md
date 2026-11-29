---
name: contextindex-video-preview
description: Revise a ContextIndex product intro, diagnose narration joins, and hand the owner a working Remotion Studio preview before rendering the reviewed cut.
---

# ContextIndex product intro review

Keep the editable TSX scenes, measured timeline, script and input manifest in the repository. For a new cut, record changed binary inputs under a versioned path on the local `media-assets` branch so a previous cut can still be restored. Reuse existing captures and unchanged voice takes. Synthesize only the lines whose delivery or text needs to change.

Frame the opening and closing around what the index and local AI do for the viewer. Use the demo repository for specific evidence inside the product. For indexing scenes, consult the marketing website’s `wwwroot/js/hero-background.js` for its vector fragments and math. Make them readable beside the product and keep illustrative graphics clear of measured run data. Use the previously approved `intro-narrated` camera and `intro-tour` storyboard as references for entrances, drift, depth and a settled reading position.

For a reported sound or pause, inspect the actual delivered audio around the timestamp, the raw take, the new mix and the neighbouring speech boundaries. Keep consonants, taper the tail and verify the silence between takes. Play the same section in the browser with narration enabled.

Serve the exact composition locally and provide the working deep link, the editable source location and the Windows restart command. Verify the preview plays, scrubs, loads its assets and plays the correct voice. Let the owner review this revision before encoding its MP4. New screenshots and publication follow the owner’s existing media approvals.

Record finished or preview duration, frames, fresh and reused screenshots, take and character counts, demonstrated source volume, changed Remotion code and any measured generation costs. Mark estimates and their cutoff. The v5 source, commands, historical costs and timing evidence are in `tools/media/remotion/narration/intro-v5/` from the ContextIndex repository root.
