// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// The media tool: see tools/media/README.md. Also reachable as `dotnet run --project tools/showcase -- media <command>`.
// UTF-8 output: the translation commands print every UI language (Arabic, Greek), also into pipes on Windows.
System.Console.OutputEncoding = new System.Text.UTF8Encoding(false);
return ContextIndex.Media.Cli.MediaCli.Execute(args);
