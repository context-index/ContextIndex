// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Cli;

/// <summary>The entry point of the command-line tool; the commands are in <see cref="Framework.CliCatalog"/>.</summary>
public static class Program
{
    public static Task<int> Main(string[] args) =>
        // The PDF helper of ContextIndex Engine (Analyzers/Attachments/EnginePdfAnalyzer.cs): this executable started again to read one PDF file.
        Analyzers.Attachments.EnginePdfAnalyzer.RunHelperIfRequested(args, typeof(Program)) ? Task.FromResult(0) : Framework.CliApplication.RunAsync(args);
}
