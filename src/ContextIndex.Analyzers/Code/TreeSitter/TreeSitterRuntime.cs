// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Loads the native Tree-sitter runtime and grammars (TreeSitter.DotNet) once per process. Every failure - a missing or incompatible
/// native library, an unsupported platform, the kill switch - makes a grammar unavailable, so that its files are analyzed by the structural
/// analyzer instead (<see cref="GenericCodeAnalyzer"/>). Nothing here throws.
/// </summary>
internal static class TreeSitterRuntime
{
    /// <summary>
    /// Environment variable that turns the Tree-sitter analyzer off (<c>0</c>, <c>false</c>, <c>off</c>, <c>no</c>): all files then use the
    /// structural analyzer, as before the Tree-sitter analyzer existed.
    /// </summary>
    public const string EnvironmentVariable = "CONTEXTINDEX_TREE_SITTER";

    private static readonly ConcurrentDictionary<string, Lazy<LoadedGrammar?>> Grammars = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string> Failures = new(StringComparer.Ordinal);

    /// <summary>Overrides the loader in tests (grammar name → language or exception); null uses the native libraries.</summary>
    internal static Func<string, Language>? LoaderOverride { get; set; }

    /// <summary>Overrides <see cref="EnvironmentVariable"/> in tests.</summary>
    internal static bool? EnabledOverride { get; set; }

    public static bool Enabled => EnabledOverride ?? Environment.GetEnvironmentVariable(EnvironmentVariable)?.Trim().ToLowerInvariant() is not ("0" or "false" or "off" or "no");

    /// <summary>The grammar, or null when it cannot be loaded on this machine (the reason is in <see cref="FailureOf"/>).</summary>
    public static LoadedGrammar? Grammar(string name)
    {
        if (!Enabled) return null;
        return Grammars.GetOrAdd(name, n => new Lazy<LoadedGrammar?>(() => Load(n), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    public static bool IsAvailable(string name) => Grammar(name) is not null;

    /// <summary>Why a grammar is unavailable (null when it loaded or was never requested).</summary>
    public static string? FailureOf(string name) => Failures.GetValueOrDefault(name);

    /// <summary>Forgets the loaded grammars and failures (tests switch the loader).</summary>
    internal static void Reset()
    {
        Grammars.Clear();
        Failures.Clear();
    }

    private static LoadedGrammar? Load(string name)
    {
        try
        {
            var language = LoaderOverride is { } loader ? loader(name) : new Language(name);
            // A parser per grammar proves that the runtime library loads, links and accepts the grammar's ABI version.
            using (var parser = new Parser(language))
            using (var tree = parser.Parse(""))
            {
                if (tree is null) throw new InvalidOperationException("The parser returned no tree.");
            }
            return new LoadedGrammar(name, language);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // DllNotFoundException, EntryPointNotFoundException, BadImageFormatException, PlatformNotSupportedException,
            // ArgumentException (ABI mismatch), TypeInitializationException ...
            Failures[name] = ex.GetType().Name + ": " + ex.Message;
            return null;
        }
    }
}

/// <summary>A loaded grammar with its node type names by symbol id (reading <see cref="Node.Type"/> marshals a new string per call).</summary>
internal sealed class LoadedGrammar
{
    private readonly string[] typeNames;

    public LoadedGrammar(string name, Language language)
    {
        Name = name;
        Language = language;
        var symbols = language.Symbols;
        typeNames = new string[symbols.Count];
        for (var i = 0; i < symbols.Count; i++) typeNames[i] = symbols[i].Name;
    }

    public string Name { get; }

    /// <summary>Shared by all parsers of the grammar (Tree-sitter languages are immutable); never disposed.</summary>
    public Language Language { get; }

    public string TypeOf(Node node)
    {
        var id = node.TypeId;
        return id < typeNames.Length ? typeNames[id] : node.Type;
    }
}
