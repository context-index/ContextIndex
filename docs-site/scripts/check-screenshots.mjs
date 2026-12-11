#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
import screenshots from './current-screenshots.cjs';

const {available, total, themes} = screenshots.readScreenshots();
console.log(`Screenshots: ${available.length} ready, ${total - available.length} awaiting an updated capture.`);
for (const [theme, counts] of Object.entries(themes)) {
  console.log(`  ${theme}: ${counts.available} of ${counts.total} ready` + (theme === 'dark' ? ' (the light capture shows in the dark theme meanwhile)' : ''));
}
