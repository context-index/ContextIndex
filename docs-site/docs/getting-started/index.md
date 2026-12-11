---
title: "Getting started"
description: "Start here: what ContextIndex does, what your machine needs, and the way from the download to the first search and the first connected coding agent."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

This section takes you from nothing to a working installation: a project is indexed, you have searched it, and your coding agent
asks ContextIndex instead of reading your files one by one.

## The path {#the-path}

| Step | Page | Time |
|---|---|---|
| 1. Understand what ContextIndex is and what it does with your files | [What is ContextIndex?](./getting-started/what-is-contextindex) | 3 minutes |
| 2. Check that your machine is suitable | [System requirements](./getting-started/system-requirements) | 2 minutes |
| 3. Download, start, create the administrator, index a project, search, connect an agent | [Quick start](./getting-started/quick-start) | 5 to 10 minutes plus indexing |
| 4. The setup page in detail: SQLite or PostgreSQL, the setup token | [First-run setup](./getting-started/first-run-setup) | when needed |
| 5. Learn the words used everywhere: projects, source folders, chunks, embeddings, entities | [Concepts and glossary](./getting-started/concepts) | 5 minutes |

## Which installation? {#which-installation}

| Situation | Installation | Database |
|---|---|---|
| Your own Windows PC | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (default) |
| Your own Linux workstation | [Linux](./installation/linux) | SQLite |
| A Mac with Apple Silicon | [macOS](./installation/macos) | SQLite |
| Containers, or a quick test without installing anything | [Docker](./installation/docker) | SQLite, or PostgreSQL with the overlay |
| A server for a team | [Linux](./installation/linux) or [Docker](./installation/docker), Central mode | [PostgreSQL with pgvector](./installation/postgresql) |

All installations offer the same features. Only the GPU acceleration of the local AI chat depends on the platform (Windows and Linux on
x64; see [System requirements](./getting-started/system-requirements#gpu-optional)).

## After the start {#after-the-start}

- [The user guide](./user-guide) explains every screen of the web interface.
- [Administration & configuration](./administration) covers users, sign-in, databases, settings and security.
- [Troubleshooting](./troubleshooting) lists problems by message and symptom.
