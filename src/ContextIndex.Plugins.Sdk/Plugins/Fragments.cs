// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// Plugin that understands embedded fragments of a language (e.g. fenced <c>sql</c> blocks inside Markdown).
/// The indexing engine routes fragments to the first implementation whose <see cref="CanAnalyzeFragment"/> matches.
/// </summary>
public interface IFragmentLanguageAnalyzer
{
    string Id { get; }
    bool CanAnalyzeFragment(string language);
    Task<DocumentAnalysis> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken);
}
