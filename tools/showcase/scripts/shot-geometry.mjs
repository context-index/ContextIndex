// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// Prints where a capture's marked regions land on the composed image (stage coordinates, as templates/docs/docs.js computes them).
// Usage: node shot-geometry.mjs <work>/docs-captures/manifest.json <name>.<lang>.<theme> [...]
import { readFileSync } from "node:fs";

const manifest = JSON.parse(readFileSync(process.argv[2], "utf8"));
const round = v => Math.round(v * 10) / 10;
for (const key of process.argv.slice(3)) {
    const shot = manifest[key];
    if (!shot) {
        console.log(`${key}: no such capture`);
        continue;
    }
    let content, width, height;
    if (shot.kind === "page") {
        const s = 1020 / shot.width, shown = shot.height * s;
        width = 1100;
        height = (shot.fade ? 80 : 120) + shown;
        content = { x: 40, y: 80, s };
    } else {
        const pad = shot.pad || 0, s = Math.min(1, (1100 - 80 - 2 * pad) / shot.width);
        const top = shot.fadeTop ? 0 : 40, bottom = shot.fadeBottom ? 0 : 40;
        width = shot.width * s + 2 * pad + 80;
        height = top + shot.height * s + 2 * pad + bottom - (shot.fadeTop ? pad : 0) - (shot.fadeBottom ? pad : 0);
        content = { x: 40 + pad, y: top + (shot.fadeTop ? 0 : pad), s };
    }
    console.log(`${key}: ${shot.kind}, capture ${shot.width} x ${shot.height}, image ${round(width)} x ${round(height)}, scale ${round(content.s * 1000) / 1000}`);
    (shot.marks || []).forEach((mark, i) => {
        const b = shot.boxes?.[mark];
        const box = b ? [content.x + b[0] * content.s, content.y + b[1] * content.s, b[2] * content.s, b[3] * content.s].map(round).join(", ") : "missing";
        console.log(`  ${i + 1} ${mark}: ${box}${(shot.framed || []).includes(mark) ? " (framed)" : ""}`);
    });
}
