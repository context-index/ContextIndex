#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import screenshots from './current-screenshots.cjs';

const {available, total} = screenshots.readScreenshots();
console.log(`Screenshots: ${available.length} ready, ${total - available.length} awaiting an updated capture.`);
