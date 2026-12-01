// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Dart;

/// <summary>
/// Language-aware Dart / Flutter analyzer built on <see cref="DartLexer"/> and <see cref="DartParser"/>.
/// Extracts the library, types (classes, widgets, mixins, enums, extensions, extension types, typedefs), members,
/// import/export graph, inheritance, Flutter widget/state links, retrofit/chopper REST client endpoints and
/// type usages, plus declaration-aligned chunks and sections.
/// </summary>
/// <remarks>
/// <para>Key scheme (lowercase): <c>library:dart:{libraryId}</c>, <c>type:dart:{libraryId}#{type}</c>,
/// <c>method:dart:{libraryId}#{type}.{name}</c> (setters <c>{name}=</c>, operators <c>operator{symbol}</c>),
/// <c>constructor:dart:{libraryId}#{type}.{Type[.named]}</c>, <c>field:dart:{libraryId}#{type}.{name}</c>,
/// <c>function:dart:{libraryId}#{name}</c>, <c>variable:dart:{libraryId}#{name}</c>. Typedefs use kind
/// <c>typedef</c> with a <c>type:</c> key so they resolve like types. Unresolved type targets use
/// <c>type:dart:#{name}</c> and are resolved centrally by short name.</para>
/// <para>Relations: imports/exports/parts → <c>imports</c> (properties directive, uri, prefix, show, hide, deferred,
/// conditional, condition); <c>part of</c> → <c>part_of</c>; <c>extends</c> → <c>inherits</c>; <c>with</c> →
/// <c>inherits</c> with <c>via=mixin</c>; <c>implements</c> → <c>implements</c>; mixin/extension <c>on</c> → <c>uses</c>
/// with <c>via=on</c>; extension type representation → <c>uses</c> with <c>via=representation</c>;
/// <c>State&lt;W&gt;</c> → <c>state_of</c> W; retrofit/chopper methods → <c>calls</c> an <c>endpoint</c> entity.
/// All of these use the context's fact certainty. Type usages inside members are <c>uses</c> relations: same-file
/// types with the fact certainty, other UpperCamelCase type-like references with <see cref="Certainty.Inferred"/>
/// (SDK and common Flutter types excluded, see <see cref="DartKnownTypes"/>).</para>
/// <para>Entity line ranges include annotations but not doc comments; chunks include doc comments.</para>
/// </remarks>
public sealed class DartAnalyzer : IContentAnalyzer
{
    public const string AnalyzerId = "dart";

    public string Id => AnalyzerId;
    public string DisplayName => "Dart / Flutter";
    public string Version => "1.0.0";
    public int Priority => 100;

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        var extension = string.IsNullOrEmpty(file.Extension) ? Path.GetExtension(file.RelativePath) : file.Extension;
        return string.Equals(extension.TrimStart('.'), "dart", StringComparison.OrdinalIgnoreCase);
    }

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Analyze(context, file));
    }

    /// <summary>Synchronous analysis; never throws for any input.</summary>
    public static DocumentAnalysis Analyze(AnalysisContext context, SourceFile file)
    {
        var analysis = new DocumentAnalysis();
        try
        {
            new DartKnowledgeBuilder(context, file, analysis).Build();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error,
                $"Dart analysis failed: {ex.GetType().Name}: {ex.Message}", null, AnalyzerId));
        }
        return analysis;
    }
}
