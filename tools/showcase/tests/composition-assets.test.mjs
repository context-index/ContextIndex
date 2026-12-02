// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0

import assert from 'node:assert/strict';
import { access, readFile } from 'node:fs/promises';
import test from 'node:test';

test('the documentation frame can load every stylesheet and script it declares', async () => {
    const frame = new URL('../templates/docs/shot.html', import.meta.url);
    const html = await readFile(frame, 'utf8');
    const paths = Array.from(html.matchAll(/<(?:link|script)\b[^>]*?\s(?:href|src)="([^"]+)"/g), match => match[1]);
    assert.ok(paths.includes('../_showcase.css'), 'the frame needs the shared canvas reset');
    for (const path of paths) {
        await access(new URL(path, frame));
    }
});
